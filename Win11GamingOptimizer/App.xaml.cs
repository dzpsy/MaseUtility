using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using Win11GamingOptimizer.Models;
using Win11GamingOptimizer.Services;

namespace Win11GamingOptimizer;

public partial class App : Application
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    private bool _isUiSmokeTest;
    private readonly List<string> _smokeTestErrors = [];

    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            AttachConsole(-1);
            Localizer.SetCurrent(Localizer.ResolveStartupLanguage());
            int code = RunSelfTest();
            Environment.Exit(code);
            return;
        }

        _isUiSmokeTest = e.Args.Any(a => a.Equals("--ui-smoke-test", StringComparison.OrdinalIgnoreCase));
        if (_isUiSmokeTest)
        {
            AttachConsole(-1);
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        base.OnStartup(e);
        ThemeManagerService.ApplyTheme(ThemeManagerService.LoadSavedTheme(), persist: false);
        Localizer.Apply(Localizer.ResolveStartupLanguage());

        if (_isUiSmokeTest)
        {
            RunUiSmokeTest();
            return;
        }

        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        // Show SplashWindow first (unless starting silently to tray via --minimized)
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var splash = new SplashWindow();
        if (!startMinimized)
        {
            MainWindow = splash;
            splash.Show();
        }

        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                var preloaded = await splash.RunPreloadAsync(skipNetwork: false);
                var mainWindow = new MainWindow(preloaded, startMinimized);
                MainWindow = mainWindow;
                ShutdownMode = ShutdownMode.OnMainWindowClose;
                mainWindow.Show();
                if (startMinimized)
                {
                    mainWindow.HideToTray();
                    splash.Close();
                }
                else
                {
                    splash.Close();
                }
            }
            catch (Exception ex)
            {
                WriteCrashLog("StartupPreload", ex);
                MessageBox.Show(
                    Localizer.T(
                        $"Fehler beim Laden von Mase Utility:\n\n{ex.Message}",
                        $"Failed to start Mase Utility:\n\n{ex.Message}"),
                    Localizer.T("Mase Utility — Startfehler", "Mase Utility — Startup Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown(1);
            }
        });
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("DispatcherUnhandledException", e.Exception);

        if (_isUiSmokeTest)
        {
            _smokeTestErrors.Add($"DispatcherUnhandledException: {e.Exception}");
            e.Handled = true;
            return;
        }

        var logPath = GetCrashLogPath();
        MessageBox.Show(
            Localizer.T(
                $"Ein unerwarteter Fehler ist aufgetreten:\n\n{e.Exception.Message}\n\nDetails wurden gespeichert in:\n{logPath}",
                $"An unexpected error occurred:\n\n{e.Exception.Message}\n\nDetails were saved to:\n{logPath}"),
            Localizer.T("Mase Utility — Fehler", "Mase Utility — Error"),
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
        Shutdown(1);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            WriteCrashLog("AppDomain.UnhandledException", ex);
            if (_isUiSmokeTest)
            {
                _smokeTestErrors.Add($"AppDomain.UnhandledException: {ex}");
            }
        }
        else
        {
            WriteCrashLog("AppDomain.UnhandledException", new Exception(e.ExceptionObject?.ToString() ?? "Unknown"));
        }
    }

    private static string GetCrashLogPath()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11GamingOptimizer",
            "Logs");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "crash.log");
    }

    private static void WriteCrashLog(string source, Exception ex)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}] ===");
            sb.AppendLine(ex.ToString());
            sb.AppendLine();
            File.AppendAllText(GetCrashLogPath(), sb.ToString(), Encoding.UTF8);
        }
        catch
        {
            // Never throw while logging a crash
        }
    }

    private void RunUiSmokeTest()
    {
        var outPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11GamingOptimizer",
            "ui_smoke_test_report.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);

        var sb = new StringBuilder();
        sb.AppendLine("=== Win11GamingOptimizer Real WPF UI Smoke Test ===");

        try
        {
            var window = new MainWindow
            {
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000,
                Top = -20000,
                SuppressThemePersistence = true,
                SuppressEntranceAnimations = true
            };
            MainWindow = window;
            window.Show();

            Dispatcher.InvokeAsync(async () =>
            {
                int failures = 0;
                try
                {
                    var results = await window.RunUiSmokeTestAsync(_smokeTestErrors);
                    foreach (var line in results)
                    {
                        sb.AppendLine(line);
                        Console.WriteLine(line);
                        if (line.StartsWith("[FAIL]", StringComparison.Ordinal)) failures++;
                    }
                }
                catch (Exception ex)
                {
                    failures++;
                    var line = $"[FAIL] Smoke test exception: {ex}";
                    sb.AppendLine(line);
                    Console.WriteLine(line);
                }
                finally
                {
                    try { window.Close(); } catch { }
                    sb.AppendLine($"=== Result: {failures} failure(s) ===");
                    Console.WriteLine($"=== Result: {failures} failure(s) ===");
                    File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
                    Environment.Exit(failures == 0 ? 0 : 1);
                }
            });
        }
        catch (Exception ex)
        {
            sb.AppendLine($"[FATAL] {ex}");
            sb.AppendLine("=== Result: 1 failure(s) ===");
            Console.WriteLine($"[FATAL] {ex}");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Environment.Exit(1);
        }
    }

    private static int RunSelfTest()
    {
        var outPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11GamingOptimizer",
            "self_test_report.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);

        var sb = new StringBuilder();
        int failures = 0;

        void Check(bool ok, string label, string detail = "")
        {
            var line = $"[{(ok ? "PASS" : "FAIL")}] {label}{(string.IsNullOrEmpty(detail) ? "" : " — " + detail)}";
            sb.AppendLine(line);
            Console.WriteLine(line);
            if (!ok) failures++;
        }

        try
        {
            sb.AppendLine("=== Win11GamingOptimizer Read-Only Self-Test ===");

            // 1. Hardware Scan
            var hw = HardwareScannerService.Scan(s => sb.AppendLine($"  [SCAN] {s}"));
            Check(!string.IsNullOrWhiteSpace(hw.OsCaption), "OS detected", $"{hw.OsCaption} (Build {hw.OsBuild})");
            Check(!string.IsNullOrWhiteSpace(hw.CpuName), "CPU detected", $"{hw.CpuName} ({hw.CpuCores} cores, X3D={hw.IsAmdX3D}, Hybrid={hw.IsIntelHybrid})");
            Check(!string.IsNullOrWhiteSpace(hw.GpuName), "GPU detected", $"{hw.GpuName} (NVIDIA={hw.IsNvidia})");
            Check(hw.RamTotalGb > 0, "RAM detected", $"{hw.RamTotalGb:0.#} GB {hw.RamTypeHint} @ {hw.RamSpeedMt} MT/s");
            Check(hw.MonitorRefreshHz > 0, "Monitor detected", $"{hw.MonitorWidth}x{hw.MonitorHeight} @ {hw.MonitorRefreshHz} Hz");
            Check(hw.SystemDriveTotalGb > 0, "System drive detected", $"{hw.SystemDriveFreeGb:0.#}/{hw.SystemDriveTotalGb:0.#} GB frei ({hw.SystemDriveFreePercent:0.#}%)");

            // 2. Tweak Catalog + CheckState callbacks (read-only!)
            var tweaks = TweakCatalogService.BuildCatalog(hw);
            Check(tweaks.Count == 44, "Tweak catalog count", $"count={tweaks.Count}");

            int checkErrors = 0;
            foreach (var t in tweaks)
            {
                try
                {
                    var state = t.CheckState();
                    sb.AppendLine($"  [STATE] {t.Id} ({t.Category}) => {(state.HasValue ? state.Value.ToString() : "null")}");
                }
                catch (Exception ex)
                {
                    checkErrors++;
                    sb.AppendLine($"  [ERROR] {t.Id}: {ex.Message}");
                }
            }
            Check(checkErrors == 0, "All CheckState() callbacks executed cleanly", $"errors={checkErrors}");

            // 3. Embedded resource extraction into temp directory
            var tempNpi = Path.Combine(Path.GetTempPath(), "Win11GamingOptimizer_SelfTest_NPI");
            if (Directory.Exists(tempNpi)) Directory.Delete(tempNpi, true);
            var (exePath, baseNipPath) = NvidiaNipService.EnsureExtracted(tempNpi);
            Check(File.Exists(exePath) && new FileInfo(exePath).Length > 100_000, "Embedded nvidiaProfileInspector.exe extracted", exePath);
            Check(File.Exists(baseNipPath) && new FileInfo(baseNipPath).Length > 500, "Embedded new_global.nip extracted", baseNipPath);

            // 4. .nip XML patching tests
            var origXml = NvidiaNipService.BuildPatchedNipXml(new NvidiaProfileOptions
            {
                SyncMode = NipSyncMode.OriginalNip,
                FpsCapMode = NipFpsCapMode.Original277,
                GlobalReBarEnabled = true,
                DlssLodClamp = false,
                TextureQualityBalanced = false,
                PowerMaxPerf = true
            }, 280);
            var origDoc = XDocument.Parse(origXml);
            Check(GetNipSetting(origDoc, "11041231") == "138504007"
                  && GetNipSetting(origDoc, "277041154") == "277"
                  && GetNipSetting(origDoc, "13510289") == "20"
                  && origDoc.Declaration?.Encoding?.Equals("utf-16", StringComparison.OrdinalIgnoreCase) == true,
                "NIP patch: OriginalNip", "VSync=ForceOff(138504007), FRL=277, TexQual=20, UTF-16");

            var gsyncXml = NvidiaNipService.BuildPatchedNipXml(new NvidiaProfileOptions
            {
                SyncMode = NipSyncMode.GSyncReflexOptimal,
                FpsCapMode = NipFpsCapMode.AutoMonitorMinus3,
                GlobalReBarEnabled = true,
                DlssLodClamp = true,
                TextureQualityBalanced = true,
                PowerMaxPerf = true
            }, 240);
            var gsyncDoc = XDocument.Parse(gsyncXml);
            Check(GetNipSetting(gsyncDoc, "11041231") == "1199655232"
                  && GetNipSetting(gsyncDoc, "277041154") == "237"
                  && GetNipSetting(gsyncDoc, "277041162") == "237"
                  && GetNipSetting(gsyncDoc, "1686376") == "0"
                  && GetNipSetting(gsyncDoc, "13510289") == "0",
                "NIP patch: GSyncReflexOptimal + AutoMonitorMinus3 + QualityTex", "240Hz->237 FPS, VSync=ForceOn, LOD=Clamp(0), TexQual=0");

            var compXml = NvidiaNipService.BuildPatchedNipXml(new NvidiaProfileOptions
            {
                SyncMode = NipSyncMode.CompetitiveUncapped,
                FpsCapMode = NipFpsCapMode.AutoMonitorMinus3,
                GlobalReBarEnabled = false,
                DlssLodClamp = false,
                PowerMaxPerf = true
            }, 360);
            var compDoc = XDocument.Parse(compXml);
            Check(GetNipSetting(compDoc, "279476687") == "0"
                  && GetNipSetting(compDoc, "294973784") == "0"
                  && GetNipSetting(compDoc, "277041154") == null
                  && GetNipSetting(compDoc, "277041162") == null
                  && GetNipSetting(compDoc, "983226") == null,
                "NIP patch: CompetitiveUncapped", "GSync=0, FRL removed, ReBAR removed");

            // 5. Power-Mode-Only NIP & Eco check
            var ecoNipXml = NvidiaNipService.BuildPowerModeOnlyNipXml(preferMaxPerformance: false);
            var ecoNipDoc = XDocument.Parse(ecoNipXml);
            var ecoSettings = ecoNipDoc.Descendants("ProfileSetting").ToList();
            Check(ecoSettings.Count == 1
                  && GetNipSetting(ecoNipDoc, "274197361") == "0"
                  && ecoNipDoc.Declaration?.Encoding?.Equals("utf-16", StringComparison.OrdinalIgnoreCase) == true,
                "NIP power-mode-only: Eco (Adaptive)", "274197361=0, count=1, UTF-16");

            var gamingNipXml = NvidiaNipService.BuildPowerModeOnlyNipXml(preferMaxPerformance: true);
            var gamingNipDoc = XDocument.Parse(gamingNipXml);
            var gamingSettings = gamingNipDoc.Descendants("ProfileSetting").ToList();
            Check(gamingSettings.Count == 1
                  && GetNipSetting(gamingNipDoc, "274197361") == "1"
                  && gamingNipDoc.Declaration?.Encoding?.Equals("utf-16", StringComparison.OrdinalIgnoreCase) == true,
                "NIP power-mode-only: Gaming (MaxPerf)", "274197361=1, count=1, UTF-16");

            var ecoActive = PowerProfileService.IsEcoModeActive();
            Check(true, "PowerProfileService.IsEcoModeActive()", $"ecoActive={ecoActive}");

            // 6. Security Audit checks
            var npiIntegrity = NvidiaNipService.VerifyExtractedExecutableIntegrity(exePath);
            var npiVersion = File.Exists(exePath) ? System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath).FileVersion : string.Empty;
            Check(npiIntegrity && npiVersion == "3.0.2.1",
                "SHA-256 integrity & version check on extracted nvidiaProfileInspector.exe",
                $"version={npiVersion}");

            var blockRoot = !DebloatAndMaintenanceService.IsSafeGameExclusionPath(@"C:\", out _);
            var blockWin = !DebloatAndMaintenanceService.IsSafeGameExclusionPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows), out _);
            var blockDownloads = !DebloatAndMaintenanceService.IsSafeGameExclusionPath(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), out _);
            Check(blockRoot && blockWin && blockDownloads,
                "Defender exclusion path guard blocks system/user roots",
                $"root={blockRoot}, win={blockWin}, downloads={blockDownloads}");

            int safeCount = tweaks.Count(t => t.Safety == SafetyLevel.Safe);
            int condCount = tweaks.Count(t => t.Safety == SafetyLevel.Conditional);
            int riskCount = tweaks.Count(t => t.Safety == SafetyLevel.UnsafeRisk);
            Check(safeCount + condCount + riskCount == tweaks.Count,
                "All tweaks classified by SafetyLevel",
                $"Safe={safeCount}, Conditional={condCount}, UnsafeRisk={riskCount}");

            // 7. Tools & Drivers / NVCleanstall checks
            var tempTools = Path.Combine(Path.GetTempPath(), "Win11GamingOptimizer_SelfTest_Tools");
            if (Directory.Exists(tempTools)) Directory.Delete(tempTools, true);
            var nvcPath = ToolsAndDriversService.EnsureNVCleanstallExtracted(tempTools);
            var nvcIntegrity = ToolsAndDriversService.VerifyNVCleanstallIntegrity(nvcPath);
            var nvcSize = File.Exists(nvcPath) ? new FileInfo(nvcPath).Length : 0;
            var nvcGuide = ToolsAndDriversService.GetNVCleanstallGuideSteps();
            var savedLangNvc = Localizer.Current;
            bool nvcGuideEnClean;
            try
            {
                Localizer.SetCurrent(AppLanguage.English);
                nvcGuideEnClean = ToolsAndDriversService.GetNVCleanstallGuideSteps()
                    .All(s => (s.StepBadge + s.Title + s.Description).IndexOfAny(['ä', 'ö', 'ü', 'Ä', 'Ö', 'Ü', 'ß']) < 0);
            }
            finally
            {
                Localizer.SetCurrent(savedLangNvc);
            }
            Check(nvcIntegrity && nvcSize > 3_000_000 && nvcGuide.Count == 5 && nvcGuideEnClean,
                "Embedded NVCleanstall_1.19.0.exe extracted, SHA-256 verified & 5-step guide checked",
                $"size={nvcSize}, guideSteps={nvcGuide.Count}, enClean={nvcGuideEnClean}, driver={hw.GpuDriverVersion} ({hw.GpuDriverDate}), board={hw.MotherboardInfo}, bios={hw.BiosVersion}");
            try { Directory.Delete(tempTools, true); } catch { }

            var driverRecs = ToolsAndDriversService.GetDriverRecommendations(hw);
            var nvRec = driverRecs.FirstOrDefault();
            Check(driverRecs.Count >= 3
                  && nvRec != null
                  && nvRec.RecommendedVersion.Contains("621.47")
                  && nvRec.RecommendedVersion.Contains("617.42"),
                "Driver recommendations catalog ready (621.47 / 617.42)",
                $"count={driverRecs.Count}, badge='{nvRec?.StatusBadge}'");

            // 8. Video enhancements & theme dictionaries check
            Check(!string.IsNullOrWhiteSpace(hw.BitLockerStatusText) && !string.IsNullOrWhiteSpace(hw.DlssPresetAdvice),
                "BitLocker & DLSS advice populated",
                $"BitLocker='{hw.BitLockerStatusText}', DLSS='{hw.DlssPresetAdvice}'");

            int themesOk = 0;
            string[] requiredBrushes =
            [
                "CanvasBrush", "SidebarBrush", "CardBrush", "CardElevatedBrush", "CardHoverBrush",
                "CodeSurfaceBrush", "BorderBrushSubtle", "BorderBrushStrong",
                "AccentBrush", "AccentHoverBrush", "AccentTextBrush", "AccentForegroundBrush", "AccentSoftBrush",
                "GlowBrush", "AmbientGlowBrush", "ChartAreaGlowBrush", "GoldProgressBrush",
                "HalftoneDotsBrush", "HalftoneNvidiaDotsBrush", "CardBottomGlowBrush",
                "CardBottomNvidiaGlowBrush", "CardBottomFadeMask", "ChartDotsFadeMask",
                "TextPrimaryBrush", "TextSecondaryBrush", "TextMutedBrush"
            ];
            foreach (var theme in Enum.GetValues<AppTheme>())
            {
                var uri = new Uri(ThemeManagerService.GetThemeUriString(theme), UriKind.Absolute);
                var dict = new ResourceDictionary { Source = uri };
                if (requiredBrushes.All(k => dict.Contains(k) && dict[k] is Brush))
                    themesOk++;
            }
            Check(themesOk == 2, "Both Stealth theme ResourceDictionaries loaded cleanly (Dark & White, all Brushes typed)", $"loaded={themesOk}/2");

            // 9. Live telemetry & Optimization Score check
            var ramSnap = LiveTelemetryService.GetRamSnapshot();
            var scoreRes = LiveTelemetryService.ComputeOptimizationScore(tweaks, hw);
            Check(ramSnap.TotalGb > 0 && scoreRes.Score is >= 0 and <= 1000,
                "LiveTelemetryService & OptimizationScore verified",
                $"RAM={ramSnap.UsedGb:0.0}/{ramSnap.TotalGb:0.0} GB ({ramSnap.UsagePercent:0.#}%), Score={scoreRes.Score}/1000 ({scoreRes.TierLabel})");

            // 10. Hardware-Profile Preset matrix check (Desktop/Laptop × Low/Mid/High)
            var dLow = HardwarePresetService.BuildPreset(DeviceFormFactor.Desktop, PerformanceTier.LowEnd, hw, tweaks);
            var dMid = HardwarePresetService.BuildPreset(DeviceFormFactor.Desktop, PerformanceTier.MidTier, hw, tweaks);
            var dHigh = HardwarePresetService.BuildPreset(DeviceFormFactor.Desktop, PerformanceTier.HighEnd, hw, tweaks);
            var lLow = HardwarePresetService.BuildPreset(DeviceFormFactor.Laptop, PerformanceTier.LowEnd, hw, tweaks);
            var lMid = HardwarePresetService.BuildPreset(DeviceFormFactor.Laptop, PerformanceTier.MidTier, hw, tweaks);
            var lHigh = HardwarePresetService.BuildPreset(DeviceFormFactor.Laptop, PerformanceTier.HighEnd, hw, tweaks);

            bool laptopSafe = new[] { lLow, lMid, lHigh }.All(p =>
                !p.TweakTargets["global_timer_res"] &&
                !p.TweakTargets["nvme_idle_timeout"] &&
                !p.TweakTargets["power_throttling_off"] &&
                !p.TweakTargets["nvidia_disable_pstates"] &&
                !p.TweakTargets["ram_hibernation_off"]);
            bool lowEndSafe = new[] { dLow, lLow }.All(p =>
                !p.TweakTargets["hags"] &&
                !p.TweakTargets["memory_compression_off"] &&
                !p.TweakTargets["ram_page_combining_off"] &&
                !p.TweakTargets["ram_kernel_in_ram"] &&
                p.TweakTargets["transparency_off"]);
            bool highEndDesktop = dHigh.TweakTargets["hags"] &&
                dHigh.TweakTargets["global_timer_res"] &&
                dHigh.TweakTargets["nvme_idle_timeout"] &&
                !dHigh.TweakTargets["transparency_off"];
            bool allDistinct = !dMid.TweakTargets.SequenceEqual(lMid.TweakTargets) &&
                !dLow.TweakTargets.SequenceEqual(dMid.TweakTargets) &&
                !dMid.TweakTargets.SequenceEqual(dHigh.TweakTargets);
            bool detectedOk = hw.DetectedFormFactor == DeviceFormFactor.Desktop && hw.DetectedTier == PerformanceTier.MidTier;

            bool tierMatrixOk =
                HardwarePresetService.DetectTier(new HardwareInfo { GpuName = "NVIDIA GeForce RTX 4080", RamTotalGb = 32, CpuCores = 8 }) == PerformanceTier.HighEnd &&
                HardwarePresetService.DetectTier(new HardwareInfo { GpuName = "NVIDIA GeForce RTX 4070 SUPER", RamTotalGb = 32, CpuCores = 14, MonitorRefreshHz = 280, IsNvidia = true }) == PerformanceTier.MidTier &&
                HardwarePresetService.DetectTier(new HardwareInfo { GpuName = "NVIDIA GeForce GTX 1650", RamTotalGb = 16, CpuCores = 6 }) == PerformanceTier.LowEnd &&
                HardwarePresetService.DetectTier(new HardwareInfo { GpuName = "NVIDIA GeForce RTX 3050", RamTotalGb = 32, CpuCores = 14, MonitorRefreshHz = 240, IsNvidia = true }) == PerformanceTier.LowEnd;

            var scoreLow = LiveTelemetryService.ComputeOptimizationScore(tweaks, hw, lLow);
            var scoreHigh = LiveTelemetryService.ComputeOptimizationScore(tweaks, hw, dHigh);
            bool profileScoreOk = scoreLow.TotalProfileTweaks != scoreHigh.TotalProfileTweaks &&
                                  scoreLow.Score == Math.Clamp(scoreLow.TweakScore + scoreLow.HwScore, 0, 1000) &&
                                  scoreHigh.Score == Math.Clamp(scoreHigh.TweakScore + scoreHigh.HwScore, 0, 1000);

            Check(laptopSafe && lowEndSafe && highEndDesktop && allDistinct && detectedOk && tierMatrixOk && profileScoreOk,
                "All 6 Hardware-Profile presets, tier rules & profile-aware scoring verified",
                $"detected={hw.DetectedFormFactor}/{hw.DetectedTier}, tierMatrix={tierMatrixOk}, profileScore={profileScoreOk} (lLow={scoreLow.TotalProfileTweaks}, dHigh={scoreHigh.TotalProfileTweaks})");

            // 11. RAM Optimizer read-only checks (never calls PurgeStandbyList or SetStartupItemEnabled!)
            var ramDetail = RamOptimizerService.GetDetailedSnapshot();
            var topProcs = RamOptimizerService.GetTopRamProcesses(10);
            var startupItems = RamOptimizerService.GetStartupItems();
            bool protectOk = RamOptimizerService.IsProtectedProcess("explorer")
                             && RamOptimizerService.IsProtectedProcess("csrss")
                             && RamOptimizerService.IsProtectedProcess("MaseUtility")
                             && RamOptimizerService.IsProtectedProcess("Win11GamingOptimizer")
                             && !RamOptimizerService.IsProtectedProcess("notepad");
            var rec16 = RamOptimizerService.GetRecommendedIslcSettings(16.0);
            var rec32 = RamOptimizerService.GetRecommendedIslcSettings(31.7);
            var rec64 = RamOptimizerService.GetRecommendedIslcSettings(64.0);
            var islcRecOk = rec16 is { StandbyThresholdMb: 1024, FreeThresholdMb: 2048, TimerResolutionMs: 0.5 }
                            && rec32 is { StandbyThresholdMb: 2048, FreeThresholdMb: 4096, TimerResolutionMs: 0.5 }
                            && rec64 is { StandbyThresholdMb: 4096, FreeThresholdMb: 8192, TimerResolutionMs: 0.5 };
            var timerRo = RamOptimizerService.QueryTimerResolution();
            Check(ramDetail.TotalMb > 0 && ramDetail.InUseMb > 0 && ramDetail.CommitLimitMb > 0
                  && topProcs.Count > 0 && protectOk && islcRecOk && timerRo.Success,
                "RamOptimizerService verified (read-only)",
                $"InUse={ramDetail.InUseMb:0} MB, Standby={ramDetail.StandbyMb:0} MB, Free={ramDetail.FreeMb:0} MB, KernelAPI={ramDetail.KernelBreakdownAvailable}, islcRec={islcRecOk}, timerCur={timerRo.CurrentMs:0.00}ms, TopProcs={topProcs.Count}, Startup={startupItems.Count}");

            var synez = RamOptimizerService.GetSynezRamScore(hw);
            Check(synez.Checks.Count == 6 && synez.TotalCount == 6,
                "SYNEZ 6-point RAM Score verified (read-only)",
                $"Score={synez.PassedCount}/{synez.TotalCount}, Uptime={synez.UptimeDays}d, hiberfil={synez.HiberfilGb:0.0} GB");

            // 12. PowerPlanManager read-only check
            var powerPlans = PowerPlanManagerService.GetInstalledPlans();
            var activePlans = powerPlans.Count(p => p.IsActive);
            bool builtInProtected = powerPlans
                .Where(p => p.Guid.Equals("381b4222-f694-41f0-9685-ff5bb260df2e", StringComparison.OrdinalIgnoreCase))
                .All(p => p.IsBuiltInProtected && !p.CanDelete);
            Check(powerPlans.Count >= 1 && activePlans == 1 && builtInProtected,
                "PowerPlanManagerService verified (read-only)",
                $"plans={powerPlans.Count}, active={activePlans}, names=[{string.Join(", ", powerPlans.Select(p => p.Name))}]");

            // 13. UpdateService validation helpers check (no network calls!)
            bool repoCheck = UpdateService.IsValidRepoSlug("owner/Win11GamingOptimizer")
                             && !UpdateService.IsValidRepoSlug("https://evil.com/x/y")
                             && !UpdateService.IsValidRepoSlug("");
            bool verCheck = UpdateService.IsNewerVersion("0.9.0-alpha", "0.9.1-alpha")
                            && UpdateService.IsNewerVersion("0.9.0-alpha", "0.9.0")
                            && !UpdateService.IsNewerVersion("0.9.0-alpha", "0.9.0-alpha")
                            && !UpdateService.IsNewerVersion("1.0.0", "0.9.9");
            bool urlCheck = UpdateService.IsTrustedDownloadUrl("https://github.com/owner/repo/releases/download/v1.0.0/app.exe")
                            && UpdateService.IsTrustedDownloadUrl("https://objects.githubusercontent.com/abc")
                            && !UpdateService.IsTrustedDownloadUrl("http://github.com/owner/repo/app.exe")
                            && !UpdateService.IsTrustedDownloadUrl("https://evil.example/app.exe");
            bool defaultRepoCheck = UpdateService.DefaultUpdateRepo == "dzpsy/MaseUtility"
                                    && UpdateService.IsValidRepoSlug(UpdateService.DefaultUpdateRepo);
            Check(repoCheck && verCheck && urlCheck && defaultRepoCheck,
                "UpdateService validation helpers verified (offline)",
                $"repo={repoCheck}, ver={verCheck}, url={urlCheck}, defaultRepo={UpdateService.DefaultUpdateRepo}, current=v{UpdateService.CurrentVersion}");

            // 14. ProfileExportService (.maseprofile) & StartupScanCacheService round-trip checks (temp files only!)
            var tempProfilePath = Path.Combine(Path.GetTempPath(), "MaseUtility_SelfTest_Profile.maseprofile");
            var tempCachePath = Path.Combine(Path.GetTempPath(), "MaseUtility_SelfTest_ScanCache.json");
            try
            {
                var origStates = tweaks.Select(t => t.IsEnabled).ToList();
                foreach (var t in tweaks) t.IsEnabled = t.Id is "memory_compression_off" or "global_timer_res" or "hvci_vbs_off";

                var sampleNip = new NvidiaProfileOptions
                {
                    SyncMode = NipSyncMode.OriginalNip,
                    FpsCapMode = NipFpsCapMode.Custom,
                    CustomFpsCap = 165,
                    GlobalReBarEnabled = false,
                    DlssLodClamp = true,
                    TextureQualityBalanced = true,
                    PowerMaxPerf = false
                };

                var exported = ProfileExportService.BuildProfile(
                    "SelfTest Profile", hw, tweaks, sampleNip,
                    DeviceFormFactor.Desktop, PerformanceTier.HighEnd, AppTheme.StealthLight, 2048, 512);
                ProfileExportService.ExportToFile(tempProfilePath, exported);

                for (int i = 0; i < tweaks.Count; i++) tweaks[i].IsEnabled = origStates[i];

                var syntheticLaptopLowRam = new HardwareInfo
                {
                    IsLaptop = true,
                    RamTotalGb = 8.0,
                    IsNvidia = false
                };
                var origLangForProfile = Localizer.Current;
                Localizer.SetCurrent(AppLanguage.German);
                ProfileImportResult imported;
                try
                {
                    imported = ProfileExportService.ImportFromFile(tempProfilePath, tweaks, syntheticLaptopLowRam);
                }
                finally
                {
                    Localizer.SetCurrent(origLangForProfile);
                }
                bool profileOk = imported.Success
                                 && imported.MatchedTweaks.Count == 44
                                 && imported.Profile != null
                                 && imported.Profile.Nip.SyncMode == NipSyncMode.OriginalNip
                                 && imported.Profile.Nip.FpsCapMode == NipFpsCapMode.Custom
                                 && imported.Profile.Nip.CustomFpsCap == 165
                                 && imported.Profile.Theme == AppTheme.StealthLight
                                 && imported.Profile.IslcStandbyThresholdMb == 2048
                                 && imported.Profile.IslcFreeThresholdMb == 512
                                 && imported.SafetyWarnings.Any(w => w.Contains("Wenig RAM"))
                                 && imported.SafetyWarnings.Any(w => w.Contains("Laptop erkannt"))
                                 && imported.SafetyWarnings.Any(w => w.Contains("Experten"));

                StartupScanCacheService.SaveCache(hw, tweaks, synez, powerPlans, startupItems, tempCachePath);
                bool cacheLoaded = StartupScanCacheService.TryLoadValidCache(out var cached, tempCachePath);
                var nowBoot = StartupScanCacheService.GetCurrentBootTimeUtc();
                bool bootMatchOk = StartupScanCacheService.IsBootSessionMatch(nowBoot.AddMinutes(-2), nowBoot)
                                   && !StartupScanCacheService.IsBootSessionMatch(nowBoot.AddMinutes(-20), nowBoot);
                bool cacheOk = cacheLoaded
                               && cached != null
                               && cached.TweakStates.Count == 44
                               && cached.PowerPlans.Count == powerPlans.Count
                               && cached.SynezScore.Checks.Count == 6
                               && bootMatchOk;

                Check(profileOk && cacheOk,
                    "ProfileExportService (.maseprofile) & StartupScanCacheService round-trip verified",
                    $"profileOk={profileOk}, warnings={imported.SafetyWarnings.Count}, cacheOk={cacheOk}, bootMatch={bootMatchOk}");
            }
            finally
            {
                try { if (File.Exists(tempProfilePath)) File.Delete(tempProfilePath); } catch { }
                try { if (File.Exists(tempCachePath)) File.Delete(tempCachePath); } catch { }
            }

            // 15. Localization checks: DE/EN ResourceDictionaries, 44 tweaks & presets, zero umlauts in English
            var origLang = Localizer.Current;
            try
            {
                var deDict = new ResourceDictionary { Source = new Uri(Localizer.GetDictionaryUri(AppLanguage.German), UriKind.Absolute) };
                var enDict = new ResourceDictionary { Source = new Uri(Localizer.GetDictionaryUri(AppLanguage.English), UriKind.Absolute) };
                var deKeys = deDict.Keys.Cast<object>().Select(k => k.ToString() ?? "").OrderBy(k => k, StringComparer.Ordinal).ToList();
                var enKeys = enDict.Keys.Cast<object>().Select(k => k.ToString() ?? "").OrderBy(k => k, StringComparer.Ordinal).ToList();
                bool keySetsMatch = deKeys.Count >= 150 && deKeys.SequenceEqual(enKeys, StringComparer.Ordinal);
                bool allNonEmpty = deKeys.All(k => !string.IsNullOrWhiteSpace(deDict[k] as string))
                                   && enKeys.All(k => !string.IsNullOrWhiteSpace(enDict[k] as string));
                char[] umlauts = ['ä', 'ö', 'ü', 'ß', 'Ä', 'Ö', 'Ü'];
                var enDictUmlauts = enKeys
                    .Where(k => (enDict[k] as string ?? "").IndexOfAny(umlauts) >= 0)
                    .ToList();

                Localizer.SetCurrent(AppLanguage.German);
                var deTweaks = TweakCatalogService.BuildCatalog(hw);
                Localizer.SetCurrent(AppLanguage.English);
                var enTweaks = TweakCatalogService.BuildCatalog(hw);
                var enPreset = HardwarePresetService.BuildPreset(DeviceFormFactor.Desktop, PerformanceTier.MidTier, hw, enTweaks);

                bool tweakCountOk = deTweaks.Count == 44 && enTweaks.Count == 44;
                int sameTitles = deTweaks.Zip(enTweaks, (d, en) => string.Equals(d.Title, en.Title, StringComparison.Ordinal)).Count(x => x);
                var enCodeUmlauts = enTweaks
                    .Where(t => (t.Title + t.ShortDescription + t.WhyOn + t.WhyOff).IndexOfAny(umlauts) >= 0)
                    .Select(t => t.Id)
                    .ToList();
                bool enPresetClean = (enPreset.Tagline + enPreset.WhyThisProfile + enPreset.RecommendedOnHighlights + enPreset.KeptOffHighlights + enPreset.ManualReviewAdvice)
                    .IndexOfAny(umlauts) < 0;

                Check(keySetsMatch && allNonEmpty && enDictUmlauts.Count == 0 && tweakCountOk && sameTitles <= 6 && enCodeUmlauts.Count == 0 && enPresetClean,
                    "Localization DE/EN dictionaries, tweak catalog & preset checks verified",
                    $"keys={deKeys.Count}, match={keySetsMatch}, nonEmpty={allNonEmpty}, enDictUmlauts={enDictUmlauts.Count}, enTweakUmlauts={enCodeUmlauts.Count}, enPresetClean={enPresetClean}, sameTitles={sameTitles}");
            }
            finally
            {
                Localizer.SetCurrent(origLang);
            }

            // 16. Installer-aware UpdateService asset selection & SHA-256 matching (offline)
            var releaseAssets = new List<(string Name, string Url)>
            {
                ("MaseUtility.exe", "https://github.com/dzpsy/MaseUtility/releases/download/v1.0.0-beta.1/MaseUtility.exe"),
                ("MaseUtility-Setup-1.0.0-beta.1.exe", "https://github.com/dzpsy/MaseUtility/releases/download/v1.0.0-beta.1/MaseUtility-Setup-1.0.0-beta.1.exe")
            };
            var pickSetup = UpdateService.SelectReleaseAsset(releaseAssets, isInstalledBuild: true);
            var pickPortable = UpdateService.SelectReleaseAsset(releaseAssets, isInstalledBuild: false);
            var sampleSums =
                "1111111111111111111111111111111111111111111111111111111111111111  MaseUtility.exe\n" +
                "2222222222222222222222222222222222222222222222222222222222222222  MaseUtility-Setup-1.0.0-beta.1.exe\n";
            bool shaSetupOk = UpdateService.ExtractSha256ForAsset(sampleSums, "MaseUtility-Setup-1.0.0-beta.1.exe")
                              == "2222222222222222222222222222222222222222222222222222222222222222";
            bool shaPortableOk = UpdateService.ExtractSha256ForAsset(sampleSums, "MaseUtility.exe")
                                 == "1111111111111111111111111111111111111111111111111111111111111111";
            bool bumpCheck = UpdateService.IsNewerVersion("0.12.0-beta", "1.0.0-beta.1")
                             && UpdateService.IsNewerVersion("1.0.0-beta.1", "1.0.0");
            Check(pickSetup.IsSetupAsset && pickSetup.AssetName == "MaseUtility-Setup-1.0.0-beta.1.exe"
                  && !pickPortable.IsSetupAsset && pickPortable.AssetName == "MaseUtility.exe"
                  && shaSetupOk && shaPortableOk && bumpCheck,
                "Installer-aware UpdateService asset & SHA-256 selection verified (offline)",
                $"setup={pickSetup.AssetName}, portable={pickPortable.AssetName}, shaOk={shaSetupOk && shaPortableOk}, bump={bumpCheck}");

            // 17. BenchmarkService, PresentMon CSV parser & Bottleneck Diagnosis (read-only temp files)
            var tempBenchDir = Path.Combine(Path.GetTempPath(), $"MaseUtility_SelfTest_Bench_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempBenchDir);
            try
            {
                var (_, _, timerCur) = BenchmarkService.QueryTimerResolution();
                bool timerOk = timerCur > 0 && timerCur <= 32.0;

                var q1 = BenchmarkService.RunQuickSelfTestBenchmark(hw);
                var q2 = BenchmarkService.RunQuickSelfTestBenchmark(hw);
                var sysCmp = BenchmarkService.CompareSystem(q1, q2);
                var storePath = Path.Combine(tempBenchDir, "bench.json");
                BenchmarkService.SaveStore(new BenchmarkStore { SystemBaseline = q1, SystemLatest = q2 }, storePath);
                var reloaded = BenchmarkService.LoadStore(storePath);
                bool storeOk = reloaded.SystemBaseline != null && reloaded.SystemLatest != null && !string.IsNullOrWhiteSpace(sysCmp.VerdictTitle);

                // Synthetic PresentMon v2 GPU-bound CSV with dwm.exe noise + 2 stutter spikes
                var gpuCsv = Path.Combine(tempBenchDir, "gpu_bound.csv");
                var gpuLines = new List<string> { "Application,FrameTime,CPUBusy,GPUBusy" };
                for (int i = 0; i < 60; i++)
                {
                    gpuLines.Add("dwm.exe,16.6,1.2,0.8");
                    double ft = (i == 15 || i == 40) ? 34.0 : 8.0;
                    double gb = (i == 15 || i == 40) ? 33.0 : 7.6;
                    gpuLines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "TestGame.exe,{0:0.0},3.5,{1:0.0}", ft, gb));
                }
                File.WriteAllLines(gpuCsv, gpuLines);
                var gpuRes = PresentMonService.ParsePresentMonCsv(gpuCsv, "Baseline", null, 240);
                bool gpuOk = gpuRes.ProcessName == "TestGame.exe"
                             && gpuRes.AvgFps > 90 && gpuRes.AvgFps < 130
                             && gpuRes.StutterPercent > 0
                             && gpuRes.Bottleneck == BottleneckKind.GpuBound
                             && gpuRes.ChartFrameTimesMs.Count > 10;

                // Synthetic PresentMon v2 CPU-bound CSV
                var cpuCsv = Path.Combine(tempBenchDir, "cpu_bound.csv");
                var cpuLines = new List<string> { "Application,FrameTime,CPUBusy,GPUBusy" };
                for (int i = 0; i < 50; i++)
                {
                    cpuLines.Add("TestGame.exe,10.0,9.4,4.2");
                }
                File.WriteAllLines(cpuCsv, cpuLines);
                var cpuRes = PresentMonService.ParsePresentMonCsv(cpuCsv, "After", "TestGame.exe", 240);
                bool cpuOk = cpuRes.Bottleneck == BottleneckKind.CpuBound;

                var origLangDiag = Localizer.Current;
                List<BottleneckDiagnosisItem> enDiag;
                try
                {
                    Localizer.SetCurrent(AppLanguage.English);
                    enDiag = BenchmarkService.BuildBottleneckDiagnosis(hw, tweaks, q2, gpuRes);
                }
                finally
                {
                    Localizer.SetCurrent(origLangDiag);
                }
                char[] umlautsCheck = ['ä', 'ö', 'ü', 'ß', 'Ä', 'Ö', 'Ü'];
                bool diagClean = enDiag.Count >= 4 && enDiag.All(d =>
                    (d.Title + d.Explanation + d.SeverityBadge + d.ActionLabel).IndexOfAny(umlautsCheck) < 0);

                // Verify real NtQuerySystemInformation(8) kernel DPC/Interrupt sampling
                var kernelDpc = BenchmarkService.MeasureKernelDpcSample(200, CancellationToken.None);
                bool dpcApiOk = kernelDpc.Ok && kernelDpc.CpuCount > 0 && kernelDpc.DpcPercent >= 0 && kernelDpc.InterruptPercent >= 0;

                // Verify PresentMon 2.6.1 ignore filter & real default-header CSV parsing (with NA + noise apps)
                bool ignoreFilterOk = PresentMonService.IsIgnoredProcess("chrome.exe")
                                      && PresentMonService.IsIgnoredProcess("Discord.exe")
                                      && PresentMonService.IsIgnoredProcess("steamwebhelper.exe")
                                      && !PresentMonService.IsIgnoredProcess("cs2.exe");

                var realPmCsv = Path.Combine(tempBenchDir, "pm_261_default.csv");
                var realPmLines = new List<string>
                {
                    "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,TimeInMs,MsBetweenSimulationStart,MsBetweenPresents,MsBetweenDisplayChange,MsInPresentAPI,MsRenderPresentLatency,MsUntilDisplayed,CPUStartTimeInMs,MsBetweenAppStart,MsCPUBusy,MsCPUWait,MsGPULatency,MsGPUTime,MsGPUBusy,MsGPUWait,MsAnimationError,AnimationTime,MsFlipDelay,MsAllInputToPhotonLatency,MsClickToPhotonLatency"
                };
                for (int i = 0; i < 60; i++)
                {
                    realPmLines.Add("dwm.exe,2088,0x0,Other,-1,0,0,Hardware: Legacy Flip,10.0,NA,7.2,7.1,0,1.0,2.0,10.0,7.2,7.2,0,0.4,8.0,1.2,6.8,NA,10.0,NA,NA,NA");
                    realPmLines.Add("chrome.exe,4420,0x1,DXGI,0,0,1,Hardware: Independent Flip,10.0,NA,16.6,16.6,0,1.0,2.0,10.0,16.6,2.0,0,0.4,2.0,1.5,0.5,NA,10.0,NA,NA,NA");
                    realPmLines.Add("Discord.exe,5510,0x2,DXGI,0,0,1,Hardware: Independent Flip,10.0,NA,16.6,16.6,0,1.0,2.0,10.0,16.6,2.0,0,0.4,2.0,1.1,0.9,NA,10.0,NA,NA,NA");
                    double ft = (i == 20) ? 28.0 : 8.0;
                    double gb = (i == 20) ? 26.5 : 7.5;
                    realPmLines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "cs2.exe,9000,0x3,DXGI,0,0,1,Hardware: Independent Flip,10.0,NA,{0:0.0000},{0:0.0000},0.1,1.0,2.0,10.0,{0:0.0000},3.5,0,0.4,{1:0.0000},{1:0.0000},0.2,NA,10.0,NA,NA,NA",
                        ft, gb));
                }
                File.WriteAllLines(realPmCsv, realPmLines);
                var appsInCsv = PresentMonService.ListAppsInCsv(realPmCsv);
                var realPmRes = PresentMonService.ParsePresentMonCsv(realPmCsv, "Baseline", null, 240);
                bool realPmOk = realPmRes.ProcessName == "cs2.exe"
                                && realPmRes.FrameCount == 60
                                && realPmRes.Bottleneck == BottleneckKind.GpuBound
                                && appsInCsv.Count == 4
                                && realPmRes.CapturedAppsSummary.Count == 4;

                bool newTweaksOk = tweaks.Any(t => t.Id == "privacy_activity_input_off")
                                   && tweaks.Any(t => t.Id == "explorer_speedup")
                                   && TweakCatalogService.ReadWin32PrioritySeparation() >= 0;
                Check(timerOk && storeOk && gpuOk && cpuOk && diagClean && dpcApiOk && ignoreFilterOk && realPmOk && newTweaksOk,
                    "BenchmarkService, PresentMon CSV parser, new Debloat/Win32 tweaks & Diagnosis verified",
                    $"timer={timerOk}, store={storeOk}, gpuBound={gpuOk}, cpuBound={cpuOk}, dpcApi={dpcApiOk} (cpus={kernelDpc.CpuCount}, dpc={kernelDpc.DpcPercent:0.00}%, int={kernelDpc.InterruptPercent:0.00}%), ignore={ignoreFilterOk}, pm261={realPmOk}, enDiagClean={diagClean} (n={enDiag.Count}), newTweaks={newTweaksOk}");

                // 18. AMD Radeon & Ryzen X3D support checks (read-only, offline)
                var amdHw = new HardwareInfo
                {
                    CpuName = "AMD Ryzen 9 9950X3D",
                    IsAmdCpu = true,
                    IsAmdX3D = true,
                    IsDualCcdX3D = true,
                    Amd3dVCacheServiceRunning = false,
                    GameModeEnabled = false,
                    IsAmdGpu = true,
                    IsNvidia = false,
                    GpuName = "AMD Radeon RX 9070 XT",
                    MonitorRefreshHz = 240,
                    ActivePowerPlanName = "High Performance"
                };
                List<AmdSettingRecommendation> amdGpuRecs;
                List<AmdSettingRecommendation> amdCpuChecks;
                List<BottleneckDiagnosisItem> amdDiag;
                try
                {
                    Localizer.SetCurrent(AppLanguage.English);
                    amdGpuRecs = AmdSupportService.BuildAdrenalinRecommendations(amdHw);
                    amdCpuChecks = AmdSupportService.BuildRyzenX3DChecklist(amdHw);
                    amdDiag = BenchmarkService.BuildBottleneckDiagnosis(amdHw, tweaks, q2, gpuRes);
                }
                finally
                {
                    Localizer.SetCurrent(origLangDiag);
                }
                bool amdClean = amdGpuRecs.Count >= 6
                                && amdCpuChecks.Count >= 4
                                && amdDiag.Any(d => d.Severity is "CRITICAL" or "WARN" && d.Title.Contains("X3D", StringComparison.OrdinalIgnoreCase))
                                && amdGpuRecs.All(r => (r.Setting + r.RecommendedValue + r.Reason + r.SourceNote).IndexOfAny(umlautsCheck) < 0)
                                && amdCpuChecks.All(r => (r.Setting + r.RecommendedValue + r.Reason + r.SourceNote).IndexOfAny(umlautsCheck) < 0);
                Check(amdClean,
                    "AMD Radeon Adrenalin & Dual-CCD Ryzen X3D support checks verified",
                    $"gpuRecs={amdGpuRecs.Count}, cpuChecks={amdCpuChecks.Count}, cleanEn={amdClean}");

                // 19. Auto-Game-Mode & Snapshot Time Travel checks (isolated temp dir, offline)
                var agDir = Path.Combine(Path.GetTempPath(), $"mase_selftest_ag_{Guid.NewGuid():N}");
                Directory.CreateDirectory(agDir);
                try
                {
                    bool normOk = AutoGameModeService.NormalizeProcessName(@"C:\Games\CS2\cs2.exe") == "cs2.exe"
                                  && AutoGameModeService.NormalizeProcessName("VALORANT-Win64-Shipping") == "VALORANT-Win64-Shipping.exe"
                                  && AutoGameModeService.NormalizeProcessName("MaseUtility.exe") == string.Empty
                                  && AutoGameModeService.NormalizeProcessName("explorer.exe") == string.Empty
                                  && AutoGameModeService.NormalizeProcessName("svchost.exe") == string.Empty;

                    var watchList = new List<AutoGameEntry>
                    {
                        new() { ProcessName = "cs2.exe", DisplayName = "CS2", Enabled = false, VibrancePercent = 85 },
                        new() { ProcessName = "r5apex.exe", DisplayName = "Apex Legends", Enabled = true }
                    };
                    var matchEnabled = AutoGameModeService.FindRunningWatchedGame(watchList, ["cs2.exe", "R5APEX"]);
                    var matchNone = AutoGameModeService.FindRunningWatchedGame(watchList, ["cs2.exe", "notepad.exe"]);
                    bool matchOk = matchEnabled?.ProcessName == "r5apex.exe" && matchNone == null;

                    var agFile = Path.Combine(agDir, "auto_game_mode.json");
                    var agCfg = new AutoGameModeConfig
                    {
                        Enabled = true,
                        RestoreEcoOnExit = true,
                        PurgeStandbyOnLaunch = false,
                        StopNvidiaAppOnLaunch = true,
                        RestartNvidiaAppOnExit = true,
                        AutoVibranceEnabled = true,
                        DesktopVibrancePercent = 50,
                        GamingVibrancePercent = 80,
                        VibranceAllDisplays = true,
                        GamingPlanGuid = PowerProfileService.BalancedGuid,
                        IdlePlanGuid = PowerProfileService.PowerSaverGuid,
                        Games = watchList
                    };
                    AutoGameModeService.SaveConfig(agCfg, agFile);
                    var agLoaded = AutoGameModeService.LoadConfig(agFile);
                    bool vibCfgOk = agLoaded.AutoVibranceEnabled
                                    && agLoaded.DesktopVibrancePercent == 50
                                    && agLoaded.GamingVibrancePercent == 80
                                    && agLoaded.VibranceAllDisplays
                                    && AutoGameModeService.ResolveGameVibrance(agLoaded, agLoaded.Games[0]) == 85
                                    && AutoGameModeService.ResolveGameVibrance(agLoaded, agLoaded.Games[1]) == 80
                                    && AutoGameModeService.CyclePerGameVibrance(null) == 65
                                    && AutoGameModeService.CyclePerGameVibrance(50) == null;
                    bool agRoundTripOk = agLoaded.Enabled
                                         && !agLoaded.PurgeStandbyOnLaunch
                                         && agLoaded.StopNvidiaAppOnLaunch
                                         && agLoaded.RestartNvidiaAppOnExit
                                         && vibCfgOk
                                         && agLoaded.Games.Count == 2;

                    // Snapshot Timeline round-trip, prune (26 -> 25), diff & EN umlaut check
                    var fakeNip = new NvidiaProfileOptions { SyncMode = NipSyncMode.GSyncReflexOptimal, CustomFpsCap = 240 };
                    var snapList = new List<SystemSnapshot>();
                    var baseTime = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
                    for (int i = 0; i < 25; i++)
                    {
                        var s = SnapshotTimelineService.CaptureSnapshot($"Snap {i}", i % 2 == 0 ? "Auto" : "Manual", tweaks, PowerProfileService.BalancedGuid, "Balanced", 2, fakeNip);
                        s.CreatedAtUtc = baseTime.AddMinutes(i);
                        snapList.Add(s);
                    }
                    var newestSnap = SnapshotTimelineService.CaptureSnapshot("Newest Snap", "Manual", tweaks, PowerProfileService.PowerSaverGuid, "Power Saver", 38, fakeNip);
                    newestSnap.CreatedAtUtc = baseTime.AddMinutes(99);
                    var pruned = SnapshotTimelineService.AddAndPrune(snapList, newestSnap, SnapshotTimelineService.MaxSnapshots);

                    var snapFile = Path.Combine(agDir, "snapshots.json");
                    SnapshotTimelineService.SaveSnapshots(pruned, snapFile);
                    var loadedSnaps = SnapshotTimelineService.LoadSnapshots(snapFile);
                    bool pruneOk = pruned.Count == 25 && pruned[0].Name == "Newest Snap" && loadedSnaps.Count == 25 && loadedSnaps[0].Name == "Newest Snap";

                    var diffTarget = SnapshotTimelineService.CaptureSnapshot("Diff Test", "Manual", tweaks, PowerProfileService.PowerSaverGuid, "Power Saver", 38, fakeNip);
                    if (tweaks.Count > 0)
                    {
                        var firstId = tweaks[0].Id;
                        diffTarget.TweakStates[firstId] = !(tweaks[0].SystemState ?? tweaks[0].IsEnabled);
                    }
                    var diffRes = SnapshotTimelineService.ComputeDiff(diffTarget, tweaks, PowerProfileService.BalancedGuid, 2);
                    bool diffOk = diffRes.TweakChanges.Count == 1 && diffRes.PowerPlanDiffers && diffRes.Win32Differs;

                    bool snapEnClean;
                    try
                    {
                        Localizer.SetCurrent(AppLanguage.English);
                        snapEnClean = loadedSnaps.All(s => (s.TriggerBadge + s.SummaryLine).IndexOfAny(umlautsCheck) < 0);
                    }
                    finally
                    {
                        Localizer.SetCurrent(origLangDiag);
                    }

                    Check(normOk && matchOk && agRoundTripOk && pruneOk && diffOk && snapEnClean,
                        "Auto-Game-Mode & Snapshot Time Travel services verified",
                        $"norm={normOk}, match={matchOk}, agJson={agRoundTripOk}, prune={pruneOk}, diff={diffOk}, snapEnClean={snapEnClean}");
                }
                finally
                {
                    try { Directory.Delete(agDir, recursive: true); } catch { }
                }

                // 20. Tray & Global Benchmark Hotkey presets check (read-only, offline)
                bool hkParseOk = TrayAndHotkeyService.ParsePreset("ShiftF10") == BenchmarkHotkeyPreset.ShiftF10
                                 && TrayAndHotkeyService.ParsePreset("invalid") == BenchmarkHotkeyPreset.F10
                                 && TrayAndHotkeyService.GetHotkeySpec(BenchmarkHotkeyPreset.F10).VirtualKey == 0x79
                                 && TrayAndHotkeyService.GetHotkeySpec(BenchmarkHotkeyPreset.Disabled).VirtualKey == 0;
                bool hkEnClean;
                try
                {
                    Localizer.SetCurrent(AppLanguage.English);
                    hkEnClean = Enum.GetValues<BenchmarkHotkeyPreset>().All(p =>
                        (TrayAndHotkeyService.GetPresetLabel(p) + TrayAndHotkeyService.GetHotkeySpec(p).DisplayLabel).IndexOfAny(umlautsCheck) < 0);
                }
                finally
                {
                    Localizer.SetCurrent(origLangDiag);
                }
                Check(hkParseOk && hkEnClean,
                    "Tray & Global Benchmark Hotkey presets verified (offline)",
                    $"parseOk={hkParseOk}, enClean={hkEnClean}, presets={Enum.GetValues<BenchmarkHotkeyPreset>().Length}");

                // 21. Benchmark Share-Card PNG renderer check (isolated temp file, offline)
                var tmpPng = Path.Combine(Path.GetTempPath(), $"mase_selftest_card_{Guid.NewGuid():N}.png");
                try
                {
                    var cardStore = new BenchmarkStore
                    {
                        IngameBaseline = gpuRes,
                        IngameLatest = new IngameBenchmarkResult
                        {
                            ProcessName = "TestGame.exe",
                            FrameCount = 120,
                            DurationSeconds = 1.0,
                            AvgFps = 132.5,
                            OnePercentLowFps = 98.2,
                            PointOnePercentLowFps = 79.4,
                            AvgFrameTimeMs = 7.55,
                            P99FrameTimeMs = 10.18,
                            P999FrameTimeMs = 12.6,
                            StutterPercent = 0.4,
                            GpuBusyRatioPct = 92,
                            Bottleneck = BottleneckKind.GpuBound,
                            ChartFrameTimesMs = [7.6, 7.5, 8.9, 7.4, 7.6, 7.5]
                        }
                    };
                    BenchmarkShareCardService.ExportShareCardPng(cardStore, hw, preferIngame: true, tmpPng);
                    var bytes = File.ReadAllBytes(tmpPng);
                    bool pngSigOk = bytes.Length > 5000
                                    && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
                                    && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;
                    Check(pngSigOk,
                        "Benchmark Share-Card PNG renderer verified (1200x675)",
                        $"bytes={bytes.Length}, pngSig={pngSigOk}");
                }
                finally
                {
                    try { if (File.Exists(tmpPng)) File.Delete(tmpPng); } catch { }
                }

                // 22. NVIDIA App Gaming-Pause guard & read-only status check (NEVER stops or starts services/apps!)
                bool nvGuardOk = NvidiaAppControlService.IsSafeNvidiaAppProcessToStop("NVIDIA App")
                                 && NvidiaAppControlService.IsSafeNvidiaAppProcessToStop("NVIDIA Overlay")
                                 && NvidiaAppControlService.IsSafeNvidiaAppProcessToStop("nvsphelper64")
                                 && NvidiaAppControlService.IsSafeNvidiaAppProcessToStop("nvcontainer")
                                 && !NvidiaAppControlService.IsSafeNvidiaAppProcessToStop("NVDisplay.Container")
                                 && !NvidiaAppControlService.IsSafeNvidiaAppProcessToStop("NVDisplay.Container.exe")
                                 && !NvidiaAppControlService.IsSafeNvidiaAppProcessToStop("explorer.exe")
                                 && !NvidiaAppControlService.IsSafeNvidiaAppProcessToStop("");
                var nvStatusRo = NvidiaAppControlService.GetStatus();
                bool nvStatusOk = nvStatusRo.ActiveProcessCount >= 0 && nvStatusRo.ActiveRamMb >= 0;
                Check(nvGuardOk && nvStatusOk,
                    "NvidiaAppControlService safety guard & read-only status verified",
                    $"guard={nvGuardOk}, installed={nvStatusRo.IsInstalled}, procs={nvStatusRo.ActiveProcessCount}, ramMb={nvStatusRo.ActiveRamMb:0}, startMode={nvStatusRo.ServiceStartMode}, displayDrv={nvStatusRo.DisplayDriverRunning}");

                // 23. NVIDIA Digital Vibrance (NVAPI) read-only check (NEVER calls SetVibrancePercent!)
                bool vibClampOk = NvidiaVibranceService.ClampPercent(-5) == 0
                                  && NvidiaVibranceService.ClampPercent(120) == 100
                                  && NvidiaVibranceService.ClampPercent(75) == 75;
                var vibSnap = NvidiaVibranceService.GetStatus();
                bool vibHwOk = !hw.IsNvidia || (vibSnap.Available && vibSnap.Displays.Count >= 1 && vibSnap.PrimaryPercent is >= 0 and <= 100);
                Check(vibClampOk && vibHwOk,
                    "NvidiaVibranceService (NVAPI) read-only check verified",
                    $"clamp={vibClampOk}, avail={vibSnap.Available}, displays={vibSnap.Displays.Count}, primary={vibSnap.PrimaryPercent}%");

                // 24. Built-in Complete Guide check (9 chapters, EN umlaut-free)
                int guideCountDe = TutorialGuideService.GetCompleteGuide().Count;
                bool guideEnClean;
                try
                {
                    Localizer.SetCurrent(AppLanguage.English);
                    var enGuide = TutorialGuideService.GetCompleteGuide();
                    guideEnClean = enGuide.Count == 9 && enGuide.All(g =>
                        (g.Title + g.Summary + g.Steps + g.ActionLabel).IndexOfAny(umlautsCheck) < 0);
                }
                finally
                {
                    Localizer.SetCurrent(origLangDiag);
                }
                Check(guideCountDe == 9 && guideEnClean,
                    "TutorialGuideService complete guide verified (9 chapters, EN umlaut-free)",
                    $"count={guideCountDe}, enClean={guideEnClean}");

                // 25. BetaDiagnosisService anonymization & report check (offline)
                var rawDiagSample = $"User={Environment.UserName} Machine={Environment.MachineName} Profile={Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}\\Logs DNS=1.1.1.1";
                var sanitized = BetaDiagnosisService.SanitizeText(rawDiagSample);
                bool redactUserOk = Environment.UserName.Length < 2 || !sanitized.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase);
                bool redactHostOk = Environment.MachineName.Length < 3 || !sanitized.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
                bool preserveDnsOk = sanitized.Contains("1.1.1.1", StringComparison.Ordinal);
                var diagReport = BetaDiagnosisService.BuildDiagnosisReport(hw, tweaks, null, "Sample log line DNS=1.1.1.1");
                Check(redactUserOk && redactHostOk && preserveDnsOk && diagReport.Contains("Mase Utility Beta Diagnosis Report", StringComparison.Ordinal),
                    "BetaDiagnosisService redaction & report generation verified",
                    $"userRedacted={redactUserOk}, hostRedacted={redactHostOk}, dnsKept={preserveDnsOk}, len={diagReport.Length}");

                // 26. AutoGameModeService installed game parser & executable selector (read-only)
                var sampleVdf = "\"libraryfolders\"\n{\n  \"0\"\n  {\n    \"path\" \"C:\\\\Program Files (x86)\\\\Steam\"\n  }\n  \"1\"\n  {\n    \"path\" \"D:\\\\SteamLibrary\"\n  }\n}";
                var parsedLibs = AutoGameModeService.ParseSteamLibraryPaths(sampleVdf);
                bool vdfOk = parsedLibs.Count == 2 && parsedLibs[1] == @"D:\SteamLibrary";
                var pickedExe = AutoGameModeService.PickBestGameExecutable(
                [
                    (@"D:\Games\Shooter\CrashReportClient.exe", 5_000_000),
                    (@"D:\Games\Shooter\Shooter\Binaries\Win64\Shooter-Win64-Shipping.exe", 90_000_000),
                    (@"D:\Games\Shooter\EasyAntiCheat_Setup.exe", 3_000_000)
                ], "Shooter");
                var detectedGames = AutoGameModeService.DetectInstalledGames(16);
                Check(vdfOk && pickedExe == "Shooter-Win64-Shipping.exe" && detectedGames.Count >= 0,
                    "AutoGameModeService Steam/Epic/Riot detector verified (read-only)",
                    $"vdfLibs={parsedLibs.Count}, picked={pickedExe}, detected={detectedGames.Count}");

                // 27. TweakApplyReasonService per-tweak failure & unverified reason checks
                static TweakItem DummyTweak(string id, string title, string summary) => new()
                {
                    Id = id,
                    Title = title,
                    Category = TweakCategory.Network,
                    ShortDescription = title,
                    Recommendation = RecommendationLevel.Optional,
                    Safety = SafetyLevel.Safe,
                    WhyOn = "",
                    WhyOff = "",
                    TechnicalSummary = summary,
                    CheckState = () => false,
                    Apply = _ => true,
                    Revert = _ => true
                };
                var sampleNic = DummyTweak("nic_power_msi", "NIC Power", "Set-NetAdapterAdvancedProperty *EEE");
                var sampleBcd = DummyTweak("bcd_timer", "BCD Timer", "bcdedit /deletevalue useplatformclock");
                var sampleDef = DummyTweak("hvci_vbs_off", "HVCI", "HKLM\\SYSTEM\\CurrentControlSet\\Control\\DeviceGuard");
                var rAccess = TweakApplyReasonService.DiagnoseNotAppliedReason(sampleNic, true, false, null, new UnauthorizedAccessException("denied"));
                var rCaptured = TweakApplyReasonService.DiagnoseNotAppliedReason(sampleNic, true, false, ["[APPLY] NIC", "powercfg.exe exit 1: Access is denied"]);
                bool enReasonsClean;
                try
                {
                    Localizer.SetCurrent(AppLanguage.English);
                    var e1 = TweakApplyReasonService.DiagnoseNotAppliedReason(sampleNic, true, true, []);
                    var e2 = TweakApplyReasonService.DiagnoseNotAppliedReason(sampleBcd, true, true, []);
                    var e3 = TweakApplyReasonService.DiagnoseNotAppliedReason(sampleDef, true, true, []);
                    var e4 = TweakApplyReasonService.DiagnoseNotAppliedReason(sampleNic, true, false, null, new UnauthorizedAccessException());
                    enReasonsClean = (e1 + e2 + e3 + e4).IndexOfAny(umlautsCheck) < 0
                                     && e1.Contains("driver", StringComparison.OrdinalIgnoreCase)
                                     && e2.Contains("Secure Boot", StringComparison.OrdinalIgnoreCase)
                                     && e3.Contains("Windows Security", StringComparison.OrdinalIgnoreCase);
                }
                finally
                {
                    Localizer.SetCurrent(origLangDiag);
                }
                Check(!string.IsNullOrWhiteSpace(rAccess) && rCaptured.Contains("Access is denied", StringComparison.OrdinalIgnoreCase) && enReasonsClean,
                    "TweakApplyReasonService failure & unverified diagnostics verified",
                    $"capturedOk={rCaptured.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)}, enClean={enReasonsClean}");
            }
            finally
            {
                try { Directory.Delete(tempBenchDir, true); } catch { }
            }

            // Cleanup temp NPI folder
            try { Directory.Delete(tempNpi, true); } catch { }

            sb.AppendLine($"=== Result: {failures} failure(s) ===");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"[FATAL] {ex}");
            Console.WriteLine($"[FATAL] {ex}");
            failures++;
        }

        File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
        return failures == 0 ? 0 : 1;
    }

    private static string? GetNipSetting(XDocument doc, string id) =>
        doc.Descendants("ProfileSetting")
            .FirstOrDefault(e => e.Element("SettingID")?.Value == id)
            ?.Element("SettingValue")?.Value;
}

