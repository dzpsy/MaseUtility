using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Win11GamingOptimizer.Services;

public sealed class NvidiaDisplayVibrance
{
    public uint DisplayIndex { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public int CurrentPercent { get; set; } = 50;
    public int MinPercent { get; set; }
    public int MaxPercent { get; set; } = 100;
    public int DefaultPercent { get; set; } = 50;
}

public sealed class NvidiaVibranceSnapshot
{
    public bool Available { get; set; }
    public string Reason { get; set; } = string.Empty;
    public List<NvidiaDisplayVibrance> Displays { get; set; } = [];

    public int PrimaryPercent => Displays.Count > 0 ? Displays[0].CurrentPercent : 50;
}

/// <summary>
/// Read/write NVIDIA Digital Vibrance directly through nvapi64.dll (dynamic NativeLibrary.TryLoad).
/// Zero overlay memory, 100% anti-cheat safe, works even while NVIDIA App / NvContainerLocalSystem is stopped,
/// and degrades cleanly on AMD/Intel systems.
/// </summary>
public static class NvidiaVibranceService
{
    private const uint ID_NvAPI_Initialize = 0x0150E828;
    private const uint ID_NvAPI_Unload = 0xD22BDD7E;
    private const uint ID_NvAPI_EnumNvidiaDisplayHandle = 0x9ABDD40D;
    private const uint ID_NvAPI_GetAssociatedNvidiaDisplayName = 0x22A78B05;
    private const uint ID_NvAPI_GetDVCInfoEx = 0x0E45002D;
    private const uint ID_NvAPI_SetDVCLevelEx = 0x4A82C2B1;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvDisplayDvcInfoEx
    {
        public uint Version;
        public int CurrentLevel;
        public int MinLevel;
        public int MaxLevel;
        public int DefaultLevel;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr NvQueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvInit();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvUnload();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvEnumDisplay(uint index, out IntPtr handle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvGetDisplayName(IntPtr handle, StringBuilder name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvGetDvcEx(IntPtr handle, uint outputId, ref NvDisplayDvcInfoEx info);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvSetDvcEx(IntPtr handle, uint outputId, ref NvDisplayDvcInfoEx info);

    public static int ClampPercent(int value) => Math.Clamp(value, 0, 100);

    private static uint MakeDvcVersion() => (1u << 16) | (uint)Marshal.SizeOf<NvDisplayDvcInfoEx>();

    private static bool TryBindNvApi(
        out IntPtr lib,
        out NvInit init,
        out NvUnload unload,
        out NvEnumDisplay enumDisp,
        out NvGetDisplayName getName,
        out NvGetDvcEx getDvc,
        out NvSetDvcEx setDvc,
        out string errorReason)
    {
        lib = IntPtr.Zero;
        init = null!;
        unload = null!;
        enumDisp = null!;
        getName = null!;
        getDvc = null!;
        setDvc = null!;
        errorReason = string.Empty;

        if (!NativeLibrary.TryLoad("nvapi64.dll", out lib))
        {
            errorReason = Localizer.T(
                "nvapi64.dll nicht gefunden (nur für NVIDIA-GPUs verfügbar).",
                "nvapi64.dll not found (available on NVIDIA GPUs only).");
            return false;
        }

        if (!NativeLibrary.TryGetExport(lib, "nvapi_QueryInterface", out var queryPtr) || queryPtr == IntPtr.Zero)
        {
            NativeLibrary.Free(lib);
            lib = IntPtr.Zero;
            errorReason = Localizer.T(
                "nvapi_QueryInterface fehlt im installierten Treiber.",
                "nvapi_QueryInterface export missing in installed driver.");
            return false;
        }

        var query = Marshal.GetDelegateForFunctionPointer<NvQueryInterface>(queryPtr);
        var pInit = query(ID_NvAPI_Initialize);
        var pUnload = query(ID_NvAPI_Unload);
        var pEnum = query(ID_NvAPI_EnumNvidiaDisplayHandle);
        var pName = query(ID_NvAPI_GetAssociatedNvidiaDisplayName);
        var pGet = query(ID_NvAPI_GetDVCInfoEx);
        var pSet = query(ID_NvAPI_SetDVCLevelEx);

        if (pInit == IntPtr.Zero || pUnload == IntPtr.Zero || pEnum == IntPtr.Zero
            || pName == IntPtr.Zero || pGet == IntPtr.Zero || pSet == IntPtr.Zero)
        {
            NativeLibrary.Free(lib);
            lib = IntPtr.Zero;
            errorReason = Localizer.T(
                "Digital-Vibrance-Funktionen in NVAPI nicht verfügbar.",
                "Digital Vibrance functions unavailable in NVAPI.");
            return false;
        }

        init = Marshal.GetDelegateForFunctionPointer<NvInit>(pInit);
        unload = Marshal.GetDelegateForFunctionPointer<NvUnload>(pUnload);
        enumDisp = Marshal.GetDelegateForFunctionPointer<NvEnumDisplay>(pEnum);
        getName = Marshal.GetDelegateForFunctionPointer<NvGetDisplayName>(pName);
        getDvc = Marshal.GetDelegateForFunctionPointer<NvGetDvcEx>(pGet);
        setDvc = Marshal.GetDelegateForFunctionPointer<NvSetDvcEx>(pSet);
        return true;
    }

    public static NvidiaVibranceSnapshot GetStatus()
    {
        var snap = new NvidiaVibranceSnapshot();
        IntPtr lib = IntPtr.Zero;

        try
        {
            if (!TryBindNvApi(out lib, out var init, out var unload, out var enumDisp, out var getName, out var getDvc, out _, out var err))
            {
                snap.Reason = err;
                return snap;
            }

            int initRc = init();
            if (initRc != 0)
            {
                snap.Reason = Localizer.T(
                    $"NVAPI konnte nicht initialisiert werden (Code {initRc}).",
                    $"Could not initialize NVAPI (code {initRc}).");
                return snap;
            }

            try
            {
                for (uint i = 0; i < 16; i++)
                {
                    if (enumDisp(i, out var handle) != 0 || handle == IntPtr.Zero)
                        break;

                    var nameBuf = new StringBuilder(64);
                    _ = getName(handle, nameBuf);

                    var info = new NvDisplayDvcInfoEx { Version = MakeDvcVersion() };
                    if (getDvc(handle, 0, ref info) == 0)
                    {
                        snap.Displays.Add(new NvidiaDisplayVibrance
                        {
                            DisplayIndex = i,
                            DisplayName = nameBuf.Length > 0 ? nameBuf.ToString() : $"DISPLAY{i + 1}",
                            CurrentPercent = info.CurrentLevel,
                            MinPercent = info.MinLevel,
                            MaxPercent = info.MaxLevel,
                            DefaultPercent = info.DefaultLevel
                        });
                    }
                }
            }
            finally
            {
                try { unload(); } catch { }
            }

            snap.Available = snap.Displays.Count > 0;
            if (!snap.Available && string.IsNullOrEmpty(snap.Reason))
            {
                snap.Reason = Localizer.T(
                    "Kein aktives NVIDIA-Display mit Digital-Vibrance-Support gefunden.",
                    "No active NVIDIA display with Digital Vibrance support found.");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvidiaVibranceService] GetStatus failed: {ex.Message}");
            snap.Available = false;
            snap.Reason = ex.Message;
        }
        finally
        {
            if (lib != IntPtr.Zero)
            {
                try { NativeLibrary.Free(lib); } catch { }
            }
        }

        return snap;
    }

    public static (bool Success, string Message) SetVibrancePercent(
        int percent,
        bool allDisplays = false,
        Action<string>? log = null)
    {
        int clamped = ClampPercent(percent);
        IntPtr lib = IntPtr.Zero;
        int applied = 0;

        try
        {
            if (!TryBindNvApi(out lib, out var init, out var unload, out var enumDisp, out _, out var getDvc, out var setDvc, out var err))
            {
                log?.Invoke(err);
                return (false, err);
            }

            int initRc = init();
            if (initRc != 0)
            {
                var initMsg = Localizer.T(
                    $"NVAPI konnte nicht initialisiert werden (Code {initRc}).",
                    $"Could not initialize NVAPI (code {initRc}).");
                log?.Invoke(initMsg);
                return (false, initMsg);
            }

            try
            {
                uint maxCount = allDisplays ? 16u : 1u;
                for (uint i = 0; i < maxCount; i++)
                {
                    if (enumDisp(i, out var handle) != 0 || handle == IntPtr.Zero)
                        break;

                    var info = new NvDisplayDvcInfoEx { Version = MakeDvcVersion() };
                    if (getDvc(handle, 0, ref info) != 0)
                        continue;

                    int target = Math.Clamp(clamped, info.MinLevel, info.MaxLevel);
                    info.CurrentLevel = target;
                    if (setDvc(handle, 0, ref info) == 0)
                    {
                        applied++;
                    }
                }
            }
            finally
            {
                try { unload(); } catch { }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvidiaVibranceService] SetVibrancePercent failed: {ex.Message}");
            var exMsg = Localizer.T(
                $"Digital Vibrance konnte nicht gesetzt werden: {ex.Message}",
                $"Could not apply Digital Vibrance: {ex.Message}");
            log?.Invoke(exMsg);
            return (false, exMsg);
        }
        finally
        {
            if (lib != IntPtr.Zero)
            {
                try { NativeLibrary.Free(lib); } catch { }
            }
        }

        if (applied > 0)
        {
            var okMsg = Localizer.T(
                $"Digital Vibrance auf {clamped} % gesetzt ({applied} Display{(applied == 1 ? "" : "s")}).",
                $"Digital Vibrance set to {clamped}% ({applied} display{(applied == 1 ? "" : "s")}).");
            log?.Invoke(okMsg);
            return (true, okMsg);
        }

        var failMsg = Localizer.T(
            "Kein NVIDIA-Display konnte aktualisiert werden.",
            "No NVIDIA display could be updated.");
        log?.Invoke(failMsg);
        return (false, failMsg);
    }
}

