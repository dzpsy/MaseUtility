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
    private bool _telemetryTickRunning;
    private readonly DispatcherTimer _islcTimer;
    private bool _islcTickRunning;
    private bool _isEcoModeCached;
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
    private CancellationTokenSource? _sysBenchCts;
    private CancellationTokenSource? _ingameBenchCts;
    private CancellationTokenSource? _ingameStopEarlyCts;
    private bool _ingameSaveAsBaseline = true;
    private AutoGameModeConfig _autoGameConfig = new();
    private bool _autoGameLoaded;
    private bool _autoGameUiReady;
    private readonly DispatcherTimer _autoGameTimer;
    private bool _autoGameTickRunning;
    private string? _autoGameActiveProcess;
    private string? _autoGameSavedPlanGuid;
    private DateTime? _autoGameExitedSinceUtc;
    private bool _autoGameStoppedNvidiaApp;
    private bool _autoGameVibranceApplied;
    private List<SystemSnapshot> _snapshots = [];
    private readonly object _snapshotLock = new();
    private bool _snapshotsLoaded;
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
    private bool _islcUiReady;
    private bool _islcTimerActive;
    private double _islcActiveTimerMs = 0.5;
    private bool _trayUiReady;
    private bool _benchHotkeyUiReady;
    private readonly bool _startMinimized;
    private bool _isExplicitExit;
    private TrayAndHotkeyService? _trayAndHotkey;
    private UpdateCheckResult? _pendingUpdate;
    private readonly PreloadedAppData? _preloaded;
    private Task? _initTask;
    private TaskCompletionSource<StealthDialogResult>? _dialogTcs;
    private TaskCompletionSource<StealthDialogResult>? _previewTcs;

    internal bool SuppressThemePersistence { get; set; }
    internal bool SuppressEntranceAnimations { get; set; }

    public MainWindow() : this(null, false) { }

    public MainWindow(PreloadedAppData? preloaded, bool startMinimized = false)
    {
        _preloaded = preloaded;
        _startMinimized = startMinimized;
        InitializeComponent();
        PreviewKeyDown += MainWindow_PreviewKeyDown;
        LogEntriesList.ItemsSource = _logger.Entries;
        SyncAppearanceButtons(ThemeManagerService.LoadSavedTheme());
        SyncLanguageButtons(Localizer.Current);
        _uiMode = ThemeManagerService.LoadUiExperienceMode();

        _telemetryTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1500)
        };
        _telemetryTimer.Tick += async (_, _) => await UpdateLiveTelemetryAsync();

        _islcTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _islcTimer.Tick += async (_, _) => await IslcBackgroundWatcher_TickAsync();

        _autoGameTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(2500)
        };
        _autoGameTimer.Tick += async (_, _) => await AutoGameWatcher_TickAsync();

        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized)
            {
                if (!SuppressThemePersistence)
                {
                    _telemetryTimer.Stop();
                    if (ThemeManagerService.LoadMinimizeToTray())
                    {
                        HideToTray();
                    }
                }
                return;
            }

            if (_hasPlayedInitialEntrance && !SuppressThemePersistence && !_telemetryTimer.IsEnabled)
            {
                _telemetryTimer.Start();
            }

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

            if (!SuppressThemePersistence)
            {
                _trayAndHotkey = new TrayAndHotkeyService();
                _trayAndHotkey.Attach(hwnd);
                _trayAndHotkey.OpenRequested += () => _ = Dispatcher.BeginInvoke(RestoreFromTray);
                _trayAndHotkey.EcoModeRequested += () => _ = Dispatcher.BeginInvoke(() =>
                {
                    RestoreFromTray();
                    ApplyEcoPowerMode_Click(this, new RoutedEventArgs());
                });
                _trayAndHotkey.GamingModeRequested += () => _ = Dispatcher.BeginInvoke(() =>
                {
                    RestoreFromTray();
                    ApplyGamingPowerMode_Click(this, new RoutedEventArgs());
                });
                _trayAndHotkey.PurgeRamRequested += () => _ = Task.Run(() =>
                {
                    var (_, _, msg) = RamOptimizerService.PurgeStandbyList(_logger.Log);
                    _ = Dispatcher.BeginInvoke(() => FooterStatusText.Text = msg);
                });
                _trayAndHotkey.BenchmarkHotkeyPressed += () => _ = Dispatcher.BeginInvoke(HandleGlobalBenchmarkHotkey);
                _trayAndHotkey.StopNvidiaAppRequested += () => _ = Dispatcher.BeginInvoke(async () => await StopNvidiaAppFromTrayAsync());
                _trayAndHotkey.StartNvidiaAppRequested += () => _ = Dispatcher.BeginInvoke(async () => await StartNvidiaAppFromTrayAsync());
                _trayAndHotkey.ExitRequested += () => _ = Dispatcher.BeginInvoke(() =>
                {
                    _isExplicitExit = true;
                    Close();
                });

                if (_startMinimized || ThemeManagerService.LoadMinimizeToTray())
                {
                    _trayAndHotkey.ShowTrayIcon("Mase Utility");
                }

                ApplyBenchmarkHotkey(ThemeManagerService.LoadBenchmarkHotkey(), persist: false);
            }
        };

        Closing += (_, e) =>
        {
            if (_isExplicitExit || SuppressThemePersistence)
                return;

            if (ThemeManagerService.LoadMinimizeToTray())
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            if (!ThemeManagerService.LoadHideCloseMinimizePrompt())
            {
                e.Cancel = true;
                ShowCloseMinimizePrompt();
            }
        };

        Closed += (_, _) =>
        {
            _sysBenchCts?.Cancel();
            _sysBenchCts?.Dispose();
            _sysBenchCts = null;
            _ingameBenchCts?.Cancel();
            _ingameBenchCts?.Dispose();
            _ingameBenchCts = null;
            _ingameStopEarlyCts?.Dispose();
            _ingameStopEarlyCts = null;
            _telemetryTimer.Stop();
            _islcTimer.Stop();
            _autoGameTimer.Stop();
            if (_autoGameVibranceApplied && !SuppressThemePersistence)
            {
                NvidiaVibranceService.SetVibrancePercent(
                    _autoGameConfig.DesktopVibrancePercent,
                    _autoGameConfig.VibranceAllDisplays,
                    _logger.Log);
                _autoGameVibranceApplied = false;
            }
            if (_islcTimerActive && !SuppressThemePersistence)
            {
                RamOptimizerService.SetProcessTimerResolution(_islcActiveTimerMs, enable: false, _logger.Log);
                _islcTimerActive = false;
            }
            _trayAndHotkey?.Dispose();
            _trayAndHotkey = null;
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
                _isExplicitExit = true;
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

            if (!_startMinimized && !SuppressThemePersistence && !ThemeManagerService.LoadOnboardingCompleted())
            {
                ShowOnboardingWizard();
            }
            else if (!ThemeManagerService.LoadHideAlphaNotice() && ThemeManagerService.LoadOnboardingCompleted())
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
        RebuildQuickSearchIndex();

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
            if (_hw.IsAmdGpu && !_hw.IsNvidia)
            {
                _activeSubSections["NvidiaGpu"] = "AmdRadeon";
            }
            _profileInitialized = true;
        }
        RefreshAmdSupportUi();
        RefreshNvidiaAppControlUi();
        RefreshHardwarePresetUi();

        _selectedWin32Mode = TweakCatalogService.ReadWin32PrioritySeparation() switch
        {
            38 => 38,
            42 => 42,
            24 => 24,
            _ => 2
        };
        RefreshWin32PriorityUi();

        if (!_autoGameLoaded)
        {
            _autoGameConfig = AutoGameModeService.LoadConfig();
            _autoGameLoaded = true;
        }
        RefreshAutoGameUi();
        UpdateAutoGameTimerState();

        if (!_snapshotsLoaded)
        {
            _snapshots = SnapshotTimelineService.LoadSnapshots();
            _snapshotsLoaded = true;
        }
        RefreshSnapshotsUi();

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
        InitIslcAutoSettingsUi();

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

        RefreshTrayAndAutoStartUi();
        InitBenchmarkHotkeyUi();
        ListCompleteGuide.ItemsSource = TutorialGuideService.GetCompleteGuide();
        ApplyUiExperienceMode(_uiMode, persist: false);

        if (!_benchmarkLoaded)
        {
            _benchmarkStore = BenchmarkService.LoadStore();
            _benchmarkLoaded = true;
        }
        RefreshBenchmarkAllUi();
    }

    internal void HideToTray()
    {
        if (SuppressThemePersistence) return;
        _telemetryTimer.Stop();
        _trayAndHotkey?.ShowTrayIcon("Mase Utility");
        ShowInTaskbar = false;
        Hide();
    }

    internal void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
        if (_hasPlayedInitialEntrance && !SuppressThemePersistence && !_telemetryTimer.IsEnabled)
        {
            _telemetryTimer.Start();
        }
    }

    private void RefreshTrayAndAutoStartUi()
    {
        if (ChkMinimizeToTray == null) return;
        _trayUiReady = false;
        try
        {
            ChkMinimizeToTray.IsChecked = ThemeManagerService.LoadMinimizeToTray();
            if (!SuppressThemePersistence)
            {
                _ = Task.Run(() =>
                {
                    bool enabled = TrayAndHotkeyService.IsAutoStartEnabled();
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        _trayUiReady = false;
                        try { ChkStartWithWindows.IsChecked = enabled; }
                        finally { _trayUiReady = true; }
                    });
                });
            }
            else
            {
                ChkStartWithWindows.IsChecked = false;
            }
        }
        finally
        {
            _trayUiReady = true;
        }
    }

    private void MinimizeToTrayToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_trayUiReady || SuppressThemePersistence) return;
        bool enable = ChkMinimizeToTray.IsChecked == true;
        ThemeManagerService.SaveMinimizeToTray(enable);
        if (enable)
        {
            _trayAndHotkey?.ShowTrayIcon("Mase Utility");
            TxtTrayAutoStartStatus.Text = Localizer.T(
                "System-Tray aktiv (Schließen/Minimieren blendet neben der Uhr aus).",
                "System Tray active (closing/minimizing hides by the clock).");
        }
        else
        {
            _trayAndHotkey?.HideTrayIcon();
            TxtTrayAutoStartStatus.Text = Localizer.T(
                "System-Tray deaktiviert (Schließen beendet die App normal).",
                "System Tray disabled (closing exits normally).");
        }
    }

    private async void StartWithWindowsToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_trayUiReady || SuppressThemePersistence) return;
        bool enable = ChkStartWithWindows.IsChecked == true;
        ChkStartWithWindows.IsEnabled = false;
        var (ok, msg) = await Task.Run(() => TrayAndHotkeyService.SetAutoStartEnabled(enable));
        ChkStartWithWindows.IsEnabled = true;

        TxtTrayAutoStartStatus.Text = msg;
        if (!ok)
        {
            _trayUiReady = false;
            try { ChkStartWithWindows.IsChecked = !enable; }
            finally { _trayUiReady = true; }
        }
        _logger.Log(msg);
    }

    private void SendToTrayNow_Click(object sender, RoutedEventArgs e) => HideToTray();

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
        if (_telemetryTickRunning) return;
        if (WindowState == WindowState.Minimized && !SuppressThemePersistence)
            return;

        _telemetryTickRunning = true;
        try
        {
            bool dashVisible = PageDashboard.Visibility == Visibility.Visible;
            bool ramVisible = PageRamOptimizer.Visibility == Visibility.Visible;

            var ramFast = LiveTelemetryService.GetRamSnapshot();
            BadgeRamUsage.Text = $"{ramFast.UsagePercent:0}%";

            if (ramVisible)
            {
                var detail = await Task.Run(RamOptimizerService.GetDetailedSnapshot);
                ApplyRamBreakdownToUi(detail);
            }

            if (!dashVisible) return;

            var (cpuPct, gpuPct, ram) = await Task.Run(() => _telemetry.Sample(sampleGpu: dashVisible));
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
        finally
        {
            _telemetryTickRunning = false;
        }
    }

    private async Task IslcBackgroundWatcher_TickAsync()
    {
        if (_islcTickRunning || SuppressThemePersistence || ChkAutoStandbyCleaner?.IsChecked != true)
            return;

        if ((DateTime.UtcNow - _lastAutoStandbyPurgeUtc).TotalSeconds < 30)
            return;

        if (!int.TryParse(TxtStandbyThresholdMb?.Text.Trim(), out var sbLimit) ||
            !int.TryParse(TxtFreeThresholdMb?.Text.Trim(), out var freeLimit) ||
            sbLimit < 256 || freeLimit < 64)
            return;

        _islcTickRunning = true;
        try
        {
            var detail = await Task.Run(RamOptimizerService.GetDetailedSnapshot);
            if (detail.StandbyMb >= sbLimit && detail.FreeMb <= freeLimit)
            {
                _lastAutoStandbyPurgeUtc = DateTime.UtcNow;
                var (_, _, msg) = await Task.Run(() => RamOptimizerService.PurgeStandbyList(_logger.Log));
                TxtStandbyResult.Text = msg;
                TxtAutoCleanerStatus.Text = Localizer.T(
                    $"Aktiv — zuletzt automatisch geleert ({DateTime.Now:HH:mm:ss}): {msg}",
                    $"Active — last auto-purge ({DateTime.Now:HH:mm:ss}): {msg}");
                if (PageRamOptimizer.Visibility == Visibility.Visible)
                {
                    ApplyRamBreakdownToUi(await Task.Run(RamOptimizerService.GetDetailedSnapshot));
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ISLC Background Watcher] {ex.Message}");
        }
        finally
        {
            _islcTickRunning = false;
        }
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
            "SimpleHome" => NavSimpleHome,
            "Dashboard" => NavDashboard,
            "Guide" => NavGuide,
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

        PageSimple.Visibility = pageTag == "SimpleHome" ? Visibility.Visible : Visibility.Collapsed;
        PageDashboard.Visibility = pageTag == "Dashboard" ? Visibility.Visible : Visibility.Collapsed;
        PageGuide.Visibility = pageTag == "Guide" ? Visibility.Visible : Visibility.Collapsed;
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
            "SimpleHome" => Localizer.T("Schnellstart (Einfach)", "Quick Start (Simple)"),
            "Dashboard" => Localizer.T("Dashboard", "Dashboard"),
            "Guide" => Localizer.S("S.Sub.LogsGuide"),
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
                _ = Dispatcher.InvokeAsync(RedrawFrametimeChart, DispatcherPriority.Loaded);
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
                    "SimpleHome" => PageSimple,
                    "Dashboard" => PageDashboard,
                    "Guide" => PageGuide,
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
                SecGamingAutoGame.Visibility = subKey == "AutoGame" ? Visibility.Visible : Visibility.Collapsed;
                SecGamingDefender.Visibility = subKey == "Defender" ? Visibility.Visible : Visibility.Collapsed;
                return subKey switch
                {
                    "AutoGame" => SecGamingAutoGame,
                    "Defender" => SecGamingDefender,
                    _ => SecGamingTweaks
                };

            case "NvidiaGpu":
                SecNvidiaPreset.Visibility = subKey == "Preset" ? Visibility.Visible : Visibility.Collapsed;
                SecNvidiaAmd.Visibility = subKey == "AmdRadeon" ? Visibility.Visible : Visibility.Collapsed;
                SecNvidiaTweaks.Visibility = subKey == "Tweaks" ? Visibility.Visible : Visibility.Collapsed;
                SecNvidiaNvc.Visibility = subKey == "Nvc" ? Visibility.Visible : Visibility.Collapsed;
                SecNvidiaDrivers.Visibility = subKey == "Drivers" ? Visibility.Visible : Visibility.Collapsed;
                return subKey switch
                {
                    "AmdRadeon" => SecNvidiaAmd,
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
                SecLogsSnapshots.Visibility = subKey == "Snapshots" ? Visibility.Visible : Visibility.Collapsed;
                SecLogsBackupLog.Visibility = subKey == "BackupLog" ? Visibility.Visible : Visibility.Collapsed;
                return subKey switch
                {
                    "Snapshots" => SecLogsSnapshots,
                    "BackupLog" => SecLogsBackupLog,
                    _ => SecLogsSettings
                };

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
        Sync(SideSubGamingAutoGame, PillGamingAutoGame, "GamingCore", "AutoGame");
        Sync(SideSubGamingDefender, PillGamingDefender, "GamingCore", "Defender");

        Sync(SideSubNvidiaPreset, PillNvidiaPreset, "NvidiaGpu", "Preset");
        Sync(SideSubNvidiaAmd, PillNvidiaAmd, "NvidiaGpu", "AmdRadeon");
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
        Sync(SideSubLogsSnapshots, PillLogsSnapshots, "Logs", "Snapshots");
        Sync(SideSubLogsBackupLog, PillLogsBackupLog, "Logs", "BackupLog");
    }

    private static string GetSubSectionLabel(string pageTag, string subKey) => (pageTag, subKey) switch
    {
        ("Benchmark", "System") => Localizer.S("S.Sub.BenchSystem"),
        ("Benchmark", "Ingame") => Localizer.S("S.Sub.BenchIngame"),
        ("Benchmark", "Diagnosis") => Localizer.S("S.Sub.BenchDiagnosis"),
        ("GamingCore", "Tweaks") => Localizer.S("S.Sub.GamingTweaks"),
        ("GamingCore", "AutoGame") => Localizer.S("S.Sub.GamingAutoGame"),
        ("GamingCore", "Defender") => Localizer.S("S.Sub.GamingDefender"),
        ("NvidiaGpu", "Preset") => Localizer.S("S.Sub.NvidiaPreset"),
        ("NvidiaGpu", "AmdRadeon") => Localizer.S("S.Sub.NvidiaAmd"),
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
        ("Logs", "Snapshots") => Localizer.S("S.Sub.LogsSnapshots"),
        ("Logs", "BackupLog") => Localizer.S("S.Sub.LogsBackupLog"),
        _ => string.Empty
    };

    private void GuideJump_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag || string.IsNullOrWhiteSpace(tag))
            return;

        var parts = tag.Split(':');
        if (parts.Length == 2)
            NavigateToSection(parts[0], parts[1]);
        else
            NavigateToPage(tag);
    }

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

    private static bool IsEcoPlanName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        (name.Contains("Energiesparmodus", StringComparison.OrdinalIgnoreCase)
         || name.Contains("Power saver", StringComparison.OrdinalIgnoreCase));

    private void UpdateEcoModeBadge()
    {
        bool eco = IsEcoPlanName(_hw.ActivePowerPlanName);
        _isEcoModeCached = eco;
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
        RefreshSimpleModeUi();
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
        int succeeded = 0, unverified = 0, failed = 0;
        bool rebootNeeded = false;
        string backupPath = string.Empty;
        var okLines = new List<string>();
        var issueLines = new List<string>();
        var issueBullets = new List<string>();

        SystemSnapshot? preChangeSnap = !SuppressThemePersistence
            ? PrepareAutoSnapshotOnUiThread(Localizer.T(
                $"Vor {pending.Count} Änderung(en)",
                $"Before {pending.Count} change(s)"))
            : null;

        await Task.Run(() =>
        {
            if (preChangeSnap != null)
            {
                FinalizeAndSaveAutoSnapshot(preChangeSnap);
            }
            backupPath = BackupService.CreateRegistryBackup(_logger.Log);
            foreach (var t in pending)
            {
                bool enable = t.IsEnabled;
                var tweakLogs = new List<string>();
                void TweakLog(string msg)
                {
                    tweakLogs.Add(msg);
                    _logger.Log(msg);
                }

                try
                {
                    _logger.Log($"[{(enable ? "APPLY" : "REVERT")}] {t.Title} → {t.TechnicalSummary}");
                    bool ok = enable ? t.Apply(TweakLog) : t.Revert(TweakLog);
                    t.RefreshStatusAndSyncToggle(syncToggle: true);
                    if (ok)
                    {
                        if (t.SystemState == enable)
                        {
                            succeeded++;
                            if (t.RequiresReboot) rebootNeeded = true;
                            okLines.Add($"[✓ {(enable ? Localizer.T("EIN", "ON") : Localizer.T("AUS", "OFF"))}] {t.Title}\n    → {t.TechnicalSummary}");
                        }
                        else if (t.RequiresReboot)
                        {
                            succeeded++;
                            rebootNeeded = true;
                            okLines.Add($"[✓ {(enable ? Localizer.T("EIN · Neustart", "ON · Reboot") : Localizer.T("AUS · Neustart", "OFF · Reboot"))}] {t.Title}\n    → {t.TechnicalSummary}");
                        }
                        else
                        {
                            unverified++;
                            var reason = TweakApplyReasonService.DiagnoseNotAppliedReason(t, enable, true, tweakLogs);
                            var expectedTxt = TweakApplyReasonService.FormatState(enable);
                            var readTxt = TweakApplyReasonService.FormatState(t.SystemState);
                            _logger.Log(Localizer.T(
                                $"[VERIFY-WARN] {t.Title}: Erwartet {expectedTxt}, gelesen {readTxt}. Grund: {reason}",
                                $"[VERIFY-WARN] {t.Title}: expected {expectedTxt}, read {readTxt}. Reason: {reason}"));
                            issueBullets.Add($"• {t.Title}: {reason}");
                            issueLines.Add(Localizer.T(
                                $"[⚠ NICHT ANGEWENDET] {t.Title}\n    Grund: {reason}\n    Status: Erwartet {expectedTxt} · Gelesen {readTxt}\n    Ziel: {t.TechnicalSummary}",
                                $"[⚠ NOT APPLIED] {t.Title}\n    Reason: {reason}\n    State: Expected {expectedTxt} · Read {readTxt}\n    Target: {t.TechnicalSummary}"));
                        }
                    }
                    else
                    {
                        failed++;
                        var reason = TweakApplyReasonService.DiagnoseNotAppliedReason(t, enable, false, tweakLogs);
                        var expectedTxt = TweakApplyReasonService.FormatState(enable);
                        var readTxt = TweakApplyReasonService.FormatState(t.SystemState);
                        _logger.Log(Localizer.T(
                            $"[FEHLER] {t.Title}: {reason}",
                            $"[ERROR] {t.Title}: {reason}"));
                        issueBullets.Add($"• {t.Title}: {reason}");
                        issueLines.Add(Localizer.T(
                            $"[✗ FEHLGESCHLAGEN] {t.Title}\n    Grund: {reason}\n    Status: Erwartet {expectedTxt} · Gelesen {readTxt}\n    Ziel: {t.TechnicalSummary}",
                            $"[✗ FAILED] {t.Title}\n    Reason: {reason}\n    State: Expected {expectedTxt} · Read {readTxt}\n    Target: {t.TechnicalSummary}"));
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    t.RefreshStatusAndSyncToggle(syncToggle: true);
                    var reason = TweakApplyReasonService.DiagnoseNotAppliedReason(t, enable, false, tweakLogs, ex);
                    var expectedTxt = TweakApplyReasonService.FormatState(enable);
                    var readTxt = TweakApplyReasonService.FormatState(t.SystemState);
                    _logger.Log(Localizer.T($"[FEHLER] {t.Title}: {ex.Message}", $"[ERROR] {t.Title}: {ex.Message}"));
                    issueBullets.Add($"• {t.Title}: {reason}");
                    issueLines.Add(Localizer.T(
                        $"[✗ FEHLGESCHLAGEN] {t.Title}\n    Grund: {reason}\n    Status: Erwartet {expectedTxt} · Gelesen {readTxt}\n    Ziel: {t.TechnicalSummary}",
                        $"[✗ FAILED] {t.Title}\n    Reason: {reason}\n    State: Expected {expectedTxt} · Read {readTxt}\n    Target: {t.TechnicalSummary}"));
                }
            }
        });

        BindAllViews();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(false, unverified > 0
            ? Localizer.T(
                $"Fertig: {succeeded} verifiziert, {unverified} nicht angewendet, {failed} Fehler.",
                $"Done: {succeeded} verified, {unverified} not applied, {failed} failed.")
            : Localizer.T(
                $"Fertig: {succeeded} OK, {failed} Fehler.",
                $"Done: {succeeded} OK, {failed} failed."));

        var summary = Localizer.T(
            $"{succeeded} Änderung(en) verifiziert" +
            (unverified > 0 ? $", {unverified} nicht angewendet" : "") +
            (failed > 0 ? $", {failed} fehlgeschlagen." : "."),
            $"{succeeded} change(s) verified" +
            (unverified > 0 ? $", {unverified} not applied" : "") +
            (failed > 0 ? $", {failed} failed." : "."));

        if (issueBullets.Count > 0)
        {
            var shown = issueBullets.Take(4).ToList();
            int extra = issueBullets.Count - shown.Count;
            summary += "\n\n" + Localizer.T("Nicht angewendet / Grund:", "Not applied / reason:") + "\n"
                       + string.Join("\n", shown);
            if (extra > 0)
            {
                summary += "\n" + Localizer.T(
                    $"… und {extra} weitere (siehe Details unten).",
                    $"... and {extra} more (see details below).");
            }
        }

        var detailSections = new List<string> { $"Backup: {backupPath}" };
        if (issueLines.Count > 0)
        {
            detailSections.Add(
                Localizer.T("=== NICHT ANGEWENDET / FEHLGESCHLAGEN ===", "=== NOT APPLIED / FAILED ===")
                + "\n" + string.Join("\n\n", issueLines));
        }
        if (okLines.Count > 0)
        {
            detailSections.Add(
                Localizer.T("=== ERFOLGREICH ANGEWENDET ===", "=== APPLIED SUCCESSFULLY ===")
                + "\n" + string.Join("\n", okLines));
        }
        var details = string.Join("\n\n", detailSections);

        var tone = (failed > 0 || unverified > 0) ? StealthDialogTone.Warning : StealthDialogTone.Success;
        var badge = failed > 0
            ? Localizer.T("⚠ MIT FEHLERN", "⚠ WITH ERRORS")
            : unverified > 0
                ? Localizer.T("⚠ NICHT ALLES ANGEWENDET", "⚠ NOT ALL APPLIED")
                : Localizer.T("✓ VERIFIZIERT", "✓ VERIFIED");

        await ShowStealthDialogAsync(
            Localizer.T("Änderungen abgeschlossen", "Changes completed"),
            summary,
            tone,
            badgeText: badge,
            detailsText: details,
            showRebootBadge: rebootNeeded);
    }

}
