using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

/// <summary>
/// Pure WPF 1200x675 (16:9) Stealth Dark benchmark share-card renderer (PNG export).
/// Zero external imaging NuGets required.
/// </summary>
public static class BenchmarkShareCardService
{
    private const int Width = 1200;
    private const int Height = 675;

    private static readonly Typeface UiBold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface UiSemi = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface UiRegular = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface MonoSemi = new(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static readonly ConcurrentDictionary<string, Brush> BrushCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<(string Hex, double Thickness, bool Dashed), Pen> PenCache = new();

    private static Brush Freeze(string hex) =>
        BrushCache.GetOrAdd(hex, h =>
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h));
            b.Freeze();
            return b;
        });

    private static Pen FreezePen(string hex, double thickness, bool dashed = false) =>
        PenCache.GetOrAdd((hex.ToUpperInvariant(), thickness, dashed), k =>
        {
            var p = new Pen(Freeze(k.Hex), k.Thickness);
            if (k.Dashed)
            {
                p.DashStyle = new DashStyle([6, 4], 0);
            }
            p.Freeze();
            return p;
        });

    public static void ExportShareCardPng(
        BenchmarkStore store,
        HardwareInfo hw,
        bool preferIngame,
        string outputPath)
    {
        bool hasIngame = store.IngameBaseline != null || store.IngameLatest != null;
        bool hasSystem = store.SystemBaseline != null || store.SystemLatest != null;

        bool renderIngame = preferIngame ? hasIngame : (!hasSystem && hasIngame);
        if (!renderIngame && !hasSystem)
        {
            throw new InvalidOperationException(Localizer.T(
                "Noch keine Benchmark-Ergebnisse zum Exportieren vorhanden.",
                "No benchmark results available to export yet."));
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            DrawCardBackground(dc);
            DrawHeader(dc, hw, renderIngame);

            if (renderIngame)
            {
                DrawIngameContent(dc, store);
            }
            else
            {
                DrawSystemContent(dc, store);
            }

            DrawFooter(dc);
        }

        var rtb = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        encoder.Save(fs);
    }

    private static void DrawCardBackground(DrawingContext dc)
    {
        var bgGrad = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString("#09090C"),
            (Color)ColorConverter.ConvertFromString("#101116"),
            new Point(0, 0),
            new Point(1, 1));
        bgGrad.Freeze();
        dc.DrawRectangle(bgGrad, null, new Rect(0, 0, Width, Height));

        // Subtle outer border
        dc.DrawRoundedRectangle(null, FreezePen("#262832", 2), new Rect(16, 16, Width - 32, Height - 32), 20, 20);

        // Subtle top glow accent
        var glow = new RadialGradientBrush(
            (Color)ColorConverter.ConvertFromString("#1CE4E4E7"),
            (Color)ColorConverter.ConvertFromString("#00000000"))
        {
            Center = new Point(0.22, 0.08),
            RadiusX = 0.5,
            RadiusY = 0.35
        };
        glow.Freeze();
        dc.DrawRoundedRectangle(glow, null, new Rect(16, 16, Width - 32, Height - 32), 20, 20);
    }

    private static void DrawHeader(DrawingContext dc, HardwareInfo hw, bool isIngame)
    {
        // Mase Utility M Badge
        dc.DrawRoundedRectangle(Freeze("#161820"), FreezePen("#525866", 1.5), new Rect(48, 44, 48, 48), 12, 12);
        var mGeo = Geometry.Parse("M 58,80 L 58,56 L 64.5,56 L 72,67.5 L 79.5,56 L 86,56 L 86,80 L 80,80 L 80,65.5 L 72,77 L 64,65.5 L 64,80 Z");
        dc.DrawGeometry(Freeze("#F4F4F5"), null, mGeo);

        DrawText(dc, "Mase Utility · Benchmark Report", 112, 43, UiBold, 24, "#F4F4F5");

        var hwLine = $"{Shorten(hw.CpuName, 36)}  ·  {Shorten(hw.GpuName.Replace("NVIDIA GeForce ", "", StringComparison.OrdinalIgnoreCase), 28)}  ·  {hw.RamTotalGb:0.#} GB RAM  ·  {hw.MonitorRefreshHz} Hz";
        DrawText(dc, hwLine, 112, 74, UiRegular, 13.5, "#A1A1AA");

        // Mode Badge (top-right)
        var badgeText = isIngame ? "IN-GAME · PRESENTMON" : "SYSTEM BENCHMARK";
        var badgeRect = new Rect(Width - 266, 48, 218, 32);
        dc.DrawRoundedRectangle(Freeze("#181A22"), FreezePen("#3F4452", 1.2), badgeRect, 8, 8);
        DrawTextCentered(dc, badgeText, badgeRect, MonoSemi, 11.5, "#E4E4E7");

        dc.DrawLine(FreezePen("#22252E", 1), new Point(48, 112), new Point(Width - 48, 112));
    }

    private static void DrawIngameContent(DrawingContext dc, BenchmarkStore store)
    {
        var baseRes = store.IngameBaseline;
        var lastRes = store.IngameLatest ?? baseRes!;
        bool hasCompare = baseRes != null && store.IngameLatest != null;
        IngameComparisonSummary? cmp = hasCompare ? BenchmarkService.CompareIngame(baseRes!, store.IngameLatest!) : null;

        DrawText(dc, $"{lastRes.ProcessName}  ·  {lastRes.FrameCount:N0} frames  ·  {lastRes.DurationSeconds:0.0} s", 48, 128, UiSemi, 14, "#D4D4D8");
        DrawTextRight(dc, lastRes.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), Width - 48, 130, MonoSemi, 12, "#71717A");

        var cardW = (Width - 96 - 42) / 4.0;
        var y = 164.0;
        var cardH = 122.0;

        string avgDelta = cmp != null ? FormatDelta(cmp.AvgFpsDeltaPct, "%", lowerIsBetter: false) : Localizer.T("● Baseline", "● Baseline");
        string avgColor = cmp != null ? DeltaColor(cmp.AvgFpsDeltaPct, lowerIsBetter: false) : "#A1A1AA";

        string p1Delta = cmp != null ? FormatDelta(cmp.OnePercentLowDeltaPct, "%", lowerIsBetter: false) : $"P99 {lastRes.P99FrameTimeMs:0.0} ms";
        string p1Color = cmp != null ? DeltaColor(cmp.OnePercentLowDeltaPct, lowerIsBetter: false) : "#71717A";

        string p01Delta = cmp != null ? FormatDelta(cmp.PointOneLowDeltaPct, "%", lowerIsBetter: false) : $"P99.9 {lastRes.P999FrameTimeMs:0.0} ms";
        string p01Color = cmp != null ? DeltaColor(cmp.PointOneLowDeltaPct, lowerIsBetter: false) : "#71717A";

        string limitText = lastRes.Bottleneck switch
        {
            BottleneckKind.GpuBound => "GPU-Bound",
            BottleneckKind.CpuBound => "CPU/RAM-Bound",
            BottleneckKind.CappedOrVSync => "FPS Cap / Sync",
            BottleneckKind.Balanced => "Balanced",
            _ => "Unknown"
        };
        string stutterDelta = cmp != null ? FormatDelta(cmp.StutterDeltaPct, "% pts", lowerIsBetter: true) : $"Stutter {lastRes.StutterPercent:0.0}%";
        string stutterColor = cmp != null ? DeltaColor(cmp.StutterDeltaPct, lowerIsBetter: true) : "#71717A";

        DrawKpiCard(dc, new Rect(48, y, cardW, cardH), "AVERAGE FPS", $"{lastRes.AvgFps:0.0}", $"{lastRes.AvgFrameTimeMs:0.00} ms avg", avgDelta, avgColor);
        DrawKpiCard(dc, new Rect(48 + (cardW + 14) * 1, y, cardW, cardH), "1% LOW FPS", $"{lastRes.OnePercentLowFps:0.0}", $"P99 {lastRes.P99FrameTimeMs:0.00} ms", p1Delta, p1Color);
        DrawKpiCard(dc, new Rect(48 + (cardW + 14) * 2, y, cardW, cardH), "0.1% LOW FPS", $"{lastRes.PointOnePercentLowFps:0.0}", $"P99.9 {lastRes.P999FrameTimeMs:0.00} ms", p01Delta, p01Color);
        DrawKpiCard(dc, new Rect(48 + (cardW + 14) * 3, y, cardW, cardH), "BOTTLENECK & STUTTER", limitText, lastRes.GpuBusyRatioPct.HasValue ? $"GPU Busy {lastRes.GpuBusyRatioPct:0}%" : $"Stutter {lastRes.StutterPercent:0.0}%", stutterDelta, stutterColor, valueFontSize: 22);

        // Frametime Graph Container
        var chartBox = new Rect(48, 308, Width - 96, 250);
        dc.DrawRoundedRectangle(Freeze("#0E1015"), FreezePen("#262933", 1), chartBox, 14, 14);
        DrawText(dc, Localizer.T("Frametime-Verlauf (ms — niedriger & glatter ist besser)", "Frametime Graph (ms -- lower & flatter is better)"), 68, 322, UiSemi, 13, "#D4D4D8");

        // Legend
        dc.DrawLine(FreezePen("#71717A", 2, dashed: true), new Point(Width - 260, 331), new Point(Width - 236, 331));
        DrawText(dc, Localizer.T("Baseline", "Baseline"), Width - 228, 322, UiRegular, 12, "#A1A1AA");
        dc.DrawLine(FreezePen("#F4F4F5", 2.5), new Point(Width - 150, 331), new Point(Width - 126, 331));
        DrawText(dc, Localizer.T("Nachher", "After"), Width - 118, 322, UiRegular, 12, "#F4F4F5");

        var plot = new Rect(112, 358, Width - 180, 174);
        var baseSeries = store.IngameBaseline?.ChartFrameTimesMs;
        var afterSeries = store.IngameLatest?.ChartFrameTimesMs;
        var all = new List<double>();
        if (baseSeries != null) all.AddRange(baseSeries);
        if (afterSeries != null) all.AddRange(afterSeries);

        if (all.Count >= 2)
        {
            double maxMs = Math.Max(10.0, all.Max() * 1.12);
            // Horizontal gridlines
            for (int g = 0; g <= 2; g++)
            {
                double gy = plot.Top + g * (plot.Height / 2.0);
                dc.DrawLine(FreezePen("#1F222C", 1), new Point(plot.Left, gy), new Point(plot.Right, gy));
                double labelMs = maxMs * (1.0 - g * 0.5);
                DrawTextRight(dc, $"{labelMs:0.0} ms", plot.Left - 10, gy - 8, MonoSemi, 10.5, "#71717A");
            }

            if (baseSeries != null && baseSeries.Count >= 2)
                DrawPolyline(dc, baseSeries, plot, maxMs, FreezePen("#71717A", 2, dashed: true));
            if (afterSeries != null && afterSeries.Count >= 2)
                DrawPolyline(dc, afterSeries, plot, maxMs, FreezePen("#F4F4F5", 2.5));
        }

        // Verdict Banner
        var verdictTitle = cmp?.VerdictTitle ?? Localizer.T("Baseline gespeichert", "Baseline saved");
        var verdictDetail = cmp?.VerdictDetail ?? Localizer.T("Nach deinen Optimierungen erneut messen für den direkten Vergleich.", "Capture again after optimizations for a direct comparison.");
        DrawVerdictBar(dc, new Rect(48, 574, Width - 96, 48), verdictTitle, verdictDetail, cmp?.VerdictTone ?? "NEUTRAL");
    }

    private static void DrawSystemContent(DrawingContext dc, BenchmarkStore store)
    {
        var baseRes = store.SystemBaseline;
        var lastRes = store.SystemLatest ?? baseRes!;
        bool hasCompare = baseRes != null && store.SystemLatest != null;
        SystemComparisonSummary? cmp = hasCompare ? BenchmarkService.CompareSystem(baseRes!, store.SystemLatest!) : null;

        DrawText(dc, $"{Localizer.T("Powerplan", "Power plan")}: {lastRes.PowerPlanName}  ·  Build {lastRes.OsBuild}", 48, 130, UiSemi, 14, "#D4D4D8");
        DrawTextRight(dc, lastRes.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), Width - 48, 132, MonoSemi, 12, "#71717A");

        var cardW = (Width - 96 - 42) / 4.0;
        var y = 174.0;
        var cardH = 148.0;

        string jDelta = cmp != null ? FormatDelta(cmp.JitterDeltaMs, "ms", lowerIsBetter: true) : $"P99 {lastRes.P99WakeupMs:0.0} ms";
        string cDelta = cmp != null ? FormatDelta(cmp.CpuConsistencyDeltaPct, "% pts", lowerIsBetter: false) : $"1T {lastRes.CpuSingleScore:0}";
        string dDelta = cmp != null ? FormatDelta(cmp.DpcTotalDeltaPct, "%", lowerIsBetter: true) : $"{lastRes.InterruptsPerSec / 1000.0:0.0}k intr/s";
        string rDelta = cmp != null ? FormatDelta(cmp.RamInUseDeltaMb, "MB", lowerIsBetter: true) : $"{lastRes.ProcessCount} procs";

        double dpcTotal = lastRes.AvgDpcPercent + lastRes.AvgInterruptPercent;
        DrawKpiCard(dc, new Rect(48, y, cardW, cardH), "TIMER JITTER (1 MS)", $"{lastRes.JitterMs:0.00} ms", $"Res {lastRes.TimerResolutionMs:0.00} ms · P99 {lastRes.P99WakeupMs:0.0} ms", jDelta, cmp != null ? DeltaColor(cmp.JitterDeltaMs, true) : "#71717A");
        DrawKpiCard(dc, new Rect(48 + (cardW + 14) * 1, y, cardW, cardH), "CPU CONSISTENCY", $"{lastRes.CpuConsistencyPct:0.0}%", $"1T {lastRes.CpuSingleScore:0} · MT {lastRes.CpuMultiScore:0}", cDelta, cmp != null ? DeltaColor(cmp.CpuConsistencyDeltaPct, false) : "#71717A");
        DrawKpiCard(dc, new Rect(48 + (cardW + 14) * 2, y, cardW, cardH), "DPC + INTERRUPTS", $"{dpcTotal:0.00}%", $"DPC {lastRes.AvgDpcPercent:0.00}% · INT {lastRes.AvgInterruptPercent:0.00}%", dDelta, cmp != null ? DeltaColor(cmp.DpcTotalDeltaPct, true) : "#71717A");
        DrawKpiCard(dc, new Rect(48 + (cardW + 14) * 3, y, cardW, cardH), "RAM & PROCESSES", $"{lastRes.RamInUseMb / 1024.0:0.0} GB", $"SB {lastRes.RamStandbyMb / 1024.0:0.0} GB · {lastRes.ProcessCount} procs", rDelta, cmp != null ? DeltaColor(cmp.RamInUseDeltaMb, true) : "#71717A");

        var verdictBox = new Rect(48, 360, Width - 96, 178);
        dc.DrawRoundedRectangle(Freeze("#0E1015"), FreezePen("#262933", 1), verdictBox, 14, 14);
        var title = cmp?.VerdictTitle ?? Localizer.T("System-Baseline gespeichert", "System baseline saved");
        var detail = cmp?.VerdictDetail ?? Localizer.T("Nach deinen Optimierungen + Neustart erneut messen für den direkten Vergleich.", "Run again after optimizations + reboot for a direct comparison.");
        DrawText(dc, title, 74, 392, UiBold, 20, cmp?.VerdictTone == "OK" ? "#4ADE80" : cmp?.VerdictTone == "WARN" ? "#FBBF24" : "#F4F4F5");
        DrawWrappedText(dc, detail, 74, 430, Width - 148, UiRegular, 14.5, "#A1A1AA");

        DrawVerdictBar(dc, new Rect(48, 566, Width - 96, 52), "Kernel API", "NtQuerySystemInformation(8) · timeBeginPeriod(1) · Core-0 Pinned Single-Thread", "NEUTRAL");
    }

    private static void DrawKpiCard(
        DrawingContext dc,
        Rect rect,
        string label,
        string value,
        string sub,
        string delta,
        string deltaColorHex,
        double valueFontSize = 31)
    {
        dc.DrawRoundedRectangle(Freeze("#13151C"), FreezePen("#262933", 1), rect, 12, 12);
        DrawText(dc, label, rect.Left + 18, rect.Top + 16, UiSemi, 11, "#71717A");
        DrawText(dc, value, rect.Left + 18, rect.Top + 40, UiBold, valueFontSize, "#F4F4F5");
        DrawText(dc, sub, rect.Left + 18, rect.Bottom - 42, UiRegular, 11.5, "#A1A1AA");
        DrawText(dc, delta, rect.Left + 18, rect.Bottom - 24, MonoSemi, 11.5, deltaColorHex);
    }

    private static void DrawVerdictBar(DrawingContext dc, Rect rect, string title, string detail, string tone)
    {
        var accentHex = tone == "OK" ? "#4ADE80" : tone == "WARN" ? "#FBBF24" : "#71717A";
        dc.DrawRoundedRectangle(Freeze("#12141A"), FreezePen("#262933", 1), rect, 10, 10);
        dc.DrawRoundedRectangle(Freeze(accentHex), null, new Rect(rect.Left + 14, rect.Top + 12, 4, rect.Height - 24), 2, 2);
        DrawText(dc, title, rect.Left + 30, rect.Top + 14, UiSemi, 13, accentHex == "#71717A" ? "#F4F4F5" : accentHex);
        DrawText(dc, Shorten(detail, 110), rect.Left + 250, rect.Top + 15, UiRegular, 12, "#A1A1AA");
    }

    private static void DrawPolyline(DrawingContext dc, List<double> series, Rect plot, double maxMs, Pen pen)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            double stepX = plot.Width / Math.Max(1, series.Count - 1);
            for (int i = 0; i < series.Count; i++)
            {
                double x = plot.Left + i * stepX;
                double norm = Math.Clamp(series[i] / maxMs, 0, 1);
                double y = plot.Bottom - norm * plot.Height;
                var pt = new Point(x, y);
                if (i == 0) ctx.BeginFigure(pt, false, false);
                else ctx.LineTo(pt, true, false);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private static void DrawFooter(DrawingContext dc)
    {
        DrawText(dc, $"Mase Utility v{UpdateService.CurrentVersion}", 48, Height - 42, MonoSemi, 11.5, "#71717A");
        DrawTextRight(dc, "github.com/dzpsy/MaseUtility  ·  Anti-Cheat Safe (ETW)", Width - 48, Height - 42, UiRegular, 11.5, "#71717A");
    }

    private static string FormatDelta(double delta, string unit, bool lowerIsBetter)
    {
        double abs = Math.Abs(delta);
        if (abs < 0.01) return "±0";
        bool improved = lowerIsBetter ? delta < 0 : delta > 0;
        string sign = delta > 0 ? "+" : "-";
        string val = unit == "MB" ? $"{abs:0}" : $"{abs:0.00}";
        return $"{sign}{val} {unit} {(improved ? "▲" : "▼")}";
    }

    private static string DeltaColor(double delta, bool lowerIsBetter)
    {
        if (Math.Abs(delta) < 0.01) return "#A1A1AA";
        bool improved = lowerIsBetter ? delta < 0 : delta > 0;
        return improved ? "#4ADE80" : "#FBBF24";
    }

    private static string Shorten(string value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return "—";
        var v = value.Trim();
        return v.Length <= maxLen ? v : v[..(maxLen - 1)] + "…";
    }

    private static void DrawText(DrawingContext dc, string text, double x, double y, Typeface tf, double size, string colorHex)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, size, Freeze(colorHex), 1.0);
        dc.DrawText(ft, new Point(x, y));
    }

    private static void DrawTextRight(DrawingContext dc, string text, double rightX, double y, Typeface tf, double size, string colorHex)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, size, Freeze(colorHex), 1.0);
        dc.DrawText(ft, new Point(rightX - ft.Width, y));
    }

    private static void DrawTextCentered(DrawingContext dc, string text, Rect rect, Typeface tf, double size, string colorHex)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, size, Freeze(colorHex), 1.0);
        dc.DrawText(ft, new Point(rect.Left + (rect.Width - ft.Width) / 2.0, rect.Top + (rect.Height - ft.Height) / 2.0));
    }

    private static void DrawWrappedText(DrawingContext dc, string text, double x, double y, double maxWidth, Typeface tf, double size, string colorHex)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, size, Freeze(colorHex), 1.0)
        {
            MaxTextWidth = maxWidth
        };
        dc.DrawText(ft, new Point(x, y));
    }
}

