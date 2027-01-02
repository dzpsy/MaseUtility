using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class BenchmarkService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION
    {
        public long IdleTime;
        public long KernelTime;
        public long UserTime;
        public long DpcTime;
        public long InterruptTime;
        public uint InterruptCount;
        public uint Reserved;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryTimerResolution(
        out uint minimumResolution,
        out uint maximumResolution,
        out uint currentResolution);

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(
        int infoClass,
        IntPtr buffer,
        int length,
        out int returnLength);

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll")]
    private static extern UIntPtr SetThreadAffinityMask(IntPtr hThread, UIntPtr dwThreadAffinityMask);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string BenchmarksDirectory
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Win11GamingOptimizer",
                "benchmarks");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string DefaultStorePath => Path.Combine(BenchmarksDirectory, "benchmark_state.json");

    public static BenchmarkStore LoadStore(string? path = null)
    {
        var target = path ?? DefaultStorePath;
        try
        {
            if (!File.Exists(target)) return new BenchmarkStore();
            var json = File.ReadAllText(target);
            return JsonSerializer.Deserialize<BenchmarkStore>(json, JsonOptions) ?? new BenchmarkStore();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BenchmarkService] LoadStore failed: {ex.Message}");
            return new BenchmarkStore();
        }
    }

    public static void SaveStore(BenchmarkStore store, string? path = null)
    {
        var target = path ?? DefaultStorePath;
        var dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(store, JsonOptions);
        AtomicFileHelper.WriteAllText(target, json);
    }

    public static void ExportReportJson(
        BenchmarkStore store,
        HardwareInfo hw,
        IReadOnlyList<BottleneckDiagnosisItem> diagnosis,
        string outputPath)
    {
        var report = new
        {
            exportedAtUtc = DateTime.UtcNow,
            appVersion = UpdateService.CurrentVersion,
            hardware = new
            {
                os = $"{hw.OsCaption} (Build {hw.OsBuild})",
                cpu = hw.CpuName,
                gpu = hw.GpuName,
                gpuDriver = hw.GpuDriverVersion,
                ramGb = hw.RamTotalGb,
                ramSpeedMt = hw.RamSpeedMt,
                monitor = $"{hw.MonitorWidth}x{hw.MonitorHeight} @ {hw.MonitorRefreshHz} Hz"
            },
            store.SystemBaseline,
            store.SystemLatest,
            systemComparison = (store.SystemBaseline != null && store.SystemLatest != null)
                ? CompareSystem(store.SystemBaseline, store.SystemLatest)
                : null,
            store.IngameBaseline,
            store.IngameLatest,
            ingameComparison = (store.IngameBaseline != null && store.IngameLatest != null)
                ? CompareIngame(store.IngameBaseline, store.IngameLatest)
                : null,
            diagnosis = diagnosis.Select(d => new
            {
                d.Severity,
                d.Title,
                d.MetricBadge,
                d.Explanation
            })
        };

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        AtomicFileHelper.WriteAllText(outputPath, JsonSerializer.Serialize(report, JsonOptions));
    }

    public static (double MinMs, double MaxMs, double CurrentMs) QueryTimerResolution()
    {
        try
        {
            int status = NtQueryTimerResolution(out uint min, out uint max, out uint cur);
            if (status == 0 && cur > 0)
            {
                return (min / 10000.0, max / 10000.0, cur / 10000.0);
            }
        }
        catch
        {
            // Safe fallback below
        }
        return (15.625, 0.5, 15.625);
    }

    public static async Task<SystemBenchmarkResult> RunSystemBenchmarkAsync(
        HardwareInfo hw,
        string label,
        IProgress<(int Percent, string Status)>? progress = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            // Phase 1 (0 -> 30%): Timer & Scheduler Jitter (under real game-requested 1ms timer)
            progress?.Report((4, Localizer.T("Messe Timer-Auflösung & Scheduler-Jitter…", "Measuring timer resolution & scheduler jitter…")));
            var (_, _, idleTimerMs) = QueryTimerResolution();
            double curTimerMs = idleTimerMs;
            List<double> sleepSamples;
            bool timerRequested = timeBeginPeriod(1) == 0;
            try
            {
                (_, _, curTimerMs) = QueryTimerResolution();
                sleepSamples = MeasureSleepWakeups(140, progress, ct);
            }
            finally
            {
                if (timerRequested) timeEndPeriod(1);
            }
            sleepSamples.Sort();
            double medWake = ComputePercentile(sleepSamples, 50);
            double p99Wake = ComputePercentile(sleepSamples, 99);
            double maxWake = sleepSamples.Count > 0 ? sleepSamples[^1] : 0;
            double jitterMs = Math.Max(0, p99Wake - medWake);

            // Phase 2 (30 -> 65%): CPU Burst & Frame Consistency
            progress?.Report((32, Localizer.T("Messe CPU-Single-Core-Konstanz…", "Measuring CPU single-thread consistency…")));
            var frameDurations = MeasureCpuSingleFrames(75, innerWork: 42000, progress, ct);
            frameDurations.Sort();
            double cpuMedMs = Math.Max(0.01, ComputePercentile(frameDurations, 50));
            double cpuP99Ms = Math.Max(cpuMedMs, ComputePercentile(frameDurations, 99));
            double cpuConsistency = Math.Clamp((cpuMedMs / cpuP99Ms) * 100.0, 0, 100);
            double cpuSingleScore = Math.Round(10000.0 / Math.Max(0.1, cpuMedMs), 0);

            progress?.Report((52, Localizer.T("Messe CPU-Multi-Thread-Burst…", "Measuring CPU multi-thread burst…")));
            double cpuMultiScore = MeasureCpuMultiBurst(TimeSpan.FromMilliseconds(1500), ct);
            progress?.Report((65, Localizer.T("Messe DPC / Interrupts & Hintergrundlast…", "Measuring DPC / interrupts & background load…")));

            // Phase 3 (65 -> 90%): DPC / Interrupts & Background Process CPU
            var (avgDpc, avgIntr, avgIntrPerSec, avgCs, topProcs) = SampleDpcAndBackgroundLoad(samples: 5, intervalMs: 450, ct);
            progress?.Report((90, Localizer.T("Lese RAM- & Powerplan-Snapshot…", "Reading RAM & power plan snapshot…")));

            // Phase 4 (90 -> 100%): RAM & Power Plan
            var ram = RamOptimizerService.GetDetailedSnapshot();
            int procCount = 0;
            try { procCount = Process.GetProcesses().Length; } catch { }
            var activePlan = PowerPlanManagerService.GetInstalledPlans().FirstOrDefault(p => p.IsActive)?.Name
                             ?? Localizer.T("Unbekannt", "Unknown");

            progress?.Report((100, Localizer.T("System-Test abgeschlossen.", "System benchmark complete.")));

            return new SystemBenchmarkResult
            {
                TimestampUtc = DateTime.UtcNow,
                Label = label,
                PowerPlanName = activePlan,
                HardwareSummary = $"{hw.CpuName} | {hw.GpuName} | {hw.RamTotalGb:0.#} GB",
                OsBuild = hw.OsBuild.ToString(),
                IdleTimerResolutionMs = Math.Round(idleTimerMs, 3),
                TimerResolutionMs = Math.Round(curTimerMs, 3),
                MedianWakeupMs = Math.Round(medWake, 3),
                P99WakeupMs = Math.Round(p99Wake, 3),
                MaxWakeupMs = Math.Round(maxWake, 3),
                JitterMs = Math.Round(jitterMs, 3),
                CpuSingleScore = cpuSingleScore,
                CpuMultiScore = cpuMultiScore,
                CpuFrameMedianMs = Math.Round(cpuMedMs, 3),
                CpuFrameP99Ms = Math.Round(cpuP99Ms, 3),
                CpuConsistencyPct = Math.Round(cpuConsistency, 1),
                AvgDpcPercent = Math.Round(avgDpc, 3),
                AvgInterruptPercent = Math.Round(avgIntr, 3),
                InterruptsPerSec = Math.Round(avgIntrPerSec, 0),
                ContextSwitchesPerSec = Math.Round(avgCs, 0),
                TopBackgroundProcesses = topProcs,
                RamInUseMb = Math.Round(ram.InUseMb, 0),
                RamStandbyMb = Math.Round(ram.StandbyMb, 0),
                RamFreeMb = Math.Round(ram.FreeMb, 0),
                ProcessCount = procCount
            };
        }, ct);
    }

    public static SystemBenchmarkResult RunQuickSelfTestBenchmark(HardwareInfo hw)
    {
        var (_, _, curTimerMs) = QueryTimerResolution();
        var sleepSamples = MeasureSleepWakeups(10, null, CancellationToken.None);
        sleepSamples.Sort();
        double medWake = ComputePercentile(sleepSamples, 50);
        double p99Wake = ComputePercentile(sleepSamples, 99);
        double maxWake = sleepSamples.Count > 0 ? sleepSamples[^1] : 0;

        var frames = MeasureCpuSingleFrames(8, innerWork: 8000, null, CancellationToken.None);
        frames.Sort();
        double cpuMed = Math.Max(0.01, ComputePercentile(frames, 50));
        double cpuP99 = Math.Max(cpuMed, ComputePercentile(frames, 99));

        var ram = RamOptimizerService.GetDetailedSnapshot();
        return new SystemBenchmarkResult
        {
            TimestampUtc = DateTime.UtcNow,
            Label = "SelfTest",
            PowerPlanName = "SelfTest",
            HardwareSummary = $"{hw.CpuName} | {hw.GpuName}",
            OsBuild = hw.OsBuild.ToString(),
            TimerResolutionMs = Math.Round(curTimerMs, 3),
            MedianWakeupMs = Math.Round(medWake, 3),
            P99WakeupMs = Math.Round(p99Wake, 3),
            MaxWakeupMs = Math.Round(maxWake, 3),
            JitterMs = Math.Round(Math.Max(0, p99Wake - medWake), 3),
            CpuSingleScore = Math.Round(10000.0 / Math.Max(0.1, cpuMed), 0),
            CpuMultiScore = 1000,
            CpuFrameMedianMs = Math.Round(cpuMed, 3),
            CpuFrameP99Ms = Math.Round(cpuP99, 3),
            CpuConsistencyPct = Math.Round(Math.Clamp((cpuMed / cpuP99) * 100.0, 0, 100), 1),
            RamInUseMb = Math.Round(ram.InUseMb, 0),
            RamStandbyMb = Math.Round(ram.StandbyMb, 0),
            RamFreeMb = Math.Round(ram.FreeMb, 0),
            ProcessCount = 100
        };
    }

    private static List<double> MeasureSleepWakeups(
        int count,
        IProgress<(int Percent, string Status)>? progress,
        CancellationToken ct)
    {
        var list = new List<double>(count);
        var sw = new Stopwatch();
        for (int i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            sw.Restart();
            Thread.Sleep(1);
            sw.Stop();
            list.Add(sw.Elapsed.TotalMilliseconds);
            if (progress != null && i % 14 == 0)
            {
                int pct = 5 + (int)(i * 25.0 / Math.Max(1, count));
                progress.Report((pct, Localizer.T(
                    $"Messe Timer- & Scheduler-Jitter ({i + 1}/{count})…",
                    $"Measuring timer & scheduler jitter ({i + 1}/{count})…")));
            }
        }
        return list;
    }

    private static List<double> MeasureCpuSingleFrames(
        int frames,
        int innerWork,
        IProgress<(int Percent, string Status)>? progress,
        CancellationToken ct)
    {
        var list = new List<double>(frames);
        var prevPriority = Thread.CurrentThread.Priority;
        UIntPtr prevAffinity = UIntPtr.Zero;
        IntPtr threadHandle = IntPtr.Zero;
        bool pinned = false;

        try
        {
            Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
            if (Environment.ProcessorCount <= 64)
            {
                threadHandle = GetCurrentThread();
                prevAffinity = SetThreadAffinityMask(threadHandle, (UIntPtr)1);
                pinned = prevAffinity != UIntPtr.Zero;
            }

            // Warmup twice so JIT compilation and CPU boost ramp do not skew the first frame
            _ = RunCpuWorkKernel(Math.Min(8000, innerWork), 1);
            _ = RunCpuWorkKernel(Math.Min(8000, innerWork), 2);

            var sw = new Stopwatch();
            for (int i = 0; i < frames; i++)
            {
                ct.ThrowIfCancellationRequested();
                sw.Restart();
                double checksum = RunCpuWorkKernel(innerWork, i + 1);
                sw.Stop();
                if (checksum == 1.234567890123) list.Add(0); // prevents dead-code elimination
                list.Add(sw.Elapsed.TotalMilliseconds);
                if (progress != null && i % 10 == 0)
                {
                    int pct = 32 + (int)(i * 18.0 / Math.Max(1, frames));
                    progress.Report((pct, Localizer.T(
                        $"Messe CPU-Konstanz ({i + 1}/{frames})…",
                        $"Measuring CPU consistency ({i + 1}/{frames})…")));
                }
            }
        }
        finally
        {
            if (pinned && threadHandle != IntPtr.Zero && prevAffinity != UIntPtr.Zero)
            {
                SetThreadAffinityMask(threadHandle, prevAffinity);
            }
            try { Thread.CurrentThread.Priority = prevPriority; } catch { }
        }
        return list;
    }

    private static double RunCpuWorkKernel(int iterations, int seed)
    {
        double acc = 1.0 + seed * 0.001;
        long mix = 0x517cc1b727220a95L ^ seed;
        for (int i = 1; i <= iterations; i++)
        {
            mix = (mix * 6364136223846793005L) + 1442695040888963407L;
            double x = ((mix & 0xFFFF) + i) * 0.0001;
            acc += Math.Sin(x) * Math.Sqrt(x + 1.0001);
        }
        return acc;
    }

    private static double MeasureCpuMultiBurst(TimeSpan duration, CancellationToken ct)
    {
        int threads = Math.Max(1, Environment.ProcessorCount);
        long totalBatches = 0;
        var sw = Stopwatch.StartNew();
        try
        {
            Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = ct }, idx =>
            {
                long local = 0;
                while (sw.Elapsed < duration && !ct.IsCancellationRequested)
                {
                    _ = RunCpuWorkKernel(8000, idx + (int)local);
                    local++;
                }
                Interlocked.Add(ref totalBatches, local);
            });
        }
        catch (OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
        }
        sw.Stop();
        double seconds = Math.Max(0.1, sw.Elapsed.TotalSeconds);
        return Math.Round((totalBatches / seconds) * 10.0, 0);
    }

    private static SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION[]? ReadProcessorPerformanceInfo()
    {
        int n = Math.Max(1, Environment.ProcessorCount);
        int stride = Marshal.SizeOf<SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION>();
        int bytes = n * stride;
        IntPtr buf = Marshal.AllocHGlobal(bytes);
        try
        {
            int status = NtQuerySystemInformation(8, buf, bytes, out int retLen);
            if (status != 0 || retLen < stride) return null;
            int count = Math.Min(n, retLen / stride);
            var arr = new SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION[count];
            for (int i = 0; i < count; i++)
            {
                arr[i] = Marshal.PtrToStructure<SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION>(IntPtr.Add(buf, i * stride));
            }
            return arr;
        }
        catch
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    public static (bool Ok, int CpuCount, double DpcPercent, double InterruptPercent, double InterruptsPerSec)
        MeasureKernelDpcSample(int sampleMs, CancellationToken ct)
    {
        var a = ReadProcessorPerformanceInfo();
        if (a == null || a.Length == 0) return (false, 0, 0, 0, 0);

        var sw = Stopwatch.StartNew();
        int waited = 0;
        int safeMs = Math.Clamp(sampleMs, 50, 5000);
        while (waited < safeMs)
        {
            ct.ThrowIfCancellationRequested();
            int step = Math.Min(50, safeMs - waited);
            Thread.Sleep(step);
            waited += step;
        }
        sw.Stop();

        var b = ReadProcessorPerformanceInfo();
        if (b == null || b.Length == 0) return (false, 0, 0, 0, 0);

        int count = Math.Min(a.Length, b.Length);
        long dKernel = 0, dUser = 0, dDpc = 0, dIntr = 0, dIntrCount = 0;
        for (int i = 0; i < count; i++)
        {
            dKernel += Math.Max(0, b[i].KernelTime - a[i].KernelTime);
            dUser += Math.Max(0, b[i].UserTime - a[i].UserTime);
            dDpc += Math.Max(0, b[i].DpcTime - a[i].DpcTime);
            dIntr += Math.Max(0, b[i].InterruptTime - a[i].InterruptTime);
            dIntrCount += unchecked((uint)(b[i].InterruptCount - a[i].InterruptCount));
        }

        // KernelTime already includes IdleTime, DpcTime, and InterruptTime on Windows
        long total = Math.Max(1, dKernel + dUser);
        double elapsedSec = Math.Max(0.05, sw.Elapsed.TotalSeconds);
        return (
            true,
            count,
            Math.Clamp((dDpc * 100.0) / total, 0, 100),
            Math.Clamp((dIntr * 100.0) / total, 0, 100),
            dIntrCount / elapsedSec);
    }

    private static (double AvgDpc, double AvgIntr, double AvgIntrPerSec, double AvgCs, List<BackgroundProcessLoad> TopProcs)
        SampleDpcAndBackgroundLoad(int samples, int intervalMs, CancellationToken ct)
    {
        PerformanceCounter? csCounter = null;
        try
        {
            csCounter = new PerformanceCounter("System", "Context Switches/sec", true);
            _ = csCounter.NextValue();
        }
        catch { csCounter = null; }

        var selfPid = Environment.ProcessId;
        var startCpu = new Dictionary<int, (string Name, TimeSpan Cpu, double MemMb)>();
        var kernelStart = ReadProcessorPerformanceInfo();
        var swTotal = Stopwatch.StartNew();
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == 0 || p.Id == 4 || p.Id == selfPid) continue;
                    startCpu[p.Id] = (p.ProcessName, p.TotalProcessorTime, p.WorkingSet64 / (1024.0 * 1024.0));
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        double csSum = 0;
        int csN = 0;

        for (int i = 0; i < samples; i++)
        {
            ct.ThrowIfCancellationRequested();
            Thread.Sleep(intervalMs);
            if (csCounter != null) { try { csSum += csCounter.NextValue(); csN++; } catch { } }
        }

        swTotal.Stop();
        var kernelEnd = ReadProcessorPerformanceInfo();
        csCounter?.Dispose();

        double dpcPct = 0, intrPct = 0, intrPerSec = 0;
        if (kernelStart != null && kernelEnd != null && kernelStart.Length > 0 && kernelEnd.Length > 0)
        {
            int count = Math.Min(kernelStart.Length, kernelEnd.Length);
            long dKernel = 0, dUser = 0, dDpc = 0, dIntr = 0, dIntrCount = 0;
            for (int i = 0; i < count; i++)
            {
                dKernel += Math.Max(0, kernelEnd[i].KernelTime - kernelStart[i].KernelTime);
                dUser += Math.Max(0, kernelEnd[i].UserTime - kernelStart[i].UserTime);
                dDpc += Math.Max(0, kernelEnd[i].DpcTime - kernelStart[i].DpcTime);
                dIntr += Math.Max(0, kernelEnd[i].InterruptTime - kernelStart[i].InterruptTime);
                dIntrCount += unchecked((uint)(kernelEnd[i].InterruptCount - kernelStart[i].InterruptCount));
            }
            // KernelTime already includes IdleTime, DpcTime, and InterruptTime on Windows
            long total = Math.Max(1, dKernel + dUser);
            dpcPct = Math.Clamp((dDpc * 100.0) / total, 0, 100);
            intrPct = Math.Clamp((dIntr * 100.0) / total, 0, 100);
            intrPerSec = dIntrCount / Math.Max(0.2, swTotal.Elapsed.TotalSeconds);
        }

        double elapsedMs = Math.Max(200.0, swTotal.Elapsed.TotalMilliseconds);
        int cpuCount = Math.Max(1, Environment.ProcessorCount);
        var byName = new Dictionary<string, (double CpuPct, double MemMb)>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (!startCpu.TryGetValue(p.Id, out var prev)) continue;
                    var deltaMs = (p.TotalProcessorTime - prev.Cpu).TotalMilliseconds;
                    if (deltaMs < 0) continue;
                    double pct = Math.Clamp((deltaMs / (elapsedMs * cpuCount)) * 100.0, 0, 100);
                    double memMb = p.WorkingSet64 / (1024.0 * 1024.0);
                    if (byName.TryGetValue(prev.Name, out var agg))
                        byName[prev.Name] = (agg.CpuPct + pct, agg.MemMb + memMb);
                    else
                        byName[prev.Name] = (pct, memMb);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        var top = byName
            .Where(kv => !kv.Key.Equals("Idle", StringComparison.OrdinalIgnoreCase) && !kv.Key.Equals("System", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(kv => kv.Value.CpuPct)
            .ThenByDescending(kv => kv.Value.MemMb)
            .Take(5)
            .Select(kv => new BackgroundProcessLoad
            {
                Name = kv.Key,
                CpuPercent = Math.Round(kv.Value.CpuPct, 1),
                MemoryMb = Math.Round(kv.Value.MemMb, 0)
            })
            .ToList();

        return (dpcPct, intrPct, intrPerSec, csN > 0 ? csSum / csN : 0, top);
    }

    public static double ComputePercentile(IReadOnlyList<double> sortedAsc, double percentile)
    {
        if (sortedAsc.Count == 0) return 0;
        if (sortedAsc.Count == 1) return sortedAsc[0];
        double rank = Math.Clamp(percentile / 100.0, 0, 1) * (sortedAsc.Count - 1);
        int lo = (int)Math.Floor(rank);
        int hi = (int)Math.Ceiling(rank);
        if (lo == hi) return sortedAsc[lo];
        double frac = rank - lo;
        return sortedAsc[lo] + (sortedAsc[hi] - sortedAsc[lo]) * frac;
    }

    public static SystemComparisonSummary CompareSystem(SystemBenchmarkResult baseline, SystemBenchmarkResult latest)
    {
        double jitterDelta = latest.JitterMs - baseline.JitterMs;
        double singlePct = PctChange(baseline.CpuSingleScore, latest.CpuSingleScore);
        double multiPct = PctChange(baseline.CpuMultiScore, latest.CpuMultiScore);
        double consDelta = latest.CpuConsistencyPct - baseline.CpuConsistencyPct;
        double dpcDelta = (latest.AvgDpcPercent + latest.AvgInterruptPercent) - (baseline.AvgDpcPercent + baseline.AvgInterruptPercent);
        double ramDelta = latest.RamInUseMb - baseline.RamInUseMb;
        int procDelta = latest.ProcessCount - baseline.ProcessCount;

        int wins = 0;
        int regressions = 0;
        if (jitterDelta <= -0.25) wins++; else if (jitterDelta >= 0.40) regressions++;
        if (singlePct >= 2.5) wins++; else if (singlePct <= -2.5) regressions++;
        if (multiPct >= 2.5) wins++; else if (multiPct <= -2.5) regressions++;
        if (consDelta >= 2.0) wins++; else if (consDelta <= -2.5) regressions++;
        if (dpcDelta <= -0.3) wins++; else if (dpcDelta >= 0.5) regressions++;
        if (ramDelta <= -250) wins++; else if (ramDelta >= 400) regressions++;

        string tone;
        string title;
        string detail;

        if (wins > regressions)
        {
            tone = "OK";
            title = Localizer.T("Messbare Verbesserung erkannt", "Measurable improvement detected");
            detail = Localizer.T(
                $"Im Vergleich zur Baseline sind {wins} Kennzahlen besser geworden (Jitter {jitterDelta:+0.00;-0.00;0.00} ms, CPU Single {singlePct:+0.0;-0.0;0.0} %, RAM {ramDelta:+0;-0;0} MB).",
                $"Compared to baseline, {wins} metrics improved (Jitter {jitterDelta:+0.00;-0.00;0.00} ms, CPU Single {singlePct:+0.0;-0.0;0.0}%, RAM {ramDelta:+0;-0;0} MB).");
        }
        else if (regressions > wins)
        {
            tone = "WARN";
            title = Localizer.T("Etwas schwächer als die Baseline", "Slightly slower than baseline");
            detail = Localizer.T(
                $"Prüfe aktiven Powerplan ({latest.PowerPlanName}), Hintergrundlast und Temperaturen. Alles innerhalb von ±2 % ist normales Messrauschen.",
                $"Check your active power plan ({latest.PowerPlanName}), background load, and thermals. Changes within +/-2% are normal measurement noise.");
        }
        else
        {
            tone = "NEUTRAL";
            title = Localizer.T("Im Bereich des Messrauschens (±2 %)", "Within measurement noise (+/-2%)");
            detail = Localizer.T(
                "System-Werte sind ähnlich zur Baseline. Falls du Registry-/Timer-Tweaks geändert hast, starte den PC neu und teste zusätzlich im Spiel mit PresentMon.",
                "System values are close to baseline. If you changed registry or timer tweaks, reboot first and run an in-game PresentMon capture.");
        }

        return new SystemComparisonSummary
        {
            JitterDeltaMs = Math.Round(jitterDelta, 3),
            CpuSingleDeltaPct = Math.Round(singlePct, 1),
            CpuMultiDeltaPct = Math.Round(multiPct, 1),
            CpuConsistencyDeltaPct = Math.Round(consDelta, 1),
            DpcTotalDeltaPct = Math.Round(dpcDelta, 2),
            RamInUseDeltaMb = Math.Round(ramDelta, 0),
            ProcessCountDelta = procDelta,
            VerdictTitle = title,
            VerdictDetail = detail,
            VerdictTone = tone
        };
    }

    public static IngameComparisonSummary CompareIngame(IngameBenchmarkResult baseline, IngameBenchmarkResult latest)
    {
        double avgPct = PctChange(baseline.AvgFps, latest.AvgFps);
        double p1Pct = PctChange(baseline.OnePercentLowFps, latest.OnePercentLowFps);
        double p01Pct = PctChange(baseline.PointOnePercentLowFps, latest.PointOnePercentLowFps);
        double stutterDelta = latest.StutterPercent - baseline.StutterPercent;

        string tone;
        string title;
        string detail;

        if (p1Pct >= 3.0 || p01Pct >= 5.0 || (avgPct >= 2.5 && stutterDelta <= 0.2))
        {
            tone = "OK";
            title = Localizer.T("Spürbare Ingame-Verbesserung", "Real in-game improvement");
            detail = Localizer.T(
                $"Avg FPS {avgPct:+0.0;-0.0;0.0} %, 1% Low {p1Pct:+0.0;-0.0;0.0} %, 0.1% Low {p01Pct:+0.0;-0.0;0.0} %, Stutter {stutterDelta:+0.00;-0.00;0.00} %-Punkte.",
                $"Avg FPS {avgPct:+0.0;-0.0;0.0}%, 1% Low {p1Pct:+0.0;-0.0;0.0}%, 0.1% Low {p01Pct:+0.0;-0.0;0.0}%, Stutter {stutterDelta:+0.00;-0.00;0.00} pts.");
        }
        else if (p1Pct <= -4.0 || avgPct <= -3.0 || stutterDelta >= 1.0)
        {
            tone = "WARN";
            title = Localizer.T("Messbar schlechter als die Baseline", "Measurably slower than baseline");
            detail = Localizer.T(
                $"Avg FPS {avgPct:+0.0;-0.0;0.0} %, 1% Low {p1Pct:+0.0;-0.0;0.0} %. Prüfe geänderte Tweaks, Shader-Cache oder Hintergrundprogramme.",
                $"Avg FPS {avgPct:+0.0;-0.0;0.0}%, 1% Low {p1Pct:+0.0;-0.0;0.0}%. Review recent tweaks, shader cache, or background apps.");
        }
        else
        {
            tone = "NEUTRAL";
            title = Localizer.T("Unterschied im Messrauschen (±2 %)", "Difference within noise (+/-2%)");
            detail = latest.Bottleneck == BottleneckKind.GpuBound
                ? Localizer.T(
                    "Deine GPU war voll ausgelastet (GPU-Limit) — Windows-Tweaks erhöhen dort kaum die FPS. Grafiksettings/DLSS bringen den größten Sprung.",
                    "Your GPU was saturated (GPU-bound) -- Windows tweaks rarely raise avg FPS there. Lower settings or DLSS will help most.")
                : Localizer.T(
                    "Avg FPS und 1% Lows liegen sehr nah an der Baseline. Für sichere Schlüsse 2–3 Durchläufe in exakt derselben Spielszene testen.",
                    "Avg FPS and 1% lows are very close to baseline. Run 2-3 passes in the exact same scene for reliable results.");
        }

        return new IngameComparisonSummary
        {
            AvgFpsDeltaPct = Math.Round(avgPct, 1),
            OnePercentLowDeltaPct = Math.Round(p1Pct, 1),
            PointOneLowDeltaPct = Math.Round(p01Pct, 1),
            StutterDeltaPct = Math.Round(stutterDelta, 2),
            VerdictTitle = title,
            VerdictDetail = detail,
            VerdictTone = tone
        };
    }

    public static List<BottleneckDiagnosisItem> BuildBottleneckDiagnosis(
        HardwareInfo hw,
        IReadOnlyList<TweakItem> tweaks,
        SystemBenchmarkResult? sysLatest,
        IngameBenchmarkResult? ingameLatest)
    {
        var items = new List<BottleneckDiagnosisItem>();

        // 1. Power plan check (critical if Eco/Power Saver)
        bool eco = PowerProfileService.IsEcoModeActive();
        string activePlan = PowerPlanManagerService.GetInstalledPlans().FirstOrDefault(p => p.IsActive)?.Name
                            ?? Localizer.T("Unbekannt", "Unknown");
        items.Add(eco
            ? MakeDiag("CRITICAL",
                Localizer.T("Energiesparmodus ist aktiv", "Power Saver mode is active"),
                activePlan,
                Localizer.T(
                    "Der Energiesparplan drosselt CPU-Boost-Takte drastisch und verursacht niedrige 1%-Lows sowie Mikroruckler. Vor dem Spielen auf Gaming / Ausbalanciert umschalten.",
                    "Power Saver aggressively throttles CPU boost clocks, hurting 1% lows and causing micro-stutters. Switch to Gaming / Balanced before playing."),
                Localizer.T("Zum Power-Schalter", "Open Power Mode"), "Dashboard", "")
            : MakeDiag("OK",
                Localizer.T("Energieplan ist gaming-tauglich", "Power plan is gaming-ready"),
                activePlan,
                Localizer.T(
                    "Kein Energiesparplan aktiv. CPU kann sauber hochboosten.",
                    "No power-saving plan active. CPU boost behavior is unrestricted."),
                Localizer.T("Pläne ansehen", "Manage Plans"), "CpuPowerStorage", "Plans"));

        // 2. In-game PresentMon bottleneck check
        if (ingameLatest != null)
        {
            if (ingameLatest.Bottleneck == BottleneckKind.GpuBound)
            {
                items.Add(MakeDiag("WARN",
                    Localizer.T("GPU-Limit im Spiel erkannt", "GPU-bound in-game bottleneck"),
                    $"{ingameLatest.GpuBusyRatioPct:0}% GPU Busy",
                    Localizer.T(
                        $"In {ingameLatest.ProcessName} war die Grafikkarte fast dauerhaft ausgelastet. Windows-Tweaks bringen hier kaum mehr Avg-FPS — DLSS, Auflösung oder Schatten/Raytracing senken bringt am meisten.",
                        $"In {ingameLatest.ProcessName} your GPU stayed saturated. Windows tweaks rarely raise avg FPS here -- DLSS, resolution, or lowering heavy settings helps most."),
                    Localizer.T("NVIDIA-Preset", "NVIDIA Preset"), "NvidiaGpu", "Preset"));
            }
            else if (ingameLatest.Bottleneck == BottleneckKind.CpuBound)
            {
                items.Add(MakeDiag("WARN",
                    Localizer.T("CPU- / RAM-Limit im Spiel erkannt", "CPU / RAM bottleneck detected"),
                    ingameLatest.GpuBusyRatioPct.HasValue ? $"{ingameLatest.GpuBusyRatioPct:0}% GPU Busy" : "CPU/Engine",
                    Localizer.T(
                        $"In {ingameLatest.ProcessName} musste die GPU auf CPU/RAM warten. Powerplan, Timer-Auflösung, weniger Hintergrund-Apps und RAM-Tuning bringen hier den größten Effekt.",
                        $"In {ingameLatest.ProcessName} the GPU waited on CPU/RAM. Power plan, timer resolution, fewer background apps, and RAM tuning give the biggest gains here."),
                    Localizer.T("CPU & Power", "CPU & Power"), "CpuPowerStorage", "Tweaks"));
            }
            else if (ingameLatest.Bottleneck == BottleneckKind.CappedOrVSync)
            {
                items.Add(MakeDiag("OK",
                    Localizer.T("FPS-Limit / G-Sync aktiv", "FPS cap / G-Sync active"),
                    $"{ingameLatest.AvgFps:0} FPS",
                    Localizer.T(
                        $"{ingameLatest.ProcessName} lief nah an der Monitor-Bildwiederholrate ({hw.MonitorRefreshHz} Hz). Gut für ruhige Frametimes und geringe Input-Latenz.",
                        $"{ingameLatest.ProcessName} ran close to your display refresh rate ({hw.MonitorRefreshHz} Hz). Great for steady frametimes and low latency."),
                    Localizer.T("Sync prüfen", "Check Sync"), "NvidiaGpu", "Preset"));
            }
            else
            {
                items.Add(MakeDiag("OK",
                    Localizer.T("Ausgewogene Ingame-Last", "Balanced in-game load"),
                    $"{ingameLatest.AvgFps:0} FPS · 1% {ingameLatest.OnePercentLowFps:0}",
                    Localizer.T(
                        $"Letzte Messung ({ingameLatest.ProcessName}) zeigt kein extremes Einzel-Limit.",
                        $"Latest capture ({ingameLatest.ProcessName}) shows no severe single bottleneck."),
                    Localizer.T("Messung öffnen", "Open Capture"), "Benchmark", "Ingame"));
            }

            if (ingameLatest.StutterPercent >= 1.5)
            {
                items.Add(MakeDiag(ingameLatest.StutterPercent >= 4.0 ? "CRITICAL" : "WARN",
                    Localizer.T("Auffällige Frametime-Spikes / Stutter", "Noticeable frametime spikes / stutter"),
                    $"{ingameLatest.StutterPercent:0.0}% Stutter",
                    Localizer.T(
                        "Viele Frames dauerten deutlich länger als der Median. Häufige Ursachen: Shader-Cache-Aufbau, RGB-/Overlay-Tools, DPC-Spikes oder volle RAM-Standby-Liste.",
                        "Many frames took much longer than the median. Common causes: shader compilation, RGB/overlay tools, DPC spikes, or RAM standby pressure."),
                    Localizer.T("RAM & Standby", "RAM & Standby"), "RamOptimizer", "LiveIslc"));
            }
        }
        else
        {
            items.Add(MakeDiag("WARN",
                Localizer.T("Noch keine Ingame-Messung vorhanden", "No in-game capture yet"),
                "PresentMon",
                Localizer.T(
                    "Ohne Ingame-Test lässt sich CPU- vs. GPU-Limit nicht sicher unterscheiden. Schalte im Tab 'Ingame FPS (PresentMon)' eine kurze Aufnahme ein und wieder aus.",
                    "Without an in-game capture, CPU vs. GPU limits cannot be separated accurately. Toggle a quick in-game capture ON/OFF in 'In-Game FPS (PresentMon)'."),
                Localizer.T("Ingame-Test öffnen", "Open In-Game Test"), "Benchmark", "Ingame"));
        }

        // 3. Display refresh rate check
        if (hw.MonitorRefreshHz <= 60)
        {
            items.Add(MakeDiag("WARN",
                Localizer.T("Monitor läuft nur mit 60 Hz", "Display is running at 60 Hz"),
                $"{hw.MonitorRefreshHz} Hz",
                Localizer.T(
                    "Falls dein Monitor 120/144/240+ Hz unterstützt, stelle die Bildwiederholrate in den Windows-Anzeigeeinstellungen hoch — sonst fühlt sich selbst hohe FPS träge an.",
                    "If your monitor supports 120/144/240+ Hz, raise the refresh rate in Windows Display Settings so high FPS actually feels smooth."),
                Localizer.T("Display-Tweaks", "Display Tweaks"), "GamingCore", "Tweaks"));
        }
        else
        {
            int cap = Math.Max(30, hw.MonitorRefreshHz - 3);
            items.Add(MakeDiag("OK",
                Localizer.T("Hohe Bildwiederholrate aktiv", "High refresh rate active"),
                $"{hw.MonitorRefreshHz} Hz",
                Localizer.T(
                    $"Empfohlenes G-Sync-Limit: {cap} FPS (Monitor Hz - 3) mit Reflex AN.",
                    $"Recommended G-Sync cap: {cap} FPS (Monitor Hz - 3) with Reflex ON."),
                Localizer.T("FPS-Limit prüfen", "Check FPS Cap"), "NvidiaGpu", "Preset"));
        }

        // 4. Timer & Scheduler jitter (if system benchmark exists — measured with game-requested 1ms timer)
        if (sysLatest != null)
        {
            if (sysLatest.P99WakeupMs >= 4.0 || sysLatest.JitterMs >= 2.0)
            {
                items.Add(MakeDiag("WARN",
                    Localizer.T("Erhöhter Timer- / Scheduler-Jitter", "Elevated timer / scheduler jitter"),
                    $"Res {sysLatest.TimerResolutionMs:0.00} ms · P99 {sysLatest.P99WakeupMs:0.0} ms · Jitter {sysLatest.JitterMs:0.00} ms",
                    Localizer.T(
                        "Selbst bei angefordertem 1-ms-Timer schwanken die Wakeup-Zeiten deutlich. Prüfe 'Global Timer Resolution' und bcdedit-Timer-Overrides.",
                        "Even with a requested 1 ms timer, wakeup timings fluctuate noticeably. Check 'Global Timer Resolution' and bcdedit timer overrides."),
                    Localizer.T("Gaming-Kern öffnen", "Open Gaming Core"), "GamingCore", "Tweaks"));
            }
            else
            {
                items.Add(MakeDiag("OK",
                    Localizer.T("Timer & Scheduler laufen sauber", "Timer & scheduler look steady"),
                    $"Res {sysLatest.TimerResolutionMs:0.00} ms · P99 {sysLatest.P99WakeupMs:0.0} ms · Jitter {sysLatest.JitterMs:0.00} ms",
                    Localizer.T(
                        $"Aktive Gaming-Timer-Auflösung: {sysLatest.TimerResolutionMs:0.00} ms (Median Wakeup {sysLatest.MedianWakeupMs:0.00} ms).",
                        $"Active gaming timer resolution: {sysLatest.TimerResolutionMs:0.00} ms (median wakeup {sysLatest.MedianWakeupMs:0.00} ms)."),
                    "", "", ""));
            }

            // 5. DPC / Interrupt & Background CPU load
            double totalDpcIntr = sysLatest.AvgDpcPercent + sysLatest.AvgInterruptPercent;
            var heavyBg = sysLatest.TopBackgroundProcesses.Where(p => p.CpuPercent >= 4.0).ToList();
            if (totalDpcIntr >= 2.5 || heavyBg.Count > 0)
            {
                string culprit = heavyBg.Count > 0
                    ? string.Join(", ", heavyBg.Select(p => $"{p.Name} ({p.CpuPercent:0.0}%)"))
                    : Localizer.T("Treiber/Kernel-Last (DPC)", "Driver/kernel load (DPC)");
                items.Add(MakeDiag("WARN",
                    Localizer.T("Spürbare Hintergrund- / DPC-Last", "Noticeable background / DPC load"),
                    $"DPC+INT {totalDpcIntr:0.0}%",
                    Localizer.T(
                        $"Auffällig: {culprit}. RGB-Suites, Browser-Tabs oder Overlays können beim Spielen kurze Ruckler verursachen.",
                        $"Detected: {culprit}. RGB suites, browser tabs, or overlays can trigger short stutters while gaming."),
                    Localizer.T("Top-Prozesse", "Top Processes"), "RamOptimizer", "Processes"));
            }
            else
            {
                items.Add(MakeDiag("OK",
                    Localizer.T("DPC / Interrupts unauffällig", "DPC / interrupts look clean"),
                    $"DPC+INT {totalDpcIntr:0.0}%",
                    Localizer.T(
                        "Keine auffälligen Hintergrund-CPU-Fresser während des letzten System-Tests.",
                        "No heavy background CPU consumers detected during the last system test."),
                    "", "", ""));
            }
        }

        // 6. Live RAM pressure check
        var ram = RamOptimizerService.GetDetailedSnapshot();
        if (ram.UsagePercent >= 80.0 || (ram.StandbyMb >= 4096 && ram.FreeMb <= 1024))
        {
            items.Add(MakeDiag("WARN",
                Localizer.T("RAM-Druck / große Standby-Liste", "RAM pressure / large standby list"),
                $"{ram.UsagePercent:0}% · SB {ram.StandbyMb / 1024.0:0.0} GB",
                Localizer.T(
                    "Wenig direkt freier Arbeitsspeicher kann Nachlade-Ruckler auslösen. Nutze den Standby-Cleaner oder schließe Speicherfresser.",
                    "Low directly free RAM can trigger hitching. Use the standby cleaner or close heavy background apps."),
                Localizer.T("RAM-Cleaner öffnen", "Open RAM Cleaner"), "RamOptimizer", "LiveIslc"));
        }
        else
        {
            items.Add(MakeDiag("OK",
                Localizer.T("Genug freier Arbeitsspeicher", "Healthy free memory headroom"),
                $"{ram.UsagePercent:0}% {Localizer.T("belegt", "used")}",
                Localizer.T(
                    $"Standby: {ram.StandbyMb / 1024.0:0.0} GB · Direkt frei: {ram.FreeMb / 1024.0:0.0} GB.",
                    $"Standby: {ram.StandbyMb / 1024.0:0.0} GB · Directly free: {ram.FreeMb / 1024.0:0.0} GB."),
                "", "", ""));
        }

        // 7. NVIDIA driver check
        if (hw.IsNvidia && !string.IsNullOrWhiteSpace(hw.GpuDriverVersion))
        {
            var recs = ToolsAndDriversService.GetDriverRecommendations(hw);
            bool isOlder = hw.GpuDriverVersion.StartsWith("5", StringComparison.Ordinal) ||
                           (double.TryParse(hw.GpuDriverVersion, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var drvNum)
                            && drvNum < 617.42);
            if (isOlder && recs.Count > 0)
            {
                items.Add(MakeDiag("WARN",
                    Localizer.T("Älterer NVIDIA-Treiber installiert", "Older NVIDIA driver installed"),
                    hw.GpuDriverVersion,
                    Localizer.T(
                        "Prüfe die empfohlenen Treiberversionen (621.47 für RTX 40/50 bzw. 617.42 für RTX 30/20) für bessere 1%-Lows und DLSS-Fixes.",
                        "Check the recommended driver builds (621.47 for RTX 40/50 or 617.42 for RTX 30/20) for better 1% lows and DLSS fixes."),
                    Localizer.T("Treiber-Tipps", "Driver Notes"), "NvidiaGpu", "Drivers"));
            }
            else
            {
                items.Add(MakeDiag("OK",
                    Localizer.T("NVIDIA-Treiber ist aktuell genug", "NVIDIA driver looks current"),
                    hw.GpuDriverVersion,
                    Localizer.T(
                        "Details und Alternativ-Versionen findest du im Bereich 'Treiber-Empfehlungen'.",
                        "Details and alternative versions are available in 'Driver Recommendations'."),
                    Localizer.T("Treiber ansehen", "View Drivers"), "NvidiaGpu", "Drivers"));
            }
        }

        // 7b. AMD Ryzen / X3D scheduling & Radeon Adrenalin check
        if (hw.IsAmdCpu)
        {
            bool isBalanced = activePlan.Contains("Balanced", StringComparison.OrdinalIgnoreCase)
                           || activePlan.Contains("Ausbalanciert", StringComparison.OrdinalIgnoreCase);
            if (hw.IsDualCcdX3D && (!isBalanced || !hw.Amd3dVCacheServiceRunning || !hw.GameModeEnabled))
            {
                items.Add(MakeDiag("CRITICAL",
                    Localizer.T("AMD Dual-CCD X3D Konfiguration prüfen", "Check AMD dual-CCD X3D configuration"),
                    $"Plan: {(isBalanced ? "OK" : activePlan)} · 3DV: {(hw.Amd3dVCacheServiceRunning ? "ON" : "OFF")}",
                    Localizer.T(
                        "Für korrektes CCD-Core-Parking braucht dein Dual-CCD X3D den Plan 'Ausbalanciert', den aktiven Dienst 'amd3dvcache' (AMD Chipsatz-Treiber) und Game Mode AN (Xbox Game Bar nicht entfernen!).",
                        "For proper CCD core parking, dual-CCD X3D requires the Balanced plan, running 'amd3dvcache' service (AMD chipset driver), and Game Mode ON (keep Xbox Game Bar installed)."),
                    isBalanced ? Localizer.T("AMD-Checkliste", "AMD Checklist") : Localizer.T("Powerplan öffnen", "Open Power Plans"),
                    isBalanced ? "NvidiaGpu" : "CpuPowerStorage",
                    isBalanced ? "AmdRadeon" : "Plans"));
            }
            else if (hw.IsAmdX3D && !isBalanced)
            {
                items.Add(MakeDiag("WARN",
                    Localizer.T("AMD X3D: Balanced-Powerplan empfohlen", "AMD X3D: Balanced power plan recommended"),
                    activePlan,
                    Localizer.T(
                        "AMD validiert Boost-Verhalten und Core Parking auf Ryzen X3D für den Windows-Plan 'Ausbalanciert' (Balanced).",
                        "AMD validates boost behavior and core parking on Ryzen X3D specifically for the Windows Balanced plan."),
                    Localizer.T("Pläne öffnen", "Open Plans"), "CpuPowerStorage", "Plans"));
            }
            else
            {
                items.Add(MakeDiag("OK",
                    Localizer.T("AMD Ryzen / X3D Setup sieht sauber aus", "AMD Ryzen / X3D setup looks clean"),
                    hw.IsAmdX3D ? "X3D OK" : "Ryzen OK",
                    Localizer.T(
                        "Balanced-Powerplan ist aktiv. Halte Chipsatz-Treiber (amd.com) & BIOS/EXPO aktuell.",
                        "Balanced power plan is active. Keep chipset drivers (amd.com) & BIOS/EXPO up to date."),
                    Localizer.T("AMD-Guide", "AMD Guide"), "NvidiaGpu", "AmdRadeon"));
            }
        }

        if (hw.IsAmdGpu && !hw.IsNvidia)
        {
            items.Add(MakeDiag("OK",
                Localizer.T("AMD Radeon Guide verfügbar", "AMD Radeon guide available"),
                hw.GpuDriverVersion,
                Localizer.T(
                    "Nutze Anti-Lag 2 (im Spiel), FreeSync + Hz-3-Limit und lasse ULPS/Thermal-Registry-Hacks unberührt.",
                    "Use Anti-Lag 2 (in-game), FreeSync + Hz-3 cap, and leave ULPS/thermal registry hacks untouched."),
                Localizer.T("Radeon öffnen", "Open Radeon"), "NvidiaGpu", "AmdRadeon"));
        }

        // 8. Profile alignment check
        if (tweaks.Count > 0)
        {
            var profile = HardwarePresetService.BuildPreset(hw.DetectedFormFactor, hw.DetectedTier, hw, tweaks);
            var diff = HardwarePresetService.ComputeDiff(tweaks, profile);
            if (diff.ToEnableCount + diff.ToDisableCount > 0)
            {
                items.Add(MakeDiag("WARN",
                    Localizer.T("Offene Empfehlungen im Hardware-Profil", "Pending recommendations in hardware profile"),
                    $"{diff.ToEnableCount + diff.ToDisableCount} diff",
                    Localizer.T(
                        $"Für dein erkanntes Profil ({profile.DisplayName}) weichen {diff.ToEnableCount + diff.ToDisableCount} Schalter ab. Prüfe die Änderungen zuerst in der Vorschau.",
                        $"For your detected profile ({profile.DisplayName}), {diff.ToEnableCount + diff.ToDisableCount} toggles differ. Inspect them safely in the preview first."),
                    Localizer.T("Preset prüfen", "Inspect Preset"), "Dashboard", ""));
            }
        }

        return items
            .OrderBy(i => i.Severity switch { "CRITICAL" => 0, "WARN" => 1, _ => 2 })
            .ToList();
    }

    private static BottleneckDiagnosisItem MakeDiag(
        string severity,
        string title,
        string metric,
        string explanation,
        string actionLabel,
        string targetPage,
        string targetSub)
    {
        var (badge, fg, bg) = severity switch
        {
            "CRITICAL" => (Localizer.T("⛔ KRITISCH", "⛔ CRITICAL"), "#F87171", "#2A1215"),
            "WARN" => (Localizer.T("⚠ PRÜFEN", "⚠ CHECK"), "#FBBF24", "#2B1F0B"),
            _ => (Localizer.T("✓ OK", "✓ OK"), "#4ADE80", "#0D261B")
        };

        return new BottleneckDiagnosisItem
        {
            Severity = severity,
            SeverityBadge = badge,
            StatusColorHex = fg,
            StatusBgHex = bg,
            Title = title,
            MetricBadge = metric,
            Explanation = explanation,
            ActionLabel = actionLabel,
            TargetPageTag = targetPage,
            TargetSubKey = targetSub
        };
    }

    private static double PctChange(double baseline, double latest)
    {
        if (Math.Abs(baseline) < 0.0001) return 0;
        return ((latest - baseline) / baseline) * 100.0;
    }
}
