using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.Json;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public sealed record IslcRecommendation(
    string TierLabel,
    int StandbyThresholdMb,
    int FreeThresholdMb,
    double TimerResolutionMs);

public static class RamOptimizerService
{
    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyListCommand = 4; // NEVER use 2 (EmptyWorkingSets)!
    private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint SE_PRIVILEGE_ENABLED = 0x00000002;
    private const string SeProfileSingleProcessName = "SeProfileSingleProcessPrivilege";

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_MEMORY_LIST_INFORMATION
    {
        public UIntPtr ZeroPageCount;
        public UIntPtr FreePageCount;
        public UIntPtr ModifiedPageCount;
        public UIntPtr ModifiedNoWritePageCount;
        public UIntPtr BadPageCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public UIntPtr[] PageCountByPriority;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public UIntPtr[] RepurposedPagesByPriority;
        public UIntPtr ModifiedPageCountPageFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(
        int SystemInformationClass,
        IntPtr SystemInformation,
        int SystemInformationLength,
        out int ReturnLength);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(
        int SystemInformationClass,
        ref int SystemInformation,
        int SystemInformationLength);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryTimerResolution(
        out uint MinimumResolution,
        out uint MaximumResolution,
        out uint CurrentResolution);

    [DllImport("ntdll.dll")]
    private static extern int NtSetTimerResolution(
        uint DesiredResolution,
        bool SetResolution,
        out uint CurrentResolution);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out LUID lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(
        IntPtr TokenHandle,
        bool DisableAllPrivileges,
        ref TOKEN_PRIVILEGES NewState,
        int BufferLength,
        IntPtr PreviousState,
        IntPtr ReturnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "Memory Compression", "Secure System",
        "smss", "csrss", "wininit", "services", "lsass", "svchost",
        "dwm", "winlogon", "fontdrvhost", "explorer", "sihost", "ctfmon",
        "conhost", "RuntimeBroker", "SearchIndexer", "StartMenuExperienceHost",
        "ShellExperienceHost", "TextInputHost", "LockApp", "LogonUI",
        "MsMpEng", "NisSrv", "SecurityHealthService", "SecurityHealthSystray",
        "vgc", "vgtray", "FACEITService", "FACEITClient", "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService",
        "MaseUtility", "Win11GamingOptimizer", "nvcontainer", "NVDisplay.Container", "audiodg", "WmiPrvSE",
        "dasHost", "spoolsv", "WUDFHost", "taskhostw"
    };

    public static bool IsProtectedProcess(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return true;
        return ProtectedProcesses.Contains(processName.Trim());
    }

    public static IslcRecommendation GetRecommendedIslcSettings(double ramTotalGb)
    {
        if (ramTotalGb >= 48.0) return new IslcRecommendation("64 GB+", 4096, 8192, 0.5);
        if (ramTotalGb >= 24.0) return new IslcRecommendation("32 GB", 2048, 4096, 0.5);
        return new IslcRecommendation("16 GB", 1024, 2048, 0.5);
    }

    public static (bool Success, double MinMs, double MaxMs, double CurrentMs) QueryTimerResolution()
    {
        try
        {
            int rc = NtQueryTimerResolution(out uint minUnits, out uint maxUnits, out uint curUnits);
            if (rc != 0) return (false, 0, 0, 0);
            return (true, minUnits / 10000.0, maxUnits / 10000.0, curUnits / 10000.0);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[RamOptimizerService] QueryTimerResolution failed: {ex.Message}");
            return (false, 0, 0, 0);
        }
    }

    public static (bool Success, double ActualMs, string Message) SetProcessTimerResolution(
        double desiredMs,
        bool enable,
        Action<string>? log = null)
    {
        try
        {
            double clamped = Math.Clamp(desiredMs, 0.5, 15.6);
            uint units = (uint)Math.Clamp(Math.Round(clamped * 10000.0), 5000, 156250);
            int rc = NtSetTimerResolution(units, enable, out uint actualUnits);
            double actualMs = actualUnits / 10000.0;
            if (rc != 0)
            {
                var err = Localizer.T(
                    $"Timer-Resolution konnte nicht gesetzt werden (NTSTATUS 0x{rc:X8}).",
                    $"Could not change timer resolution (NTSTATUS 0x{rc:X8}).");
                log?.Invoke(err);
                return (false, actualMs, err);
            }

            var msg = enable
                ? Localizer.T(
                    $"Timer-Resolution aktiv: {actualMs:0.00} ms (Ziel {clamped:0.##} ms, solange Mase Utility läuft).",
                    $"Timer resolution active: {actualMs:0.00} ms (target {clamped:0.##} ms while Mase Utility is open).")
                : Localizer.T(
                    $"Timer-Resolution freigegeben (aktuell: {actualMs:0.00} ms).",
                    $"Timer resolution released (current: {actualMs:0.00} ms).");
            log?.Invoke(msg);
            return (true, actualMs, msg);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[RamOptimizerService] SetProcessTimerResolution failed: {ex.Message}");
            var err = Localizer.T(
                $"Timer-Resolution Fehler: {ex.Message}",
                $"Timer resolution error: {ex.Message}");
            log?.Invoke(err);
            return (false, 0, err);
        }
    }

    public static RamDetailedSnapshot GetDetailedSnapshot()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
        {
            return new RamDetailedSnapshot(0, 0, 0, 0, 0, 0, 0, 0, false);
        }

        const double mbDiv = 1024d * 1024d;
        double totalMb = mem.ullTotalPhys / mbDiv;
        double availMb = mem.ullAvailPhys / mbDiv;
        double inUseMb = Math.Max(0, totalMb - availMb);
        double commitLimitMb = mem.ullTotalPageFile / mbDiv;
        double commitUsedMb = Math.Max(0, commitLimitMb - (mem.ullAvailPageFile / mbDiv));
        double usagePct = Math.Clamp((inUseMb * 100d) / totalMb, 0, 100);

        double standbyMb = 0;
        double modifiedMb = 0;
        double freeMb = availMb;
        bool kernelOk = false;

        int structSize = Marshal.SizeOf<SYSTEM_MEMORY_LIST_INFORMATION>();
        IntPtr buffer = Marshal.AllocHGlobal(structSize);
        try
        {
            int status = NtQuerySystemInformation(SystemMemoryListInformation, buffer, structSize, out _);
            if (status == 0)
            {
                var info = Marshal.PtrToStructure<SYSTEM_MEMORY_LIST_INFORMATION>(buffer);
                double pageBytes = Environment.SystemPageSize;
                double pageToMb = pageBytes / mbDiv;

                ulong freePages = info.ZeroPageCount.ToUInt64() + info.FreePageCount.ToUInt64();
                ulong standbyPages = 0;
                if (info.PageCountByPriority != null)
                {
                    foreach (var p in info.PageCountByPriority)
                        standbyPages += p.ToUInt64();
                }

                freeMb = freePages * pageToMb;
                standbyMb = standbyPages * pageToMb;
                modifiedMb = info.ModifiedPageCount.ToUInt64() * pageToMb;
                kernelOk = true;
            }
        }
        catch
        {
            kernelOk = false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        if (!kernelOk)
        {
            standbyMb = Math.Max(0, availMb - freeMb);
        }

        return new RamDetailedSnapshot(
            Math.Round(totalMb, 0),
            Math.Round(inUseMb, 0),
            Math.Round(standbyMb, 0),
            Math.Round(modifiedMb, 0),
            Math.Round(freeMb, 0),
            Math.Round(commitUsedMb, 0),
            Math.Round(commitLimitMb, 0),
            Math.Round(usagePct, 1),
            kernelOk);
    }

    public static (bool Success, double FreedMb, string Message) PurgeStandbyList(Action<string>? log = null)
    {
        try
        {
            var before = GetDetailedSnapshot();
            if (!EnablePrivilege(SeProfileSingleProcessName))
            {
                var err = Localizer.T(
                    "SeProfileSingleProcessPrivilege konnte nicht aktiviert werden (Administratorrechte prüfen).",
                    "Could not enable SeProfileSingleProcessPrivilege (check administrator rights).");
                log?.Invoke(Localizer.T($"RAM Standby-Purge Warnung: {err}", $"RAM Standby purge warning: {err}"));
                return (false, 0, err);
            }

            int command = MemoryPurgeStandbyListCommand;
            int status = NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int));
            if (status != 0)
            {
                var err = Localizer.T(
                    $"NtSetSystemInformation fehlgeschlagen (NTSTATUS 0x{status:X8}).",
                    $"NtSetSystemInformation failed (NTSTATUS 0x{status:X8}).");
                log?.Invoke(Localizer.T($"RAM Standby-Purge Fehler: {err}", $"RAM Standby purge error: {err}"));
                return (false, 0, err);
            }

            var after = GetDetailedSnapshot();
            double freedMb = Math.Max(0, Math.Round(before.StandbyMb - after.StandbyMb, 0));
            var msg = freedMb >= 1024
                ? Localizer.T(
                    $"Standby-List geleert — {freedMb / 1024.0:0.00} GB Cache freigegeben.",
                    $"Standby list cleared — {freedMb / 1024.0:0.00} GB cache freed.")
                : Localizer.T(
                    $"Standby-List geleert — {freedMb:0} MB Cache freigegeben.",
                    $"Standby list cleared — {freedMb:0} MB cache freed.");
            log?.Invoke(Localizer.T(
                $"RAM Standby-Purge: Vorher {before.StandbyMb:0} MB Standby → Nachher {after.StandbyMb:0} MB ({msg})",
                $"RAM Standby purge: before {before.StandbyMb:0} MB standby → after {after.StandbyMb:0} MB ({msg})"));
            return (true, freedMb, msg);
        }
        catch (Exception ex)
        {
            log?.Invoke(Localizer.T($"RAM Standby-Purge Ausnahme: {ex.Message}", $"RAM Standby purge exception: {ex.Message}"));
            return (false, 0, Localizer.T($"Fehler: {ex.Message}", $"Error: {ex.Message}"));
        }
    }

    private static bool EnablePrivilege(string privilegeName)
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out token))
                return false;

            if (!LookupPrivilegeValue(null, privilegeName, out var luid))
                return false;

            var tp = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SE_PRIVILEGE_ENABLED
            };

            if (!AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                return false;

            return Marshal.GetLastWin32Error() == 0;
        }
        finally
        {
            if (token != IntPtr.Zero) CloseHandle(token);
        }
    }

    public static List<RamProcessGroupItem> GetTopRamProcesses(int maxCount = 12)
    {
        var map = new Dictionary<string, (long Bytes, List<int> Pids)>(StringComparer.OrdinalIgnoreCase);

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                var name = proc.ProcessName;
                if (string.IsNullOrWhiteSpace(name)) continue;

                long ws = proc.WorkingSet64;
                if (!map.TryGetValue(name, out var entry))
                {
                    entry = (0, []);
                }
                entry.Bytes += ws;
                entry.Pids.Add(proc.Id);
                map[name] = entry;
            }
            catch
            {
                // Access denied or process exited during scan
            }
            finally
            {
                proc.Dispose();
            }
        }

        return map
            .OrderByDescending(kv => kv.Value.Bytes)
            .Take(maxCount)
            .Select(kv => new RamProcessGroupItem
            {
                ProcessName = kv.Key,
                DisplayName = kv.Key,
                InstanceCount = kv.Value.Pids.Count,
                TotalMemoryMb = Math.Round(kv.Value.Bytes / (1024d * 1024d), 0),
                ProcessIds = kv.Value.Pids,
                IsProtected = IsProtectedProcess(kv.Key)
            })
            .ToList();
    }

    public static (bool Success, int ClosedCount, string Message) CloseProcessGroup(
        RamProcessGroupItem item,
        Action<string>? log = null)
    {
        if (IsProtectedProcess(item.ProcessName))
        {
            var blocked = Localizer.T(
                "System- oder Anti-Cheat-Prozesse sind geschützt und werden nicht beendet.",
                "System or anti-cheat processes are protected and will not be closed.");
            log?.Invoke(Localizer.T(
                $"RAM Prozess-Schutz: Beenden von '{item.ProcessName}' blockiert.",
                $"RAM process guard: blocked closing '{item.ProcessName}'."));
            return (false, 0, blocked);
        }

        int closed = 0;
        var remaining = new List<Process>();

        foreach (var pid in item.ProcessIds)
        {
            try
            {
                var p = Process.GetProcessById(pid);
                if (IsProtectedProcess(p.ProcessName))
                {
                    p.Dispose();
                    continue;
                }

                if (p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow())
                {
                    remaining.Add(p);
                }
                else
                {
                    remaining.Add(p);
                }
            }
            catch
            {
                // Already exited
            }
        }

        // Wait briefly for graceful closes
        var deadline = DateTime.UtcNow.AddMilliseconds(1200);
        while (remaining.Count > 0 && DateTime.UtcNow < deadline)
        {
            remaining.RemoveAll(p =>
            {
                try
                {
                    if (p.HasExited)
                    {
                        closed++;
                        p.Dispose();
                        return true;
                    }
                }
                catch
                {
                    p.Dispose();
                    return true;
                }
                return false;
            });
            if (remaining.Count > 0) Thread.Sleep(100);
        }

        // Force-close remaining instances of this user app
        foreach (var p in remaining)
        {
            try
            {
                if (!p.HasExited)
                {
                    p.Kill(entireProcessTree: false);
                    closed++;
                }
            }
            catch (Exception ex)
            {
                log?.Invoke(Localizer.T(
                    $"RAM Prozess schließen Warnung ({item.ProcessName} PID {p.Id}): {ex.Message}",
                    $"RAM close process warning ({item.ProcessName} PID {p.Id}): {ex.Message}"));
            }
            finally
            {
                p.Dispose();
            }
        }

        var msg = Localizer.T(
            $"{item.ProcessName}: {closed} Prozess(e) beendet.",
            $"{item.ProcessName}: closed {closed} process(es).");
        log?.Invoke($"RAM Optimizer: {msg}");
        return (closed > 0, closed, msg);
    }

    public static List<StartupAppItem> GetStartupItems()
    {
        var items = new List<StartupAppItem>();
        ReadRunKey(items, RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", Localizer.T("Benutzer (HKCU)", "User (HKCU)"));
        ReadRunKey(items, RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", Localizer.T("System (HKLM)", "System (HKLM)"));
        ReadRunKey(items, RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32", Localizer.T("System 32-Bit", "System 32-bit"));

        return items
            .OrderByDescending(i => i.IsEnabled)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadRunKey(
        List<StartupAppItem> target,
        RegistryHive hive,
        string runSubKey,
        string approvedSubKey,
        string locationLabel)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var runKey = baseKey.OpenSubKey(runSubKey, false);
            if (runKey == null) return;

            using var approvedKey = baseKey.OpenSubKey(approvedSubKey, false);

            foreach (var name in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = runKey.GetValue(name)?.ToString()?.Trim() ?? "";
                bool enabled = true;

                if (approvedKey?.GetValue(name) is byte[] bytes && bytes.Length > 0)
                {
                    // Windows Task Manager convention: even first byte (0x02 / 0x06 / 0x00) = enabled, odd (0x03 / 0x07) = disabled
                    enabled = (bytes[0] % 2) == 0;
                }

                bool isSystemHint =
                    name.Contains("SecurityHealth", StringComparison.OrdinalIgnoreCase) ||
                    cmd.Contains("SecurityHealthSystray", StringComparison.OrdinalIgnoreCase) ||
                    cmd.Contains("RtkAudUService", StringComparison.OrdinalIgnoreCase);

                target.Add(new StartupAppItem
                {
                    Name = name,
                    Command = cmd,
                    LocationLabel = locationLabel,
                    Hive = hive,
                    ApprovedSubKey = approvedSubKey,
                    IsEnabled = enabled,
                    IsSystemHint = isSystemHint
                });
            }
        }
        catch
        {
            // Non-fatal if key missing or denied
        }
    }

    public static bool SetStartupItemEnabled(StartupAppItem item, bool enabled, Action<string>? log = null)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(item.Hive, RegistryView.Registry64);
            using var approvedKey = baseKey.CreateSubKey(item.ApprovedSubKey, true);
            if (approvedKey == null) return false;

            var data = new byte[12];
            data[0] = enabled ? (byte)0x02 : (byte)0x03;
            if (!enabled)
            {
                var ft = BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
                Array.Copy(ft, 0, data, 4, Math.Min(8, ft.Length));
            }

            approvedKey.SetValue(item.Name, data, RegistryValueKind.Binary);
            item.IsEnabled = enabled;
            log?.Invoke(Localizer.T(
                $"Autostart {(enabled ? "aktiviert" : "deaktiviert")}: {item.Name} ({item.LocationLabel})",
                $"Startup {(enabled ? "enabled" : "disabled")}: {item.Name} ({item.LocationLabel})"));
            return true;
        }
        catch (Exception ex)
        {
            log?.Invoke(Localizer.T(
                $"Autostart Fehler ({item.Name}): {ex.Message}",
                $"Startup error ({item.Name}): {ex.Message}"));
            return false;
        }
    }

    public sealed record MmAgentState(
        bool SysMainRunning,
        bool? MemoryCompression,
        bool? PageCombining,
        bool? ApplicationPreLaunch,
        bool? ApplicationLaunchPrefetching);

    public static MmAgentState GetMmAgentState()
    {
        bool sysMainRunning = false;
        try
        {
            using var sc = new ServiceController("SysMain");
            sysMainRunning = sc.Status == ServiceControllerStatus.Running;
        }
        catch
        {
            sysMainRunning = false;
        }

        if (!sysMainRunning)
        {
            return new MmAgentState(false, null, null, null, null);
        }

        try
        {
            var res = CommandRunner.RunPowerShell(
                "(Get-MMAgent -ErrorAction SilentlyContinue) | Select-Object MemoryCompression,PageCombining,ApplicationPreLaunch,ApplicationLaunchPrefetching | ConvertTo-Json -Compress",
                12000);
            if (res.Success && !string.IsNullOrWhiteSpace(res.StdOut))
            {
                using var doc = JsonDocument.Parse(res.StdOut.Trim());
                var root = doc.RootElement;
                static bool? ReadBool(JsonElement el, string name) =>
                    el.TryGetProperty(name, out var prop) && prop.ValueKind is JsonValueKind.True or JsonValueKind.False
                        ? prop.GetBoolean()
                        : null;

                return new MmAgentState(
                    true,
                    ReadBool(root, "MemoryCompression"),
                    ReadBool(root, "PageCombining"),
                    ReadBool(root, "ApplicationPreLaunch"),
                    ReadBool(root, "ApplicationLaunchPrefetching"));
            }
        }
        catch
        {
            // Non-fatal fallback
        }

        return new MmAgentState(true, null, null, null, null);
    }

    public static SynezRamScoreSnapshot GetSynezRamScore(HardwareInfo hw)
    {
        var mm = GetMmAgentState();
        var checks = new List<SynezRamCheckItem>();

        // 1. Memory Compression
        bool mcOff = !mm.SysMainRunning || mm.MemoryCompression == false;
        checks.Add(new SynezRamCheckItem
        {
            Title = "Memory Compression",
            StatusText = mcOff ? Localizer.T("AUS", "OFF") : Localizer.T("AN", "ON"),
            Detail = mcOff
                ? (!mm.SysMainRunning
                    ? Localizer.T("SysMain ist aus — Kompression kann nicht laufen.", "SysMain is off — compression cannot run.")
                    : Localizer.T("Windows komprimiert keinen RAM per CPU.", "Windows is not compressing RAM on the CPU."))
                : Localizer.T(
                    "Aktiv — Windows komprimiert RAM-Seiten per CPU (gut bei <16 GB).",
                    "On — Windows compresses RAM pages on the CPU (useful with <16 GB)."),
            Passed = mcOff
        });

        // 2. Page Combining
        var disablePc = RegistryHelper.ReadDword(
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
            "DisablePageCombining");
        bool pcOff = disablePc == 1 || mm.PageCombining == false || !mm.SysMainRunning;
        checks.Add(new SynezRamCheckItem
        {
            Title = "Page Combining",
            StatusText = pcOff ? Localizer.T("AUS", "OFF") : Localizer.T("AN", "ON"),
            Detail = pcOff
                ? Localizer.T(
                    "Windows scannt deinen RAM nicht im Hintergrund nach Duplikaten.",
                    "Windows is not scanning RAM in the background for duplicate pages.")
                : Localizer.T(
                    "Aktiv — periodischer RAM-Scan nach identischen Seiten läuft.",
                    "On — periodic RAM scan for identical pages is active."),
            Passed = pcOff
        });

        // 3. App Preloading (PreLaunch + LaunchPrefetching)
        bool plOff = !mm.SysMainRunning ||
                     (mm.ApplicationPreLaunch == false && mm.ApplicationLaunchPrefetching == false);
        checks.Add(new SynezRamCheckItem
        {
            Title = Localizer.T("App-Preloading (PreLaunch/Prefetch)", "App Preloading (PreLaunch/Prefetch)"),
            StatusText = plOff ? Localizer.T("AUS", "OFF") : Localizer.T("AN", "ON"),
            Detail = plOff
                ? (!mm.SysMainRunning
                    ? Localizer.T("SysMain ist aus — kein App-Vorladen.", "SysMain is off — no app preloading.")
                    : Localizer.T("Apps werden nicht vorab in den RAM geladen.", "Apps are not preloaded into RAM."))
                : Localizer.T(
                    "Aktiv — Windows lädt vermutete Apps vorab in den RAM.",
                    "On — Windows preloads predicted apps into RAM."),
            Passed = plOff
        });

        // 4. Fast Startup & hiberfil.sys
        int uptimeDays = Math.Max(0, (int)Math.Floor(Environment.TickCount64 / 86_400_000.0));
        double hiberfilGb = 0;
        bool hiberfilExists = false;
        try
        {
            var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            var hf = new FileInfo(Path.Combine(sysRoot, "hiberfil.sys"));
            if (hf.Exists)
            {
                hiberfilExists = true;
                hiberfilGb = Math.Round(hf.Length / (1024d * 1024d * 1024d), 1);
            }
        }
        catch { }

        var hiberboot = RegistryHelper.ReadDword(
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\Session Manager\Power",
            "HiberbootEnabled");
        bool fsOff = hiberboot == 0 || !hiberfilExists;
        checks.Add(new SynezRamCheckItem
        {
            Title = "Fast Startup & hiberfil.sys",
            StatusText = fsOff
                ? Localizer.T("AUS", "OFF")
                : Localizer.T($"AN ({hiberfilGb:0.0} GB)", $"ON ({hiberfilGb:0.0} GB)"),
            Detail = fsOff
                ? Localizer.T(
                    $"Echter Neustart beim Herunterfahren (Uptime: {uptimeDays} Tage).",
                    $"Full shutdown reboot enabled (uptime: {uptimeDays} days).")
                : Localizer.T(
                    $"Fast Startup/Ruhezustand aktiv — hiberfil.sys belegt {hiberfilGb:0.0} GB (Uptime: {uptimeDays} Tage).",
                    $"Fast Startup/hibernation is on — hiberfil.sys uses {hiberfilGb:0.0} GB (uptime: {uptimeDays} days)."),
            Passed = fsOff
        });

        // 5. Kernel im RAM (DisablePagingExecutive)
        var dpe = RegistryHelper.ReadDword(
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
            "DisablePagingExecutive");
        bool kernelInRam = dpe == 1;
        checks.Add(new SynezRamCheckItem
        {
            Title = Localizer.T("Kernel im RAM (DisablePagingExecutive)", "Kernel in RAM (DisablePagingExecutive)"),
            StatusText = kernelInRam ? Localizer.T("AN", "ON") : Localizer.T("AUS", "OFF"),
            Detail = kernelInRam
                ? Localizer.T(
                    "Windows-Kern & Treiber bleiben dauerhaft im schnellen RAM.",
                    "Windows kernel and drivers stay in RAM.")
                : Localizer.T(
                    "Windows darf Kern-/Treiberdaten auf die SSD auslagern.",
                    "Windows can page kernel and driver data to disk."),
            Passed = kernelInRam
        });

        // 6. Schnelle NTFS-Lookups (NtfsMemoryUsage)
        var nmu = RegistryHelper.ReadDword(
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\FileSystem",
            "NtfsMemoryUsage");
        bool ntfsFast = nmu == 2;
        checks.Add(new SynezRamCheckItem
        {
            Title = Localizer.T("NTFS File-Lookups (MemoryUsage=2)", "NTFS File Lookups (MemoryUsage=2)"),
            StatusText = ntfsFast ? Localizer.T("AN", "ON") : Localizer.T("STANDARD", "DEFAULT"),
            Detail = ntfsFast
                ? Localizer.T(
                    "Größerer NTFS-Metadaten-Cache für schnelleres Nachladen.",
                    "Larger NTFS metadata cache for faster file lookups.")
                : Localizer.T(
                    "Standardgröße — kann ab 16 GB RAM erhöht werden.",
                    "Default size — can be raised on systems with 16+ GB RAM."),
            Passed = ntfsFast
        });

        var warning = hw.RamTotalGb < 15.5
            ? Localizer.T(
                $"Unter 16 GB RAM erkannt ({hw.RamTotalGb:0.#} GB): 'Memory Compression AUS', 'Page Combining AUS' & 'Kernel im RAM' bitte überspringen!",
                $"Less than 16 GB RAM detected ({hw.RamTotalGb:0.#} GB): skip 'Memory Compression OFF', 'Page Combining OFF', and 'Kernel in RAM'.")
            : string.Empty;

        return new SynezRamScoreSnapshot
        {
            PassedCount = checks.Count(c => c.Passed),
            TotalCount = checks.Count,
            UptimeDays = uptimeDays,
            HiberfilGb = hiberfilGb,
            RamWarningNote = warning,
            Checks = checks
        };
    }
}

