using System.Text.Json.Serialization;

namespace Win11GamingOptimizer.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BottleneckKind
{
    Unknown,
    GpuBound,
    CpuBound,
    Balanced,
    CappedOrVSync
}

public sealed class BackgroundProcessLoad
{
    public string Name { get; set; } = string.Empty;
    public double CpuPercent { get; set; }
    public double MemoryMb { get; set; }
    public string CpuText => $"{CpuPercent:0.0}%";
    public string MemoryText => $"{MemoryMb:0} MB";
}

public sealed class SystemBenchmarkResult
{
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string Label { get; set; } = "Baseline";
    public string PowerPlanName { get; set; } = string.Empty;
    public string HardwareSummary { get; set; } = string.Empty;
    public string OsBuild { get; set; } = string.Empty;

    // Timer & Scheduler
    public double IdleTimerResolutionMs { get; set; }
    public double TimerResolutionMs { get; set; }
    public double MedianWakeupMs { get; set; }
    public double P99WakeupMs { get; set; }
    public double MaxWakeupMs { get; set; }
    public double JitterMs { get; set; }

    // CPU Burst & Consistency
    public double CpuSingleScore { get; set; }
    public double CpuMultiScore { get; set; }
    public double CpuFrameMedianMs { get; set; }
    public double CpuFrameP99Ms { get; set; }
    public double CpuConsistencyPct { get; set; }

    // DPC / Interrupt & Background
    public double AvgDpcPercent { get; set; }
    public double AvgInterruptPercent { get; set; }
    public double InterruptsPerSec { get; set; }
    public double ContextSwitchesPerSec { get; set; }
    public List<BackgroundProcessLoad> TopBackgroundProcesses { get; set; } = [];

    // RAM & Processes
    public double RamInUseMb { get; set; }
    public double RamStandbyMb { get; set; }
    public double RamFreeMb { get; set; }
    public int ProcessCount { get; set; }
}

public sealed class IngameBenchmarkResult
{
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string Label { get; set; } = "Baseline";
    public string ProcessName { get; set; } = string.Empty;
    public double DurationSeconds { get; set; }
    public int FrameCount { get; set; }
    public string SourceFile { get; set; } = string.Empty;
    public string SourceCsvPath { get; set; } = string.Empty;
    public List<string> CapturedAppsSummary { get; set; } = [];

    // FPS & Frametimes
    public double AvgFps { get; set; }
    public double MedianFps { get; set; }
    public double OnePercentLowFps { get; set; }
    public double PointOnePercentLowFps { get; set; }
    public double AvgFrameTimeMs { get; set; }
    public double MedianFrameTimeMs { get; set; }
    public double P99FrameTimeMs { get; set; }
    public double P999FrameTimeMs { get; set; }
    public double MaxFrameTimeMs { get; set; }
    public double StutterPercent { get; set; }

    // GPU vs CPU Limit
    public double? AvgGpuBusyMs { get; set; }
    public double? AvgCpuBusyMs { get; set; }
    public double? GpuBusyRatioPct { get; set; }
    public BottleneckKind Bottleneck { get; set; } = BottleneckKind.Unknown;

    // Downsampled chart series (<= 180 points)
    public List<double> ChartFrameTimesMs { get; set; } = [];
}

public sealed class BenchmarkStore
{
    public SystemBenchmarkResult? SystemBaseline { get; set; }
    public SystemBenchmarkResult? SystemLatest { get; set; }
    public IngameBenchmarkResult? IngameBaseline { get; set; }
    public IngameBenchmarkResult? IngameLatest { get; set; }
    public string? CustomPresentMonPath { get; set; }
}

public sealed class SystemComparisonSummary
{
    public double JitterDeltaMs { get; set; }
    public double CpuSingleDeltaPct { get; set; }
    public double CpuMultiDeltaPct { get; set; }
    public double CpuConsistencyDeltaPct { get; set; }
    public double DpcTotalDeltaPct { get; set; }
    public double RamInUseDeltaMb { get; set; }
    public int ProcessCountDelta { get; set; }
    public string VerdictTitle { get; set; } = string.Empty;
    public string VerdictDetail { get; set; } = string.Empty;
    public string VerdictTone { get; set; } = "NEUTRAL"; // OK | NEUTRAL | WARN
}

public sealed class IngameComparisonSummary
{
    public double AvgFpsDeltaPct { get; set; }
    public double OnePercentLowDeltaPct { get; set; }
    public double PointOneLowDeltaPct { get; set; }
    public double StutterDeltaPct { get; set; }
    public string VerdictTitle { get; set; } = string.Empty;
    public string VerdictDetail { get; set; } = string.Empty;
    public string VerdictTone { get; set; } = "NEUTRAL"; // OK | NEUTRAL | WARN
}

public sealed class BottleneckDiagnosisItem
{
    public string Severity { get; set; } = "OK"; // CRITICAL | WARN | OK
    public string SeverityBadge { get; set; } = string.Empty;
    public string StatusColorHex { get; set; } = "#4ADE80";
    public string StatusBgHex { get; set; } = "#0D261B";
    public string Title { get; set; } = string.Empty;
    public string MetricBadge { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = string.Empty;
    public string TargetPageTag { get; set; } = string.Empty;
    public string TargetSubKey { get; set; } = string.Empty;
    public bool HasAction => !string.IsNullOrEmpty(TargetPageTag);
    public string TargetNavTag => string.IsNullOrEmpty(TargetSubKey) ? TargetPageTag : $"{TargetPageTag}:{TargetSubKey}";
}

