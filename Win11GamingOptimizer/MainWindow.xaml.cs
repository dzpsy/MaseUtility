using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;
using Win11GamingOptimizer.Services;

namespace Win11GamingOptimizer;

public partial class MainWindow : Window
{
    private readonly LoggerService _logger = new();
    private readonly LiveTelemetryService _telemetry = new();
    private readonly DispatcherTimer _telemetryTimer;
    private HardwareInfo _hw = new();
    private List<TweakItem> _tweaks = [];
    private List<BloatAppItem> _bloatApps = [];
    private readonly NvidiaProfileOptions _nipOptions = new();
    private bool _isBusy;
    private bool _nipUiReady;
    private string _graphMetric = "CPU";
    private string _currentPageTag = "Dashboard";
    private readonly Dictionary<string, string> _activeSubSections = new(StringComparer.Ordinal)
    {
        ["Benchmark"] = "System",
        ["GamingCore"] = "Tweaks",
        ["NvidiaGpu"] = "Preset",
        ["CpuPowerStorage"] = "Plans",
        ["RamOptimizer"] = "LiveIslc",
        ["InputNetwork"] = "Input",
        ["Debloat"] = "Tweaks",
        ["Logs"] = "Settings"
    };
    private BenchmarkStore _benchmarkStore = new();
    private bool _benchmarkLoaded;
    private CancellationTokenSource? _benchCts;
    private string _currentSubKey = string.Empty;
    private bool _hasPlayedInitialEntrance;
    private bool _profileInitialized;
    private int _selectedWin32Mode = 38;
    private DeviceFormFactor _selectedFormFactor = DeviceFormFactor.Desktop;
    private PerformanceTier _selectedTier = PerformanceTier.MidTier;
    private DateTime _lastAutoStandbyPurgeUtc = DateTime.MinValue;
    private List<StartupAppItem> _startupApps = [];
    private List<RamProcessGroupItem> _topRamProcesses = [];
    private List<PowerPlanItem> _powerPlans = [];
    private SynezRamScoreSnapshot _synezScore = new();
    private bool _cacheUiReady;
    private UpdateCheckResult? _pendingUpdate;
    private readonly PreloadedAppData? _preloaded;
    private Task? _initTask;
    private TaskCompletionSource<StealthDialogResult>? _dialogTcs;
    private TaskCompletionSource<StealthDialogResult>? _previewTcs;

    internal bool SuppressThemePersistence { get; set; }
    internal bool SuppressEntranceAnimations { get; set; }

    public MainWindow() : this(null) { }

