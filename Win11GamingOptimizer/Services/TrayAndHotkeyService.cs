using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Win11GamingOptimizer.Services;

public enum BenchmarkHotkeyPreset
{
    Disabled,
    F10,
    F9,
    F11,
    ShiftF10,
    CtrlAltF10
}

/// <summary>
/// Pure Win32 System-Tray icon (Shell_NotifyIconW), native context menu,
/// anti-cheat-safe global benchmark hotkey (RegisterHotKey), and Task Scheduler autostart.
/// Zero WinForms dependency.
/// </summary>
public sealed class TrayAndHotkeyService : IDisposable
{
    public const string AutoStartTaskName = "MaseUtilityAutoStart";

    private const int HotkeyId = 0x4D55; // "MU"
    private const uint TrayCallbackMsg = 0x8001; // WM_APP + 1
    private const uint TrayIconId = 1;

    private const int WM_NULL = 0x0000;
    private const int WM_HOTKEY = 0x0312;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_CONTEXTMENU = 0x007B;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;

    private const uint VK_F9 = 0x78;
    private const uint VK_F10 = 0x79;
    private const uint VK_F11 = 0x7A;

    private const uint MF_STRING = 0x00000000;
    private const uint MF_SEPARATOR = 0x00000800;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_RIGHTBUTTON = 0x0002;

    private const uint IDM_OPEN = 1001;
    private const uint IDM_ECO = 1002;
    private const uint IDM_GAMING = 1003;
    private const uint IDM_PURGE_RAM = 1004;
    private const uint IDM_TOGGLE_BENCH = 1005;
    private const uint IDM_EXIT = 1006;
    private const uint IDM_NVAPP_STOP = 1007;
    private const uint IDM_NVAPP_START = 1008;

