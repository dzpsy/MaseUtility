using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class PresentMonService
{
    public const string PresentMonVersion = "2.6.1";
    public const string PresentMonAssetName = "PresentMon-2.6.1-x64.exe";
    public const string PresentMonDownloadUrl = "https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe";
    public const string PresentMonReleasesUrl = "https://github.com/GameTechDev/PresentMon/releases";
    public const string SessionName = "MaseUtilityBench";

    private static readonly HttpClient SharedHttp = CreateSharedHttpClient();

    private static HttpClient CreateSharedHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(2)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MaseUtility/{UpdateService.CurrentVersion}");
        return client;
    }

    private static readonly HashSet<string> IgnoredDesktopProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        // Windows shell & system
        "dwm", "explorer", "MaseUtility", "TextInputHost", "SearchHost",
        "ShellExperienceHost", "StartMenuExperienceHost", "ApplicationFrameHost",
        "SystemSettings", "svchost", "csrss", "winlogon", "ctfmon", "LockApp",
        "PhoneExperienceHost", "WidgetBoard", "Widgets", "ShellHost",
        "ScreenClippingHost", "SnippingTool", "Taskmgr",
        // Browsers
        "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc",
        // Chat, overlays, capture & media
        "Discord", "DiscordPTB", "DiscordCanary", "Spotify", "obs64", "obs32",
        "NVIDIA Overlay", "NvidiaShare", "nvcontainer", "NVIDIA Broadcast",
        "RTSS", "MSIAfterburner", "GameBar", "XboxPcApp", "CrosshairX",
        "Overwolf", "OverwolfBrowser", "Medal", "MedalEncoder",
        // Launchers
        "steam", "steamwebhelper", "EpicGamesLauncher", "EpicWebHelper",
        "RiotClientUx", "RiotClientServices", "Battle.net", "EADesktop",
        "UbisoftConnect", "upc", "GOGGalaxy",
        // Wallpaper, editors & terminals
        "wallpaper32", "wallpaper64", "Code", "Antigravity", "devenv",
        "WindowsTerminal", "cmd", "powershell", "pwsh"
    };

    public static bool IsIgnoredProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return true;
        var clean = processName.Trim();
        if (IgnoredDesktopProcesses.Contains(clean)) return true;
        var noExt = Path.GetFileNameWithoutExtension(clean);
        return !string.IsNullOrWhiteSpace(noExt) && IgnoredDesktopProcesses.Contains(noExt);
    }

    public static bool IsProcessCurrentlyRunning(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        var target = Path.GetFileNameWithoutExtension(processName.Trim());
        if (string.IsNullOrWhiteSpace(target)) return false;

        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (string.Equals(p.ProcessName, target, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        return false;
    }

    public static List<(string AppName, int FrameCount)> ListAppsInCsv(string csvPath)
    {
        if (!File.Exists(csvPath)) return [];
        using var reader = new StreamReader(csvPath);
        string? headerLine = reader.ReadLine();
        if (string.IsNullOrWhiteSpace(headerLine)) return [];
        var headers = SplitCsvLine(headerLine);
        int idxApp = FindColumn(headers, "Application");
        if (idxApp < 0) return [];

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cols = SplitCsvLine(line);
            if (cols.Length <= idxApp) continue;
            string app = cols[idxApp].Trim();
            if (string.IsNullOrEmpty(app)) continue;
            counts[app] = counts.TryGetValue(app, out int c) ? c + 1 : 1;
        }

        return counts
            .OrderByDescending(kv => kv.Value)
            .Select(kv => (kv.Key, kv.Value))
            .ToList();
    }

    public static string DefaultExePath => Path.Combine(ToolsAndDriversService.ToolsDirectory, PresentMonAssetName);

    public static string? ResolvePresentMonPath(string? customPath)
    {
        if (!string.IsNullOrWhiteSpace(customPath)
            && customPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && File.Exists(customPath))
        {
            return customPath;
        }
        return File.Exists(DefaultExePath) ? DefaultExePath : null;
    }

    public static bool IsPresentMonAvailable(string? customPath) => ResolvePresentMonPath(customPath) != null;

    public static async Task<string> DownloadPresentMonAsync(
        IProgress<int>? progress,
        Action<string> log,
        CancellationToken ct = default)
    {
        if (!UpdateService.IsTrustedDownloadUrl(PresentMonDownloadUrl))
        {
            throw new InvalidOperationException(Localizer.T(
                "Ungültige PresentMon-Download-URL blockiert.",
                "Blocked untrusted PresentMon download URL."));
        }

        Directory.CreateDirectory(ToolsAndDriversService.ToolsDirectory);
        var partPath = DefaultExePath + ".part";

        log(Localizer.T(
            $"Lade offizielles Intel PresentMon {PresentMonVersion} von GitHub…",
            $"Downloading official Intel PresentMon {PresentMonVersion} from GitHub…"));

        try
        {
            using var resp = await SharedHttp.GetAsync(PresentMonDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            var totalBytes = resp.Content.Headers.ContentLength;
            await using (var netStream = await resp.Content.ReadAsStreamAsync(ct))
            await using (var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[65536];
                long readTotal = 0;
                int read;
                while ((read = await netStream.ReadAsync(buffer, ct)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    readTotal += read;
                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        progress?.Report((int)Math.Clamp((readTotal * 100L) / totalBytes.Value, 0, 100));
                    }
                }
            }

            var fi = new FileInfo(partPath);
            if (!fi.Exists || fi.Length < 200_000 || fi.Length > 50_000_000)
            {
                TryDelete(partPath);
                throw new InvalidDataException(Localizer.T(
                    $"Heruntergeladene Datei hat unerwartete Größe ({fi.Length} Bytes).",
                    $"Downloaded file has an unexpected size ({fi.Length} bytes)."));
            }

            // Verify PE "MZ" magic header
            var magic = new byte[2];
            await using (var fs = File.OpenRead(partPath))
            {
                _ = await fs.ReadAsync(magic.AsMemory(0, 2), ct);
            }
            if (magic[0] != (byte)'M' || magic[1] != (byte)'Z')
            {
                TryDelete(partPath);
                throw new InvalidDataException(Localizer.T(
                    "Datei ist keine gültige Windows-EXE (MZ-Header fehlt).",
                    "File is not a valid Windows executable (missing MZ header)."));
            }

            var hashHex = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(partPath, ct))).ToLowerInvariant();
            if (File.Exists(DefaultExePath)) File.Delete(DefaultExePath);
            File.Move(partPath, DefaultExePath);

            progress?.Report(100);
            log(Localizer.T(
                $"Intel PresentMon {PresentMonVersion} gespeichert ({fi.Length / 1024} KB, SHA-256: {hashHex[..16]}…).",
                $"Saved Intel PresentMon {PresentMonVersion} ({fi.Length / 1024} KB, SHA-256: {hashHex[..16]}…)."));
            return DefaultExePath;
        }
        catch
        {
            TryDelete(partPath);
            throw;
        }
    }

    public static List<string> GetCandidateGameProcesses()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (IsIgnoredProcess(p.ProcessName)) continue;
                    bool hasWindow = p.MainWindowHandle != IntPtr.Zero;
                    bool largeMem = p.WorkingSet64 > 250L * 1024L * 1024L;
                    if (!hasWindow && !largeMem) continue;
                    names.Add(p.ProcessName + ".exe");
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static async Task<IngameBenchmarkResult> RunCaptureAsync(
        string presentMonExe,
        string? processName,
        bool playBeep,
        int monitorRefreshHz,
        string label,
        IProgress<(bool IsRecording, string Status)>? progress,
        Action<string> log,
        CancellationToken stopAndAnalyzeCt = default,
        CancellationToken abortCt = default)
    {
        if (!File.Exists(presentMonExe))
        {
            throw new FileNotFoundException(Localizer.T(
                "Intel PresentMon EXE wurde nicht gefunden.",
                "Intel PresentMon executable was not found."), presentMonExe);
        }

        string? cleanProc = string.IsNullOrWhiteSpace(processName) ? null : Path.GetFileName(processName.Trim());
        if (cleanProc != null && !cleanProc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            cleanProc += ".exe";

        if (playBeep)
        {
            try { Console.Beep(880, 110); } catch { }
        }

        var csvPath = Path.Combine(
            BenchmarkService.BenchmarksDirectory,
            $"capture_{DateTime.Now:yyyyMMdd_HHmmss}.csv");

        var psi = new ProcessStartInfo
        {
            FileName = presentMonExe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(presentMonExe) ?? ToolsAndDriversService.ToolsDirectory
        };
        psi.ArgumentList.Add("--session_name");
        psi.ArgumentList.Add(SessionName);
        psi.ArgumentList.Add("--stop_existing_session");
        psi.ArgumentList.Add("--output_file");
        psi.ArgumentList.Add(csvPath);
        psi.ArgumentList.Add("--no_console_stats");

        if (!string.IsNullOrWhiteSpace(cleanProc))
        {
            psi.ArgumentList.Add("--process_name");
            psi.ArgumentList.Add(cleanProc);
        }
        else
        {
            psi.ArgumentList.Add("--exclude");
            psi.ArgumentList.Add("dwm.exe");
            psi.ArgumentList.Add("--exclude");
            psi.ArgumentList.Add("explorer.exe");
            psi.ArgumentList.Add("--exclude");
            psi.ArgumentList.Add("MaseUtility.exe");
        }

        log(Localizer.T(
            $"Starte PresentMon-Aufnahme (EIN/AUS, Ziel: {cleanProc ?? "Auto"}, Session: {SessionName})…",
            $"Starting PresentMon capture (ON/OFF, target: {cleanProc ?? "Auto"}, session: {SessionName})…"));

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException(Localizer.T(
                "PresentMon konnte nicht gestartet werden.",
                "Could not start PresentMon."));

        var outTask = proc.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errTask = proc.StandardError.ReadToEndAsync(CancellationToken.None);

        var sw = Stopwatch.StartNew();
        bool stopTriggered = false;

        progress?.Report((true, Localizer.T(
            $"Aufnahme EIN (00:00, Ziel: {cleanProc ?? "Auto"}) · warte auf Spiel-Frames…",
            $"Recording ON (00:00, target: {cleanProc ?? "Auto"}) · waiting for game frames…")));

        while (!proc.HasExited)
        {
            if (abortCt.IsCancellationRequested)
            {
                TerminatePresentMonSession(presentMonExe);
                try { if (!proc.WaitForExit(1500)) proc.Kill(entireProcessTree: true); } catch { }
                abortCt.ThrowIfCancellationRequested();
            }

            if (stopAndAnalyzeCt.IsCancellationRequested && !stopTriggered)
            {
                stopTriggered = true;
                progress?.Report((false, Localizer.T(
                    "Stoppe Aufnahme sauber & werte aus…",
                    "Stopping capture cleanly & analyzing…")));
                TerminatePresentMonSession(presentMonExe);
                if (!proc.WaitForExit(5000))
                {
                    try { proc.Kill(entireProcessTree: true); } catch { }
                }
                break;
            }

            long csvBytes = 0;
            try { if (File.Exists(csvPath)) csvBytes = new FileInfo(csvPath).Length; } catch { }

            string elapsedText = sw.Elapsed.ToString(@"mm\:ss");
            string sizeInfo;
            if (csvBytes > 0)
            {
                sizeInfo = Localizer.T($"{csvBytes / 1024} KB erfasst", $"{csvBytes / 1024} KB captured");
            }
            else if (cleanProc != null && !IsProcessCurrentlyRunning(cleanProc))
            {
                sizeInfo = Localizer.T($"warte auf {cleanProc}…", $"waiting for {cleanProc}…");
            }
            else
            {
                sizeInfo = Localizer.T("warte auf Spiel-Frames…", "waiting for game frames…");
            }

            progress?.Report((true, Localizer.T(
                $"Aufnahme EIN ({elapsedText}, Ziel: {cleanProc ?? "Auto"}) · {sizeInfo}",
                $"Recording ON ({elapsedText}, target: {cleanProc ?? "Auto"}) · {sizeInfo}")));

            await Task.Delay(400, CancellationToken.None);
        }

        if (playBeep)
        {
            try { Console.Beep(1320, 160); } catch { }
        }

        string stdout = string.Empty;
        string stderr = string.Empty;
        try { stdout = (await outTask).Trim(); } catch { }
        try { stderr = (await errTask).Trim(); } catch { }

        if (!File.Exists(csvPath) || new FileInfo(csvPath).Length < 50)
        {
            var diagParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(stdout)) diagParts.Add($"stdout: {stdout}");
            if (!string.IsNullOrWhiteSpace(stderr)) diagParts.Add($"stderr: {stderr}");
            var diagText = diagParts.Count > 0 ? $"\nPresentMon: {string.Join(" | ", diagParts)}" : string.Empty;

            throw new InvalidOperationException(Localizer.T(
                $"Keine Frames aufgezeichnet. Prüfe, ob das Spiel aktiv gerendert hat. Hinweis: Bei Unreal-Engine-Spielen heißt der echte Prozess oft '*Win64-Shipping.exe' (nicht der Launcher) — alternativ 'Auto' wählen.{diagText}",
                $"No frames captured. Make sure the game was actively rendering. Note: Unreal Engine games often run as '*Win64-Shipping.exe' instead of the launcher name -- or use 'Auto' mode.{diagText}"));
        }

        var result = ParsePresentMonCsv(csvPath, label, cleanProc, monitorRefreshHz);
        log(Localizer.T(
            $"PresentMon fertig: {result.ProcessName} — Avg {result.AvgFps:0.0} FPS, 1% Low {result.OnePercentLowFps:0.0}, 0.1% Low {result.PointOnePercentLowFps:0.0}, Limit: {result.Bottleneck}.",
            $"PresentMon done: {result.ProcessName} -- Avg {result.AvgFps:0.0} FPS, 1% Low {result.OnePercentLowFps:0.0}, 0.1% Low {result.PointOnePercentLowFps:0.0}, Limit: {result.Bottleneck}."));
        progress?.Report((false, Localizer.T("Aufnahme ausgewertet.", "Capture analyzed.")));
        return result;
    }

    private static void TerminatePresentMonSession(string presentMonExe)
    {
        try
        {
            var stopPsi = new ProcessStartInfo
            {
                FileName = presentMonExe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(presentMonExe) ?? ToolsAndDriversService.ToolsDirectory
            };
            stopPsi.ArgumentList.Add("--session_name");
            stopPsi.ArgumentList.Add(SessionName);
            stopPsi.ArgumentList.Add("--terminate_existing_session");

            using var stopProc = Process.Start(stopPsi);
            stopProc?.WaitForExit(4000);
        }
        catch { }
    }

    public static IngameBenchmarkResult ParsePresentMonCsv(
        string csvPath,
        string label,
        string? preferredProcess,
        int monitorRefreshHz)
    {
        if (!File.Exists(csvPath))
            throw new FileNotFoundException("PresentMon CSV not found.", csvPath);

        using var reader = new StreamReader(csvPath);
        string? headerLine = reader.ReadLine();
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            throw new InvalidDataException(Localizer.T(
                "CSV-Datei ist leer.",
                "CSV file is empty."));
        }

        var headers = SplitCsvLine(headerLine);
        int idxApp = FindColumn(headers, "Application");
        int idxFt = FindColumn(headers, "FrameTime", "MsBetweenPresents", "MsBetweenDisplayChange");
        int idxGpu = FindColumn(headers, "GPUBusy", "MsGPUBusy", "msGPUBusy");
        int idxCpu = FindColumn(headers, "CPUBusy", "MsCPUBusy", "msCPUBusy");

        if (idxApp < 0 || idxFt < 0)
        {
            throw new InvalidDataException(Localizer.T(
                "Unbekanntes CSV-Format (Spalten 'Application' und 'FrameTime'/'MsBetweenPresents' fehlen).",
                "Unrecognized CSV format (missing 'Application' and 'FrameTime'/'MsBetweenPresents' columns)."));
        }

        var byApp = new Dictionary<string, (List<double> Ft, List<double> Gpu, List<double> Cpu)>(StringComparer.OrdinalIgnoreCase);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cols = SplitCsvLine(line);
            if (cols.Length <= Math.Max(idxApp, idxFt)) continue;

            string app = cols[idxApp].Trim();
            if (string.IsNullOrEmpty(app)) continue;
            if (!double.TryParse(cols[idxFt], NumberStyles.Float, CultureInfo.InvariantCulture, out double ft)) continue;
            if (double.IsNaN(ft) || double.IsInfinity(ft) || ft <= 0.1 || ft > 5000.0) continue;

            if (!byApp.TryGetValue(app, out var bucket))
            {
                bucket = ([], [], []);
                byApp[app] = bucket;
            }
            bucket.Ft.Add(ft);

            if (idxGpu >= 0 && cols.Length > idxGpu &&
                double.TryParse(cols[idxGpu], NumberStyles.Float, CultureInfo.InvariantCulture, out double gb) &&
                !double.IsNaN(gb) && !double.IsInfinity(gb) && gb >= 0 && gb <= 5000.0)
            {
                bucket.Gpu.Add(gb);
            }

            if (idxCpu >= 0 && cols.Length > idxCpu &&
                double.TryParse(cols[idxCpu], NumberStyles.Float, CultureInfo.InvariantCulture, out double cb) &&
                !double.IsNaN(cb) && !double.IsInfinity(cb) && cb >= 0 && cb <= 5000.0)
            {
                bucket.Cpu.Add(cb);
            }
        }

        string? selectedApp = null;
        if (!string.IsNullOrWhiteSpace(preferredProcess))
        {
            var prefNorm = Path.GetFileNameWithoutExtension(preferredProcess.Trim());
            selectedApp = byApp.Keys.FirstOrDefault(k =>
                k.Equals(preferredProcess.Trim(), StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileNameWithoutExtension(k).Equals(prefNorm, StringComparison.OrdinalIgnoreCase));
        }

        if (selectedApp == null)
        {
            selectedApp = byApp
                .Where(kv => !IsIgnoredProcess(kv.Key))
                .OrderByDescending(kv => kv.Value.Ft.Count)
                .Select(kv => kv.Key)
                .FirstOrDefault();
        }

        var capturedSummary = byApp
            .OrderByDescending(kv => kv.Value.Ft.Count)
            .Take(5)
            .Select(kv => $"{kv.Key} ({kv.Value.Ft.Count})")
            .ToList();

        if (selectedApp == null || byApp[selectedApp].Ft.Count < 20)
        {
            var seenNote = capturedSummary.Count > 0
                ? Localizer.T(
                    $"\nErkannte Prozesse in der CSV: {string.Join(", ", capturedSummary)}.",
                    $"\nProcesses found in CSV: {string.Join(", ", capturedSummary)}.")
                : string.Empty;
            throw new InvalidDataException(Localizer.T(
                $"Zu wenige gültige Spiel-Frames in der Messung gefunden (< 20). Wähle das laufende Spiel direkt aus und versuche es erneut.{seenNote}",
                $"Too few valid game frames captured (< 20). Select the running game process directly and try again.{seenNote}"));
        }

        var raw = byApp[selectedApp];
        var ftRaw = raw.Ft;
        var ftSorted = ftRaw.OrderBy(v => v).ToList();

        double totalMs = ftRaw.Sum();
        double avgFt = totalMs / ftRaw.Count;
        double medFt = BenchmarkService.ComputePercentile(ftSorted, 50);
        double p99Ft = Math.Max(0.1, BenchmarkService.ComputePercentile(ftSorted, 99));
        double p999Ft = Math.Max(0.1, BenchmarkService.ComputePercentile(ftSorted, 99.9));
        double maxFt = ftSorted[^1];

        double avgFps = 1000.0 / avgFt;
        double medFps = 1000.0 / Math.Max(0.1, medFt);
        double p1Low = 1000.0 / p99Ft;
        double p01Low = 1000.0 / p999Ft;

        double stutterThreshold = Math.Max(medFt * 2.0, medFt + 8.0);
        int stutterCount = ftRaw.Count(v => v > stutterThreshold);
        double stutterPct = (stutterCount * 100.0) / ftRaw.Count;

        double? avgGpuBusy = raw.Gpu.Count >= 10 ? raw.Gpu.Average() : null;
        double? avgCpuBusy = raw.Cpu.Count >= 10 ? raw.Cpu.Average() : null;
        double? gpuRatio = avgGpuBusy.HasValue ? Math.Clamp((avgGpuBusy.Value / avgFt) * 100.0, 0, 100) : null;

        var bottleneck = ClassifyBottleneck(avgFps, gpuRatio, monitorRefreshHz);
        var chartPoints = DownsampleSeriesPreserveSpikes(ftRaw, maxPoints: 180);

        return new IngameBenchmarkResult
        {
            TimestampUtc = DateTime.UtcNow,
            Label = label,
            ProcessName = selectedApp,
            DurationSeconds = Math.Round(totalMs / 1000.0, 1),
            FrameCount = ftRaw.Count,
            SourceFile = Path.GetFileName(csvPath),
            SourceCsvPath = csvPath,
            CapturedAppsSummary = capturedSummary,
            AvgFps = Math.Round(avgFps, 1),
            MedianFps = Math.Round(medFps, 1),
            OnePercentLowFps = Math.Round(p1Low, 1),
            PointOnePercentLowFps = Math.Round(p01Low, 1),
            AvgFrameTimeMs = Math.Round(avgFt, 2),
            MedianFrameTimeMs = Math.Round(medFt, 2),
            P99FrameTimeMs = Math.Round(p99Ft, 2),
            P999FrameTimeMs = Math.Round(p999Ft, 2),
            MaxFrameTimeMs = Math.Round(maxFt, 2),
            StutterPercent = Math.Round(stutterPct, 2),
            AvgGpuBusyMs = avgGpuBusy.HasValue ? Math.Round(avgGpuBusy.Value, 2) : null,
            AvgCpuBusyMs = avgCpuBusy.HasValue ? Math.Round(avgCpuBusy.Value, 2) : null,
            GpuBusyRatioPct = gpuRatio.HasValue ? Math.Round(gpuRatio.Value, 1) : null,
            Bottleneck = bottleneck,
            ChartFrameTimesMs = chartPoints
        };
    }

    private static BottleneckKind ClassifyBottleneck(double avgFps, double? gpuBusyRatioPct, int monitorRefreshHz)
    {
        if (monitorRefreshHz > 0)
        {
            bool nearHz = Math.Abs(avgFps - monitorRefreshHz) <= monitorRefreshHz * 0.04;
            bool nearCap = Math.Abs(avgFps - (monitorRefreshHz - 3)) <= 3.0;
            if ((nearHz || nearCap) && (gpuBusyRatioPct ?? 0) < 88.0)
                return BottleneckKind.CappedOrVSync;
        }

        if (!gpuBusyRatioPct.HasValue) return BottleneckKind.Unknown;
        if (gpuBusyRatioPct.Value >= 88.0) return BottleneckKind.GpuBound;
        if (gpuBusyRatioPct.Value < 75.0) return BottleneckKind.CpuBound;
        return BottleneckKind.Balanced;
    }

    private static List<double> DownsampleSeriesPreserveSpikes(List<double> values, int maxPoints)
    {
        if (values.Count <= maxPoints)
            return values.Select(v => Math.Round(v, 2)).ToList();

        var result = new List<double>(maxPoints);
        double bucketSize = (double)values.Count / maxPoints;
        for (int i = 0; i < maxPoints; i++)
        {
            int start = (int)Math.Floor(i * bucketSize);
            int end = Math.Min(values.Count, (int)Math.Ceiling((i + 1) * bucketSize));
            if (end <= start) end = Math.Min(values.Count, start + 1);

            double sum = 0;
            double max = 0;
            for (int j = start; j < end; j++)
            {
                double v = values[j];
                sum += v;
                if (v > max) max = v;
            }
            double avg = sum / (end - start);
            // Preserve visible stutter spikes while keeping general line honest
            double point = max > avg * 1.65 ? max : avg;
            result.Add(Math.Round(point, 2));
        }
        return result;
    }

    private static int FindColumn(string[] headers, params string[] candidates)
    {
        foreach (var cand in candidates)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                if (headers[i].Trim().Equals(cand, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }
        return -1;
    }

    private static string[] SplitCsvLine(string line)
    {
        var list = new List<string>();
        bool inQuotes = false;
        int start = 0;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"') inQuotes = !inQuotes;
            else if (c == ',' && !inQuotes)
            {
                list.Add(line[start..i].Trim().Trim('"'));
                start = i + 1;
            }
        }
        list.Add(line[start..].Trim().Trim('"'));
        return list.ToArray();
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}