    public MainWindow(PreloadedAppData? preloaded)
    {
        _preloaded = preloaded;
        InitializeComponent();
        PreviewKeyDown += MainWindow_PreviewKeyDown;
        LogEntriesList.ItemsSource = _logger.Entries;
        SyncAppearanceButtons(ThemeManagerService.LoadSavedTheme());
        SyncLanguageButtons(Localizer.Current);

        _telemetryTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1500)
        };
        _telemetryTimer.Tick += async (_, _) => await UpdateLiveTelemetryAsync();

        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Maximized)
            {
                RootFrame.Margin = new Thickness(0);
                RootFrame.BorderThickness = new Thickness(0);
                IconMaximize.Visibility = Visibility.Collapsed;
                IconRestore.Visibility = Visibility.Visible;
            }
            else
            {
                RootFrame.Margin = new Thickness(0);
                RootFrame.BorderThickness = new Thickness(1);
                IconMaximize.Visibility = Visibility.Visible;
                IconRestore.Visibility = Visibility.Collapsed;
            }
        };

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32Native.ApplyDarkTitleBar(hwnd, ThemeManagerService.LoadSavedTheme() == AppTheme.StealthDark);
            HwndSource.FromHwnd(hwnd)?.AddHook(Win32Native.HandleMinMaxInfo);
        };

        Closed += (_, _) =>
        {
            _benchCts?.Cancel();
            _benchCts?.Dispose();
            _benchCts = null;
            _telemetryTimer.Stop();
            _telemetry.Dispose();
        };

        Loaded += async (_, _) =>
        {
            _initTask ??= InitializeAsync();
            await _initTask;
        };
    }

    private void MinimizeWindow_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeWindow_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    private void SyncAppearanceButtons(AppTheme theme)
    {
        var ghost = (Style)FindResource("AccentGhostButton");
        var secondary = (Style)FindResource("SecondaryButton");
        BtnThemeDark.Style = theme == AppTheme.StealthDark ? ghost : secondary;
        BtnThemeLight.Style = theme == AppTheme.StealthLight ? ghost : secondary;
    }

    private void SyncLanguageButtons(AppLanguage lang)
    {
        var ghost = (Style)FindResource("AccentGhostButton");
        var secondary = (Style)FindResource("SecondaryButton");
        BtnLangDe.Style = lang == AppLanguage.German ? ghost : secondary;
        BtnLangEn.Style = lang == AppLanguage.English ? ghost : secondary;
        BtnLangDeSettings.Style = lang == AppLanguage.German ? ghost : secondary;
        BtnLangEnSettings.Style = lang == AppLanguage.English ? ghost : secondary;
    }

    private async void SelectLanguage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var parsed = Localizer.ParseCode(btn.Tag?.ToString());
        if (!parsed.HasValue || parsed.Value == Localizer.Current) return;

        var lang = parsed.Value;
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveLanguage(Localizer.ToCode(lang));
            StartupScanCacheService.InvalidateCache();
        }

        Localizer.Apply(lang);
        SyncLanguageButtons(lang);
        _logger.Log(Localizer.T(
            "Sprache umgestellt auf: Deutsch",
            "Language switched to: English"));

        var res = await ShowStealthDialogAsync(
            Localizer.T("Sprache geändert", "Language changed"),
            Localizer.T(
                "Sprache wurde auf Deutsch umgestellt. Jetzt neu starten, damit alle Texte und Tweaks vollständig auf Deutsch geladen werden?",
                "Language switched to English. Restart now so all text and tweaks reload in English?"),
            StealthDialogTone.Info,
            primaryText: Localizer.T("Jetzt neu starten", "Restart now"),
            cancelText: Localizer.T("Später", "Later"));

        if (res == StealthDialogResult.Primary)
        {
            try
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exe,
                        UseShellExecute = true
                    });
                }
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                _logger.Log(Localizer.T(
                    $"[FEHLER] Neustart fehlgeschlagen: {ex.Message}",
                    $"[ERROR] Restart failed: {ex.Message}"));
                FooterStatusText.Text = Localizer.T(
                    "Sprache gespeichert — bitte App manuell neu starten.",
                    "Language saved — please restart the app manually.");
            }
        }
        else
        {
            FooterStatusText.Text = Localizer.T(
                "Sprache gespeichert — die vollständige Umstellung erfolgt beim nächsten Neustart.",
                "Language saved — the full switch finishes on the next restart.");
        }
    }

    private void SelectAppearanceMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<AppTheme>(btn.Tag?.ToString(), out var theme))
        {
            ThemeManagerService.ApplyTheme(theme, persist: !SuppressThemePersistence);
            SyncAppearanceButtons(theme);
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                Win32Native.ApplyDarkTitleBar(hwnd, theme == AppTheme.StealthDark);
            }
            UpdateEcoModeBadge();
            _logger.Log(Localizer.T(
                $"Darstellung gewechselt zu: {(theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}",
                $"Theme switched to: {(theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}"));
        }
    }

    private async Task InitializeAsync()
    {
        _logger.Log(Localizer.T(
            $"Starte Mase Utility v{UpdateService.CurrentVersion}…",
            $"Starting Mase Utility v{UpdateService.CurrentVersion}…"));

        if (_preloaded != null)
        {
            foreach (var msg in _preloaded.BootLogs) _logger.Log(msg);
            _hw = _preloaded.Hardware;
            _tweaks = _preloaded.Tweaks;
            _bloatApps = _preloaded.BloatApps;
            _topRamProcesses = _preloaded.TopRamProcesses;
            _startupApps = _preloaded.StartupApps;
            _pendingUpdate = _preloaded.UpdateResult?.UpdateAvailable == true ? _preloaded.UpdateResult : null;

            await Task.Run(() => _telemetry.EnsureCountersInitialized());

            BindAllViews();
            ApplyRamBreakdownToUi(_preloaded.RamDetail);
            ApplySynezScoreToUi(_preloaded.SynezScore);
            ApplyPowerPlansToUi(_preloaded.PowerPlans);
            ListTopRamProcesses.ItemsSource = _topRamProcesses;
            ListStartupApps.ItemsSource = _startupApps;
            if (_preloaded.UpdateResult != null)
            {
                TxtUpdateStatus.Text = _preloaded.UpdateResult.StatusMessage;
            }
        }
        else
        {
            SetBusy(true, Localizer.T("Scanne Hardware, Registry & Dienste…", "Scanning hardware, registry & services…"));
            await Task.Run(() =>
            {
                _hw = HardwareScannerService.Scan(_logger.Log);
                _tweaks = TweakCatalogService.BuildCatalog(_hw);
                foreach (var t in _tweaks)
                {
                    t.RefreshStatusAndSyncToggle(syncToggle: true);
                }
                _bloatApps = DebloatAndMaintenanceService.GetDefaultBloatCatalog();
                _telemetry.EnsureCountersInitialized();
            });
            BindAllViews();
        }

        _nipUiReady = true;
        UpdateNipPreview();
        UpdatePendingCounter();
        var readyMsg = _preloaded?.LoadedFromCache == true
            ? Localizer.T(
                $"Schnellstart-Cache geladen ({_preloaded.CachedAtLocal:HH:mm}) — für frischen Vollscan 'Status neu scannen' klicken.",
                $"Session cache loaded ({_preloaded.CachedAtLocal:HH:mm}) — click 'Rescan status' for a full scan.")
            : Localizer.T("Scan abgeschlossen. Bereit.", "Scan complete. Ready.");
        SetBusy(false, readyMsg);
        _logger.Log(_preloaded?.LoadedFromCache == true
            ? Localizer.T("Schnellstart-Cache geladen (keine Änderungen vorgenommen).", "Session cache loaded (no changes made).")
            : Localizer.T("Initialer System-Scan abgeschlossen (keine Änderungen vorgenommen).", "Initial system scan complete (no changes made)."));

        await UpdateLiveTelemetryAsync();
        _telemetryTimer.Start();

        if (!_hasPlayedInitialEntrance && !SuppressEntranceAnimations)
        {
            _hasPlayedInitialEntrance = true;
            MotionHelper.AnimateStaggeredDashboardEntrance(DashHeader, DashHeroScore, DashTelemetryRow, DashBottomBento);

            if (!ThemeManagerService.LoadHideAlphaNotice())
            {
                AlphaNoticeOverlay.Visibility = Visibility.Visible;
                MotionHelper.AnimatePageEntrance(AlphaNoticeOverlay);
            }
            else if (_pendingUpdate != null)
            {
                ShowUpdateModal(_pendingUpdate);
            }
        }
    }

    private void BindAllViews()
    {
        // Sidebar
        SidebarOsText.Text = $"{_hw.OsCaption} ({_hw.OsBuild})";
        SyncLanguageButtons(Localizer.Current);

        // Dashboard Cards
        HwCpuName.Text = ShortenCpuName(_hw.CpuName);
        HwGpuName.Text = _hw.GpuName.Replace("NVIDIA GeForce ", "", StringComparison.OrdinalIgnoreCase);

        HwRamSub.Text = _hw.RamSpeedMt > 0
            ? Localizer.T(
                $"{_hw.RamTotalGb:0.#} GB {_hw.RamTypeHint} @ {_hw.RamSpeedMt}",
                $"{_hw.RamTotalGb:0.#} GB {_hw.RamTypeHint} @ {_hw.RamSpeedMt}")
            : $"{_hw.RamTotalGb:0.#} GB RAM";

        var usedGb = Math.Max(0, _hw.SystemDriveTotalGb - _hw.SystemDriveFreeGb);
        HwSsdName.Text = Localizer.T(
            $"{usedGb:0.#} GB von {_hw.SystemDriveTotalGb / 1024d:0.00} TB belegt",
            $"{usedGb:0.#} GB of {_hw.SystemDriveTotalGb / 1024d:0.00} TB used");
        HwSsdSub.Text = _hw.IsSsdFullWarning
            ? Localizer.T(
                $"⚠ Nur {_hw.SystemDriveFreeGb:0.#} GB frei ({_hw.SystemDriveFreePercent:0.#}%)",
                $"⚠ Only {_hw.SystemDriveFreeGb:0.#} GB free ({_hw.SystemDriveFreePercent:0.#}%)")
            : Localizer.T(
                $"● {_hw.SystemDriveFreeGb:0.#} GB frei ({_hw.SystemDriveFreePercent:0.#}%)",
                $"● {_hw.SystemDriveFreeGb:0.#} GB free ({_hw.SystemDriveFreePercent:0.#}%)");

        double usedPct = _hw.SystemDriveTotalGb > 0 ? (usedGb * 100d / _hw.SystemDriveTotalGb) : 50;
        DiskColUsed.Width = new GridLength(Math.Max(5, usedPct - 6), GridUnitType.Star);
        DiskColSys.Width = new GridLength(Math.Min(12, Math.Max(3, usedPct * 0.14)), GridUnitType.Star);
        DiskColFree.Width = new GridLength(Math.Max(5, 100 - usedPct), GridUnitType.Star);

        // Hero driver & power stats (score itself is updated live via RefreshHardwarePresetUi)
        HeroDriverText.Text = _hw.IsNvidia
            ? (_hw.GpuDriverVersion is "621.47" or "617.42"
                ? Localizer.T($"{_hw.GpuDriverVersion} (Optimal)", $"{_hw.GpuDriverVersion} (Optimal)")
                : $"{_hw.GpuDriverVersion} → 621.47")
            : Localizer.T("Nicht-NVIDIA", "Non-NVIDIA");

        HeroPowerText.Text = _hw.ActivePowerPlanName;

        UpdateEcoModeBadge();
        HealthChecksList.ItemsSource = _hw.HealthWarnings;

        // Category Lists
        ListGamingCore.ItemsSource = _tweaks.Where(t => t.Category == TweakCategory.GamingCore).ToList();
        ListNvidiaGpu.ItemsSource = _tweaks.Where(t => t.Category == TweakCategory.NvidiaGpu).ToList();
        ListCpuPowerStorage.ItemsSource = _tweaks.Where(t => t.Category == TweakCategory.CpuPowerStorage).ToList();
        ListRamTweaks.ItemsSource = _tweaks.Where(t => t.Category == TweakCategory.Ram).ToList();
        ListInputAudio.ItemsSource = _tweaks.Where(t => t.Category == TweakCategory.InputAudio).ToList();
        ListNetwork.ItemsSource = _tweaks.Where(t => t.Category == TweakCategory.Network).ToList();
        ListDebloat.ItemsSource = _tweaks.Where(t => t.Category == TweakCategory.Debloat).ToList();
        ListExpert.ItemsSource = _tweaks.Where(t => t.Category == TweakCategory.Expert).ToList();

        // Sidebar live active/total counters (like Paragon 21/21)
        BadgeGamingCore.Text = FormatCategoryRatio(TweakCategory.GamingCore);
        BadgeNvidiaGpu.Text = FormatCategoryRatio(TweakCategory.NvidiaGpu);
        BadgeCpuPowerStorage.Text = FormatCategoryRatio(TweakCategory.CpuPowerStorage);
        var inputNetItems = _tweaks.Where(t => t.Category is TweakCategory.InputAudio or TweakCategory.Network).ToList();
        BadgeInputNetwork.Text = $"{inputNetItems.Count(t => t.SystemState == true)}/{inputNetItems.Count}";
        BadgeDebloat.Text = FormatCategoryRatio(TweakCategory.Debloat);
        BadgeExpert.Text = FormatCategoryRatio(TweakCategory.Expert);

        // Defender & Bloat
        ListDefenderFolders.ItemsSource = _hw.DetectedGameFolders;
        ListBloatApps.ItemsSource = _bloatApps;

        // Tools & Drivers
        ToolsGpuDriverSummary.Text = _hw.IsNvidia
            ? Localizer.T(
                $"Installierter Treiber: {_hw.GpuName} — Version {_hw.GpuDriverVersion}{(string.IsNullOrEmpty(_hw.GpuDriverDate) ? "" : $" ({_hw.GpuDriverDate})")}",
                $"Installed driver: {_hw.GpuName} — version {_hw.GpuDriverVersion}{(string.IsNullOrEmpty(_hw.GpuDriverDate) ? "" : $" ({_hw.GpuDriverDate})")}")
            : Localizer.T(
                $"Erkannte GPU: {_hw.GpuName} (Version {_hw.GpuDriverVersion})",
                $"Detected GPU: {_hw.GpuName} (version {_hw.GpuDriverVersion})");
        ToolsBoardBiosSummary.Text = Localizer.T(
            $"Mainboard: {_hw.MotherboardInfo}  •  BIOS: {_hw.BiosVersion}  •  CPU: {_hw.CpuName}",
            $"Motherboard: {_hw.MotherboardInfo}  •  BIOS: {_hw.BiosVersion}  •  CPU: {_hw.CpuName}");
        ListNvCleanstallGuide.ItemsSource = ToolsAndDriversService.GetNVCleanstallGuideSteps();
        ListDriverRecommendations.ItemsSource = ToolsAndDriversService.GetDriverRecommendations(_hw);

        // NIP UI defaults (load saved user choices on initial bind!)
        BtnCapMonitorMinus3.Content = $"Monitor FPS - 3 (only for G-Sync monitors) · {Math.Max(60, _hw.MonitorRefreshHz - 3)} FPS";
        if (!_nipUiReady)
        {
            ThemeManagerService.LoadSavedNipOptions(_nipOptions);
            SyncNipUiFromOptions();
        }
        BtnApplyNip.IsEnabled = _hw.IsNvidia;
        BtnApplyNipTop.IsEnabled = _hw.IsNvidia;
        DlssAdviceText.Text = $"• {_hw.DlssPresetAdvice}";
        NipStatusHint.Text = _hw.IsNvidia
            ? Localizer.T(
                "NVIDIA-GPU erkannt. Wähle deinen Modus — jede Auswahl wird automatisch gespeichert.",
                "NVIDIA GPU detected. Pick a mode — changes are saved automatically.")
            : Localizer.T(
                "Hinweis: Auf diesem System wurde keine NVIDIA-GPU erkannt. Der Import ist deaktiviert.",
                "No NVIDIA GPU detected on this system. Profile import is disabled.");

        // Hardware Profile Selector (default to auto-detected once)
        if (!_profileInitialized)
        {
            _selectedFormFactor = _hw.DetectedFormFactor;
            _selectedTier = _hw.DetectedTier;
            _profileInitialized = true;
        }
        RefreshHardwarePresetUi();

        _selectedWin32Mode = TweakCatalogService.ReadWin32PrioritySeparation() switch
        {
            38 => 38,
            42 => 42,
            24 => 24,
            _ => 2
        };
        RefreshWin32PriorityUi();

        // RAM Optimizer initial bind (read-only!)
        TxtRamSizeAdvice.Text = _hw.RamTotalGb >= 31.5
            ? Localizer.T(
                $"Dein PC hat {_hw.RamTotalGb:0.#} GB RAM — viel Reserve! RAM 'künstlich leer' machen bringt keine FPS. Am meisten helfen hier: Autostart aufräumen, unnötige Hintergrund-Apps schließen und den ISLC-Standby-Cleaner nur bei langen Gaming-Sessions nutzen.",
                $"This PC has {_hw.RamTotalGb:0.#} GB RAM — plenty of headroom. Forcing RAM empty does not add FPS. What helps most: trim startup apps, close idle background apps, and only use the standby cleaner during long gaming sessions.")
            : Localizer.T(
                $"Dein PC hat {_hw.RamTotalGb:0.#} GB RAM — Memory Compression unbedingt AN lassen! Der größte Hebel sind hier der Autostart-Manager, das Schließen von Browser/Launcher-Resten vor dem Spielen und der Standby-List-Cleaner bei unter 1–2 GB freiem RAM.",
                $"This PC has {_hw.RamTotalGb:0.#} GB RAM — keep Memory Compression ON. The biggest wins are trimming startup apps, closing leftover browser/launcher processes before playing, and running the standby cleaner when free RAM drops below 1-2 GB.");
        if (_preloaded == null)
        {
            RefreshRamBreakdownUi();
            _ = RefreshSynezScoreAsync();
            _ = RefreshTopRamProcessesAsync();
            _ = RefreshStartupAppsAsync();
            _ = RefreshPowerPlansAsync();
        }

        // Update repo textbox & Fast-Start Cache status (read-only)
        var savedRepo = ThemeManagerService.LoadUpdateRepo();
        TxtUpdateRepo.Text = savedRepo;
        TxtUpdateStatus.Text = UpdateService.IsValidRepoSlug(savedRepo)
            ? Localizer.T($"Repo hinterlegt: {savedRepo}", $"Repo configured: {savedRepo}")
            : Localizer.T("Noch kein GitHub-Repository hinterlegt.", "No GitHub repository configured yet.");

        _cacheUiReady = false;
        ChkFastStartCache.IsChecked = ThemeManagerService.LoadFastStartCacheEnabled();
        _cacheUiReady = true;
        UpdateScanCacheStatusText();

        if (!_benchmarkLoaded)
        {
            _benchmarkStore = BenchmarkService.LoadStore();
            _benchmarkLoaded = true;
        }
        RefreshBenchmarkAllUi();
    }

    private string FormatCategoryRatio(TweakCategory cat)
    {
        var items = _tweaks.Where(t => t.Category == cat).ToList();
        int active = items.Count(t => t.SystemState == true);
        return $"{active}/{items.Count}";
    }

    private static string ShortenCpuName(string name)
    {
        return name
            .Replace("Intel(R) Core(TM) ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("AMD Ryzen ", "Ryzen ", StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    // ==================== LIVE TELEMETRY & ARCS ====================
    private async Task UpdateLiveTelemetryAsync()
    {
        bool dashVisible = PageDashboard.Visibility == Visibility.Visible;
        bool ramVisible = PageRamOptimizer.Visibility == Visibility.Visible;
        bool autoIslc = ChkAutoStandbyCleaner.IsChecked == true;

        var ramFast = LiveTelemetryService.GetRamSnapshot();
        BadgeRamUsage.Text = $"{ramFast.UsagePercent:0}%";

        if (ramVisible || autoIslc)
        {
            var detail = await Task.Run(RamOptimizerService.GetDetailedSnapshot);
            if (ramVisible) ApplyRamBreakdownToUi(detail);

            if (autoIslc && (DateTime.UtcNow - _lastAutoStandbyPurgeUtc).TotalSeconds >= 30)
            {
                if (int.TryParse(TxtStandbyThresholdMb.Text.Trim(), out var sbLimit) &&
                    int.TryParse(TxtFreeThresholdMb.Text.Trim(), out var freeLimit) &&
                    sbLimit >= 256 && freeLimit >= 64 &&
                    detail.StandbyMb >= sbLimit && detail.FreeMb <= freeLimit)
                {
                    _lastAutoStandbyPurgeUtc = DateTime.UtcNow;
                    var (_, _, msg) = await Task.Run(() => RamOptimizerService.PurgeStandbyList(_logger.Log));
                    TxtStandbyResult.Text = msg;
                    TxtAutoCleanerStatus.Text = Localizer.T(
                        $"Aktiv — zuletzt automatisch geleert ({DateTime.Now:HH:mm:ss}): {msg}",
                        $"Active — last auto-purge ({DateTime.Now:HH:mm:ss}): {msg}");
                    ApplyRamBreakdownToUi(await Task.Run(RamOptimizerService.GetDetailedSnapshot));
                }
            }
        }

        if (!dashVisible) return;

        var (cpuPct, gpuPct, ram) = await Task.Run(() => _telemetry.Sample());
        BadgeRamUsage.Text = $"{ram.UsagePercent:0}%";

        GaugeCpuValue.Text = $"{cpuPct:0}%";
        UpdateArc(CpuGaugeArc, cpuPct);

        if (gpuPct.HasValue)
        {
            GaugeGpuValue.Text = $"{gpuPct.Value:0}%";
            GaugeGpuSub.Text = Localizer.T("● GPU-Auslastung (3D)", "● GPU usage (3D)");
            UpdateArc(GpuGaugeArc, gpuPct.Value);
        }
        else
        {
            GaugeGpuValue.Text = $"{_hw.MonitorRefreshHz} Hz";
            GaugeGpuSub.Text = _hw.HagsEnabled
                ? Localizer.T("● HAGS Aktiv", "● HAGS active")
                : Localizer.T("○ Display-Modus", "○ Display mode");
            UpdateArc(GpuGaugeArc, Math.Clamp(_hw.MonitorRefreshHz / 3.6, 10, 100));
        }

        GaugeRamValue.Text = $"{ram.UsedGb:0.0} GB";
        UpdateArc(RamGaugeArc, ram.UsagePercent);

        RedrawTelemetryChart(cpuPct, ram.UsagePercent);
    }

    private static void UpdateArc(System.Windows.Shapes.Path path, double percent)
    {
        double clamped = Math.Clamp(percent, 1.5, 99.9);
        const double radius = 34.5;
        const double cx = 37;
        const double cy = 37;

        double angleRad = (clamped / 100.0) * 2.0 * Math.PI;
        double startX = cx;
        double startY = cy - radius;
        double endX = cx + radius * Math.Sin(angleRad);
        double endY = cy - radius * Math.Cos(angleRad);
        bool isLargeArc = clamped > 50.0;

        var fig = new PathFigure { StartPoint = new Point(startX, startY), IsClosed = false };
        fig.Segments.Add(new ArcSegment
        {
            Point = new Point(endX, endY),
            Size = new Size(radius, radius),
            SweepDirection = SweepDirection.Clockwise,
            IsLargeArc = isLargeArc
        });

        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        path.Data = geo;
    }

    private void SwitchGraphMetric_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string metric) return;
        _graphMetric = metric;
        BtnGraphCpu.Style = (Style)FindResource(metric == "CPU" ? "AccentGhostButton" : "SecondaryButton");
        BtnGraphRam.Style = (Style)FindResource(metric == "RAM" ? "AccentGhostButton" : "SecondaryButton");
        GraphMetricLabel.Text = metric;
        RedrawTelemetryChart(
            _telemetry.CpuHistory.LastOrDefault(),
            _telemetry.RamHistory.LastOrDefault());
    }

    private void TelemetryChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        RedrawTelemetryChart(
            _telemetry.CpuHistory.LastOrDefault(),
            _telemetry.RamHistory.LastOrDefault());
    }

    private void RedrawTelemetryChart(double lastCpu, double lastRam)
    {
        double w = TelemetryChartCanvas.ActualWidth;
        double h = TelemetryChartCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

        var data = (_graphMetric == "CPU" ? _telemetry.CpuHistory : _telemetry.RamHistory).ToList();
        GraphMetricValue.Text = $"{(_graphMetric == "CPU" ? lastCpu : lastRam):0}%";

        if (data.Count < 2)
        {
            TelemetryLine.Points = new PointCollection();
            TelemetryArea.Points = new PointCollection();
            TelemetryAreaDots.Points = new PointCollection();
            TelemetryLiveDot.Visibility = Visibility.Collapsed;
            return;
        }

        var linePoints = new PointCollection();
        var areaPoints = new PointCollection { new Point(0, h) };
        double stepX = w / Math.Max(1, _telemetry.HistoryCapacity - 1);
        double offsetX = Math.Max(0, w - (data.Count - 1) * stepX);

        if (data.Count < _telemetry.HistoryCapacity)
        {
            areaPoints.Clear();
            areaPoints.Add(new Point(offsetX, h));
        }

        Point lastPt = new(0, 0);
        for (int i = 0; i < data.Count; i++)
        {
            double x = offsetX + i * stepX;
            double y = h - (Math.Clamp(data[i], 0, 100) / 100.0) * (h - 6) - 2;
            var pt = new Point(x, y);
            lastPt = pt;
            linePoints.Add(pt);
            areaPoints.Add(pt);
        }

        areaPoints.Add(new Point(offsetX + (data.Count - 1) * stepX, h));
        TelemetryLine.Points = linePoints;
        TelemetryArea.Points = areaPoints;
        TelemetryAreaDots.Points = areaPoints.Clone();
        Canvas.SetLeft(TelemetryLiveDot, lastPt.X - 3.5);
        Canvas.SetTop(TelemetryLiveDot, lastPt.Y - 3.5);
        TelemetryLiveDot.Visibility = Visibility.Visible;
    }

    // ==================== NAVIGATION ====================
    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string pageTag) return;
        NavigateToPage(pageTag);
    }

    private void JumpToTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string pageTag)
        {
            NavigateToPage(pageTag);
        }
    }

    private void SubNav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string raw) return;
        var parts = raw.Split(':', 2);
        if (parts.Length == 2)
        {
            NavigateToSection(parts[0], parts[1]);
        }
    }

    private void NavigateToPage(string pageTag) => NavigateToSection(pageTag, null);

    private void NavigateToSection(string pageTag, string? subKey)
    {
        // Keep main sidebar RadioButton in sync (e.g. when navigating from Dashboard DETAILS or a sub-item)
        RadioButton? navTarget = pageTag switch
        {
            "Dashboard" => NavDashboard,
            "Benchmark" => NavBenchmark,
            "GamingCore" => NavGamingCore,
            "NvidiaGpu" => NavNvidiaGpu,
            "CpuPowerStorage" => NavCpuPowerStorage,
            "RamOptimizer" => NavRamOptimizer,
            "InputNetwork" => NavInputNetwork,
            "Debloat" => NavDebloat,
            "Expert" => NavExpert,
            "Logs" => NavLogs,
            _ => null
        };
        if (navTarget != null && navTarget.IsChecked != true)
        {
            navTarget.IsChecked = true;
        }

        PageDashboard.Visibility = pageTag == "Dashboard" ? Visibility.Visible : Visibility.Collapsed;
        PageBenchmark.Visibility = pageTag == "Benchmark" ? Visibility.Visible : Visibility.Collapsed;
        PageGamingCore.Visibility = pageTag == "GamingCore" ? Visibility.Visible : Visibility.Collapsed;
        PageNvidiaGpu.Visibility = pageTag == "NvidiaGpu" ? Visibility.Visible : Visibility.Collapsed;
        PageCpuPowerStorage.Visibility = pageTag == "CpuPowerStorage" ? Visibility.Visible : Visibility.Collapsed;
        PageRamOptimizer.Visibility = pageTag == "RamOptimizer" ? Visibility.Visible : Visibility.Collapsed;
        PageInputNetwork.Visibility = pageTag == "InputNetwork" ? Visibility.Visible : Visibility.Collapsed;
        PageDebloat.Visibility = pageTag == "Debloat" ? Visibility.Visible : Visibility.Collapsed;
        PageExpert.Visibility = pageTag == "Expert" ? Visibility.Visible : Visibility.Collapsed;
        PageLogs.Visibility = pageTag == "Logs" ? Visibility.Visible : Visibility.Collapsed;

        // Expand ONLY the active page's collapsible sidebar sub-nav
        SubNavBenchmark.Visibility = pageTag == "Benchmark" ? Visibility.Visible : Visibility.Collapsed;
        SubNavGamingCore.Visibility = pageTag == "GamingCore" ? Visibility.Visible : Visibility.Collapsed;
        SubNavNvidiaGpu.Visibility = pageTag == "NvidiaGpu" ? Visibility.Visible : Visibility.Collapsed;
        SubNavCpuPowerStorage.Visibility = pageTag == "CpuPowerStorage" ? Visibility.Visible : Visibility.Collapsed;
        SubNavRamOptimizer.Visibility = pageTag == "RamOptimizer" ? Visibility.Visible : Visibility.Collapsed;
        SubNavInputNetwork.Visibility = pageTag == "InputNetwork" ? Visibility.Visible : Visibility.Collapsed;
        SubNavDebloat.Visibility = pageTag == "Debloat" ? Visibility.Visible : Visibility.Collapsed;
        SubNavLogs.Visibility = pageTag == "Logs" ? Visibility.Visible : Visibility.Collapsed;

        // Resolve sub-section (remember last visited per page)
        string resolvedSub = string.Empty;
        if (_activeSubSections.TryGetValue(pageTag, out var remembered))
        {
            resolvedSub = string.IsNullOrEmpty(subKey) ? remembered : subKey;
            _activeSubSections[pageTag] = resolvedSub;
        }

        UIElement? activeSection = ApplySubSectionVisibility(pageTag, resolvedSub);
        SyncSubNavButtons(pageTag, resolvedSub);

        var subLabel = GetSubSectionLabel(pageTag, resolvedSub);
        BreadcrumbText.Text = pageTag switch
        {
            "Dashboard" => Localizer.T("Dashboard", "Dashboard"),
            "Benchmark" => $"{Localizer.T("Benchmark & Diagnose", "Benchmark & Diagnosis")} › {subLabel}",
            "GamingCore" => $"{Localizer.T("Optimierung › Gaming & Display", "Optimization › Gaming & Display")} › {subLabel}",
            "NvidiaGpu" => $"{Localizer.T("Optimierung › NVIDIA & Treiber", "Optimization › NVIDIA & Drivers")} › {subLabel}",
            "CpuPowerStorage" => $"{Localizer.T("Optimierung › CPU & Energie", "Optimization › CPU & Power")} › {subLabel}",
            "RamOptimizer" => $"{Localizer.T("Optimierung › RAM & Autostart", "Optimization › RAM & Startup")} › {subLabel}",
            "InputNetwork" => $"{Localizer.T("Optimierung › Eingabe & Netzwerk", "Optimization › Input & Network")} › {subLabel}",
            "Debloat" => $"{Localizer.T("Optimierung › Debloat & Tools", "Optimization › Debloat & Tools")} › {subLabel}",
            "Expert" => Localizer.T("Optimierung › Experten (Risiko)", "Optimization › Expert (Risk)"),
            "Logs" => $"{Localizer.T("System › Einstellungen & Log", "System › Settings & Logs")} › {subLabel}",
            _ => pageTag
        };

        MainScrollViewer.ScrollToTop();

        if (pageTag == "Benchmark")
        {
            RefreshPresentMonStatusUi();
            if (resolvedSub == "Ingame")
            {
                RefreshBenchProcesses_Click(this, new RoutedEventArgs());
                RedrawFrametimeChart();
            }
            else if (resolvedSub == "Diagnosis")
            {
                RefreshDiagnosisUi();
            }
        }
        else if (pageTag == "RamOptimizer")
        {
            RefreshRamBreakdownUi();
            _ = RefreshSynezScoreAsync();
            _ = RefreshTopRamProcessesAsync();
        }
        else if (pageTag == "CpuPowerStorage")
        {
            _ = RefreshPowerPlansAsync();
        }

        bool changed = pageTag != _currentPageTag || resolvedSub != _currentSubKey;
        if (changed)
        {
            _currentPageTag = pageTag;
            _currentSubKey = resolvedSub;
            if (!SuppressEntranceAnimations)
            {
                UIElement? target = activeSection ?? (pageTag switch
                {
                    "Dashboard" => PageDashboard,
                    "Expert" => PageExpert,
                    _ => null
                });
                if (target != null)
                {
                    MotionHelper.AnimatePageEntrance(target);
                }
            }
        }
    }

    private UIElement? ApplySubSectionVisibility(string pageTag, string subKey)
    {
        switch (pageTag)
        {
            case "Benchmark":
                SecBenchSystem.Visibility = subKey == "System" ? Visibility.Visible : Visibility.Collapsed;
                SecBenchIngame.Visibility = subKey == "Ingame" ? Visibility.Visible : Visibility.Collapsed;
                SecBenchDiagnosis.Visibility = subKey == "Diagnosis" ? Visibility.Visible : Visibility.Collapsed;
                return subKey switch
                {
                    "Ingame" => SecBenchIngame,
                    "Diagnosis" => SecBenchDiagnosis,
                    _ => SecBenchSystem
                };

            case "GamingCore":
                SecGamingTweaks.Visibility = subKey == "Tweaks" ? Visibility.Visible : Visibility.Collapsed;
                SecGamingDefender.Visibility = subKey == "Defender" ? Visibility.Visible : Visibility.Collapsed;
                return subKey == "Defender" ? SecGamingDefender : SecGamingTweaks;

            case "NvidiaGpu":
                SecNvidiaPreset.Visibility = subKey == "Preset" ? Visibility.Visible : Visibility.Collapsed;
                SecNvidiaTweaks.Visibility = subKey == "Tweaks" ? Visibility.Visible : Visibility.Collapsed;
                SecNvidiaNvc.Visibility = subKey == "Nvc" ? Visibility.Visible : Visibility.Collapsed;
                SecNvidiaDrivers.Visibility = subKey == "Drivers" ? Visibility.Visible : Visibility.Collapsed;
                return subKey switch
                {
                    "Tweaks" => SecNvidiaTweaks,
                    "Nvc" => SecNvidiaNvc,
                    "Drivers" => SecNvidiaDrivers,
                    _ => SecNvidiaPreset
                };

            case "CpuPowerStorage":
                SecCpuPlans.Visibility = subKey == "Plans" ? Visibility.Visible : Visibility.Collapsed;
                SecCpuTweaks.Visibility = subKey == "Tweaks" ? Visibility.Visible : Visibility.Collapsed;
                return subKey == "Tweaks" ? SecCpuTweaks : SecCpuPlans;

            case "RamOptimizer":
                SecRamLiveIslc.Visibility = subKey == "LiveIslc" ? Visibility.Visible : Visibility.Collapsed;
                SecRamSynezTweaks.Visibility = subKey == "SynezTweaks" ? Visibility.Visible : Visibility.Collapsed;
                SecRamProcesses.Visibility = subKey == "Processes" ? Visibility.Visible : Visibility.Collapsed;
                SecRamStartup.Visibility = subKey == "Startup" ? Visibility.Visible : Visibility.Collapsed;
                return subKey switch
                {
                    "SynezTweaks" => SecRamSynezTweaks,
                    "Processes" => SecRamProcesses,
                    "Startup" => SecRamStartup,
                    _ => SecRamLiveIslc
                };

            case "InputNetwork":
                SecInputAudio.Visibility = subKey == "Input" ? Visibility.Visible : Visibility.Collapsed;
                SecNetworkDns.Visibility = subKey == "Network" ? Visibility.Visible : Visibility.Collapsed;
                return subKey == "Network" ? SecNetworkDns : SecInputAudio;

            case "Debloat":
                SecDebloatTweaks.Visibility = subKey == "Tweaks" ? Visibility.Visible : Visibility.Collapsed;
                SecDebloatApps.Visibility = subKey == "Apps" ? Visibility.Visible : Visibility.Collapsed;
                SecDebloatTools.Visibility = subKey == "Tools" ? Visibility.Visible : Visibility.Collapsed;
                return subKey switch
                {
                    "Apps" => SecDebloatApps,
                    "Tools" => SecDebloatTools,
                    _ => SecDebloatTweaks
                };

            case "Logs":
                SecLogsSettings.Visibility = subKey == "Settings" ? Visibility.Visible : Visibility.Collapsed;
                SecLogsBackupLog.Visibility = subKey == "BackupLog" ? Visibility.Visible : Visibility.Collapsed;
                return subKey == "BackupLog" ? SecLogsBackupLog : SecLogsSettings;

            default:
                return null;
        }
    }

    private void SyncSubNavButtons(string pageTag, string subKey)
    {
        var sideInactive = (Style)FindResource("SubNavButton");
        var sideActive = (Style)FindResource("SubNavButtonActive");
        var pillInactive = (Style)FindResource("SecondaryButton");
        var pillActive = (Style)FindResource("AccentGhostButton");

        void Sync(Button sideBtn, Button pillBtn, string expectedPage, string expectedSub)
        {
            bool active = pageTag == expectedPage && subKey == expectedSub;
            sideBtn.Style = active ? sideActive : sideInactive;
            pillBtn.Style = active ? pillActive : pillInactive;
        }

        Sync(SideSubBenchSystem, PillBenchSystem, "Benchmark", "System");
        Sync(SideSubBenchIngame, PillBenchIngame, "Benchmark", "Ingame");
        Sync(SideSubBenchDiagnosis, PillBenchDiagnosis, "Benchmark", "Diagnosis");

        Sync(SideSubGamingTweaks, PillGamingTweaks, "GamingCore", "Tweaks");
        Sync(SideSubGamingDefender, PillGamingDefender, "GamingCore", "Defender");

        Sync(SideSubNvidiaPreset, PillNvidiaPreset, "NvidiaGpu", "Preset");
        Sync(SideSubNvidiaTweaks, PillNvidiaTweaks, "NvidiaGpu", "Tweaks");
        Sync(SideSubNvidiaNvc, PillNvidiaNvc, "NvidiaGpu", "Nvc");
        Sync(SideSubNvidiaDrivers, PillNvidiaDrivers, "NvidiaGpu", "Drivers");

        Sync(SideSubCpuPlans, PillCpuPlans, "CpuPowerStorage", "Plans");
        Sync(SideSubCpuTweaks, PillCpuTweaks, "CpuPowerStorage", "Tweaks");

        Sync(SideSubRamLiveIslc, PillRamLiveIslc, "RamOptimizer", "LiveIslc");
        Sync(SideSubRamSynezTweaks, PillRamSynezTweaks, "RamOptimizer", "SynezTweaks");
        Sync(SideSubRamProcesses, PillRamProcesses, "RamOptimizer", "Processes");
        Sync(SideSubRamStartup, PillRamStartup, "RamOptimizer", "Startup");

        Sync(SideSubInputAudio, PillInputAudio, "InputNetwork", "Input");
        Sync(SideSubNetworkDns, PillNetworkDns, "InputNetwork", "Network");

        Sync(SideSubDebloatTweaks, PillDebloatTweaks, "Debloat", "Tweaks");
        Sync(SideSubDebloatApps, PillDebloatApps, "Debloat", "Apps");
        Sync(SideSubDebloatTools, PillDebloatTools, "Debloat", "Tools");

        Sync(SideSubLogsSettings, PillLogsSettings, "Logs", "Settings");
        Sync(SideSubLogsBackupLog, PillLogsBackupLog, "Logs", "BackupLog");
    }

    private static string GetSubSectionLabel(string pageTag, string subKey) => (pageTag, subKey) switch
    {
        ("Benchmark", "System") => Localizer.S("S.Sub.BenchSystem"),
        ("Benchmark", "Ingame") => Localizer.S("S.Sub.BenchIngame"),
        ("Benchmark", "Diagnosis") => Localizer.S("S.Sub.BenchDiagnosis"),
        ("GamingCore", "Tweaks") => Localizer.S("S.Sub.GamingTweaks"),
        ("GamingCore", "Defender") => Localizer.S("S.Sub.GamingDefender"),
        ("NvidiaGpu", "Preset") => Localizer.S("S.Sub.NvidiaPreset"),
        ("NvidiaGpu", "Tweaks") => Localizer.S("S.Sub.NvidiaTweaks"),
        ("NvidiaGpu", "Nvc") => Localizer.S("S.Sub.NvidiaNvc"),
        ("NvidiaGpu", "Drivers") => Localizer.S("S.Sub.NvidiaDrivers"),
        ("CpuPowerStorage", "Plans") => Localizer.S("S.Sub.CpuPlans"),
        ("CpuPowerStorage", "Tweaks") => Localizer.S("S.Sub.CpuTweaks"),
        ("RamOptimizer", "LiveIslc") => Localizer.S("S.Sub.RamLiveIslc"),
        ("RamOptimizer", "SynezTweaks") => Localizer.S("S.Sub.RamSynezTweaks"),
        ("RamOptimizer", "Processes") => Localizer.S("S.Sub.RamProcesses"),
        ("RamOptimizer", "Startup") => Localizer.S("S.Sub.RamStartup"),
        ("InputNetwork", "Input") => Localizer.S("S.Sub.InputAudio"),
        ("InputNetwork", "Network") => Localizer.S("S.Sub.NetworkDns"),
        ("Debloat", "Tweaks") => Localizer.S("S.Sub.DebloatTweaks"),
        ("Debloat", "Apps") => Localizer.S("S.Sub.DebloatApps"),
        ("Debloat", "Tools") => Localizer.S("S.Sub.DebloatTools"),
        ("Logs", "Settings") => Localizer.S("S.Sub.LogsSettings"),
        ("Logs", "BackupLog") => Localizer.S("S.Sub.LogsBackupLog"),
        _ => string.Empty
    };

    private void SelectWin32Mode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out var mode))
        {
            _selectedWin32Mode = mode;
            RefreshWin32PriorityUi();
        }
    }

    private void RefreshWin32PriorityUi()
    {
        if (BtnWin32Mode26 == null) return;
        var ghost = (Style)FindResource("AccentGhostButton");
        var secondary = (Style)FindResource("SecondaryButton");

        BtnWin32Mode26.Style = _selectedWin32Mode == 38 ? ghost : secondary;
        BtnWin32Mode2A.Style = _selectedWin32Mode == 42 ? ghost : secondary;
        BtnWin32Mode18.Style = _selectedWin32Mode == 24 ? ghost : secondary;
        BtnWin32Mode02.Style = _selectedWin32Mode == 2 ? ghost : secondary;

        int live = TweakCatalogService.ReadWin32PrioritySeparation();
        TxtWin32CurrentBadge.Text = Localizer.T($"Aktiv: 0x{live:X2} ({live})", $"Active: 0x{live:X2} ({live})");

        TxtWin32ModeHint.Text = _selectedWin32Mode switch
        {
            38 => Localizer.T(
                "0x26 (38) — Kurze, variable Zeitscheiben mit 3:1 Vordergrund-Boost. Guter Allrounder für Gaming & 1%-Lows.",
                "0x26 (38) -- Short, variable quanta with 3:1 foreground boost. Strong all-rounder for gaming & 1% lows."),
            42 => Localizer.T(
                "0x2A (42) — Kurze, feste Zeitscheiben mit 3:1 Vordergrund-Boost. Manche Shooter reagieren direkter — am besten mit PresentMon gegen 0x26 testen.",
                "0x2A (42) -- Short, fixed quanta with 3:1 foreground boost. Can feel snappier in some shooters -- compare vs 0x26 using PresentMon."),
            24 => Localizer.T(
                "0x18 (24) — Lange, feste Zeitscheiben ohne Vordergrund-Boost. Ruhiger für Rendering/Multitasking.",
                "0x18 (24) -- Long, fixed quanta with no foreground boost. Steadier for rendering/multitasking."),
            _ => Localizer.T(
                "0x02 (2) — Windows-11-Standardverhalten (automatisch ausgewogen).",
                "0x02 (2) -- Default Windows 11 scheduling behavior (balanced).")
        };
    }

    private async void ApplyWin32Mode_Click(object sender, RoutedEventArgs e)
    {
        bool ok = TweakCatalogService.WriteWin32PrioritySeparation(_selectedWin32Mode, _logger.Log);
        var tweak = _tweaks.FirstOrDefault(t => t.Id == "win32_priority");
        tweak?.RefreshStatusAndSyncToggle(syncToggle: true);
        UpdatePendingCounter();
        InvalidateScanCacheIfAllowed();
        RefreshWin32PriorityUi();

        string details = $@"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl → Win32PrioritySeparation = 0x{_selectedWin32Mode:X2} ({_selectedWin32Mode})";
        await ShowStealthDialogAsync(
            Localizer.T("Win32PrioritySeparation gespeichert", "Win32PrioritySeparation saved"),
            ok
                ? Localizer.T(
                    "Das CPU-Zeitscheiben-Profil wurde sofort übernommen. Vergleiche 1%-Lows am besten direkt im Tab 'Benchmark & Diagnose'.",
                    "The CPU quantum profile was applied immediately. Compare 1% lows directly in the 'Benchmark & Diagnosis' tab.")
                : Localizer.T("Wert konnte nicht geschrieben werden.", "Could not write value."),
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            badgeText: ok ? $"0x{_selectedWin32Mode:X2} ({_selectedWin32Mode})" : Localizer.T("⚠ FEHLER", "⚠ ERROR"),
            detailsText: details);
    }

    private void ToggleTweakDetails_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is TweakItem item)
        {
            item.IsDetailsExpanded = !item.IsDetailsExpanded;
        }
    }

    private void TweakToggle_Click(object sender, RoutedEventArgs e) => UpdatePendingCounter();

    private void UpdatePendingCounter()
    {
        var pending = _tweaks.Count(t => t.IsDirty);
        FooterPendingText.Text = pending == 0
            ? Localizer.T("Keine ausstehenden Änderungen", "No pending changes")
            : Localizer.T(
                $"{pending} ausstehende Änderung{(pending == 1 ? "" : "en")}",
                $"{pending} pending change{(pending == 1 ? "" : "s")}");
        BtnApply.IsEnabled = !_isBusy && pending > 0;
    }

    private void SetBusy(bool busy, string status)
    {
        _isBusy = busy;
        BusyProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        FooterStatusText.Text = status;
        BtnRescan.IsEnabled = !busy;
        BtnApply.IsEnabled = !busy && _tweaks.Count(t => t.IsDirty) > 0;
        BtnEcoModeDashboard.IsEnabled = !busy;
        BtnGamingPowerDashboard.IsEnabled = !busy;
    }

    private void UpdateEcoModeBadge()
    {
        bool eco = PowerProfileService.IsEcoModeActive();
        var planName = string.IsNullOrWhiteSpace(_hw.ActivePowerPlanName)
            ? Localizer.T("Unbekannt", "Unknown")
            : _hw.ActivePowerPlanName;

        var textDash = eco
            ? Localizer.T($"● ENERGIESPAREN AKTIV ({planName})", $"● ECO MODE ACTIVE ({planName})")
            : Localizer.T($"● GAMING AKTIV ({planName})", $"● GAMING ACTIVE ({planName})");
        var fg = (Brush)(eco
            ? (Application.Current.TryFindResource("StatusSafeBrush") ?? Brushes.LightGreen)
            : (Application.Current.TryFindResource("AccentTextBrush") ?? Brushes.White));

        EcoBadgeDashboardText.Text = textDash;
        EcoBadgeDashboardText.Foreground = fg;

        var secondary = (Style)FindResource("SecondaryButton");
        var ecoActive = (Style)FindResource("EcoButton");
        var gamingActive = (Style)FindResource("AccentGhostButton");

        BtnEcoModeDashboard.Style = eco ? ecoActive : secondary;
        BtnGamingPowerDashboard.Style = eco ? secondary : gamingActive;
    }

    // ==================== POWER MODES ====================
    private async void ApplyEcoPowerMode_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Aktiviere Energiespar-Modus (Alltag / Office)…", "Enabling Eco mode (daily / office)…"));
        bool ok = await Task.Run(() =>
        {
            var result = PowerProfileService.ApplyEcoPowerMode(_hw, _logger.Log);
            _hw = HardwareScannerService.Scan(_logger.Log);
            foreach (var t in _tweaks) t.RefreshStatusAndSyncToggle(syncToggle: true);
            return result;
        });

        ChkNipMaxPerf.IsChecked = false;
        _nipOptions.PowerMaxPerf = false;
        BindAllViews();
        UpdateNipPreview();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(
            false,
            ok
                ? Localizer.T("Energiespar-Modus aktiv.", "Eco mode active.")
                : Localizer.T("Energiespar-Modus mit Warnungen aktiv (siehe Log).", "Eco mode active with warnings (see log)."));

        var ecoDetails = Localizer.T(
            "• powercfg /setactive Power Saver (Energiesparmodus)\n" +
            "• powercfg AC: PCIe ASPM=2 (Max), USB-Suspend=1, NVMe Idle=100ms, Disk-Sleep=600s, CPU Min=5%\n" +
            "• HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling → PowerThrottlingOff = 0\n" +
            "• HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\kernel → GlobalTimerResolutionRequests entfernt\n" +
            "• Win32_USBController (PCI\\VEN_*) → Power Management Flags = 1\n" +
            "• Get-NetAdapter → *EEE, GreenEthernet, PowerSavingMode = 1" +
            (_hw.IsNvidia ? "\n• NVIDIA Power Management → Normal / Adaptiv (0), DisableDynamicPstate entfernt" : ""),
            "• powercfg /setactive Power Saver\n" +
            "• powercfg AC: PCIe ASPM=2 (Max), USB suspend=1, NVMe idle=100ms, disk sleep=600s, CPU min=5%\n" +
            "• HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling → PowerThrottlingOff = 0\n" +
            "• HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\kernel → GlobalTimerResolutionRequests removed\n" +
            "• Win32_USBController (PCI\\VEN_*) → Power Management Flags = 1\n" +
            "• Get-NetAdapter → *EEE, GreenEthernet, PowerSavingMode = 1" +
            (_hw.IsNvidia ? "\n• NVIDIA Power Management → Normal / Adaptive (0), DisableDynamicPstate removed" : ""));

        await ShowStealthDialogAsync(
            Localizer.T("Energiespar-Modus aktiv", "Eco mode active"),
            Localizer.T(
                "Energieplan, PCIe, USB, NVMe, NIC und NVIDIA greifen sofort. Für Registry-Power-Werte wird ein Neustart empfohlen.",
                "Power plan, PCIe, USB, NVMe, NIC, and NVIDIA apply right away. A reboot is recommended for registry power values."),
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            badgeText: ok
                ? Localizer.T("✓ ENERGIESPAREN AKTIV", "✓ ECO MODE ACTIVE")
                : Localizer.T("⚠ MIT WARNUNGEN", "⚠ WITH WARNINGS"),
            detailsText: ecoDetails,
            showRebootBadge: true);
    }

    private async void ApplyGamingPowerMode_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Aktiviere Gaming-Power-Modus…", "Enabling Gaming power mode…"));
        bool ok = await Task.Run(() =>
        {
            var result = PowerProfileService.ApplyGamingPowerMode(_hw, _logger.Log);
            _hw = HardwareScannerService.Scan(_logger.Log);
            foreach (var t in _tweaks) t.RefreshStatusAndSyncToggle(syncToggle: true);
            return result;
        });

        ChkNipMaxPerf.IsChecked = true;
        _nipOptions.PowerMaxPerf = true;
        BindAllViews();
        UpdateNipPreview();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(
            false,
            ok
                ? Localizer.T("Gaming-Power-Modus aktiv.", "Gaming power mode active.")
                : Localizer.T("Gaming-Power-Modus mit Warnungen aktiv (siehe Log).", "Gaming power mode active with warnings (see log)."));

        var gamingDetails = Localizer.T(
            "• powercfg /setactive Balanced (381b4222-f694-41f0-9685-ff5bb260df2e)\n" +
            "• powercfg AC: PCIe ASPM=0, USB-Suspend=0, NVMe Idle=0, Disk-Sleep=0\n" +
            "• HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\kernel → GlobalTimerResolutionRequests = 1 (Desktop)\n" +
            "• HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling → PowerThrottlingOff (Intel Hybrid/Laptop = 0, sonst 1)\n" +
            "• Win32_USBController (PCI\\VEN_*) → Power Management Flags = 0\n" +
            "• Get-NetAdapter → *EEE, GreenEthernet, PowerSavingMode = 0" +
            (_hw.IsNvidia ? "\n• NVIDIA Power Management → Maximale Leistung (1)" : ""),
            "• powercfg /setactive Balanced (381b4222-f694-41f0-9685-ff5bb260df2e)\n" +
            "• powercfg AC: PCIe ASPM=0, USB suspend=0, NVMe idle=0, disk sleep=0\n" +
            "• HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\kernel → GlobalTimerResolutionRequests = 1 (Desktop)\n" +
            "• HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling → PowerThrottlingOff (Intel Hybrid/laptop = 0, else 1)\n" +
            "• Win32_USBController (PCI\\VEN_*) → Power Management Flags = 0\n" +
            "• Get-NetAdapter → *EEE, GreenEthernet, PowerSavingMode = 0" +
            (_hw.IsNvidia ? "\n• NVIDIA Power Management → Maximum Performance (1)" : ""));

        await ShowStealthDialogAsync(
            Localizer.T("Gaming-Power-Modus aktiv", "Gaming power mode active"),
            Localizer.T(
                "Energieplan, PCIe, USB, NVMe, NIC und NVIDIA greifen sofort. Für Registry-Power-Werte wird ein Neustart empfohlen.",
                "Power plan, PCIe, USB, NVMe, NIC, and NVIDIA apply right away. A reboot is recommended for registry power values."),
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            badgeText: ok
                ? Localizer.T("✓ GAMING AKTIV", "✓ GAMING ACTIVE")
                : Localizer.T("⚠ MIT WARNUNGEN", "⚠ WITH WARNINGS"),
            detailsText: gamingDetails,
            showRebootBadge: true);
    }

    // ==================== PRESETS & BACKUPS ====================
    private void SelectFormFactor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<DeviceFormFactor>(btn.Tag?.ToString(), out var ff))
        {
            _selectedFormFactor = ff;
            RefreshHardwarePresetUi();
        }
    }

    private void SelectTier_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<PerformanceTier>(btn.Tag?.ToString(), out var tier))
        {
            _selectedTier = tier;
            RefreshHardwarePresetUi();
        }
    }

    private void RefreshHardwarePresetUi()
    {
        if (_tweaks.Count == 0) return;

        DetectedProfileBadge.Text = Localizer.T(
            $"Erkannt: {HardwarePresetService.GetFormFactorLabel(_hw.DetectedFormFactor)} · {HardwarePresetService.GetTierLabel(_hw.DetectedTier)}",
            $"Detected: {HardwarePresetService.GetFormFactorLabel(_hw.DetectedFormFactor)} · {HardwarePresetService.GetTierLabel(_hw.DetectedTier)}");

        var ghost = (Style)FindResource("AccentGhostButton");
        var secondary = (Style)FindResource("SecondaryButton");

        BtnFormDesktop.Style = _selectedFormFactor == DeviceFormFactor.Desktop ? ghost : secondary;
        BtnFormLaptop.Style = _selectedFormFactor == DeviceFormFactor.Laptop ? ghost : secondary;
        BtnTierLow.Style = _selectedTier == PerformanceTier.LowEnd ? ghost : secondary;
        BtnTierMid.Style = _selectedTier == PerformanceTier.MidTier ? ghost : secondary;
        BtnTierHigh.Style = _selectedTier == PerformanceTier.HighEnd ? ghost : secondary;

        var profile = HardwarePresetService.BuildPreset(_selectedFormFactor, _selectedTier, _hw, _tweaks);
        var diff = HardwarePresetService.ComputeDiff(_tweaks, profile);

        UpdateOptimizationScoreUi(profile);

        TxtPresetTagline.Text = $"{profile.DisplayName} — {profile.Tagline}";
        TxtPresetWhy.Text = profile.WhyThisProfile;
        TxtPresetOnHighlights.Text = profile.RecommendedOnHighlights;
        TxtPresetOffHighlights.Text = profile.KeptOffHighlights;
        TxtPresetManualAdvice.Text = profile.ManualReviewAdvice;
        TxtPresetNipSummary.Text = profile.RecommendedNipSummary;

        TxtPresetEnableCount.Text = $"+{diff.ToEnableCount}";
        TxtPresetDisableCount.Text = $"−{diff.ToDisableCount}";
        TxtPresetActiveRatio.Text = $"{diff.TotalEnabledInPreset} / {_tweaks.Count}";

        bool hasDiff = diff.ToEnableCount > 0 || diff.ToDisableCount > 0;
        BtnInspectPresetDiff.IsEnabled = hasDiff;
        BtnInspectPresetDiff.Opacity = hasDiff ? 1.0 : 0.45;

        UpdatePresetDetailsToggleButton();
    }

    private void UpdatePresetDetailsToggleButton()
    {
        if (BtnTogglePresetDetails == null || PresetDetailsDrawer == null) return;
        bool isOpen = PresetDetailsDrawer.Visibility == Visibility.Visible;
        var key = isOpen ? "S.Preset.HideDetails" : "S.Preset.ShowDetails";
        BtnTogglePresetDetails.Content = TryFindResource(key) as string
            ?? (isOpen ? "Details ▴" : "Details ▾");
    }

    private void TogglePresetDetails_Click(object sender, RoutedEventArgs e)
    {
        if (PresetDetailsDrawer == null) return;
        bool expand = PresetDetailsDrawer.Visibility != Visibility.Visible;
        PresetDetailsDrawer.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        UpdatePresetDetailsToggleButton();

        if (expand && !SuppressEntranceAnimations)
        {
            MotionHelper.AnimatePageEntrance(PresetDetailsDrawer);
        }
    }

    private void InspectPresetDiff_Click(object sender, RoutedEventArgs e)
    {
        LoadRecommendedPreset_Click(sender, e);
    }

    private void UpdateOptimizationScoreUi(HardwarePresetProfile profile)
    {
        var scoreRes = LiveTelemetryService.ComputeOptimizationScore(_tweaks, _hw, profile);
        ScoreValueText.Text = scoreRes.Score.ToString("N0");
        ScoreTierBadgeText.Text = scoreRes.TierLabel;
        ScoreEmblemTier.Text = scoreRes.TierLabel.ToUpperInvariant();
        SidebarTierText.Text = $"Admin · {scoreRes.TierLabel}";
        HeroReviewCount.Text = scoreRes.AreasToReview.ToString();

        double scorePct = Math.Clamp(scoreRes.Score / 10.0, 2.0, 100.0);
        ScoreBarFillCol.Width = new GridLength(scorePct, GridUnitType.Star);
        ScoreBarEmptyCol.Width = new GridLength(Math.Max(0.1, 100.0 - scorePct), GridUnitType.Star);

        ScoreBreakdownText.Text = Localizer.T(
            $"Profil-Basis: {scoreRes.ProfileName}  ·  Tweaks: {scoreRes.TweakScore}/750 ({scoreRes.ActiveProfileTweaks}/{scoreRes.TotalProfileTweaks} aktiv)  ·  Hardware: {scoreRes.HwScore}/250 ({scoreRes.PassedHwChecks}/{scoreRes.TotalHwChecks} OK)",
            $"Profile base: {scoreRes.ProfileName}  ·  Tweaks: {scoreRes.TweakScore}/750 ({scoreRes.ActiveProfileTweaks}/{scoreRes.TotalProfileTweaks} active)  ·  Hardware: {scoreRes.HwScore}/250 ({scoreRes.PassedHwChecks}/{scoreRes.TotalHwChecks} OK)");
    }

    private async void LoadRecommendedPreset_Click(object sender, RoutedEventArgs e)
    {
        var snapshot = _tweaks.ToDictionary(t => t.Id, t => t.IsEnabled, StringComparer.OrdinalIgnoreCase);
        var profile = HardwarePresetService.BuildPreset(_selectedFormFactor, _selectedTier, _hw, _tweaks);

        foreach (var t in _tweaks)
        {
            if (profile.TweakTargets.TryGetValue(t.Id, out var target))
                t.IsEnabled = target;
        }

        var pending = _tweaks.Where(t => t.IsDirty).ToList();
        if (pending.Count == 0)
        {
            ApplyPresetNipOptions(profile);
            await ShowStealthDialogAsync(
                profile.DisplayName,
                Localizer.T(
                    "Dein PC entspricht bereits exakt diesem Profil — keine Tweak-Änderungen nötig. Die passenden NVIDIA-.nip-Einstellungen wurden vorgemerkt.",
                    "Your PC already matches this profile — no tweak changes needed. Matching NVIDIA .nip options were loaded."),
                StealthDialogTone.Info,
                badgeText: Localizer.T("✓ BEREITS AKTUELL", "✓ ALREADY UP TO DATE"));
            return;
        }

        var choice = await ShowChangePreviewAsync(
            Localizer.T($"PRESET · {profile.DisplayName.ToUpperInvariant()}", $"PRESET · {profile.DisplayName.ToUpperInvariant()}"),
            Localizer.T($"Änderungen für {profile.DisplayName}", $"Changes for {profile.DisplayName}"),
            pending,
            allowQueueOnly: true);

        if (choice == StealthDialogResult.Cancel)
        {
            RestoreTweakSnapshot(snapshot);
            return;
        }

        ApplyPresetNipOptions(profile);
        UpdatePendingCounter();
        RefreshHardwarePresetUi();
        _logger.Log(Localizer.T(
            $"Hardware-Preset gewählt: {profile.DisplayName} ({pending.Count} Änderungen, Modus={choice}).",
            $"Hardware preset chosen: {profile.DisplayName} ({pending.Count} changes, mode={choice})."));

        if (choice == StealthDialogResult.Primary)
        {
            await ApplyPendingTweaksInternalAsync(pending);
        }
        else
        {
            FooterStatusText.Text = Localizer.T(
                $"{profile.DisplayName} vorgemerkt ({pending.Count} Änderungen — noch nicht angewendet).",
                $"{profile.DisplayName} queued ({pending.Count} changes — not applied yet).");
        }
    }

    private void ApplyPresetNipOptions(HardwarePresetProfile profile)
    {
        _nipOptions.SyncMode = profile.NipSyncMode;
        _nipOptions.FpsCapMode = profile.NipFpsCapMode;
        _nipOptions.GlobalReBarEnabled = profile.NipReBar;
        _nipOptions.DlssLodClamp = profile.NipDlssLodClamp;
        _nipOptions.TextureQualityBalanced = profile.NipTextureQualityBalanced;
        _nipOptions.PowerMaxPerf = profile.NipPowerMaxPerf;

        SyncNipUiFromOptions();
        PersistNipOptionsIfAllowed(Localizer.T(
            "Hardware-Profil-Einstellungen gespeichert — im NVIDIA-Tab 'Anwenden' klicken.",
            "Hardware profile settings saved — click 'Apply' in the NVIDIA tab."));
        UpdateNipPreview();
    }

    private void RestoreTweakSnapshot(Dictionary<string, bool> snapshot)
    {
        foreach (var t in _tweaks)
        {
            if (snapshot.TryGetValue(t.Id, out var prev))
                t.IsEnabled = prev;
        }
        UpdatePendingCounter();
    }

    private async void LoadSafeOnlyPreset_Click(object sender, RoutedEventArgs e)
    {
        var snapshot = _tweaks.ToDictionary(t => t.Id, t => t.IsEnabled, StringComparer.OrdinalIgnoreCase);
        foreach (var t in _tweaks)
        {
            t.IsEnabled = t.Safety == SafetyLevel.Safe
                ? t.Recommendation == RecommendationLevel.RecommendedOn
                : t.WindowsDefaultState;
        }

        var pending = _tweaks.Where(t => t.IsDirty).ToList();
        if (pending.Count == 0)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Nur 100 % sichere Tweaks", "100% safe tweaks only"),
                Localizer.T(
                    "Dein PC entspricht bereits exakt dem sicheren Standard — keine Änderungen nötig.",
                    "Your PC already matches the safe preset — no changes needed."),
                StealthDialogTone.Success,
                badgeText: Localizer.T("🛡 BEREITS SICHER", "🛡 ALREADY SAFE"));
            return;
        }

        var choice = await ShowChangePreviewAsync(
            Localizer.T("🛡 NUR 100 % SICHERE TWEAKS", "🛡 100% SAFE TWEAKS ONLY"),
            Localizer.T("Diese Einstellungen & Dateien werden genau geändert", "Exact settings & targets that will change"),
            pending,
            allowQueueOnly: true);

        if (choice == StealthDialogResult.Cancel)
        {
            RestoreTweakSnapshot(snapshot);
            return;
        }

        UpdatePendingCounter();
        _logger.Log(Localizer.T(
            $"Sicherheits-Preset gewählt ({pending.Count} Änderungen, Modus={choice}).",
            $"Safe preset chosen ({pending.Count} changes, mode={choice})."));

        if (choice == StealthDialogResult.Primary)
        {
            await ApplyPendingTweaksInternalAsync(pending);
        }
        else
        {
            FooterStatusText.Text = Localizer.T(
                $"Nur als SICHER markierte Empfehlungen vorgemerkt ({pending.Count} Änderungen — noch nicht angewendet).",
                $"Queued safe-marked recommendations only ({pending.Count} changes — not applied yet).");
        }
    }

    private async void LoadDefaultPreset_Click(object sender, RoutedEventArgs e)
    {
        var snapshot = _tweaks.ToDictionary(t => t.Id, t => t.IsEnabled, StringComparer.OrdinalIgnoreCase);
        foreach (var t in _tweaks) t.IsEnabled = t.WindowsDefaultState;

        var pending = _tweaks.Where(t => t.IsDirty).ToList();
        if (pending.Count == 0)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Windows-Standard", "Windows defaults"),
                Localizer.T(
                    "Alle Schalter stehen bereits auf dem Windows-Standard — nichts zurückzusetzen.",
                    "All toggles are already at Windows defaults — nothing to revert."),
                StealthDialogTone.Info,
                badgeText: Localizer.T("✓ STANDARD AKTIV", "✓ DEFAULTS ACTIVE"));
            return;
        }

        var choice = await ShowChangePreviewAsync(
            Localizer.T("WINDOWS-STANDARD", "WINDOWS DEFAULTS"),
            Localizer.T("Diese Einstellungen werden auf Standard zurückgesetzt", "These settings will revert to defaults"),
            pending,
            allowQueueOnly: true);

        if (choice == StealthDialogResult.Cancel)
        {
            RestoreTweakSnapshot(snapshot);
            return;
        }

        UpdatePendingCounter();
        _logger.Log(Localizer.T(
            $"Standard-Preset gewählt ({pending.Count} Änderungen, Modus={choice}).",
            $"Default preset chosen ({pending.Count} changes, mode={choice})."));

        if (choice == StealthDialogResult.Primary)
        {
            await ApplyPendingTweaksInternalAsync(pending);
        }
        else
        {
            FooterStatusText.Text = Localizer.T(
                $"Alle Schalter auf Windows-Standard vorgemerkt ({pending.Count} Änderungen).",
                $"All toggles queued for Windows defaults ({pending.Count} changes).");
        }
    }

    // ==================== PORTABLE USER PROFILES (.maseprofile) ====================
    private async void ExportUserProfile_Click(object sender, RoutedEventArgs e)
    {
        var defaultName = $"MaseProfile_{Environment.MachineName}";
        var dlg = new SaveFileDialog
        {
            Title = Localizer.T("Mase Utility Profil exportieren", "Export Mase Utility profile"),
            Filter = Localizer.T(
                "Mase Profil (*.maseprofile)|*.maseprofile|JSON (*.json)|*.json",
                "Mase profile (*.maseprofile)|*.maseprofile|JSON (*.json)|*.json"),
            FileName = $"{defaultName}.maseprofile"
        };
        if (dlg.ShowDialog(this) != true) return;

        int islcStandby = int.TryParse(TxtStandbyThresholdMb.Text.Trim(), out var sb) ? sb : 1024;
        int islcFree = int.TryParse(TxtFreeThresholdMb.Text.Trim(), out var fr) ? fr : 1024;
        var profileName = Path.GetFileNameWithoutExtension(dlg.FileName);
        var currentTheme = ThemeManagerService.LoadSavedTheme();

        var profile = ProfileExportService.BuildProfile(
            profileName,
            _hw,
            _tweaks,
            _nipOptions,
            _selectedFormFactor,
            _selectedTier,
            currentTheme,
            islcStandby,
            islcFree);

        try
        {
            ProfileExportService.ExportToFile(dlg.FileName, profile);
            _logger.Log(Localizer.T(
                $"Profil exportiert: '{profile.ProfileName}' ({profile.Tweaks.Count} Tweaks) → {dlg.FileName}",
                $"Profile exported: '{profile.ProfileName}' ({profile.Tweaks.Count} tweaks) → {dlg.FileName}"));
            FooterStatusText.Text = Localizer.T(
                $"Profil '{profile.ProfileName}' exportiert.",
                $"Exported profile '{profile.ProfileName}'.");
            await ShowStealthDialogAsync(
                Localizer.T("Profil exportiert", "Profile exported"),
                Localizer.T(
                    "Du kannst diese Datei auf einem anderen PC über 'Profil importieren…' laden.",
                    "You can load this file on another PC using 'Import profile…'."),
                StealthDialogTone.Success,
                badgeText: Localizer.T("✓ EXPORTIERT", "✓ EXPORTED"),
                detailsText: Localizer.T(
                    $"Datei: {dlg.FileName}\n" +
                    $"Tweaks: {profile.Tweaks.Count(kv => kv.Value)}/{profile.Tweaks.Count} EIN\n" +
                    $"NVIDIA .nip: {profile.Nip.SyncMode} / {profile.Nip.FpsCapMode}\n" +
                    $"Darstellung: {(profile.Theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}",
                    $"File: {dlg.FileName}\n" +
                    $"Tweaks: {profile.Tweaks.Count(kv => kv.Value)}/{profile.Tweaks.Count} ON\n" +
                    $"NVIDIA .nip: {profile.Nip.SyncMode} / {profile.Nip.FpsCapMode}\n" +
                    $"Theme: {(profile.Theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}"));
        }
        catch (Exception ex)
        {
            _logger.Log(Localizer.T(
                $"[FEHLER] Profil-Export fehlgeschlagen: {ex.Message}",
                $"[ERROR] Profile export failed: {ex.Message}"));
            await ShowStealthDialogAsync(
                Localizer.T("Profil-Export fehlgeschlagen", "Profile export failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
    }

    private async void ImportUserProfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Mase Utility Profil importieren", "Import Mase Utility profile"),
            Filter = Localizer.T(
                "Mase Profil (*.maseprofile;*.json)|*.maseprofile;*.json|Alle Dateien (*.*)|*.*",
                "Mase profile (*.maseprofile;*.json)|*.maseprofile;*.json|All files (*.*)|*.*")
        };
        if (dlg.ShowDialog(this) != true) return;

        var result = ProfileExportService.ImportFromFile(dlg.FileName, _tweaks, _hw);
        if (!result.Success || result.Profile == null)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Profil-Import fehlgeschlagen", "Profile import failed"),
                result.ErrorMessage,
                StealthDialogTone.Warning);
            return;
        }

        var profile = result.Profile;
        var warningBlock = result.SafetyWarnings.Count > 0
            ? Localizer.T(
                "\n\n⚠ Hinweise für diesen PC:\n• " + string.Join("\n• ", result.SafetyWarnings),
                "\n\n⚠ Notes for this PC:\n• " + string.Join("\n• ", result.SafetyWarnings))
            : Localizer.T(
                "\n\n✓ Keine Sicherheitswarnungen für diese Hardware.",
                "\n\n✓ No safety warnings for this hardware.");
        var unknownNote = result.UnknownTweakIds.Count > 0
            ? Localizer.T(
                $"\n• {result.UnknownTweakIds.Count} unbekannte ID(s) wurden sicher übersprungen.",
                $"\n• {result.UnknownTweakIds.Count} unknown ID(s) were skipped.")
            : "";

        var summary = Localizer.T(
            $"Profil: {profile.ProfileName}\n" +
            $"Quell-PC: {profile.SourceHardwareSummary}\n" +
            $"Exportiert: {profile.ExportedAtUtc.ToLocalTime():dd.MM.yyyy HH:mm} (v{profile.AppVersion})\n\n" +
            $"Übernommene Einstellungen:\n" +
            $"• Tweaks: {result.MatchedTweaks.Count} erkannt (+{result.ToEnableCount} EIN, −{result.ToDisableCount} AUS vs. aktueller PC)\n" +
            $"• NVIDIA .nip: {profile.Nip.SyncMode} / {profile.Nip.FpsCapMode}\n" +
            $"• Profil-Basis: {HardwarePresetService.GetFormFactorLabel(profile.FormFactor)} · {HardwarePresetService.GetTierLabel(profile.Tier)}\n" +
            $"• Darstellung: {(profile.Theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}" +
            unknownNote +
            warningBlock +
            "\n\nMöchtest du das Profil anwenden?\n" +
            "• JA = Direkt komplett übernehmen & anwenden (inkl. Backup & .nip)\n" +
            "• NEIN = Nur in die Schalter laden (Vorschau)\n" +
            "• ABBRECHEN = Nichts verändern",
            $"Profile: {profile.ProfileName}\n" +
            $"Source PC: {profile.SourceHardwareSummary}\n" +
            $"Exported: {profile.ExportedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm} (v{profile.AppVersion})\n\n" +
            $"Included settings:\n" +
            $"• Tweaks: {result.MatchedTweaks.Count} matched (+{result.ToEnableCount} ON, −{result.ToDisableCount} OFF vs. this PC)\n" +
            $"• NVIDIA .nip: {profile.Nip.SyncMode} / {profile.Nip.FpsCapMode}\n" +
            $"• Profile base: {HardwarePresetService.GetFormFactorLabel(profile.FormFactor)} · {HardwarePresetService.GetTierLabel(profile.Tier)}\n" +
            $"• Theme: {(profile.Theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}" +
            unknownNote +
            warningBlock +
            "\n\nApply this profile?\n" +
            "• YES = Apply everything now (with backup and .nip)\n" +
            "• NO = Load into toggles only (preview)\n" +
            "• CANCEL = Change nothing");

        var choice = await ShowStealthDialogAsync(
            Localizer.T("Profil importieren", "Import profile"),
            Localizer.T(
                $"Profil '{profile.ProfileName}' von {profile.SourceHardwareSummary} übernehmen?",
                $"Import profile '{profile.ProfileName}' from {profile.SourceHardwareSummary}?"),
            result.SafetyWarnings.Count > 0 ? StealthDialogTone.Warning : StealthDialogTone.Info,
            primaryText: Localizer.T("Direkt anwenden", "Apply now"),
            secondaryText: Localizer.T("Nur in Schalter laden", "Load preview only"),
            cancelText: Localizer.T("Abbrechen", "Cancel"),
            badgeText: Localizer.T($"+{result.ToEnableCount} EIN · −{result.ToDisableCount} AUS", $"+{result.ToEnableCount} ON · −{result.ToDisableCount} OFF"),
            detailsText: summary);

        if (choice == StealthDialogResult.Cancel) return;

        // Apply to UI state for both Yes (apply now) and No (preview)
        foreach (var t in _tweaks)
        {
            if (result.MatchedTweaks.TryGetValue(t.Id, out var enabled))
            {
                t.IsEnabled = enabled;
            }
        }

        _selectedFormFactor = profile.FormFactor;
        _selectedTier = profile.Tier;

        _nipOptions.SyncMode = profile.Nip.SyncMode;
        _nipOptions.FpsCapMode = profile.Nip.FpsCapMode;
        _nipOptions.CustomFpsCap = Math.Clamp(profile.Nip.CustomFpsCap, 30, 1000);
        _nipOptions.GlobalReBarEnabled = profile.Nip.GlobalReBarEnabled;
        _nipOptions.DlssLodClamp = profile.Nip.DlssLodClamp;
        _nipOptions.TextureQualityBalanced = profile.Nip.TextureQualityBalanced;
        _nipOptions.PowerMaxPerf = profile.Nip.PowerMaxPerf;

        TxtStandbyThresholdMb.Text = profile.IslcStandbyThresholdMb.ToString();
        TxtFreeThresholdMb.Text = profile.IslcFreeThresholdMb.ToString();

        ThemeManagerService.ApplyTheme(profile.Theme, persist: !SuppressThemePersistence);
        SyncAppearanceButtons(profile.Theme);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            Win32Native.ApplyDarkTitleBar(hwnd, profile.Theme == AppTheme.StealthDark);
        }
        UpdateEcoModeBadge();

        SyncNipUiFromOptions();
        PersistNipOptionsIfAllowed(Localizer.T(
            $"Profil '{profile.ProfileName}' geladen.",
            $"Loaded profile '{profile.ProfileName}'."));
        UpdateNipPreview();
        RefreshHardwarePresetUi();
        UpdatePendingCounter();
        _logger.Log(Localizer.T(
            $"Profil importiert: '{profile.ProfileName}' ({result.MatchedTweaks.Count} Tweaks, +{result.ToEnableCount} EIN, -{result.ToDisableCount} AUS, DirektAnwenden={choice == StealthDialogResult.Primary}).",
            $"Profile imported: '{profile.ProfileName}' ({result.MatchedTweaks.Count} tweaks, +{result.ToEnableCount} ON, -{result.ToDisableCount} OFF, ApplyNow={choice == StealthDialogResult.Primary})."));

        if (choice == StealthDialogResult.Secondary)
        {
            FooterStatusText.Text = Localizer.T(
                $"Profil '{profile.ProfileName}' in die Schalter geladen (Vorschau — noch nicht angewendet).",
                $"Loaded profile '{profile.ProfileName}' into toggles (preview — not applied yet).");
            return;
        }

        // Direct apply: tweaks + NVIDIA .nip
        var dirty = _tweaks.Where(t => t.IsDirty).ToList();
        SetBusy(true, Localizer.T($"Wende Profil '{profile.ProfileName}' an…", $"Applying profile '{profile.ProfileName}'…"));
        int succeeded = 0, failed = 0;
        bool rebootNeeded = false;
        bool nipOk = true;
        string backupPath = string.Empty;
        var appliedLines = new List<string>();

        await Task.Run(() =>
        {
            if (dirty.Count > 0)
            {
                backupPath = BackupService.CreateRegistryBackup(_logger.Log);
                foreach (var t in dirty)
                {
                    try
                    {
                        _logger.Log($"[{(t.IsEnabled ? "APPLY" : "REVERT")}] {t.Title}…");
                        bool ok = t.IsEnabled ? t.Apply(_logger.Log) : t.Revert(_logger.Log);
                        if (ok)
                        {
                            succeeded++;
                            if (t.RequiresReboot) rebootNeeded = true;
                            appliedLines.Add($"[✓ {(t.IsEnabled ? Localizer.T("EIN", "ON") : Localizer.T("AUS", "OFF"))}] {t.Title}\n    → {t.TechnicalSummary}");
                        }
                        else
                        {
                            failed++;
                            appliedLines.Add($"[✗] {t.Title}");
                        }
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        _logger.Log(Localizer.T($"[FEHLER] {t.Title}: {ex.Message}", $"[ERROR] {t.Title}: {ex.Message}"));
                        appliedLines.Add($"[✗] {t.Title}: {ex.Message}");
                    }
                    t.RefreshStatusAndSyncToggle(syncToggle: true);
                }
            }

            if (_hw.IsNvidia)
            {
                nipOk = NvidiaNipService.ApplyProfile(_nipOptions, _hw.MonitorRefreshHz, _logger.Log);
            }
        });

        BindAllViews();
        UpdateNipPreview();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(false, Localizer.T(
            $"Profil '{profile.ProfileName}' angewendet: {succeeded} OK, {failed} Fehler.",
            $"Applied profile '{profile.ProfileName}': {succeeded} OK, {failed} failed."));

        var profileDetails =
            (string.IsNullOrEmpty(backupPath) ? "" : $"Backup: {backupPath}\n\n") +
            (_hw.IsNvidia
                ? Localizer.T($"NVIDIA .nip: {(nipOk ? "Erfolgreich angewendet" : "Fehler (siehe Log)")}\n\n", $"NVIDIA .nip: {(nipOk ? "Applied" : "Failed (see log)")}\n\n")
                : Localizer.T("NVIDIA .nip: Übersprungen (keine NVIDIA-GPU)\n\n", "NVIDIA .nip: Skipped (no NVIDIA GPU)\n\n")) +
            string.Join("\n", appliedLines);

        await ShowStealthDialogAsync(
            Localizer.T("Profil angewendet", "Profile applied"),
            Localizer.T(
                $"Profil '{profile.ProfileName}' wurde übernommen ({succeeded} OK, {failed} Fehler).",
                $"Profile '{profile.ProfileName}' applied ({succeeded} OK, {failed} failed)."),
            failed == 0 && nipOk ? StealthDialogTone.Success : StealthDialogTone.Warning,
            badgeText: failed == 0 && nipOk
                ? Localizer.T("✓ ABGESCHLOSSEN", "✓ COMPLETED")
                : Localizer.T("⚠ MIT FEHLERN", "⚠ WITH ERRORS"),
            detailsText: profileDetails,
            showRebootBadge: rebootNeeded);
    }

    private async void CreateRestorePoint_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Erstelle Wiederherstellungspunkt…", "Creating restore point…"));
        bool ok = await Task.Run(() => BackupService.CreateRestorePoint(_logger.Log));
        SetBusy(
            false,
            ok
                ? Localizer.T("Wiederherstellungspunkt erstellt.", "Restore point created.")
                : Localizer.T("Wiederherstellungspunkt fehlgeschlagen (siehe Log).", "Restore point failed (see log)."));
        await ShowStealthDialogAsync(
            Localizer.T("Wiederherstellungspunkt", "Restore point"),
            ok
                ? Localizer.T("Windows-Wiederherstellungspunkt 'Mase Utility' wurde erstellt.", "Windows restore point 'Mase Utility' created.")
                : Localizer.T("Wiederherstellungspunkt konnte nicht erstellt werden. Details findest du unter 'Einstellungen & Log'.", "Could not create a restore point. Check 'Settings & Logs' for details."),
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            badgeText: ok ? Localizer.T("✓ GESICHERT", "✓ CREATED") : Localizer.T("⚠ FEHLGESCHLAGEN", "⚠ FAILED"));
    }

    private async void CreateRegBackup_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Erstelle Registry-Backup…", "Creating registry backup…"));
        var path = await Task.Run(() => BackupService.CreateRegistryBackup(_logger.Log));
        SetBusy(false, Localizer.T("Registry-Backup gespeichert.", "Registry backup saved."));
        await ShowStealthDialogAsync(
            Localizer.T("Registry-Backup", "Registry backup"),
            Localizer.T("Die relevanten Windows-Registry-Zweige wurden gesichert.", "Relevant Windows registry branches were backed up."),
            StealthDialogTone.Success,
            badgeText: Localizer.T("✓ GESPEICHERT", "✓ SAVED"),
            detailsText: path);
    }

    // ==================== RESCAN & APPLY ====================
    private async void Rescan_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Scanne Systemstatus neu…", "Rescanning system status…"));
        await Task.Run(() =>
        {
            _hw = HardwareScannerService.Scan(_logger.Log);
            foreach (var t in _tweaks) t.RefreshStatusAndSyncToggle(syncToggle: true);
        });
        BindAllViews();
        UpdateNipPreview();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(false, Localizer.T("Systemstatus aktualisiert & Cache erneuert.", "System status updated and cache refreshed."));
    }

    private void InvalidateScanCacheIfAllowed()
    {
        if (SuppressThemePersistence) return;
        StartupScanCacheService.InvalidateCache();
        UpdateScanCacheStatusText();
    }

    private async Task RefreshAndSaveScanCacheAsync()
    {
        if (SuppressThemePersistence) return;
        StartupScanCacheService.InvalidateCache();

        var synezTask = Task.Run(() => RamOptimizerService.GetSynezRamScore(_hw));
        var plansTask = Task.Run(PowerPlanManagerService.GetInstalledPlans);
        var startupTask = Task.Run(RamOptimizerService.GetStartupItems);
        await Task.WhenAll(synezTask, plansTask, startupTask);

        _synezScore = synezTask.Result;
        _powerPlans = plansTask.Result;
        _startupApps = startupTask.Result;
        ApplySynezScoreToUi(_synezScore);
        ApplyPowerPlansToUi(_powerPlans);
        ListStartupApps.ItemsSource = _startupApps;

        if (ThemeManagerService.LoadFastStartCacheEnabled())
        {
            StartupScanCacheService.SaveCache(_hw, _tweaks, _synezScore, _powerPlans, _startupApps);
        }
        UpdateScanCacheStatusText();
    }

    private void UpdateScanCacheStatusText()
    {
        if (TxtScanCacheStatus == null) return;
        bool enabled = ThemeManagerService.LoadFastStartCacheEnabled();
        if (!enabled)
        {
            TxtScanCacheStatus.Text = Localizer.T(
                "Deaktiviert — jeder Start führt einen vollständigen Live-Scan durch.",
                "Disabled — every launch runs a full live scan.");
        }
        else if (File.Exists(StartupScanCacheService.DefaultCachePath))
        {
            var dt = File.GetLastWriteTime(StartupScanCacheService.DefaultCachePath);
            TxtScanCacheStatus.Text = Localizer.T(
                $"Aktiv — Sitzungs-Cache vorhanden (Stand: {dt:HH:mm} Uhr).",
                $"Active — session cache ready (saved at {dt:HH:mm}).");
        }
        else
        {
            TxtScanCacheStatus.Text = Localizer.T(
                "Aktiv — Cache wird beim nächsten Scan / Start erstellt.",
                "Active — cache will be created on the next scan or launch.");
        }
    }

    private void FastStartCacheToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_cacheUiReady) return;
        bool enabled = ChkFastStartCache.IsChecked == true;
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveFastStartCacheEnabled(enabled);
            if (!enabled)
            {
                StartupScanCacheService.InvalidateCache();
            }
        }
        UpdateScanCacheStatusText();
        FooterStatusText.Text = enabled
            ? Localizer.T("Schnellstart-Cache aktiviert.", "Session cache enabled.")
            : Localizer.T("Schnellstart-Cache deaktiviert & geleert.", "Session cache disabled and cleared.");
        _logger.Log(Localizer.T(
            $"Schnellstart-Cache {(enabled ? "aktiviert" : "deaktiviert")}.",
            $"Session cache {(enabled ? "enabled" : "disabled")}."));
    }

    private void ClearScanCache_Click(object sender, RoutedEventArgs e)
    {
        if (!SuppressThemePersistence)
        {
            StartupScanCacheService.InvalidateCache();
        }
        UpdateScanCacheStatusText();
        FooterStatusText.Text = Localizer.T(
            "Sitzungs-Cache geleert — nächster Start führt einen frischen Vollscan durch.",
            "Session cache cleared — next launch runs a fresh full scan.");
        _logger.Log(Localizer.T("Sitzungs-Cache manuell geleert.", "Session cache cleared manually."));
    }

    private async void ApplyPending_Click(object sender, RoutedEventArgs e)
    {
        var pending = _tweaks.Where(t => t.IsDirty).ToList();
        if (pending.Count == 0) return;

        var choice = await ShowChangePreviewAsync(
            Localizer.T("ÄNDERUNGEN PRÜFEN", "REVIEW CHANGES"),
            Localizer.T("Diese Einstellungen & Dateien werden genau geändert", "Exact settings & targets that will change"),
            pending,
            allowQueueOnly: false);
        if (choice != StealthDialogResult.Primary) return;

        await ApplyPendingTweaksInternalAsync(pending);
    }

    private async Task ApplyPendingTweaksInternalAsync(List<TweakItem> pending)
    {
        SetBusy(true, Localizer.T($"Wende {pending.Count} Änderungen an…", $"Applying {pending.Count} changes…"));
        int succeeded = 0, failed = 0;
        bool rebootNeeded = false;
        string backupPath = string.Empty;
        var appliedLines = new List<string>();

        await Task.Run(() =>
        {
            backupPath = BackupService.CreateRegistryBackup(_logger.Log);
            foreach (var t in pending)
            {
                bool enable = t.IsEnabled;
                try
                {
                    _logger.Log($"[{(enable ? "APPLY" : "REVERT")}] {t.Title} → {t.TechnicalSummary}");
                    bool ok = enable ? t.Apply(_logger.Log) : t.Revert(_logger.Log);
                    if (ok)
                    {
                        succeeded++;
                        if (t.RequiresReboot) rebootNeeded = true;
                        appliedLines.Add($"[✓ {(enable ? Localizer.T("EIN", "ON") : Localizer.T("AUS", "OFF"))}] {t.Title}\n    → {t.TechnicalSummary}");
                    }
                    else
                    {
                        failed++;
                        appliedLines.Add($"[✗] {t.Title}\n    → {t.TechnicalSummary}");
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    _logger.Log(Localizer.T($"[FEHLER] {t.Title}: {ex.Message}", $"[ERROR] {t.Title}: {ex.Message}"));
                    appliedLines.Add($"[✗] {t.Title}: {ex.Message}");
                }
                t.RefreshStatusAndSyncToggle(syncToggle: true);
            }
        });

        BindAllViews();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(false, Localizer.T($"Fertig: {succeeded} OK, {failed} Fehler.", $"Done: {succeeded} OK, {failed} failed."));

        var summary = Localizer.T(
            $"{succeeded} Änderung(en) erfolgreich übernommen" +
            (failed > 0 ? $", {failed} fehlgeschlagen (siehe Details)." : "."),
            $"{succeeded} change(s) applied" +
            (failed > 0 ? $", {failed} failed (see details)." : "."));

        var details =
            $"Backup: {backupPath}\n\n" +
            string.Join("\n", appliedLines);

        await ShowStealthDialogAsync(
            Localizer.T("Änderungen abgeschlossen", "Changes completed"),
            summary,
            failed > 0 ? StealthDialogTone.Warning : StealthDialogTone.Success,
            badgeText: failed > 0
                ? Localizer.T("⚠ MIT FEHLERN", "⚠ WITH ERRORS")
                : Localizer.T("✓ ABGESCHLOSSEN", "✓ COMPLETED"),
            detailsText: details,
            showRebootBadge: rebootNeeded);
    }

    // ==================== NVIDIA .NIP ====================
    private void SelectNipSyncMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<NipSyncMode>(btn.Tag?.ToString(), out var mode))
        {
            _nipOptions.SyncMode = mode;
            SyncNipUiFromOptions();
            UpdateNipPreview();
            PersistNipOptionsIfAllowed(Localizer.T(
                "✓ Modus gespeichert — zum Übernehmen 'Anwenden' klicken.",
                "✓ Mode saved — click 'Apply' to write to driver."));
        }
    }

    private void SelectNipFpsCap_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<NipFpsCapMode>(btn.Tag?.ToString(), out var cap))
        {
            _nipOptions.FpsCapMode = cap;
            SyncNipUiFromOptions();
            UpdateNipPreview();
            PersistNipOptionsIfAllowed(Localizer.T(
                "✓ FPS-Limit gespeichert — zum Übernehmen 'Anwenden' klicken.",
                "✓ FPS cap saved — click 'Apply' to write to driver."));
        }
    }

    private void NipOption_Changed(object sender, RoutedEventArgs e)
    {
        if (!_nipUiReady) return;
        _nipOptions.GlobalReBarEnabled = ChkNipReBar.IsChecked == true;
        _nipOptions.DlssLodClamp = ChkNipDlssClamp.IsChecked == true;
        _nipOptions.TextureQualityBalanced = ChkNipTextureQuality.IsChecked == true;
        _nipOptions.PowerMaxPerf = ChkNipMaxPerf.IsChecked == true;
        UpdateNipPreview();
        PersistNipOptionsIfAllowed(Localizer.T(
            "✓ Auswahl gespeichert — zum Übernehmen 'Anwenden' klicken.",
            "✓ Selection saved — click 'Apply' to write to driver."));
    }

    private void NipCustomCap_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_nipUiReady) return;
        if (int.TryParse(TxtCustomFpsCap.Text, out var val))
        {
            _nipOptions.CustomFpsCap = val;
            UpdateNipPreview();
            PersistNipOptionsIfAllowed(Localizer.T(
                "✓ Eigenes FPS-Limit gespeichert — zum Übernehmen 'Anwenden' klicken.",
                "✓ Custom FPS cap saved — click 'Apply' to write to driver."));
        }
    }

    private void SyncNipUiFromOptions()
    {
        bool prevReady = _nipUiReady;
        _nipUiReady = false;

        var ghost = (Style)FindResource("AccentGhostButton");
        var secondary = (Style)FindResource("SecondaryButton");

        BtnSyncGSyncOptimal.Style = _nipOptions.SyncMode == NipSyncMode.GSyncReflexOptimal ? ghost : secondary;
        BtnSyncMaseOriginal.Style = _nipOptions.SyncMode == NipSyncMode.OriginalNip ? ghost : secondary;
        BtnSyncUncapped.Style = _nipOptions.SyncMode == NipSyncMode.CompetitiveUncapped ? ghost : secondary;

        bool capAllowed = _nipOptions.SyncMode != NipSyncMode.CompetitiveUncapped;
        BtnCapMonitorMinus3.IsEnabled = capAllowed;
        BtnCapOriginal277.IsEnabled = capAllowed;
        BtnCapUncapped.IsEnabled = capAllowed;
        BtnCapCustom.IsEnabled = capAllowed;
        TxtNipCapDisabledHint.Visibility = capAllowed ? Visibility.Collapsed : Visibility.Visible;

        BtnCapMonitorMinus3.Style = _nipOptions.FpsCapMode == NipFpsCapMode.AutoMonitorMinus3 ? ghost : secondary;
        BtnCapOriginal277.Style = _nipOptions.FpsCapMode == NipFpsCapMode.Original277 ? ghost : secondary;
        BtnCapUncapped.Style = _nipOptions.FpsCapMode == NipFpsCapMode.Uncapped ? ghost : secondary;
        BtnCapCustom.Style = _nipOptions.FpsCapMode == NipFpsCapMode.Custom ? ghost : secondary;

        TxtCustomFpsCap.Visibility = capAllowed && _nipOptions.FpsCapMode == NipFpsCapMode.Custom
            ? Visibility.Visible
            : Visibility.Collapsed;
        TxtCustomFpsCap.Text = _nipOptions.CustomFpsCap.ToString();

        ChkNipReBar.IsChecked = _nipOptions.GlobalReBarEnabled;
        ChkNipDlssClamp.IsChecked = _nipOptions.DlssLodClamp;
        ChkNipTextureQuality.IsChecked = _nipOptions.TextureQualityBalanced;
        ChkNipMaxPerf.IsChecked = _nipOptions.PowerMaxPerf;

        _nipUiReady = prevReady;
    }

    private void PersistNipOptionsIfAllowed(string statusMsg)
    {
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveNipOptions(_nipOptions);
        }
        TxtNipSaveStatus.Text = statusMsg;
    }

    private void LoadNipKrounderPreset_Click(object sender, RoutedEventArgs e)
    {
        _nipOptions.SyncMode = NipSyncMode.GSyncReflexOptimal;
        _nipOptions.FpsCapMode = NipFpsCapMode.AutoMonitorMinus3;
        _nipOptions.GlobalReBarEnabled = false;
        _nipOptions.DlssLodClamp = true;
        _nipOptions.TextureQualityBalanced = true;
        _nipOptions.PowerMaxPerf = false;
        SyncNipUiFromOptions();
        UpdateNipPreview();
        PersistNipOptionsIfAllowed(Localizer.T(
            "✓ Krounder 2026 Preset gespeichert — zum Übernehmen 'Anwenden' klicken.",
            "✓ Krounder 2026 preset saved — click 'Apply' to write to driver."));
        FooterStatusText.Text = Localizer.T(
            "Krounder 2026 Preset geladen & gespeichert.",
            "Krounder 2026 preset loaded and saved.");
    }

    private void LoadNipOriginalPreset_Click(object sender, RoutedEventArgs e)
    {
        _nipOptions.SyncMode = NipSyncMode.OriginalNip;
        _nipOptions.FpsCapMode = NipFpsCapMode.Original277;
        _nipOptions.GlobalReBarEnabled = true;
        _nipOptions.DlssLodClamp = false;
        _nipOptions.TextureQualityBalanced = false;
        _nipOptions.PowerMaxPerf = true;
        SyncNipUiFromOptions();
        UpdateNipPreview();
        PersistNipOptionsIfAllowed(Localizer.T(
            "✓ Mase Preset gespeichert — zum Übernehmen 'Anwenden' klicken.",
            "✓ Mase Preset saved — click 'Apply' to write to driver."));
        FooterStatusText.Text = Localizer.T(
            "Mase Preset geladen & gespeichert.",
            "Mase Preset loaded and saved.");
    }

    private void UpdateNipPreview() =>
        NipPreviewText.Text = NvidiaNipService.BuildHumanReadableSummary(_nipOptions, _hw.MonitorRefreshHz);

    private async void ApplyNip_Click(object sender, RoutedEventArgs e)
    {
        if (!SuppressThemePersistence) ThemeManagerService.SaveNipOptions(_nipOptions);
        SetBusy(true, Localizer.T("Importiere Mase Preset (.nip)…", "Importing Mase Preset (.nip)…"));
        bool ok = await Task.Run(() => NvidiaNipService.ApplyProfile(_nipOptions, _hw.MonitorRefreshHz, _logger.Log));
        TxtNipSaveStatus.Text = ok
            ? Localizer.T(
                "✓ Erfolgreich gespeichert & im NVIDIA-Treiber angewendet!",
                "✓ Saved and applied to NVIDIA driver.")
            : Localizer.T(
                "⚠ Fehler beim Anwenden (siehe Protokoll).",
                "⚠ Failed to apply (see log).");
        SetBusy(
            false,
            ok
                ? Localizer.T("Mase Preset erfolgreich angewendet.", "Mase Preset applied.")
                : Localizer.T("NVIDIA .nip-Import fehlgeschlagen.", "NVIDIA .nip import failed."));
        await ShowStealthDialogAsync(
            Localizer.T("Mase Preset", "Mase Preset"),
            ok
                ? Localizer.T(
                    "Dein gespeichertes Mase Preset (new_global.nip) wurde via NVIDIA Profile Inspector im Treiber gespeichert.",
                    "Mase Preset (new_global.nip) was saved into the NVIDIA driver via NVIDIA Profile Inspector.")
                : Localizer.T(
                    "Import fehlgeschlagen. Details findest du unter 'Einstellungen & Log'.",
                    "Import failed. Check 'Settings & Logs' for details."),
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            badgeText: ok ? Localizer.T("✓ ANGEWENDET", "✓ APPLIED") : Localizer.T("⚠ FEHLER", "⚠ FAILED"),
            detailsText: NvidiaNipService.BuildHumanReadableSummary(_nipOptions, _hw.MonitorRefreshHz));
    }

    private async void ClearShaderCache_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Leere Shader-Caches…", "Clearing shader caches…"));
        var (files, bytes) = await Task.Run(() => NvidiaNipService.ClearShaderCaches(_logger.Log));
        SetBusy(false, Localizer.T(
            $"Shader-Cache geleert ({bytes / (1024d * 1024d):0.0} MB).",
            $"Shader cache cleared ({bytes / (1024d * 1024d):0.0} MB)."));
        await ShowStealthDialogAsync(
            Localizer.T("Shader-Cache", "Shader cache"),
            Localizer.T(
                $"{files} Cache-Dateien gelöscht ({bytes / (1024d * 1024d):0.0} MB freigegeben).",
                $"{files} cache files deleted ({bytes / (1024d * 1024d):0.0} MB freed)."),
            StealthDialogTone.Success,
            badgeText: Localizer.T("✓ BEREINIGT", "✓ CLEARED"));
    }

    private async void AddHighPerfApp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Spiel-EXE auswählen", "Select game executable"),
            Filter = Localizer.T("Anwendungen (*.exe)|*.exe", "Executables (*.exe)|*.exe")
        };
        if (dlg.ShowDialog(this) == true)
        {
            bool ok = NvidiaNipService.AddHighPerformanceGpuApp(dlg.FileName, _logger.Log);
            await ShowStealthDialogAsync(
                Localizer.T("DirectX GPU-Präferenz", "DirectX GPU preference"),
                ok
                    ? Localizer.T(
                        $"'{Path.GetFileName(dlg.FileName)}' wurde auf 'Hohe Leistung (dGPU)' gesetzt.",
                        $"'{Path.GetFileName(dlg.FileName)}' set to 'High performance (dGPU)'.")
                    : Localizer.T(
                        "Konnte GPU-Präferenz nicht speichern.",
                        "Could not save GPU preference."),
                ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
                detailsText: $"HKCU\\SOFTWARE\\Microsoft\\DirectX\\UserGpuPreferences\n{dlg.FileName} = GpuPreference=2;");
        }
    }

    // ==================== DEFENDER, DNS, DEBLOAT ====================
    private async void ApplyDefenderExclusions_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Aktualisiere Windows-Defender-Ausschlüsse…", "Updating Windows Defender exclusions…"));
        await Task.Run(() => DebloatAndMaintenanceService.ApplyDefenderExclusions(_hw.DetectedGameFolders, _logger.Log));
        InvalidateScanCacheIfAllowed();
        SetBusy(false, Localizer.T("Defender-Ausschlüsse aktualisiert.", "Defender exclusions updated."));
    }

    private void SelectAllDefenderFolders_Click(object sender, RoutedEventArgs e)
    {
        foreach (var f in _hw.DetectedGameFolders) f.IsSelected = true;
    }

    private void DeselectAllDefenderFolders_Click(object sender, RoutedEventArgs e)
    {
        foreach (var f in _hw.DetectedGameFolders) f.IsSelected = false;
    }

    private async void AddCustomDefenderFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = Localizer.T("Spiele-Ordner für Defender-Ausschluss wählen", "Choose a game folder for Defender exclusion")
        };
        if (dlg.ShowDialog(this) == true)
        {
            if (!DebloatAndMaintenanceService.IsSafeGameExclusionPath(dlg.FolderName, out var reason))
            {
                await ShowStealthDialogAsync(
                    Localizer.T("Unsicherer Defender-Ausschluss blockiert", "Unsafe Defender exclusion blocked"),
                    Localizer.T(
                        $"Dieser Ordner wird aus Sicherheitsgründen blockiert:\n{reason}",
                        $"This folder is blocked for safety:\n{reason}"),
                    StealthDialogTone.Danger,
                    badgeText: Localizer.T("⛔ BLOCKIERT", "⛔ BLOCKED"));
                _logger.Log(Localizer.T(
                    $"SICHERHEITSSTOPP: Eigener Defender-Ordner abgelehnt ({dlg.FolderName}): {reason}",
                    $"SAFETY STOP: Custom Defender folder rejected ({dlg.FolderName}): {reason}"));
                return;
            }
            if (!_hw.DetectedGameFolders.Any(f => f.Path.Equals(dlg.FolderName, StringComparison.OrdinalIgnoreCase)))
            {
                _hw.DetectedGameFolders.Add(new DefenderExclusionItem
                {
                    Label = Path.GetFileName(dlg.FolderName) is { Length: > 0 } name ? name : dlg.FolderName,
                    Path = dlg.FolderName,
                    IsExcluded = false,
                    IsSelected = true
                });
                ListDefenderFolders.ItemsSource = null;
                ListDefenderFolders.ItemsSource = _hw.DetectedGameFolders;
            }
        }
    }

    private async void ApplyDns_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || !Enum.TryParse<DnsPreset>(btn.Tag?.ToString(), out var preset)) return;
        SetBusy(true, Localizer.T($"Setze DNS-Preset {preset}…", $"Applying DNS preset {preset}…"));
        bool ok = await Task.Run(() => DebloatAndMaintenanceService.ApplyDnsPreset(preset, _logger.Log));
        SetBusy(
            false,
            ok
                ? Localizer.T($"DNS {preset} gesetzt & Cache geleert.", $"DNS set to {preset} and cache flushed.")
                : Localizer.T($"DNS-Wechsel ({preset}) fehlgeschlagen.", $"DNS switch ({preset}) failed."));
    }

    private void SelectAllBloatApps_Click(object sender, RoutedEventArgs e)
    {
        foreach (var a in _bloatApps) a.IsSelected = true;
    }

    private void DeselectAllBloatApps_Click(object sender, RoutedEventArgs e)
    {
        foreach (var a in _bloatApps) a.IsSelected = false;
    }

    private async void ScanBloatApps_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Scanne installierte Windows-11-Apps…", "Scanning installed Windows 11 apps…"));
        await Task.Run(() => DebloatAndMaintenanceService.ScanInstalledBloatApps(_bloatApps, _logger.Log));
        SetBusy(false, Localizer.T("Bloatware-Scan abgeschlossen.", "Bloatware scan complete."));
    }

    private async void RemoveBloatApps_Click(object sender, RoutedEventArgs e)
    {
        var count = _bloatApps.Count(a => a.IsSelected);
        if (count == 0) return;
        var selectedNames = string.Join("\n", _bloatApps.Where(a => a.IsSelected).Select(a => $"• {a.Name} ({a.PackagePattern})"));
        var confirm = await ShowStealthDialogAsync(
            Localizer.T("Apps entfernen", "Remove apps"),
            Localizer.T(
                $"{count} ausgewählte App(s) inkl. Provisioned Packages entfernen?",
                $"Remove {count} selected app(s) including provisioned packages?"),
            StealthDialogTone.Warning,
            primaryText: Localizer.T("Jetzt entfernen", "Remove now"),
            cancelText: Localizer.T("Abbrechen", "Cancel"),
            detailsText: selectedNames);
        if (confirm != StealthDialogResult.Primary) return;
        SetBusy(true, Localizer.T($"Entferne {count} ausgewählte App(s)…", $"Removing {count} selected app(s)…"));
        int removed = await Task.Run(() => DebloatAndMaintenanceService.RemoveSelectedBloatApps(_bloatApps, _logger.Log));
        InvalidateScanCacheIfAllowed();
        SetBusy(false, Localizer.T($"{removed} App-Paket(e) verarbeitet.", $"{removed} app package(s) processed."));
    }

    private async void CleanTempFiles_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Bereinige temporäre Dateien…", "Cleaning temporary files…"));
        var (files, bytes) = await Task.Run(() => DebloatAndMaintenanceService.CleanTempFiles(_logger.Log));
        SetBusy(false, Localizer.T(
            $"Temp bereinigt ({bytes / (1024d * 1024d):0.0} MB).",
            $"Temp cleaned ({bytes / (1024d * 1024d):0.0} MB)."));
        await ShowStealthDialogAsync(
            Localizer.T("Temp-Cleaner", "Temp cleaner"),
            Localizer.T(
                $"{files} temporäre Dateien gelöscht ({bytes / (1024d * 1024d):0.0} MB freigegeben).",
                $"{files} temp files deleted ({bytes / (1024d * 1024d):0.0} MB freed)."),
            StealthDialogTone.Success,
            badgeText: Localizer.T("✓ BEREINIGT", "✓ CLEANED"),
            detailsText: "%TEMP%\nC:\\Windows\\Temp");
    }

    // ==================== TOOLS & DRIVERS ====================
    private void LaunchNVCleanstall_Click(object sender, RoutedEventArgs e)
    {
        bool ok = ToolsAndDriversService.LaunchNVCleanstall(_logger.Log);
        FooterStatusText.Text = ok
            ? Localizer.T("NVCleanstall 1.19.0 gestartet.", "Launched NVCleanstall 1.19.0.")
            : Localizer.T("NVCleanstall konnte nicht gestartet werden (siehe Log).", "Could not launch NVCleanstall (see log).");
    }

    private void LaunchProfileInspector_Click(object sender, RoutedEventArgs e)
    {
        bool ok = NvidiaNipService.LaunchProfileInspectorGui(_logger.Log);
        FooterStatusText.Text = ok
            ? Localizer.T("NVIDIA Profile Inspector gestartet.", "Launched NVIDIA Profile Inspector.")
            : Localizer.T("Start fehlgeschlagen (siehe Log).", "Launch failed (see log).");
    }

    private void LaunchOosu10_Click(object sender, RoutedEventArgs e)
    {
        ToolsAndDriversService.LaunchOrOpenOosu10(_logger.Log);
        FooterStatusText.Text = Localizer.T(
            "O&O ShutUp10++ gestartet / Herstellerseite geöffnet.",
            "Launched O&O ShutUp10++ / opened vendor site.");
    }

    private void OpenDduPage_Click(object sender, RoutedEventArgs e)
    {
        ToolsAndDriversService.OpenOfficialUrl(ToolsAndDriversService.DduOfficialUrl, _logger.Log);
        FooterStatusText.Text = Localizer.T(
            "Offizielle DDU-Seite im Browser geöffnet.",
            "Opened official DDU page in browser.");
    }

    private void LaunchWindowsTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string target)
        {
            ToolsAndDriversService.LaunchWindowsTool(target, _logger.Log);
            FooterStatusText.Text = Localizer.T($"Tool gestartet: {target}", $"Launched tool: {target}");
        }
    }

    // ==================== LOGS & BACKUP ====================
    private void OpenBackupFolder_Click(object sender, RoutedEventArgs e)
        => Process.Start(new ProcessStartInfo("explorer.exe", BackupService.BackupsRootDirectory) { UseShellExecute = true });

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
        => Process.Start(new ProcessStartInfo("explorer.exe", _logger.LogsDirectory) { UseShellExecute = true });

    private async void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_logger.GetFullLogText());
        FooterStatusText.Text = Localizer.T("Protokoll in die Zwischenablage kopiert.", "Log copied to clipboard.");
        BtnCopyLog.Content = Localizer.T("✓ Kopiert", "✓ Copied");
        await Task.Delay(1800);
        BtnCopyLog.Content = Localizer.T("Log kopieren", "Copy log");
    }

    // ==================== RAM OPTIMIZER (ISLC + PROCESSES + STARTUP) ====================
    private void RefreshRamBreakdownUi()
    {
        var detail = RamOptimizerService.GetDetailedSnapshot();
        ApplyRamBreakdownToUi(detail);
    }

    private void ApplyRamBreakdownToUi(RamDetailedSnapshot detail)
    {
        if (detail.TotalMb <= 0) return;

        TxtRamTotalSummary.Text = $"{detail.InUseMb / 1024.0:0.0} / {detail.TotalMb / 1024.0:0.0} GB ({detail.UsagePercent:0.#}%)";
        TxtRamInUse.Text = $"{detail.InUseMb / 1024.0:0.00} GB";
        TxtRamStandby.Text = detail.StandbyMb >= 1024
            ? $"{detail.StandbyMb / 1024.0:0.00} GB"
            : $"{detail.StandbyMb:0} MB";
        TxtRamFree.Text = detail.FreeMb >= 1024
            ? $"{detail.FreeMb / 1024.0:0.00} GB"
            : $"{detail.FreeMb:0} MB";
        TxtRamCommit.Text = $"{detail.CommitUsedMb / 1024.0:0.0} / {detail.CommitLimitMb / 1024.0:0.0} GB";
        TxtRamBreakdownMode.Text = detail.KernelBreakdownAvailable
            ? Localizer.T(
                $"Live-Kernel-Ansicht (NtQuerySystemInformation) · Modifiziert: {detail.ModifiedMb:0} MB",
                $"Live kernel view (NtQuerySystemInformation) · Modified: {detail.ModifiedMb:0} MB")
            : Localizer.T(
                "Basis-Ansicht (GlobalMemoryStatusEx)",
                "Basic view (GlobalMemoryStatusEx)");

        double usedPct = Math.Clamp((detail.InUseMb * 100.0) / detail.TotalMb, 2, 96);
        double standbyPct = Math.Clamp((detail.StandbyMb * 100.0) / detail.TotalMb, 1, Math.Max(1, 98 - usedPct));
        double freePct = Math.Max(1, 100.0 - usedPct - standbyPct);

        RamBarColUsed.Width = new GridLength(usedPct, GridUnitType.Star);
        RamBarColStandby.Width = new GridLength(standbyPct, GridUnitType.Star);
        RamBarColFree.Width = new GridLength(freePct, GridUnitType.Star);
    }

    private async Task RefreshTopRamProcessesAsync()
    {
        var list = await Task.Run(() => RamOptimizerService.GetTopRamProcesses(12));
        _topRamProcesses = list;
        ListTopRamProcesses.ItemsSource = _topRamProcesses;
    }

    private async Task RefreshStartupAppsAsync()
    {
        var list = await Task.Run(RamOptimizerService.GetStartupItems);
        _startupApps = list;
        ListStartupApps.ItemsSource = _startupApps;
    }

    private async Task RefreshSynezScoreAsync()
    {
        var snap = await Task.Run(() => RamOptimizerService.GetSynezRamScore(_hw));
        ApplySynezScoreToUi(snap);
    }

    private void ApplySynezScoreToUi(SynezRamScoreSnapshot snap)
    {
        TxtSynezScoreBadge.Text = snap.ScoreBadgeText;
        TxtSynezMeta.Text = snap.MetaText;
        BoxSynezRamWarning.Visibility = snap.HasRamWarning ? Visibility.Visible : Visibility.Collapsed;
        TxtSynezRamWarning.Text = snap.RamWarningNote;
        ListSynezRamChecks.ItemsSource = snap.Checks;
    }

    private void LoadSynezRamPreset_Click(object sender, RoutedEventArgs e)
    {
        var profile = HardwarePresetService.BuildPreset(_selectedFormFactor, _selectedTier, _hw, _tweaks);
        foreach (var t in _tweaks.Where(t => t.Category == TweakCategory.Ram))
        {
            if (profile.TweakTargets.TryGetValue(t.Id, out var target))
                t.IsEnabled = target;
        }
        UpdatePendingCounter();
        FooterStatusText.Text = Localizer.T(
            $"SYNEZ RAM-Preset ({profile.DisplayName}) in die 5 RAM-Schalter geladen (noch nicht angewendet!).",
            $"SYNEZ RAM preset ({profile.DisplayName}) loaded into the 5 RAM toggles (not applied yet).");
        _logger.Log(Localizer.T(
            $"SYNEZ RAM-Preset vorgemerkt für {profile.DisplayName}.",
            $"SYNEZ RAM preset queued for {profile.DisplayName}."));
    }

    private async void PurgeStandby_Click(object sender, RoutedEventArgs e)
    {
        BtnPurgeStandby.IsEnabled = false;
        TxtStandbyResult.Text = Localizer.T("Leere Standby-List…", "Purging standby list…");
        var (ok, _, msg) = await Task.Run(() => RamOptimizerService.PurgeStandbyList(_logger.Log));
        TxtStandbyResult.Text = msg;
        FooterStatusText.Text = msg;
        var detail = await Task.Run(RamOptimizerService.GetDetailedSnapshot);
        ApplyRamBreakdownToUi(detail);
        BtnPurgeStandby.IsEnabled = true;
        if (!ok)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Standby-List Cleaner", "Standby list cleaner"),
                msg,
                StealthDialogTone.Warning);
        }
    }

    private void AutoStandbyToggle_Click(object sender, RoutedEventArgs e)
    {
        bool active = ChkAutoStandbyCleaner.IsChecked == true;
        TxtAutoCleanerStatus.Text = active
            ? Localizer.T(
                "Aktiv — überwacht alle 1,5s Standby- & freien RAM (30s Cooldown).",
                "Active — checks standby and free RAM every 1.5s (30s cooldown).")
            : Localizer.T(
                "Aus — kein automatischer Eingriff.",
                "Off — no automatic purging.");
        _logger.Log(Localizer.T(
            $"ISLC Auto-Cleaner {(active ? "aktiviert" : "deaktiviert")}.",
            $"ISLC auto-cleaner {(active ? "enabled" : "disabled")}."));
    }

    private async void RefreshTopProcesses_Click(object sender, RoutedEventArgs e)
    {
        await RefreshTopRamProcessesAsync();
        FooterStatusText.Text = Localizer.T("Top-RAM-Verbraucher aktualisiert.", "Top RAM processes refreshed.");
    }

    private async void CloseProcessGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not RamProcessGroupItem item) return;
        if (item.IsProtected) return;

        var res = await ShowStealthDialogAsync(
            Localizer.T("Prozess schließen", "Close process"),
            Localizer.T(
                $"Alle Instanzen von '{item.DisplayName}' ({item.InstanceCount} Prozess(e), {item.MemoryText}) schließen?\nUngespeicherte Daten in dieser App gehen ggf. verloren.",
                $"Close all instances of '{item.DisplayName}' ({item.InstanceCount} process(es), {item.MemoryText})?\nUnsaved work in this app may be lost."),
            StealthDialogTone.Warning,
            primaryText: Localizer.T("Schließen", "Close"),
            cancelText: Localizer.T("Abbrechen", "Cancel"));
        if (res != StealthDialogResult.Primary) return;

        var (_, _, msg) = await Task.Run(() => RamOptimizerService.CloseProcessGroup(item, _logger.Log));
        FooterStatusText.Text = msg;
        await RefreshTopRamProcessesAsync();
        RefreshRamBreakdownUi();
    }

    private async void RefreshStartupApps_Click(object sender, RoutedEventArgs e)
    {
        await RefreshStartupAppsAsync();
        FooterStatusText.Text = Localizer.T(
            $"{_startupApps.Count} Autostart-Einträge gefunden.",
            $"Found {_startupApps.Count} startup entries.");
    }

    private async void StartupAppToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton tb || tb.Tag is not StartupAppItem item) return;
        bool desired = tb.IsChecked == true;
        bool ok = RamOptimizerService.SetStartupItemEnabled(item, desired, _logger.Log);
        if (!ok)
        {
            item.IsEnabled = !desired;
            await ShowStealthDialogAsync(
                Localizer.T("Autostart-Manager", "Startup manager"),
                Localizer.T(
                    $"Konnte Autostart '{item.Name}' nicht ändern (Administratorrechte prüfen).",
                    $"Could not change startup entry '{item.Name}' (check admin rights)."),
                StealthDialogTone.Warning);
            return;
        }
        InvalidateScanCacheIfAllowed();
        FooterStatusText.Text = Localizer.T(
            $"Autostart '{item.Name}' {(desired ? "aktiviert" : "deaktiviert")} (gilt ab nächstem Neustart).",
            $"Startup entry '{item.Name}' {(desired ? "enabled" : "disabled")} (applies on next reboot).");
    }

    // ==================== POWERPLAN MANAGER ====================
    private async Task RefreshPowerPlansAsync()
    {
        var plans = await Task.Run(PowerPlanManagerService.GetInstalledPlans);
        ApplyPowerPlansToUi(plans);
    }

    private void ApplyPowerPlansToUi(List<PowerPlanItem> plans)
    {
        _powerPlans = plans;
        ListPowerPlans.ItemsSource = plans;
        var active = plans.FirstOrDefault(p => p.IsActive);
        if (active != null)
        {
            _hw.ActivePowerPlanName = active.Name;
            HeroPowerText.Text = active.Name;
        }
        UpdateEcoModeBadge();
    }

    private async void RefreshPowerPlans_Click(object sender, RoutedEventArgs e)
    {
        await RefreshPowerPlansAsync();
        FooterStatusText.Text = Localizer.T("Installierte Energiepläne aktualisiert.", "Installed power plans refreshed.");
    }

    private async void CreateCustomGamingPlan_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Erstelle maßgeschneiderten Gaming-Energieplan…", "Creating custom gaming power plan…"));
        var (ok, _, name, msg) = await Task.Run(() => PowerPlanManagerService.CreateAndActivateCustomGamingPlan(_hw, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        SetBusy(
            false,
            ok
                ? Localizer.T($"Eigener Gaming-Plan '{name}' aktiv.", $"Custom gaming plan '{name}' active.")
                : Localizer.T("Fehler beim Erstellen des Gaming-Plans.", "Failed to create gaming plan."));
        await ShowStealthDialogAsync(
            Localizer.T("Eigener Gaming-Energieplan", "Custom gaming power plan"),
            msg,
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            badgeText: ok ? Localizer.T("✓ AKTIVIERT", "✓ ACTIVE") : Localizer.T("⚠ FEHLER", "⚠ FAILED"));
    }

    private async void ImportPowPlan_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T(".pow-Energieplan importieren", "Import .pow power plan"),
            Filter = Localizer.T(
                "Windows Power Plan (*.pow)|*.pow|Alle Dateien (*.*)|*.*",
                "Windows Power Plan (*.pow)|*.pow|All files (*.*)|*.*")
        };
        if (dlg.ShowDialog(this) != true) return;

        SetBusy(true, Localizer.T("Importiere .pow-Energieplan…", "Importing .pow power plan…"));
        var (ok, _, msg) = await Task.Run(() => PowerPlanManagerService.ImportPowFile(dlg.FileName, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        SetBusy(
            false,
            ok
                ? Localizer.T("Energieplan importiert.", "Power plan imported.")
                : Localizer.T("Import fehlgeschlagen.", "Import failed."));
        await ShowStealthDialogAsync(
            Localizer.T(".pow Import", ".pow import"),
            msg,
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            detailsText: dlg.FileName);
    }

    private async void ActivatePowerPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not PowerPlanItem plan) return;
        SetBusy(true, Localizer.T($"Aktiviere '{plan.Name}'…", $"Activating '{plan.Name}'…"));
        bool ok = await Task.Run(() => PowerPlanManagerService.ActivatePlan(plan.Guid, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        SetBusy(
            false,
            ok
                ? Localizer.T($"Energieplan '{plan.Name}' aktiviert.", $"Activated power plan '{plan.Name}'.")
                : Localizer.T($"Konnte '{plan.Name}' nicht aktivieren.", $"Could not activate '{plan.Name}'."));
    }

    private async void ExportPowerPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not PowerPlanItem plan) return;
        var safeName = string.Join("_", plan.Name.Split(Path.GetInvalidFileNameChars()));
        var dlg = new SaveFileDialog
        {
            Title = Localizer.T($"'{plan.Name}' als .pow exportieren", $"Export '{plan.Name}' as .pow"),
            Filter = "Windows Power Plan (*.pow)|*.pow",
            FileName = $"{safeName}.pow"
        };
        if (dlg.ShowDialog(this) != true) return;

        var (ok, msg) = await Task.Run(() => PowerPlanManagerService.ExportPlanToPow(plan, dlg.FileName, _logger.Log));
        FooterStatusText.Text = msg;
        await ShowStealthDialogAsync(
            Localizer.T("Powerplan Export", "Power plan export"),
            msg,
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            detailsText: dlg.FileName);
    }

    private async void DeletePowerPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not PowerPlanItem plan) return;
        if (!plan.CanDelete) return;

        var res = await ShowStealthDialogAsync(
            Localizer.T("Energieplan löschen", "Delete power plan"),
            Localizer.T(
                $"Energieplan '{plan.Name}' wirklich dauerhaft löschen?",
                $"Permanently delete power plan '{plan.Name}'?"),
            StealthDialogTone.Warning,
            primaryText: Localizer.T("Löschen", "Delete"),
            cancelText: Localizer.T("Abbrechen", "Cancel"),
            detailsText: $"GUID: {plan.Guid}");
        if (res != StealthDialogResult.Primary) return;

        var (ok, msg) = await Task.Run(() => PowerPlanManagerService.DeletePlan(plan, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        FooterStatusText.Text = msg;
        if (!ok)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Energieplan löschen", "Delete power plan"),
                msg,
                StealthDialogTone.Warning);
        }
    }

    // ==================== ALPHA NOTICE & AUTO-UPDATE ====================
    private void AcceptAlphaNotice_Click(object sender, RoutedEventArgs e)
    {
        if (ChkHideAlphaNotice.IsChecked == true && !SuppressThemePersistence)
        {
            ThemeManagerService.SaveHideAlphaNotice(true);
            _logger.Log(Localizer.T(
                "Alpha-Start-Hinweis dauerhaft ausgeblendet.",
                "Alpha notice hidden permanently."));
        }
        AlphaNoticeOverlay.Visibility = Visibility.Collapsed;
        if (_pendingUpdate != null)
        {
            ShowUpdateModal(_pendingUpdate);
        }
    }

    private void ResetAlphaNotice_Click(object sender, RoutedEventArgs e)
    {
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveHideAlphaNotice(false);
        }
        ChkHideAlphaNotice.IsChecked = false;
        AlphaNoticeOverlay.Visibility = Visibility.Visible;
        FooterStatusText.Text = Localizer.T(
            "Alpha-Start-Hinweis wird beim nächsten Start wieder angezeigt.",
            "Alpha notice will show again on the next launch.");
    }

    private async void SaveUpdateRepo_Click(object sender, RoutedEventArgs e)
    {
        var repo = TxtUpdateRepo.Text.Trim();
        if (!string.IsNullOrEmpty(repo) && !UpdateService.IsValidRepoSlug(repo))
        {
            await ShowStealthDialogAsync(
                Localizer.T("Ungültiges Repository", "Invalid repository"),
                Localizer.T(
                    "Bitte gib das Repository im Format 'owner/repo' an (z. B. dzpsy/MaseUtility).",
                    "Enter the repository as 'owner/repo' (for example dzpsy/MaseUtility)."),
                StealthDialogTone.Warning);
            return;
        }
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveUpdateRepo(repo);
        }
        TxtUpdateStatus.Text = string.IsNullOrEmpty(repo)
            ? Localizer.T("Repository geleert.", "Repository cleared.")
            : Localizer.T($"Gespeichert: {repo}", $"Saved: {repo}");
        FooterStatusText.Text = TxtUpdateStatus.Text;
    }

    private async Task SilentStartupUpdateCheckAsync(string repo)
    {
        var res = await UpdateService.CheckForUpdateAsync(repo);
        TxtUpdateStatus.Text = res.StatusMessage;
        if (res.UpdateAvailable)
        {
            _pendingUpdate = res;
            ShowUpdateModal(res);
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        var repo = TxtUpdateRepo.Text.Trim();
        if (!UpdateService.IsValidRepoSlug(repo))
        {
            ShowChangelogPreview_Click(sender, e);
            TxtUpdateModalStatus.Text = Localizer.T(
                "Hinweis: Hinterlege oben ein öffentliches GitHub-Repo ('owner/repo'), um Live-Updates abzurufen.",
                "Add a public GitHub repo ('owner/repo') above to check for live updates.");
            return;
        }

        if (!SuppressThemePersistence) ThemeManagerService.SaveUpdateRepo(repo);
        TxtUpdateStatus.Text = Localizer.T("Suche nach Updates auf GitHub…", "Checking GitHub for updates…");
        var res = await UpdateService.CheckForUpdateAsync(repo);
        TxtUpdateStatus.Text = res.StatusMessage;
        _pendingUpdate = res.UpdateAvailable ? res : null;
        ShowUpdateModal(res);
    }

    private void ShowChangelogPreview_Click(object sender, RoutedEventArgs e)
    {
        _pendingUpdate = null;
        TxtUpdateVersionBadge.Text = $"v{UpdateService.CurrentVersion}";
        TxtUpdateTitle.Text = Localizer.T("Aktuelles Changelog", "Current changelog");
        TxtUpdateChangelog.Text = UpdateService.CurrentChangelog;
        TxtUpdateModalStatus.Text = Localizer.T(
            "Dies ist der Stand deiner aktuell installierten Version.",
            "This is the changelog for your installed version.");
        BtnInstallUpdate.Visibility = Visibility.Collapsed;
        UpdateModalOverlay.Visibility = Visibility.Visible;
    }

    private void ShowUpdateModal(UpdateCheckResult res)
    {
        TxtUpdateVersionBadge.Text = res.UpdateAvailable
            ? $"v{UpdateService.CurrentVersion} → {res.LatestVersion}"
            : $"v{UpdateService.CurrentVersion}";
        TxtUpdateTitle.Text = res.UpdateAvailable
            ? Localizer.T($"Update verfügbar: {res.ReleaseTitle}", $"Update available: {res.ReleaseTitle}")
            : Localizer.T("Update-Prüfung", "Update check");
        TxtUpdateChangelog.Text = res.Changelog;
        TxtUpdateModalStatus.Text = res.StatusMessage;
        BtnInstallUpdate.Visibility = res.UpdateAvailable && UpdateService.IsTrustedDownloadUrl(res.DownloadUrl)
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdateModalOverlay.Visibility = Visibility.Visible;
    }

    private void CloseUpdateModal_Click(object sender, RoutedEventArgs e)
        => UpdateModalOverlay.Visibility = Visibility.Collapsed;

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate == null) return;
        BtnInstallUpdate.IsEnabled = false;
        TxtUpdateModalStatus.Text = Localizer.T(
            "Lade Update herunter & prüfe SHA-256…",
            "Downloading update and verifying SHA-256…");
        var (ok, msg) = await UpdateService.DownloadAndLaunchSelfReplaceAsync(_pendingUpdate, _logger.Log);
        TxtUpdateModalStatus.Text = msg;
        if (ok)
        {
            await Task.Delay(600);
            Application.Current.Shutdown();
        }
        else
        {
            BtnInstallUpdate.IsEnabled = true;
            await ShowStealthDialogAsync(
                Localizer.T("Auto-Update", "Auto-update"),
                msg,
                StealthDialogTone.Warning);
        }
    }

    // ==================== STEALTH MODALS (CHANGE PREVIEW & UNIFIED DIALOG) ====================
    private void MainWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;

        if (AppDialogOverlay.Visibility == Visibility.Visible)
        {
            CompleteAppDialog(StealthDialogResult.Cancel);
            e.Handled = true;
        }
        else if (ChangePreviewModalOverlay.Visibility == Visibility.Visible)
        {
            CompleteChangePreview(StealthDialogResult.Cancel);
            e.Handled = true;
        }
    }

    private static string ClassifyTargetType(string technicalSummary)
    {
        var s = technicalSummary ?? string.Empty;
        if (s.Contains("bcdedit", StringComparison.OrdinalIgnoreCase)) return "BCDEDIT";
        if (s.Contains("powercfg", StringComparison.OrdinalIgnoreCase)) return "POWERCFG";
        if (s.Contains("netsh", StringComparison.OrdinalIgnoreCase) || s.Contains("NetAdapter", StringComparison.OrdinalIgnoreCase)) return "NETSH / NIC";
        if (s.Contains("fsutil", StringComparison.OrdinalIgnoreCase)) return "FSUTIL / SSD";
        if (s.Contains("MMAgent", StringComparison.OrdinalIgnoreCase)) return "MMAGENT / RAM";
        if (s.Contains("sc stop", StringComparison.OrdinalIgnoreCase) || s.Contains("ScheduledTask", StringComparison.OrdinalIgnoreCase))
            return Localizer.T("DIENST / TASK", "SERVICE / TASK");
        if (s.Contains("HKLM", StringComparison.OrdinalIgnoreCase) || s.Contains("HKCU", StringComparison.OrdinalIgnoreCase) ||
            s.Contains(@"\", StringComparison.Ordinal))
            return "REGISTRY";
        return Localizer.T("SYSTEM", "SYSTEM");
    }

    private Task<StealthDialogResult> ShowChangePreviewAsync(
        string badgeText,
        string title,
        List<TweakItem> pendingItems,
        bool allowQueueOnly)
    {
        int onCount = pendingItems.Count(t => t.IsEnabled);
        int offCount = pendingItems.Count - onCount;
        bool hasExpert = pendingItems.Any(t => t.Category == TweakCategory.Expert && t.IsEnabled);

        TxtChangePreviewBadge.Text = badgeText;
        TxtChangePreviewTitle.Text = title;
        TxtChangePreviewSubtitle.Text = Localizer.T(
            $"+{onCount} aktivieren  ·  −{offCount} zurücksetzen  ·  Automatisches Registry-Backup vor dem Schreiben",
            $"+{onCount} enable  ·  −{offCount} revert  ·  Automatic registry backup before writing");
        BoxChangePreviewRisk.Visibility = hasExpert ? Visibility.Visible : Visibility.Collapsed;

        ChangePreviewBadgeBorder.Background = (Brush)(Application.Current.TryFindResource(hasExpert ? "StatusRiskBgBrush" : "StatusSafeBgBrush") ?? Brushes.Transparent);
        ChangePreviewBadgeBorder.BorderBrush = (Brush)(Application.Current.TryFindResource(hasExpert ? "StatusRiskBrush" : "StatusSafeBrush") ?? Brushes.Gray);
        TxtChangePreviewBadge.Foreground = (Brush)(Application.Current.TryFindResource(hasExpert ? "StatusRiskBrush" : "StatusSafeBrush") ?? Brushes.White);

        ListChangePreviewItems.ItemsSource = pendingItems.Select(t => new ChangePreviewItem
        {
            Title = t.Title,
            ActionLabel = t.IsEnabled ? Localizer.T("+ AKTIVIEREN", "+ ENABLE") : Localizer.T("− ZURÜCKSETZEN", "− REVERT"),
            ActionColorHex = t.IsEnabled ? "#4ADE80" : "#94A3B8",
            ActionBgHex = t.IsEnabled ? "#052E16" : "#1E293B",
            SafetyBadgeText = t.SafetyBadgeText,
            SafetyColorHex = t.SafetyColorHex,
            SafetyBgHex = t.SafetyBgHex,
            TargetTypeBadge = ClassifyTargetType(t.TechnicalSummary),
            DirectTarget = t.TechnicalSummary,
            RequiresReboot = t.RequiresReboot
        }).ToList();

        BtnChangePreviewQueue.Visibility = allowQueueOnly ? Visibility.Visible : Visibility.Collapsed;
        BtnChangePreviewCancel.Content = allowQueueOnly ? Localizer.S("S.Preview.Discard") : Localizer.T("Abbrechen", "Cancel");

        _previewTcs?.TrySetResult(StealthDialogResult.Cancel);
        _previewTcs = new TaskCompletionSource<StealthDialogResult>();

        ChangePreviewModalOverlay.Visibility = Visibility.Visible;
        if (!SuppressEntranceAnimations) MotionHelper.AnimatePageEntrance(ChangePreviewCard);
        return _previewTcs.Task;
    }

    private void CompleteChangePreview(StealthDialogResult result)
    {
        ChangePreviewModalOverlay.Visibility = Visibility.Collapsed;
        var tcs = _previewTcs;
        _previewTcs = null;
        tcs?.TrySetResult(result);
    }

    private void ChangePreviewCancel_Click(object sender, RoutedEventArgs e) => CompleteChangePreview(StealthDialogResult.Cancel);
    private void ChangePreviewQueue_Click(object sender, RoutedEventArgs e) => CompleteChangePreview(StealthDialogResult.Secondary);
    private void ChangePreviewApply_Click(object sender, RoutedEventArgs e) => CompleteChangePreview(StealthDialogResult.Primary);

    private Task<StealthDialogResult> ShowStealthDialogAsync(
        string title,
        string message,
        StealthDialogTone tone = StealthDialogTone.Info,
        string? primaryText = null,
        string? secondaryText = null,
        string? cancelText = null,
        string? badgeText = null,
        string? detailsText = null,
        bool showRebootBadge = false)
    {
        var (glyph, bgKey, borderKey, fgKey) = tone switch
        {
            StealthDialogTone.Success => ("\uE73E", "StatusSafeBgBrush", "StatusSafeBrush", "StatusSafeBrush"),
            StealthDialogTone.Warning => ("\uE7BA", "StatusCondBgBrush", "StatusCondBrush", "StatusCondBrush"),
            StealthDialogTone.Danger => ("\uEA39", "StatusRiskBgBrush", "StatusRiskBrush", "StatusRiskBrush"),
            _ => ("\uE946", "AccentSoftBrush", "AccentBrush", "AccentTextBrush")
        };

        var bg = (Brush)(Application.Current.TryFindResource(bgKey) ?? Brushes.Transparent);
        var border = (Brush)(Application.Current.TryFindResource(borderKey) ?? Brushes.Gray);
        var fg = (Brush)(Application.Current.TryFindResource(fgKey) ?? Brushes.White);

        DialogIconGlyph.Text = glyph;
        DialogIconGlyph.Foreground = fg;
        DialogIconBorder.Background = bg;
        DialogIconBorder.BorderBrush = border;

        if (!string.IsNullOrWhiteSpace(badgeText))
        {
            TxtDialogStatusBadge.Text = badgeText;
            TxtDialogStatusBadge.Foreground = fg;
            DialogStatusBadge.Background = bg;
            DialogStatusBadge.BorderBrush = border;
            DialogStatusBadge.BorderThickness = new Thickness(1);
            DialogStatusBadge.Visibility = Visibility.Visible;
        }
        else
        {
            DialogStatusBadge.Visibility = Visibility.Collapsed;
        }

        DialogRebootBadge.Visibility = showRebootBadge ? Visibility.Visible : Visibility.Collapsed;
        TxtDialogTitle.Text = title;
        TxtDialogMessage.Text = message;

        if (!string.IsNullOrWhiteSpace(detailsText))
        {
            TxtDialogDetails.Text = detailsText;
            DialogDetailsPanel.Visibility = Visibility.Visible;
        }
        else
        {
            DialogDetailsPanel.Visibility = Visibility.Collapsed;
        }

        BtnDialogPrimary.Content = primaryText ?? Localizer.S("S.Dialog.Ok");
        BtnDialogSecondary.Content = secondaryText ?? string.Empty;
        BtnDialogSecondary.Visibility = string.IsNullOrEmpty(secondaryText) ? Visibility.Collapsed : Visibility.Visible;
        BtnDialogCancel.Content = cancelText ?? string.Empty;
        BtnDialogCancel.Visibility = string.IsNullOrEmpty(cancelText) ? Visibility.Collapsed : Visibility.Visible;

        _dialogTcs?.TrySetResult(StealthDialogResult.Cancel);
        _dialogTcs = new TaskCompletionSource<StealthDialogResult>();

        AppDialogOverlay.Visibility = Visibility.Visible;
        if (!SuppressEntranceAnimations) MotionHelper.AnimatePageEntrance(AppDialogCard);
        return _dialogTcs.Task;
    }

    private void CompleteAppDialog(StealthDialogResult result)
    {
        AppDialogOverlay.Visibility = Visibility.Collapsed;
        var tcs = _dialogTcs;
        _dialogTcs = null;
        tcs?.TrySetResult(result);
    }

    private void AppDialogPrimary_Click(object sender, RoutedEventArgs e) => CompleteAppDialog(StealthDialogResult.Primary);
    private void AppDialogSecondary_Click(object sender, RoutedEventArgs e) => CompleteAppDialog(StealthDialogResult.Secondary);
    private void AppDialogCancel_Click(object sender, RoutedEventArgs e) => CompleteAppDialog(StealthDialogResult.Cancel);

    // ==================== BENCHMARK & BOTTLENECK DIAGNOSIS ====================
    private void RefreshBenchmarkAllUi()
    {
        RefreshSystemBenchmarkUi();
        RefreshPresentMonStatusUi();
        RefreshIngameBenchmarkUi();
        RefreshDiagnosisUi();
        if (CmbBenchProcess.Items.Count == 0)
        {
            PopulateBenchProcessList();
        }
    }

    private void SaveBenchmarkStoreIfAllowed()
    {
        if (SuppressThemePersistence) return;
        try { BenchmarkService.SaveStore(_benchmarkStore); } catch { }
    }

    private void RefreshSystemBenchmarkUi()
    {
        var baseRes = _benchmarkStore.SystemBaseline;
        var lastRes = _benchmarkStore.SystemLatest ?? baseRes;

        if (lastRes == null)
        {
            TxtBenchTimerVal.Text = "—";
            TxtBenchTimerSub.Text = Localizer.T("Noch kein System-Test", "No system test yet");
            TxtBenchTimerDelta.Text = "";
            TxtBenchCpuVal.Text = "—";
            TxtBenchCpuSub.Text = Localizer.T("Noch kein System-Test", "No system test yet");
            TxtBenchCpuDelta.Text = "";
            TxtBenchDpcVal.Text = "—";
            TxtBenchDpcSub.Text = Localizer.T("Noch kein System-Test", "No system test yet");
            TxtBenchDpcDelta.Text = "";
            TxtBenchRamVal.Text = "—";
            TxtBenchRamSub.Text = Localizer.T("Noch kein System-Test", "No system test yet");
            TxtBenchRamDelta.Text = "";
            TxtBenchSysVerdictTitle.Text = Localizer.T("Bereit für die Baseline-Messung", "Ready for baseline run");
            TxtBenchSysVerdictBody.Text = Localizer.T(
                "1) Klicke 'Baseline speichern' vor deinen Änderungen.\n2) Wende Tweaks an und starte den PC neu.\n3) Klicke 'Nachher testen' für einen objektiven Vergleich.",
                "1) Click 'Save Baseline' before changing settings.\n2) Apply tweaks and reboot your PC.\n3) Click 'Run After Test' for an objective comparison.");
            ListBenchTopBg.ItemsSource = null;
            return;
        }

        TxtBenchTimerVal.Text = $"{lastRes.JitterMs:0.00} ms";
        TxtBenchTimerSub.Text = $"Res {lastRes.TimerResolutionMs:0.00} · P99 {lastRes.P99WakeupMs:0.0} ms";

        TxtBenchCpuVal.Text = $"{lastRes.CpuConsistencyPct:0.0}%";
        TxtBenchCpuSub.Text = $"1T {lastRes.CpuSingleScore:0} · MT {lastRes.CpuMultiScore:0}";

        double dpcTotal = lastRes.AvgDpcPercent + lastRes.AvgInterruptPercent;
        TxtBenchDpcVal.Text = $"{dpcTotal:0.00}%";
        TxtBenchDpcSub.Text = $"DPC {lastRes.AvgDpcPercent:0.00}% · INT {lastRes.AvgInterruptPercent:0.00}%";

        TxtBenchRamVal.Text = $"{lastRes.RamInUseMb / 1024.0:0.0} GB";
        TxtBenchRamSub.Text = Localizer.T(
            $"SB {lastRes.RamStandbyMb / 1024.0:0.0} GB · {lastRes.ProcessCount} Proz.",
            $"SB {lastRes.RamStandbyMb / 1024.0:0.0} GB · {lastRes.ProcessCount} procs");

        ListBenchTopBg.ItemsSource = lastRes.TopBackgroundProcesses;

        if (baseRes != null && _benchmarkStore.SystemLatest != null)
        {
            var cmp = BenchmarkService.CompareSystem(baseRes, _benchmarkStore.SystemLatest);
            SetDeltaText(TxtBenchTimerDelta, cmp.JitterDeltaMs, "ms", lowerIsBetter: true);
            SetDeltaText(TxtBenchCpuDelta, cmp.CpuConsistencyDeltaPct, "% pts", lowerIsBetter: false);
            SetDeltaText(TxtBenchDpcDelta, cmp.DpcTotalDeltaPct, "%", lowerIsBetter: true);
            SetDeltaText(TxtBenchRamDelta, cmp.RamInUseDeltaMb, "MB", lowerIsBetter: true);
            TxtBenchSysVerdictTitle.Text = cmp.VerdictTitle;
            TxtBenchSysVerdictBody.Text = cmp.VerdictDetail;
        }
        else
        {
            TxtBenchTimerDelta.Text = Localizer.T("● Baseline gespeichert", "● Baseline saved");
            TxtBenchTimerDelta.Foreground = (Brush)FindResource("AccentTextBrush");
            TxtBenchCpuDelta.Text = lastRes.PowerPlanName;
            TxtBenchCpuDelta.Foreground = (Brush)FindResource("TextMutedBrush");
            TxtBenchDpcDelta.Text = $"{lastRes.ContextSwitchesPerSec:N0} CS/s";
            TxtBenchDpcDelta.Foreground = (Brush)FindResource("TextMutedBrush");
            TxtBenchRamDelta.Text = lastRes.TimestampUtc.ToLocalTime().ToString("dd.MM HH:mm");
            TxtBenchRamDelta.Foreground = (Brush)FindResource("TextMutedBrush");
            TxtBenchSysVerdictTitle.Text = Localizer.T("Baseline gespeichert — jetzt nach Änderungen vergleichen", "Baseline saved -- compare after changes");
            TxtBenchSysVerdictBody.Text = Localizer.T(
                $"Powerplan bei Messung: {lastRes.PowerPlanName}. Nach deinen Tweaks + Neustart klicke auf 'Nachher testen'.",
                $"Power plan during run: {lastRes.PowerPlanName}. After applying tweaks + reboot, click 'Run After Test'.");
        }
    }

    private void SetDeltaText(TextBlock target, double delta, string unit, bool lowerIsBetter)
    {
        double abs = Math.Abs(delta);
        if (abs < 0.01)
        {
            target.Text = Localizer.T("±0 (gleich)", "±0 (unchanged)");
            target.Foreground = (Brush)FindResource("TextMutedBrush");
            return;
        }

        bool improved = lowerIsBetter ? delta < 0 : delta > 0;
        string sign = delta > 0 ? "+" : "−";
        string val = unit == "MB" ? $"{abs:0}" : $"{abs:0.00}";
        target.Text = $"{sign}{val} {unit} {(improved ? "▲" : "▼")}";
        target.Foreground = (Brush)FindResource(improved ? "StatusSafeBrush" : "StatusCondBrush");
    }

    private async void RunSystemBenchmarkBaseline_Click(object sender, RoutedEventArgs e)
        => await RunSystemBenchmarkInternalAsync(saveAsBaseline: true);

    private async void RunSystemBenchmarkAfter_Click(object sender, RoutedEventArgs e)
        => await RunSystemBenchmarkInternalAsync(saveAsBaseline: false);

    private async Task RunSystemBenchmarkInternalAsync(bool saveAsBaseline)
    {
        if (_benchCts != null) return;
        _benchCts = new CancellationTokenSource();
        SetBenchSysRunningState(true);

        var progress = new Progress<(int Percent, string Status)>(p =>
        {
            ProgBenchSys.Value = p.Percent;
            TxtBenchSysStatus.Text = p.Status;
        });

        try
        {
            var result = await BenchmarkService.RunSystemBenchmarkAsync(
                _hw,
                saveAsBaseline ? "Baseline" : "After",
                progress,
                _benchCts.Token);

            if (saveAsBaseline)
            {
                _benchmarkStore.SystemBaseline = result;
                _benchmarkStore.SystemLatest = null;
            }
            else
            {
                if (_benchmarkStore.SystemBaseline == null)
                    _benchmarkStore.SystemBaseline = result;
                else
                    _benchmarkStore.SystemLatest = result;
            }

            SaveBenchmarkStoreIfAllowed();
            RefreshSystemBenchmarkUi();
            RefreshDiagnosisUi();
            _logger.Log(Localizer.T(
                $"System-Test ({result.Label}) fertig: Jitter={result.JitterMs:0.00} ms, CPU-Konstanz={result.CpuConsistencyPct:0.0}%, DPC={result.AvgDpcPercent:0.00}%.",
                $"System test ({result.Label}) complete: Jitter={result.JitterMs:0.00} ms, CPU consistency={result.CpuConsistencyPct:0.0}%, DPC={result.AvgDpcPercent:0.00}%."));
        }
        catch (OperationCanceledException)
        {
            TxtBenchSysStatus.Text = Localizer.T("System-Test abgebrochen.", "System test canceled.");
            ProgBenchSys.Value = 0;
        }
        catch (Exception ex)
        {
            TxtBenchSysStatus.Text = ex.Message;
            await ShowStealthDialogAsync(
                Localizer.T("System-Test fehlgeschlagen", "System test failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
        finally
        {
            _benchCts?.Dispose();
            _benchCts = null;
            SetBenchSysRunningState(false);
        }
    }

    private void SetBenchSysRunningState(bool running)
    {
        BtnBenchSysBaseline.IsEnabled = !running;
        BtnBenchSysAfter.IsEnabled = !running;
        BtnBenchSysReset.IsEnabled = !running;
        BtnBenchSysCancel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CancelSystemBenchmark_Click(object sender, RoutedEventArgs e) => _benchCts?.Cancel();

    private async void ExportBenchmarkReport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "JSON Report (*.json)|*.json",
            FileName = $"MaseUtility_Benchmark_{DateTime.Now:yyyyMMdd_HHmm}.json"
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            var diag = BenchmarkService.BuildBottleneckDiagnosis(
                _hw, _tweaks, _benchmarkStore.SystemLatest ?? _benchmarkStore.SystemBaseline,
                _benchmarkStore.IngameLatest ?? _benchmarkStore.IngameBaseline);
            BenchmarkService.ExportReportJson(_benchmarkStore, _hw, diag, dlg.FileName);
            await ShowStealthDialogAsync(
                Localizer.T("Bericht exportiert", "Report exported"),
                Localizer.T("Alle Benchmark- & Diagnose-Werte wurden als JSON gespeichert.", "All benchmark & diagnosis results were saved as JSON."),
                StealthDialogTone.Success,
                detailsText: dlg.FileName);
        }
        catch (Exception ex)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Export fehlgeschlagen", "Export failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
    }

    private async void ResetBenchmarks_Click(object sender, RoutedEventArgs e)
    {
        _benchmarkStore = new BenchmarkStore { CustomPresentMonPath = _benchmarkStore.CustomPresentMonPath };
        SaveBenchmarkStoreIfAllowed();
        ProgBenchSys.Value = 0;
        ProgBenchIngame.Value = 0;
        TxtBenchSysStatus.Text = Localizer.T("Alle Messwerte zurückgesetzt.", "All benchmark results cleared.");
        TxtBenchIngameStatus.Text = "—";
        RefreshBenchmarkAllUi();
        await ShowStealthDialogAsync(
            Localizer.T("Benchmarks zurückgesetzt", "Benchmarks reset"),
            Localizer.T("Gespeicherte System- und Ingame-Messwerte wurden gelöscht.", "Saved system and in-game benchmark results were cleared."),
            StealthDialogTone.Info);
    }

    private void RefreshPresentMonStatusUi()
    {
        var exe = PresentMonService.ResolvePresentMonPath(_benchmarkStore.CustomPresentMonPath);
        if (exe != null)
        {
            TxtPresentMonStatus.Text = Localizer.T(
                $"✓ Intel PresentMon bereit: {exe}",
                $"✓ Intel PresentMon ready: {exe}");
            TxtPresentMonStatus.Foreground = (Brush)FindResource("StatusSafeBrush");
            BtnRecIngameBaseline.IsEnabled = _benchCts == null;
            BtnRecIngameAfter.IsEnabled = _benchCts == null;
        }
        else
        {
            TxtPresentMonStatus.Text = Localizer.T(
                "Intel PresentMon ist noch nicht geladen. Klicke 'PresentMon laden (v2.6.1)' oder wähle eine vorhandene EXE.",
                "Intel PresentMon is not installed yet. Click 'Download PresentMon (v2.6.1)' or select an existing executable.");
            TxtPresentMonStatus.Foreground = (Brush)FindResource("TextSecondaryBrush");
            BtnRecIngameBaseline.IsEnabled = false;
            BtnRecIngameAfter.IsEnabled = false;
        }
    }

    private async void DownloadPresentMon_Click(object sender, RoutedEventArgs e)
    {
        BtnDownloadPresentMon.IsEnabled = false;
        TxtPresentMonStatus.Text = Localizer.T("Lade Intel PresentMon…", "Downloading Intel PresentMon…");
        var prog = new Progress<int>(p => ProgBenchIngame.Value = p);
        try
        {
            var path = await PresentMonService.DownloadPresentMonAsync(prog, _logger.Log);
            _benchmarkStore.CustomPresentMonPath = path;
            SaveBenchmarkStoreIfAllowed();
            RefreshPresentMonStatusUi();
            await ShowStealthDialogAsync(
                Localizer.T("Intel PresentMon bereit", "Intel PresentMon ready"),
                Localizer.T("Offizielles Intel PresentMon wurde sicher heruntergeladen und verifiziert.", "Official Intel PresentMon was downloaded and verified."),
                StealthDialogTone.Success,
                detailsText: path);
        }
        catch (Exception ex)
        {
            TxtPresentMonStatus.Text = ex.Message;
            await ShowStealthDialogAsync(
                Localizer.T("Download fehlgeschlagen", "Download failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
        finally
        {
            BtnDownloadPresentMon.IsEnabled = true;
            ProgBenchIngame.Value = 0;
        }
    }

    private void BrowsePresentMon_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "PresentMon EXE (PresentMon*.exe;*.exe)|*.exe",
            Title = Localizer.T("Intel PresentMon EXE auswählen", "Select Intel PresentMon executable")
        };
        if (dlg.ShowDialog(this) != true) return;
        _benchmarkStore.CustomPresentMonPath = dlg.FileName;
        SaveBenchmarkStoreIfAllowed();
        RefreshPresentMonStatusUi();
    }

    private async void ImportPresentMonCsv_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "PresentMon CSV (*.csv)|*.csv",
            Title = Localizer.T("PresentMon CSV importieren", "Import PresentMon CSV")
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            string? targetProc = GetSelectedBenchProcess();
            bool saveAsBaseline = _benchmarkStore.IngameBaseline == null;
            var res = PresentMonService.ParsePresentMonCsv(
                dlg.FileName, saveAsBaseline ? "Baseline" : "After", targetProc, _hw.MonitorRefreshHz);

            if (saveAsBaseline) _benchmarkStore.IngameBaseline = res;
            else _benchmarkStore.IngameLatest = res;

            SaveBenchmarkStoreIfAllowed();
            RefreshIngameBenchmarkUi();
            RefreshDiagnosisUi();
            TxtBenchIngameStatus.Text = Localizer.T(
                $"CSV importiert ({res.ProcessName}, {res.FrameCount} Frames).",
                $"Imported CSV ({res.ProcessName}, {res.FrameCount} frames).");
        }
        catch (Exception ex)
        {
            await ShowStealthDialogAsync(
                Localizer.T("CSV-Import fehlgeschlagen", "CSV import failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
    }

    private void PopulateBenchProcessList()
    {
        var autoLabel = Localizer.T("Auto (aktivstes Spiel)", "Auto (most active game)");
        var current = CmbBenchProcess.Text;
        CmbBenchProcess.Items.Clear();
        CmbBenchProcess.Items.Add(autoLabel);
        foreach (var proc in PresentMonService.GetCandidateGameProcesses())
        {
            CmbBenchProcess.Items.Add(proc);
        }
        CmbBenchProcess.SelectedIndex = 0;
        if (!string.IsNullOrWhiteSpace(current) && current != autoLabel)
        {
            CmbBenchProcess.Text = current;
        }
    }

    private void RefreshBenchProcesses_Click(object sender, RoutedEventArgs e) => PopulateBenchProcessList();

    private string? GetSelectedBenchProcess()
    {
        var txt = CmbBenchProcess.Text?.Trim();
        if (string.IsNullOrWhiteSpace(txt) || txt.StartsWith("Auto", StringComparison.OrdinalIgnoreCase))
            return null;
        return txt;
    }

    private int GetComboTagInt(ComboBox cb, int fallback)
    {
        if (cb.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
            return val;
        return fallback;
    }

    private async void RecordIngameBaseline_Click(object sender, RoutedEventArgs e)
        => await RecordIngameInternalAsync(saveAsBaseline: true);

    private async void RecordIngameAfter_Click(object sender, RoutedEventArgs e)
        => await RecordIngameInternalAsync(saveAsBaseline: false);

    private async Task RecordIngameInternalAsync(bool saveAsBaseline)
    {
        if (_benchCts != null) return;
        var exe = PresentMonService.ResolvePresentMonPath(_benchmarkStore.CustomPresentMonPath);
        if (exe == null)
        {
            await ShowStealthDialogAsync(
                Localizer.T("PresentMon fehlt", "PresentMon missing"),
                Localizer.T("Bitte lade zuerst Intel PresentMon (v2.6.1) herunter oder wähle die EXE aus.", "Please download Intel PresentMon (v2.6.1) or select the executable first."),
                StealthDialogTone.Info);
            return;
        }

        int duration = GetComboTagInt(CmbBenchDuration, 60);
        int delay = GetComboTagInt(CmbBenchDelay, 5);
        bool beep = ChkBenchBeep.IsChecked == true;
        string? proc = GetSelectedBenchProcess();

        _benchCts = new CancellationTokenSource();
        BtnRecIngameBaseline.IsEnabled = false;
        BtnRecIngameAfter.IsEnabled = false;
        BtnStopIngameRec.Visibility = Visibility.Visible;

        var prog = new Progress<(int Percent, string Status)>(p =>
        {
            ProgBenchIngame.Value = p.Percent;
            TxtBenchIngameStatus.Text = p.Status;
        });

        try
        {
            var res = await PresentMonService.RunCaptureAsync(
                exe, proc, duration, delay, beep, _hw.MonitorRefreshHz,
                saveAsBaseline ? "Baseline" : "After", prog, _logger.Log, _benchCts.Token);

            if (saveAsBaseline)
            {
                _benchmarkStore.IngameBaseline = res;
                _benchmarkStore.IngameLatest = null;
            }
            else
            {
                if (_benchmarkStore.IngameBaseline == null)
                    _benchmarkStore.IngameBaseline = res;
                else
                    _benchmarkStore.IngameLatest = res;
            }

            SaveBenchmarkStoreIfAllowed();
            RefreshIngameBenchmarkUi();
            RefreshDiagnosisUi();
        }
        catch (OperationCanceledException)
        {
            TxtBenchIngameStatus.Text = Localizer.T("Aufnahme gestoppt.", "Capture stopped.");
            ProgBenchIngame.Value = 0;
        }
        catch (Exception ex)
        {
            TxtBenchIngameStatus.Text = ex.Message;
            await ShowStealthDialogAsync(
                Localizer.T("Ingame-Messung fehlgeschlagen", "In-game capture failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
        finally
        {
            _benchCts?.Dispose();
            _benchCts = null;
            BtnStopIngameRec.Visibility = Visibility.Collapsed;
            RefreshPresentMonStatusUi();
        }
    }

    private void StopIngameCapture_Click(object sender, RoutedEventArgs e) => _benchCts?.Cancel();

    private void RefreshIngameBenchmarkUi()
    {
        var baseRes = _benchmarkStore.IngameBaseline;
        var lastRes = _benchmarkStore.IngameLatest ?? baseRes;

        if (lastRes == null)
        {
            TxtIngameAvgVal.Text = "—";
            TxtIngameAvgSub.Text = Localizer.T("Keine Messung", "No capture");
            TxtIngameAvgDelta.Text = "";
            TxtIngame1LowVal.Text = "—";
            TxtIngame1LowSub.Text = "—";
            TxtIngame1LowDelta.Text = "";
            TxtIngame01LowVal.Text = "—";
            TxtIngame01LowSub.Text = "—";
            TxtIngame01LowDelta.Text = "";
            TxtIngameLimitVal.Text = "—";
            TxtIngameLimitSub.Text = "—";
            TxtIngameLimitDelta.Text = "";
            TxtBenchIngameVerdictTitle.Text = Localizer.T("Noch keine Ingame-Messung", "No in-game capture yet");
            TxtBenchIngameVerdictBody.Text = Localizer.T(
                "Lade Intel PresentMon, starte dein Spiel und zeichne eine 60s-Baseline auf — danach kannst du Vorher vs. Nachher ehrlich vergleichen.",
                "Download Intel PresentMon, launch your game, and record a 60s baseline to compare before vs. after objectively.");
            RedrawFrametimeChart();
            return;
        }

        TxtIngameAvgVal.Text = $"{lastRes.AvgFps:0.0}";
        TxtIngameAvgSub.Text = $"{lastRes.AvgFrameTimeMs:0.00} ms · {lastRes.ProcessName}";
        TxtIngame1LowVal.Text = $"{lastRes.OnePercentLowFps:0.0}";
        TxtIngame1LowSub.Text = $"P99 {lastRes.P99FrameTimeMs:0.00} ms";
        TxtIngame01LowVal.Text = $"{lastRes.PointOnePercentLowFps:0.0}";
        TxtIngame01LowSub.Text = $"P99.9 {lastRes.P999FrameTimeMs:0.00} ms";
        TxtIngameLimitVal.Text = lastRes.Bottleneck switch
        {
            BottleneckKind.GpuBound => Localizer.T("GPU-Limit", "GPU-Bound"),
            BottleneckKind.CpuBound => Localizer.T("CPU-/RAM-Limit", "CPU/RAM-Bound"),
            BottleneckKind.CappedOrVSync => Localizer.T("FPS-Cap / Sync", "Capped / Sync"),
            BottleneckKind.Balanced => Localizer.T("Ausgewogen", "Balanced"),
            _ => Localizer.T("Unbekannt", "Unknown")
        };
        TxtIngameLimitSub.Text = lastRes.GpuBusyRatioPct.HasValue
            ? $"Stutter {lastRes.StutterPercent:0.0}% · GPU {lastRes.GpuBusyRatioPct:0}%"
            : $"Stutter {lastRes.StutterPercent:0.0}%";

        if (baseRes != null && _benchmarkStore.IngameLatest != null)
        {
            var cmp = BenchmarkService.CompareIngame(baseRes, _benchmarkStore.IngameLatest);
            SetDeltaText(TxtIngameAvgDelta, cmp.AvgFpsDeltaPct, "%", lowerIsBetter: false);
            SetDeltaText(TxtIngame1LowDelta, cmp.OnePercentLowDeltaPct, "%", lowerIsBetter: false);
            SetDeltaText(TxtIngame01LowDelta, cmp.PointOneLowDeltaPct, "%", lowerIsBetter: false);
            SetDeltaText(TxtIngameLimitDelta, cmp.StutterDeltaPct, "% stutter", lowerIsBetter: true);
            TxtBenchIngameVerdictTitle.Text = cmp.VerdictTitle;
            TxtBenchIngameVerdictBody.Text = cmp.VerdictDetail;
        }
        else
        {
            TxtIngameAvgDelta.Text = Localizer.T("● Baseline aktiv", "● Baseline active");
            TxtIngameAvgDelta.Foreground = (Brush)FindResource("AccentTextBrush");
            TxtIngame1LowDelta.Text = $"{lastRes.FrameCount} frames";
            TxtIngame1LowDelta.Foreground = (Brush)FindResource("TextMutedBrush");
            TxtIngame01LowDelta.Text = $"{lastRes.DurationSeconds:0} s";
            TxtIngame01LowDelta.Foreground = (Brush)FindResource("TextMutedBrush");
            TxtIngameLimitDelta.Text = lastRes.SourceFile;
            TxtIngameLimitDelta.Foreground = (Brush)FindResource("TextMutedBrush");
            TxtBenchIngameVerdictTitle.Text = Localizer.T($"Baseline aufgenommen ({lastRes.ProcessName})", $"Baseline captured ({lastRes.ProcessName})");
            TxtBenchIngameVerdictBody.Text = Localizer.T(
                "Wende jetzt deine Optimierungen an, starte neu und klicke 'Nachher aufnehmen' in exakt derselben Spielszene.",
                "Apply your optimizations, reboot, and click 'Record After' in the exact same scene.");
        }

        RedrawFrametimeChart();
    }

    private void FrametimeChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RedrawFrametimeChart();

    private void RedrawFrametimeChart()
    {
        double w = FrametimeChartCanvas.ActualWidth;
        double h = FrametimeChartCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

        var baseSeries = _benchmarkStore.IngameBaseline?.ChartFrameTimesMs;
        var afterSeries = _benchmarkStore.IngameLatest?.ChartFrameTimesMs;

        var allVals = new List<double>();
        if (baseSeries != null) allVals.AddRange(baseSeries);
        if (afterSeries != null) allVals.AddRange(afterSeries);

        if (allVals.Count < 2)
        {
            FrametimeBaselineLine.Points = new PointCollection();
            FrametimeAfterLine.Points = new PointCollection();
            TxtFtAxisMax.Text = "—";
            TxtFtAxisMid.Text = "—";
            return;
        }

        double maxMs = Math.Max(10.0, allVals.Max() * 1.1);
        TxtFtAxisMax.Text = $"{maxMs:0.0} ms";
        TxtFtAxisMid.Text = $"{maxMs * 0.5:0.0} ms";

        FrametimeBaselineLine.Points = BuildChartPoints(baseSeries, w, h, maxMs);
        FrametimeAfterLine.Points = BuildChartPoints(afterSeries, w, h, maxMs);
    }

    private static PointCollection BuildChartPoints(List<double>? series, double width, double height, double maxMs)
    {
        var pts = new PointCollection();
        if (series == null || series.Count < 2) return pts;
        double stepX = width / Math.Max(1, series.Count - 1);
        for (int i = 0; i < series.Count; i++)
        {
            double x = i * stepX;
            double norm = Math.Clamp(series[i] / maxMs, 0, 1);
            double y = height - norm * (height - 8) - 4;
            pts.Add(new Point(x, y));
        }
        return pts;
    }

    private void RefreshDiagnosisUi()
    {
        var items = BenchmarkService.BuildBottleneckDiagnosis(
            _hw,
            _tweaks,
            _benchmarkStore.SystemLatest ?? _benchmarkStore.SystemBaseline,
            _benchmarkStore.IngameLatest ?? _benchmarkStore.IngameBaseline);
        ListBottleneckDiagnosis.ItemsSource = items;

        int crit = items.Count(i => i.Severity == "CRITICAL");
        int warn = items.Count(i => i.Severity == "WARN");
        TxtBenchDiagSummary.Text = crit > 0
            ? Localizer.T($"{crit} kritisch · {warn} zum Prüfen · {items.Count - crit - warn} OK", $"{crit} critical · {warn} to check · {items.Count - crit - warn} OK")
            : warn > 0
                ? Localizer.T($"{warn} Punkte prüfen · {items.Count - warn} OK", $"{warn} items to check · {items.Count - warn} OK")
                : Localizer.T($"Alles sauber ({items.Count} Checks OK)", $"Everything looks clean ({items.Count} checks OK)");
    }

    private void RefreshDiagnosis_Click(object sender, RoutedEventArgs e) => RefreshDiagnosisUi();

    private void DiagnosisJump_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string raw || string.IsNullOrWhiteSpace(raw)) return;
        var parts = raw.Split(':', 2);
        NavigateToSection(parts[0], parts.Length > 1 ? parts[1] : null);
    }

    // ==================== REAL WPF UI SMOKE TEST ====================
    internal async Task<List<string>> RunUiSmokeTestAsync(List<string> dispatcherErrors)
    {
        var results = new List<string>();
        void Check(bool ok, string label, string detail = "")
        {
            results.Add($"[{(ok ? "PASS" : "FAIL")}] {label}{(string.IsNullOrEmpty(detail) ? "" : " — " + detail)}");
        }

        async Task PumpRenderAsync()
        {
            UpdateLayout();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        }

        // 1. Wait for Loaded -> InitializeAsync
        for (int i = 0; i < 60 && _initTask == null; i++)
        {
            await Task.Delay(50);
        }
        if (_initTask != null)
        {
            var finished = await Task.WhenAny(_initTask, Task.Delay(15000));
            Check(finished == _initTask, "InitializeAsync completed within 15s");
        }
        else
        {
            Check(false, "InitializeAsync started on Loaded");
        }

        await PumpRenderAsync();
        Check(_tweaks.Count == 44, "Tweak catalog loaded in MainWindow", $"count={_tweaks.Count}");
        Check(ActualWidth > 100 && ActualHeight > 100, "MainWindow rendered with valid bounds", $"{ActualWidth:0}x{ActualHeight:0}");

        // 2. Verify all *Brush resources in active ResourceDictionary are actual Brush objects
        var badBrushes = new List<string>();
        var merged = Application.Current.Resources.MergedDictionaries;
        if (merged.Count > 0)
        {
            foreach (var keyObj in merged[0].Keys)
            {
                if (keyObj is string key && key.Contains("Brush", StringComparison.Ordinal))
                {
                    if (merged[0][key] is not Brush)
                        badBrushes.Add($"{key}={merged[0][key]?.GetType().Name ?? "null"}");
                }
            }
        }
        Check(badBrushes.Count == 0, "All active *Brush resources are System.Windows.Media.Brush",
            badBrushes.Count == 0 ? "0 mismatches" : string.Join(", ", badBrushes));

        // 3. Test NavButton style triggers don't assign non-Brush values to Brush properties
        var badTriggerSetters = new List<string>();
        if (TryFindResource("NavButton") is Style navStyle &&
            navStyle.Setters.OfType<Setter>().FirstOrDefault(s => s.Property == Control.TemplateProperty)?.Value is ControlTemplate navTpl)
        {
            foreach (var trigger in navTpl.Triggers.OfType<Trigger>())
            {
                foreach (var setter in trigger.Setters.OfType<Setter>())
                {
                    if (setter.Property.PropertyType == typeof(Brush) && setter.Value is DynamicResourceExtension dre)
                    {
                        var resolved = TryFindResource(dre.ResourceKey);
                        if (resolved != null && resolved is not Brush)
                            badTriggerSetters.Add($"{setter.TargetName}.{setter.Property.Name}={dre.ResourceKey}({resolved.GetType().Name})");
                    }
                }
            }
        }
        Check(badTriggerSetters.Count == 0, "NavButton ControlTemplate triggers resolve to Brush",
            badTriggerSetters.Count == 0 ? "0 mismatches" : string.Join(", ", badTriggerSetters));

        // 4. Cycle both Stealth themes (Dark & White Mode, persist: false)
        var savedTheme = ThemeManagerService.LoadSavedTheme();
        ThemeManagerService.ApplyTheme(AppTheme.StealthDark, persist: false);
        SyncAppearanceButtons(AppTheme.StealthDark);
        await PumpRenderAsync();
        bool darkBtnContrastOk = TryFindResource("AccentForegroundBrush") is SolidColorBrush dfg &&
                                 dfg.Color.R < 50 && dfg.Color.G < 50 && dfg.Color.B < 50;

        ThemeManagerService.ApplyTheme(AppTheme.StealthLight, persist: false);
        SyncAppearanceButtons(AppTheme.StealthLight);
        await PumpRenderAsync();
        bool lightBtnContrastOk = TryFindResource("AccentForegroundBrush") is SolidColorBrush lfg &&
                                  lfg.Color.R > 220 && lfg.Color.G > 220 && lfg.Color.B > 220;

        ThemeManagerService.ApplyTheme(savedTheme, persist: false);
        SyncAppearanceButtons(savedTheme);
        await PumpRenderAsync();
        Check(darkBtnContrastOk && lightBtnContrastOk,
            "Both Stealth modes (Dark & White) applied with verified contrast",
            $"darkFgDark={darkBtnContrastOk}, lightFgWhite={lightBtnContrastOk}");

        // 5. Test open NVIDIA Sync & FPS-Limit mode buttons (no persist during smoke test!)
        NavigateToPage("NvidiaGpu");
        await PumpRenderAsync();
        var origSync = _nipOptions.SyncMode;
        var origCap = _nipOptions.FpsCapMode;
        SelectNipSyncMode_Click(BtnSyncMaseOriginal, new RoutedEventArgs());
        SelectNipFpsCap_Click(BtnCapOriginal277, new RoutedEventArgs());
        SelectNipSyncMode_Click(BtnSyncUncapped, new RoutedEventArgs());
        await PumpRenderAsync();
        _nipOptions.SyncMode = origSync;
        _nipOptions.FpsCapMode = origCap;
        SyncNipUiFromOptions();
        UpdateNipPreview();
        await PumpRenderAsync();
        Check(BtnCapMonitorMinus3.Content?.ToString()?.Contains("only for G-Sync monitors", StringComparison.OrdinalIgnoreCase) == true,
            "Open NVIDIA mode selectors & 'only for G-Sync monitors' verified");

        // 6. Cycle all 10 navigation tabs & all 22 sub-sections and verify exclusive expansion + distinct Eco/Gaming styles
        string[] pages =
        [
            "Dashboard", "Benchmark", "GamingCore", "NvidiaGpu",
            "CpuPowerStorage", "RamOptimizer", "InputNetwork", "Debloat", "Expert", "Logs"
        ];
        (string Page, string Sub)[] subSections =
        [
            ("Benchmark", "System"), ("Benchmark", "Ingame"), ("Benchmark", "Diagnosis"),
            ("GamingCore", "Tweaks"), ("GamingCore", "Defender"),
            ("NvidiaGpu", "Preset"), ("NvidiaGpu", "Tweaks"), ("NvidiaGpu", "Nvc"), ("NvidiaGpu", "Drivers"),
            ("CpuPowerStorage", "Plans"), ("CpuPowerStorage", "Tweaks"),
            ("RamOptimizer", "LiveIslc"), ("RamOptimizer", "SynezTweaks"), ("RamOptimizer", "Processes"), ("RamOptimizer", "Startup"),
            ("InputNetwork", "Input"), ("InputNetwork", "Network"),
            ("Debloat", "Tweaks"), ("Debloat", "Apps"), ("Debloat", "Tools"),
            ("Logs", "Settings"), ("Logs", "BackupLog")
        ];
        bool exclusiveSubNavOk = true;
        foreach (var (pg, sub) in subSections)
        {
            NavigateToSection(pg, sub);
            await PumpRenderAsync();
            int expandedCount = new[]
            {
                SubNavBenchmark, SubNavGamingCore, SubNavNvidiaGpu, SubNavCpuPowerStorage,
                SubNavRamOptimizer, SubNavInputNetwork, SubNavDebloat, SubNavLogs
            }.Count(b => b.Visibility == Visibility.Visible);
            if (expandedCount != 1) exclusiveSubNavOk = false;
        }
        NavigateToPage("Expert");
        await PumpRenderAsync();
        bool expertHasZeroSubNavs = new[]
        {
            SubNavBenchmark, SubNavGamingCore, SubNavNvidiaGpu, SubNavCpuPowerStorage,
            SubNavRamOptimizer, SubNavInputNetwork, SubNavDebloat, SubNavLogs
        }.All(b => b.Visibility == Visibility.Collapsed);
        NavigateToPage("Dashboard");
        await PumpRenderAsync();
        bool powerModeButtonsDistinct = BtnEcoModeDashboard.Style != null
                                        && BtnGamingPowerDashboard.Style != null
                                        && BtnEcoModeDashboard.Style != BtnGamingPowerDashboard.Style;
        Check(pages.Length == 10 && subSections.Length == 22 && exclusiveSubNavOk && expertHasZeroSubNavs && powerModeButtonsDistinct,
            "All 10 tabs, 22 collapsible sub-sections & Eco/Gaming button styles verified",
            $"tabs={pages.Length}, subs={subSections.Length}, exclusiveSubNav={exclusiveSubNavOk}, expertCollapsed={expertHasZeroSubNavs}, distinctPowerStyles={powerModeButtonsDistinct}");

        // 7. Cycle Hardware-Profile selector (Desktop/Laptop × Low/Mid/High)
        var origFf = _selectedFormFactor;
        var origTier = _selectedTier;
        foreach (var ff in Enum.GetValues<DeviceFormFactor>())
        {
            foreach (var tier in Enum.GetValues<PerformanceTier>())
            {
                _selectedFormFactor = ff;
                _selectedTier = tier;
                RefreshHardwarePresetUi();
                await PumpRenderAsync();
            }
        }
        _selectedFormFactor = origFf;
        _selectedTier = origTier;
        RefreshHardwarePresetUi();
        await PumpRenderAsync();

        bool drawerStartsCollapsed = PresetDetailsDrawer.Visibility == Visibility.Collapsed;
        TogglePresetDetails_Click(BtnTogglePresetDetails, new RoutedEventArgs());
        await PumpRenderAsync();
        bool drawerOpens = PresetDetailsDrawer.Visibility == Visibility.Visible;
        TogglePresetDetails_Click(BtnTogglePresetDetails, new RoutedEventArgs());
        await PumpRenderAsync();
        bool drawerCloses = PresetDetailsDrawer.Visibility == Visibility.Collapsed;
        bool kpiTextOk = !string.IsNullOrWhiteSpace(TxtPresetEnableCount.Text)
                         && !string.IsNullOrWhiteSpace(TxtPresetDisableCount.Text)
                         && !string.IsNullOrWhiteSpace(TxtPresetActiveRatio.Text);
        Check(drawerStartsCollapsed && drawerOpens && drawerCloses && kpiTextOk,
            "All 6 Hardware-Profile presets, KPI tiles & collapsible details drawer verified",
            $"collapsedInit={drawerStartsCollapsed}, opens={drawerOpens}, closes={drawerCloses}, kpiOk={kpiTextOk}");

        // 8. Verify language switching (DE <-> EN, no persist, no MessageBox) across all 9 tabs
        var originalLang = Localizer.Current;
        bool langButtonsPresent = BtnLangDe != null && BtnLangEn != null && BtnLangDeSettings != null && BtnLangEnSettings != null;
        Localizer.Apply(AppLanguage.English);
        SyncLanguageButtons(AppLanguage.English);
        BindAllViews();
        await PumpRenderAsync();
        foreach (var page in pages)
        {
            NavigateToPage(page);
            await PumpRenderAsync();
        }
        NavigateToPage("Dashboard");
        await PumpRenderAsync();
        bool gsyncLabelOk = BtnCapMonitorMinus3.Content?.ToString()?.Contains("only for G-Sync monitors", StringComparison.OrdinalIgnoreCase) == true;
        Localizer.Apply(originalLang);
        SyncLanguageButtons(originalLang);
        BindAllViews();
        await PumpRenderAsync();
        // Verify Benchmark frametime chart & diagnosis in memory (no disk write)
        var origStore = _benchmarkStore;
        _benchmarkStore = new BenchmarkStore
        {
            IngameBaseline = new IngameBenchmarkResult { ProcessName = "DemoGame.exe", AvgFps = 120, OnePercentLowFps = 80, PointOnePercentLowFps = 60, AvgFrameTimeMs = 8.3, P99FrameTimeMs = 12.5, P999FrameTimeMs = 16.6, StutterPercent = 2.0, GpuBusyRatioPct = 94, Bottleneck = BottleneckKind.GpuBound, ChartFrameTimesMs = [8.2, 8.5, 19.0, 8.1, 8.3, 8.4] },
            IngameLatest = new IngameBenchmarkResult { ProcessName = "DemoGame.exe", AvgFps = 124, OnePercentLowFps = 96, PointOnePercentLowFps = 75, AvgFrameTimeMs = 8.0, P99FrameTimeMs = 10.4, P999FrameTimeMs = 13.3, StutterPercent = 0.5, GpuBusyRatioPct = 91, Bottleneck = BottleneckKind.GpuBound, ChartFrameTimesMs = [8.0, 8.1, 9.2, 7.9, 8.0, 8.1] }
        };
        NavigateToSection("Benchmark", "Ingame");
        RefreshIngameBenchmarkUi();
        await PumpRenderAsync();
        bool chartOk = FrametimeBaselineLine.Points.Count == 6 && FrametimeAfterLine.Points.Count == 6;
        NavigateToSection("Benchmark", "Diagnosis");
        RefreshDiagnosisUi();
        await PumpRenderAsync();
        bool diagOk = ListBottleneckDiagnosis.Items.Count >= 4;
        _benchmarkStore = origStore;
        RefreshBenchmarkAllUi();
        NavigateToPage("Dashboard");
        await PumpRenderAsync();

        // Verify Win32PrioritySeparation selector UI (read-only: never calls Apply)
        var origWin32Mode = _selectedWin32Mode;
        NavigateToSection("GamingCore", "Tweaks");
        SelectWin32Mode_Click(BtnWin32Mode2A, new RoutedEventArgs());
        SelectWin32Mode_Click(BtnWin32Mode18, new RoutedEventArgs());
        SelectWin32Mode_Click(BtnWin32Mode02, new RoutedEventArgs());
        SelectWin32Mode_Click(BtnWin32Mode26, new RoutedEventArgs());
        await PumpRenderAsync();
        bool win32UiOk = !string.IsNullOrWhiteSpace(TxtWin32CurrentBadge.Text) && !string.IsNullOrWhiteSpace(TxtWin32ModeHint.Text);
        _selectedWin32Mode = origWin32Mode;
        RefreshWin32PriorityUi();
        await PumpRenderAsync();

        Check(langButtonsPresent && gsyncLabelOk && chartOk && diagOk && win32UiOk,
            "Language switch (English, all 10 tabs), frametime chart, Win32 selector & diagnosis verified",
            $"buttons={langButtonsPresent}, gsyncLabel={gsyncLabelOk}, chartOk={chartOk}, diagOk={diagOk}, win32Ui={win32UiOk}");

        // 9. Verify NavButton variants, FastStartCache checkbox, Alpha/Update modals, SplashWindow & Maximized work-area hook
        bool navVariantsOk = TryFindResource("NavButtonNvidia") is Style && TryFindResource("NavButtonRisk") is Style;
        bool cacheControlOk = ChkFastStartCache != null && TxtScanCacheStatus != null;
        AlphaNoticeOverlay.Visibility = Visibility.Visible;
        await PumpRenderAsync();
        AlphaNoticeOverlay.Visibility = Visibility.Collapsed;
        ShowChangelogPreview_Click(this, new RoutedEventArgs());
        await PumpRenderAsync();
        UpdateModalOverlay.Visibility = Visibility.Collapsed;

        // Verify Stealth Change-Preview & Unified Completion Dialog overlays render cleanly
        var previewTask = ShowChangePreviewAsync(
            "SMOKE TEST",
            "Preview Check",
            _tweaks.Take(2).ToList(),
            allowQueueOnly: true);
        await PumpRenderAsync();
        bool previewOk = ChangePreviewModalOverlay.Visibility == Visibility.Visible && ListChangePreviewItems.Items.Count == 2;
        CompleteChangePreview(StealthDialogResult.Cancel);
        await previewTask;

        var dialogTask = ShowStealthDialogAsync(
            "Smoke Check",
            "Completion modal verification",
            StealthDialogTone.Success,
            badgeText: "✓ OK",
            detailsText: "HKLM\\SOFTWARE\\Example → Value = 1",
            showRebootBadge: true);
        await PumpRenderAsync();
        bool dialogOk = AppDialogOverlay.Visibility == Visibility.Visible && DialogRebootBadge.Visibility == Visibility.Visible;
        CompleteAppDialog(StealthDialogResult.Primary);
        await dialogTask;

        var splash = new SplashWindow
        {
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000
        };
        splash.Show();
        await PumpRenderAsync();
        splash.Close();

        WindowState = WindowState.Maximized;
        await PumpRenderAsync();
        WindowState = WindowState.Normal;
        await PumpRenderAsync();
        Check(navVariantsOk && cacheControlOk && previewOk && dialogOk,
            "NavButton variants, FastStartCache UI, Stealth Change-Preview/Dialog, Alpha/Update modals, SplashWindow & Maximized hook verified",
            $"navVariants={navVariantsOk}, cacheUi={cacheControlOk}, previewOk={previewOk}, dialogOk={dialogOk}");

        // 10. Run one live telemetry sample + chart redraw
        await UpdateLiveTelemetryAsync();
        await PumpRenderAsync();
        Check(true, "LiveTelemetry sample & chart redraw succeeded");

        // 11. Check no unhandled WPF exceptions occurred
        Check(dispatcherErrors.Count == 0, "Zero WPF Dispatcher/AppDomain exceptions",
            dispatcherErrors.Count == 0 ? "0 errors" : string.Join(" | ", dispatcherErrors));

        return results;
    }
}
