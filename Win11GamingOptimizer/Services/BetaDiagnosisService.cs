using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class BetaDiagnosisService
{
    public const string GitHubNewIssueUrl = "https://github.com/dzpsy/MaseUtility/issues/new";

    public static string SanitizeText(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var result = input;

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            result = Regex.Replace(
                result,
                Regex.Escape(userProfile.TrimEnd('\\', '/')),
                "%USERPROFILE%",
                RegexOptions.IgnoreCase);
        }

        var userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 2)
        {
            var escUser = Regex.Escape(userName);
            result = Regex.Replace(result, $@"\\Users\\{escUser}(?=\\|/|$|\s|"")", @"\Users\<user>", RegexOptions.IgnoreCase);
            result = Regex.Replace(result, $@"/Users/{escUser}(?=\\|/|$|\s|"")", @"/Users/<user>", RegexOptions.IgnoreCase);
            result = Regex.Replace(result, $@"\b{escUser}\b", "<user>", RegexOptions.IgnoreCase);
        }

        var machineName = Environment.MachineName;
        if (!string.IsNullOrWhiteSpace(machineName) && machineName.Length >= 3)
        {
            result = Regex.Replace(
                result,
                $@"\b{Regex.Escape(machineName)}\b",
                "<PC>",
                RegexOptions.IgnoreCase);
        }

        return result;
    }

    public static string BuildDiagnosisReport(
        HardwareInfo hw,
        IReadOnlyList<TweakItem> tweaks,
        BenchmarkStore? bench,
        string fullSessionLog,
        AppTheme theme = AppTheme.StealthDark,
        UiExperienceMode uiMode = UiExperienceMode.Simple,
        string? crashLogPath = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Mase Utility Beta Diagnosis Report ===");
        sb.AppendLine($"Generated (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Version:         v{UpdateService.CurrentVersion}");
        sb.AppendLine($"Build Mode:      {(UpdateService.IsInstalledBuild() ? "Installed" : "Portable")}");
        sb.AppendLine($"Language:        {Localizer.ToCode(Localizer.Current)}");
        sb.AppendLine($"UI Mode:         {uiMode}");
        sb.AppendLine($"Theme:           {theme}");
        sb.AppendLine("Privacy:         User profile paths, username, and PC name are redacted.");
        sb.AppendLine();

        sb.AppendLine("--- System & Hardware ---");
        sb.AppendLine($"OS:              {hw.OsCaption} (Build {hw.OsBuild})");
        sb.AppendLine($"Form Factor:     {hw.DetectedFormFactor} | Tier: {hw.DetectedTier}");
        sb.AppendLine($"CPU:             {hw.CpuName}");
        sb.AppendLine($"GPU:             {hw.GpuName}");
        sb.AppendLine($"GPU Driver:      {hw.GpuDriverVersion}{(string.IsNullOrWhiteSpace(hw.GpuDriverDate) ? "" : $" ({hw.GpuDriverDate})")}");
        sb.AppendLine($"RAM:             {hw.RamTotalGb:0.#} GB {hw.RamTypeHint}{(hw.RamSpeedMt > 0 ? $" @ {hw.RamSpeedMt} MT/s" : "")}");
        sb.AppendLine($"Display:         {hw.MonitorWidth}x{hw.MonitorHeight} @ {hw.MonitorRefreshHz} Hz");
        sb.AppendLine($"Active Power:    {hw.ActivePowerPlanName}");
        sb.AppendLine();

        int safeOn = tweaks.Count(t => t.Safety == SafetyLevel.Safe && t.SystemState == true);
        int safeAll = tweaks.Count(t => t.Safety == SafetyLevel.Safe);
        int condOn = tweaks.Count(t => t.Safety == SafetyLevel.Conditional && t.SystemState == true);
        int condAll = tweaks.Count(t => t.Safety == SafetyLevel.Conditional);
        int expOn = tweaks.Count(t => t.Safety == SafetyLevel.UnsafeRisk && t.SystemState == true);
        int expAll = tweaks.Count(t => t.Safety == SafetyLevel.UnsafeRisk);
        var activeIds = tweaks.Where(t => t.SystemState == true).Select(t => t.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();

        sb.AppendLine("--- Tweak States ---");
        sb.AppendLine($"Safe:            {safeOn}/{safeAll}");
        sb.AppendLine($"Conditional:     {condOn}/{condAll}");
        sb.AppendLine($"Expert (Risk):   {expOn}/{expAll}");
        sb.AppendLine($"Active IDs:      {(activeIds.Count > 0 ? string.Join(", ", activeIds) : "(none)")}");
        sb.AppendLine();

        sb.AppendLine("--- Benchmarks ---");
        if (bench?.SystemLatest != null)
        {
            var s = bench.SystemLatest;
            sb.AppendLine($"System Latest:   Jitter={s.JitterMs:0.00}ms | P99={s.P99WakeupMs:0.00}ms | DPC={s.AvgDpcPercent:0.00}% | Int={s.AvgInterruptPercent:0.00}% | TimerCur={s.TimerResolutionMs:0.00}ms");
        }
        else
        {
            sb.AppendLine("System Latest:   (none)");
        }

        if (bench?.IngameLatest != null)
        {
            var g = bench.IngameLatest;
            sb.AppendLine($"In-Game Latest:  {g.ProcessName} | Avg={g.AvgFps:0.0} FPS | 1%={g.OnePercentLowFps:0.0} | 0.1%={g.PointOnePercentLowFps:0.0} | Stutter={g.StutterPercent:0.00}% | Bottleneck={g.Bottleneck}");
        }
        else
        {
            sb.AppendLine("In-Game Latest:  (none)");
        }
        sb.AppendLine();

        sb.AppendLine("--- Session Log (last 120 lines) ---");
        if (!string.IsNullOrWhiteSpace(fullSessionLog))
        {
            var lines = fullSessionLog.Split(["\r\n", "\n"], StringSplitOptions.None);
            foreach (var line in lines.TakeLast(120))
            {
                sb.AppendLine(line);
            }
        }
        else
        {
            sb.AppendLine("(empty)");
        }
        sb.AppendLine();

        var effectiveCrashPath = crashLogPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11GamingOptimizer",
            "Logs",
            "crash.log");

        sb.AppendLine("--- Crash Log (last 60 lines) ---");
        try
        {
            if (File.Exists(effectiveCrashPath))
            {
                var crashLines = File.ReadAllLines(effectiveCrashPath);
                foreach (var line in crashLines.TakeLast(60))
                {
                    sb.AppendLine(line);
                }
            }
            else
            {
                sb.AppendLine("(no crash.log found)");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"(could not read crash.log: {ex.Message})");
        }

        return SanitizeText(sb.ToString());
    }

    public static void ExportReportToFile(string filePath, string report)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        AtomicFileHelper.WriteAllText(filePath, SanitizeText(report));
    }
}