    private static readonly IntPtr IDI_APPLICATION = new(32512);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIcons);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hmenu, uint fuFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private IntPtr _hwnd;
    private HwndSource? _hwndSource;
    private IntPtr _hIcon;
    private bool _ownsIcon;
    private bool _trayVisible;
    private bool _hotkeyRegistered;
    private uint _taskbarCreatedMsg;
    private string _currentTooltip = "Mase Utility";
    private BenchmarkHotkeyPreset _activePreset = BenchmarkHotkeyPreset.Disabled;
    private DateTime _lastHotkeyUtc = DateTime.MinValue;
    private bool _disposed;

    public event Action? OpenRequested;
    public event Action? EcoModeRequested;
    public event Action? GamingModeRequested;
    public event Action? PurgeRamRequested;
    public event Action? BenchmarkHotkeyPressed;
    public event Action? StopNvidiaAppRequested;
    public event Action? StartNvidiaAppRequested;
    public event Action? ExitRequested;

    public BenchmarkHotkeyPreset ActivePreset => _activePreset;
    public bool IsTrayVisible => _trayVisible;
    public bool IsHotkeyRegistered => _hotkeyRegistered;

    public static BenchmarkHotkeyPreset ParsePreset(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return BenchmarkHotkeyPreset.F10;
        return Enum.TryParse<BenchmarkHotkeyPreset>(raw.Trim(), ignoreCase: true, out var preset)
            ? preset
            : BenchmarkHotkeyPreset.F10;
    }

    public static (uint Modifiers, uint VirtualKey, string DisplayLabel) GetHotkeySpec(BenchmarkHotkeyPreset preset) => preset switch
    {
        BenchmarkHotkeyPreset.F9 => (MOD_NOREPEAT, VK_F9, "F9"),
        BenchmarkHotkeyPreset.F10 => (MOD_NOREPEAT, VK_F10, "F10"),
        BenchmarkHotkeyPreset.F11 => (MOD_NOREPEAT, VK_F11, "F11"),
        BenchmarkHotkeyPreset.ShiftF10 => (MOD_SHIFT | MOD_NOREPEAT, VK_F10, "Shift + F10"),
        BenchmarkHotkeyPreset.CtrlAltF10 => (MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_F10, "Ctrl + Alt + F10"),
        _ => (0, 0, Localizer.T("Aus", "Off"))
    };

    public static string GetPresetLabel(BenchmarkHotkeyPreset preset) => preset switch
    {
        BenchmarkHotkeyPreset.Disabled => Localizer.T("Deaktiviert", "Disabled"),
        BenchmarkHotkeyPreset.F9 => "F9",
        BenchmarkHotkeyPreset.F10 => Localizer.T("F10 (Standard)", "F10 (Default)"),
        BenchmarkHotkeyPreset.F11 => "F11",
        BenchmarkHotkeyPreset.ShiftF10 => "Shift + F10",
        BenchmarkHotkeyPreset.CtrlAltF10 => "Ctrl + Alt + F10",
        _ => "F10"
    };

    public static bool IsAutoStartEnabled()
    {
        try
        {
            return CommandRunner.Run("schtasks.exe", $"/Query /TN \"{AutoStartTaskName}\"", 8000).Success;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TrayAndHotkeyService] IsAutoStartEnabled failed: {ex.Message}");
            return false;
        }
    }

    public static (bool Success, string Message) SetAutoStartEnabled(bool enable)
    {
        if (!enable)
        {
            var del = CommandRunner.Run("schtasks.exe", $"/Delete /TN \"{AutoStartTaskName}\" /F", 10000);
            if (del.Success || !IsAutoStartEnabled())
            {
                return (true, Localizer.T("Autostart deaktiviert.", "Startup task removed."));
            }
            return (false, Localizer.T(
                $"Autostart konnte nicht entfernt werden: {del.StdErr} {del.StdOut}".Trim(),
                $"Could not remove startup task: {del.StdErr} {del.StdOut}".Trim()));
        }

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return (false, Localizer.T(
                "Aktueller EXE-Pfad konnte nicht ermittelt werden.",
                "Could not resolve current executable path."));
        }

        var taskCmd = $"\\\"{exePath}\\\" --minimized";
        var res = CommandRunner.Run(
            "schtasks.exe",
            $"/Create /TN \"{AutoStartTaskName}\" /SC ONLOGON /RL HIGHEST /TR \"{taskCmd}\" /F",
            12000);

        if (res.Success)
        {
            return (true, Localizer.T(
                "Autostart aktiviert (startet minimiert ins System-Tray).",
                "Startup enabled (launches minimized to System Tray)."));
        }

        return (false, Localizer.T(
            $"Autostart konnte nicht eingerichtet werden: {res.StdErr} {res.StdOut}".Trim(),
            $"Could not create startup task: {res.StdErr} {res.StdOut}".Trim()));
    }

    public void Attach(IntPtr hwnd)
    {
        if (_hwnd != IntPtr.Zero || hwnd == IntPtr.Zero || _disposed) return;
        _hwnd = hwnd;
        _taskbarCreatedMsg = RegisterWindowMessageW("TaskbarCreated");

        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);

        LoadAppIcon();
    }

    private void LoadAppIcon()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                uint extracted = ExtractIconExW(exePath, 0, out var hLarge, out var hSmall, 1);
                if (extracted > 0)
                {
                    if (hSmall != IntPtr.Zero)
                    {
                        _hIcon = hSmall;
                        _ownsIcon = true;
                        if (hLarge != IntPtr.Zero) DestroyIcon(hLarge);
                        return;
                    }
                    if (hLarge != IntPtr.Zero)
                    {
                        _hIcon = hLarge;
                        _ownsIcon = true;
                        return;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TrayAndHotkeyService] ExtractIconExW failed: {ex.Message}");
        }

        _hIcon = LoadIconW(IntPtr.Zero, IDI_APPLICATION);
        _ownsIcon = false;
    }

    public void ShowTrayIcon(string tooltip)
    {
        if (_hwnd == IntPtr.Zero || _disposed) return;
        _currentTooltip = TruncateTip(tooltip);
        var data = BuildNotifyData(_currentTooltip);
        if (_trayVisible)
        {
            Shell_NotifyIconW(NIM_MODIFY, ref data);
        }
        else
        {
            _trayVisible = Shell_NotifyIconW(NIM_ADD, ref data);
        }
    }

    public void UpdateTooltip(string tooltip)
    {
        if (_hwnd == IntPtr.Zero || _disposed) return;
        _currentTooltip = TruncateTip(tooltip);
        if (!_trayVisible) return;
        var data = BuildNotifyData(_currentTooltip);
        Shell_NotifyIconW(NIM_MODIFY, ref data);
    }

    public void HideTrayIcon()
    {
        if (_hwnd == IntPtr.Zero || !_trayVisible) return;
        var data = BuildNotifyData(string.Empty);
        Shell_NotifyIconW(NIM_DELETE, ref data);
        _trayVisible = false;
    }

    public (bool Success, string StatusText) ApplyHotkey(BenchmarkHotkeyPreset preset)
    {
        if (_hwnd == IntPtr.Zero || _disposed)
            return (false, Localizer.T("Fenster-Handle noch nicht bereit.", "Window handle not ready yet."));

        if (_hotkeyRegistered)
        {
            UnregisterHotKey(_hwnd, HotkeyId);
            _hotkeyRegistered = false;
        }

        _activePreset = preset;
        if (preset == BenchmarkHotkeyPreset.Disabled)
        {
            return (true, Localizer.T("Hotkey deaktiviert.", "Hotkey disabled."));
        }

        var (mods, vk, label) = GetHotkeySpec(preset);
        if (RegisterHotKey(_hwnd, HotkeyId, mods, vk))
        {
            _hotkeyRegistered = true;
            return (true, Localizer.T(
                $"✓ {label} aktiv (Ingame EIN/AUS · anti-cheat-sicher)",
                $"✓ {label} active (in-game ON/OFF · anti-cheat safe)"));
        }

        return (false, Localizer.T(
            $"⚠ {label} bereits belegt — wähle z. B. Shift + F10",
            $"⚠ {label} already in use -- try Shift + F10"));
    }

    private NOTIFYICONDATAW BuildNotifyData(string tip) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = TrayIconId,
        uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
        uCallbackMessage = TrayCallbackMsg,
        hIcon = _hIcon,
        szTip = tip
    };

    private static string TruncateTip(string tip)
    {
        if (string.IsNullOrWhiteSpace(tip)) return "Mase Utility";
        return tip.Length <= 127 ? tip : tip[..127];
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_disposed) return IntPtr.Zero;

        if (_taskbarCreatedMsg != 0 && msg == (int)_taskbarCreatedMsg && _trayVisible)
        {
            _trayVisible = false;
            ShowTrayIcon(_currentTooltip);
            return IntPtr.Zero;
        }

        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastHotkeyUtc).TotalMilliseconds >= 500)
            {
                _lastHotkeyUtc = now;
                BenchmarkHotkeyPressed?.Invoke();
            }
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == (int)TrayCallbackMsg)
        {
            int mouseMsg = lParam.ToInt32() & 0xFFFF;
            if (mouseMsg is WM_LBUTTONUP or WM_LBUTTONDBLCLK)
            {
                OpenRequested?.Invoke();
                handled = true;
            }
            else if (mouseMsg is WM_RBUTTONUP or WM_CONTEXTMENU)
            {
                ShowContextMenu();
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        if (_hwnd == IntPtr.Zero || _disposed) return;

        var hMenu = CreatePopupMenu();
        if (hMenu == IntPtr.Zero) return;

        try
        {
            var (_, _, hkLabel) = GetHotkeySpec(_activePreset);
            var benchText = _activePreset == BenchmarkHotkeyPreset.Disabled
                ? Localizer.T("Benchmark EIN / AUS", "Benchmark ON / OFF")
                : Localizer.T($"Benchmark EIN / AUS ({hkLabel})", $"Benchmark ON / OFF ({hkLabel})");

            AppendMenuW(hMenu, MF_STRING, new UIntPtr(IDM_OPEN), Localizer.T("Mase Utility öffnen", "Open Mase Utility"));
            AppendMenuW(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(IDM_ECO), Localizer.T("Energiespar-Modus (Eco)", "Power Saver Mode (Eco)"));
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(IDM_GAMING), Localizer.T("Gaming-Modus", "Gaming Mode"));
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(IDM_PURGE_RAM), Localizer.T("Standby-RAM leeren", "Purge Standby RAM"));
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(IDM_TOGGLE_BENCH), benchText);
            AppendMenuW(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(IDM_NVAPP_STOP), Localizer.T("NVIDIA App komplett stoppen (Gaming)", "Stop NVIDIA App completely (Gaming)"));
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(IDM_NVAPP_START), Localizer.T("NVIDIA App starten", "Start NVIDIA App"));
            AppendMenuW(hMenu, MF_SEPARATOR, UIntPtr.Zero, null);
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(IDM_EXIT), Localizer.T("Beenden", "Exit"));

            GetCursorPos(out var pt);
            SetForegroundWindow(_hwnd);
            uint cmd = TrackPopupMenuEx(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.X, pt.Y, _hwnd, IntPtr.Zero);
            PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);

            switch (cmd)
            {
                case IDM_OPEN: OpenRequested?.Invoke(); break;
                case IDM_ECO: EcoModeRequested?.Invoke(); break;
                case IDM_GAMING: GamingModeRequested?.Invoke(); break;
                case IDM_PURGE_RAM: PurgeRamRequested?.Invoke(); break;
                case IDM_TOGGLE_BENCH: BenchmarkHotkeyPressed?.Invoke(); break;
                case IDM_NVAPP_STOP: StopNvidiaAppRequested?.Invoke(); break;
                case IDM_NVAPP_START: StartNvidiaAppRequested?.Invoke(); break;
                case IDM_EXIT: ExitRequested?.Invoke(); break;
            }
        }
        finally
        {
            DestroyMenu(hMenu);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_hwnd != IntPtr.Zero && _hotkeyRegistered)
        {
            UnregisterHotKey(_hwnd, HotkeyId);
            _hotkeyRegistered = false;
        }

        HideTrayIcon();

        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        if (_ownsIcon && _hIcon != IntPtr.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
            _ownsIcon = false;
        }
    }
}

