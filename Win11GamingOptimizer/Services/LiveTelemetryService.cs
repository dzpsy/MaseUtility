using System.Diagnostics;
using System.Runtime.InteropServices;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public record RamSnapshot(double UsedGb, double TotalGb, double UsagePercent);
public record OptimizationScoreResult(
    int Score,
    string TierLabel,
    int AreasToReview,
    int TweakScore,
    int HwScore,
    int ActiveProfileTweaks,
    int TotalProfileTweaks,
    int PassedHwChecks,
    int TotalHwChecks,
    string ProfileName);

public sealed class LiveTelemetryService : IDisposable
{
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
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

    private static ulong ToUInt64(FILETIME ft) => ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;

    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _cpuPrimed;
    private readonly List<PerformanceCounter> _gpuCounters = [];
    private bool _countersInitAttempted;

    public int HistoryCapacity { get; } = 40;
    public Queue<double> CpuHistory { get; } = new();
    public Queue<double> RamHistory { get; } = new();

    public static RamSnapshot GetRamSnapshot()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
        {
            double totalGb = mem.ullTotalPhys / (1024d * 1024d * 1024d);
            double availGb = mem.ullAvailPhys / (1024d * 1024d * 1024d);
            double usedGb = Math.Max(0, totalGb - availGb);
            double pct = Math.Clamp((usedGb * 100d) / totalGb, 0, 100);
            return new RamSnapshot(Math.Round(usedGb, 1), Math.Round(totalGb, 1), Math.Round(pct, 1));
        }
        return new RamSnapshot(0, 0, 0);
    }

    public void EnsureCountersInitialized()
    {
        if (_countersInitAttempted) return;
        _countersInitAttempted = true;

        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            _prevIdle = ToUInt64(idle);
            _prevKernel = ToUInt64(kernel);
            _prevUser = ToUInt64(user);
            _cpuPrimed = true;
        }

        // Best-effort 3D GPU Engine utilization (non-fatal if unsupported/restricted)
        try
        {
            var cat = new PerformanceCounterCategory("GPU Engine");
            var names = cat.GetInstanceNames()
                .Where(n => n.EndsWith("engtype_3D", StringComparison.OrdinalIgnoreCase))
                .Take(12)
                .ToList();
            foreach (var name in names)
            {
                var c = new PerformanceCounter("GPU Engine", "Utilization Percentage", name, true);
                _ = c.NextValue();
                _gpuCounters.Add(c);
            }
        }
        catch
        {
            DisposeGpuCounters();
        }
    }

    public (double CpuPercent, double? GpuPercent, RamSnapshot Ram) Sample(bool sampleGpu = true)
    {
        EnsureCountersInitialized();

        double cpu = 0;
        if (GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
        {
            ulong idle = ToUInt64(idleFt);
            ulong kernel = ToUInt64(kernelFt);
            ulong user = ToUInt64(userFt);

            if (_cpuPrimed && kernel >= _prevKernel && user >= _prevUser && idle >= _prevIdle)
            {
                ulong dIdle = idle - _prevIdle;
                ulong dKernel = kernel - _prevKernel;
                ulong dUser = user - _prevUser;
                ulong total = dKernel + dUser;
                ulong busy = (dKernel >= dIdle ? dKernel - dIdle : 0) + dUser;
                if (total > 0)
                {
                    cpu = Math.Clamp((busy * 100.0) / total, 0, 100);
                }
            }

            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _cpuPrimed = true;
        }

        double? gpu = null;
        if (sampleGpu && _gpuCounters.Count > 0)
        {
            try
            {
                double sum = 0;
                foreach (var c in _gpuCounters)
                {
                    sum += c.NextValue();
                }
                gpu = Math.Clamp(Math.Round(sum, 1), 0, 100);
            }
            catch
            {
                gpu = null;
            }
        }

        var ram = GetRamSnapshot();

        Enqueue(CpuHistory, cpu);
        Enqueue(RamHistory, ram.UsagePercent);

        return (Math.Round(cpu, 1), gpu, ram);
    }

    private void Enqueue(Queue<double> q, double val)
    {
        q.Enqueue(val);
        while (q.Count > HistoryCapacity)
        {
            q.Dequeue();
        }
    }

    public static OptimizationScoreResult ComputeOptimizationScore(
        List<TweakItem> tweaks,
        HardwareInfo hw,
        HardwarePresetProfile? activeProfile = null)
    {
        var profile = activeProfile ?? HardwarePresetService.BuildPreset(hw.DetectedFormFactor, hw.DetectedTier, hw, tweaks);
        var profileTargets = tweaks
            .Where(t => profile.TweakTargets.TryGetValue(t.Id, out var target) && target)
            .ToList();

        int totalProfileTweaks = Math.Max(1, profileTargets.Count);
        int activeProfileTweaks = profileTargets.Count(t => t.SystemState == true);
        int areasToReview = totalProfileTweaks - activeProfileTweaks;
        int tweakScore = (int)Math.Round((activeProfileTweaks / (double)totalProfileTweaks) * 750.0);

        int passedHwChecks = 0;
        const int totalHwChecks = 4;
        if (hw.IsWindows11) passedHwChecks++;
        if (!hw.IsRamSpeedLowWarning) passedHwChecks++;
        if (!hw.Is60HzWarning) passedHwChecks++;
        if (!hw.IsSsdFullWarning) passedHwChecks++;
        int hwScore = (int)Math.Round((passedHwChecks / (double)totalHwChecks) * 250.0);

        int score = Math.Clamp(tweakScore + hwScore, 0, 1000);
        string tier = score switch
        {
            >= 920 => Localizer.T("Apex", "Apex"),
            >= 780 => Localizer.T("Pro", "Pro"),
            >= 550 => Localizer.T("Optimiert", "Optimized"),
            _ => Localizer.T("Basis", "Basic")
        };

        return new OptimizationScoreResult(
            score,
            tier,
            areasToReview,
            tweakScore,
            hwScore,
            activeProfileTweaks,
            totalProfileTweaks,
            passedHwChecks,
            totalHwChecks,
            profile.DisplayName);
    }

    private void DisposeGpuCounters()
    {
        foreach (var c in _gpuCounters)
        {
            try { c.Dispose(); } catch { }
        }
        _gpuCounters.Clear();
    }

    public void Dispose()
    {
        DisposeGpuCounters();
    }
}

