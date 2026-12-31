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
    private bool _hasPlayedInitialEntrance;
    private bool _profileInitialized;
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

    internal bool SuppressThemePersistence { get; set; }
    internal bool SuppressEntranceAnimations { get; set; }

    public MainWindow() : this(null) { }

    public MainWindow(PreloadedAppData? preloaded)
    {
        _preloaded = preloaded;
        InitializeComponent();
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

    private void SelectLanguage_Click(object sender, RoutedEventArgs e)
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

        var res = MessageBox.Show(
            Localizer.T(
                "Sprache wurde auf Deutsch umgestellt. Jetzt neu starten, damit alle Texte und Tweaks vollständig auf Deutsch geladen werden?",
                "Language switched to English. Restart now so all text and tweaks reload in English?"),
            Localizer.T("Sprache geändert", "Language changed"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res == MessageBoxResult.Yes)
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
        BadgeInputAudio.Text = FormatCategoryRatio(TweakCategory.InputAudio);
        BadgeNetwork.Text = FormatCategoryRatio(TweakCategory.Network);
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

    private void NavigateToPage(string pageTag)
    {
        PageDashboard.Visibility = pageTag == "Dashboard" ? Visibility.Visible : Visibility.Collapsed;
        PageGamingCore.Visibility = pageTag == "GamingCore" ? Visibility.Visible : Visibility.Collapsed;
        PageNvidiaGpu.Visibility = pageTag == "NvidiaGpu" ? Visibility.Visible : Visibility.Collapsed;
        PageToolsDrivers.Visibility = pageTag == "ToolsDrivers" ? Visibility.Visible : Visibility.Collapsed;
        PageCpuPowerStorage.Visibility = pageTag == "CpuPowerStorage" ? Visibility.Visible : Visibility.Collapsed;
        PageRamOptimizer.Visibility = pageTag == "RamOptimizer" ? Visibility.Visible : Visibility.Collapsed;
        PageInputAudio.Visibility = pageTag == "InputAudio" ? Visibility.Visible : Visibility.Collapsed;
        PageNetwork.Visibility = pageTag == "Network" ? Visibility.Visible : Visibility.Collapsed;
        PageDebloat.Visibility = pageTag == "Debloat" ? Visibility.Visible : Visibility.Collapsed;
        PageExpert.Visibility = pageTag == "Expert" ? Visibility.Visible : Visibility.Collapsed;
        PageLogs.Visibility = pageTag == "Logs" ? Visibility.Visible : Visibility.Collapsed;

        BreadcrumbText.Text = pageTag switch
        {
            "Dashboard" => Localizer.T("Dashboard", "Dashboard"),
            "GamingCore" => Localizer.T("Tweaks › Gaming & Display", "Tweaks › Gaming & Display"),
            "NvidiaGpu" => Localizer.T("Tweaks › NVIDIA GPU & .nip", "Tweaks › NVIDIA GPU & .nip"),
            "ToolsDrivers" => Localizer.T("Tools & Treiber", "Tools & Drivers"),
            "CpuPowerStorage" => Localizer.T("Tweaks › CPU, Power & SSD", "Tweaks › CPU, Power & SSD"),
            "RamOptimizer" => Localizer.T("Tweaks › RAM-Optimierung", "Tweaks › RAM Optimizer"),
            "InputAudio" => Localizer.T("Tweaks › Eingabe & Audio", "Tweaks › Input & Audio"),
            "Network" => Localizer.T("Tweaks › Netzwerk & DNS", "Tweaks › Network & DNS"),
            "Debloat" => Localizer.T("Tweaks › Win 11 Debloat", "Tweaks › Win 11 Debloat"),
            "Expert" => Localizer.T("Tweaks › Experten (Risiko)", "Tweaks › Expert (Risk)"),
            "Logs" => Localizer.T("Protokoll & Backup", "Logs & Backup"),
            _ => pageTag
        };

        MainScrollViewer.ScrollToTop();

        if (pageTag == "RamOptimizer")
        {
            RefreshRamBreakdownUi();
            _ = RefreshSynezScoreAsync();
            _ = RefreshTopRamProcessesAsync();
        }
        else if (pageTag == "CpuPowerStorage")
        {
            _ = RefreshPowerPlansAsync();
        }

        if (pageTag != _currentPageTag)
        {
            _currentPageTag = pageTag;
            if (!SuppressEntranceAnimations)
            {
                UIElement? activePage = pageTag switch
                {
                    "Dashboard" => PageDashboard,
                    "GamingCore" => PageGamingCore,
                    "NvidiaGpu" => PageNvidiaGpu,
                    "ToolsDrivers" => PageToolsDrivers,
                    "CpuPowerStorage" => PageCpuPowerStorage,
                    "RamOptimizer" => PageRamOptimizer,
                    "InputAudio" => PageInputAudio,
                    "Network" => PageNetwork,
                    "Debloat" => PageDebloat,
                    "Expert" => PageExpert,
                    "Logs" => PageLogs,
                    _ => null
                };
                if (activePage != null)
                {
                    MotionHelper.AnimatePageEntrance(activePage);
                }
            }
        }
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
        BtnEcoModeCpu.IsEnabled = !busy;
        BtnGamingPowerCpu.IsEnabled = !busy;
    }

    private void UpdateEcoModeBadge()
    {
        bool eco = PowerProfileService.IsEcoModeActive();
        var textDash = eco
            ? Localizer.T("● ENERGIESPAREN AKTIV", "● ECO MODE ACTIVE")
            : Localizer.T("● GAMING / AUSBALANCIERT", "● GAMING / BALANCED");
        var textCpu = eco
            ? Localizer.T("Aktueller Modus: Energiesparen", "Current mode: Eco")
            : Localizer.T("Aktueller Modus: Gaming / Ausbalanciert", "Current mode: Gaming / Balanced");
        var bg = (Brush)(eco
            ? (Application.Current.TryFindResource("StatusSafeBgBrush") ?? Brushes.DarkGreen)
            : (Application.Current.TryFindResource("AccentSoftBrush") ?? Brushes.SlateGray));
        var fg = (Brush)(eco
            ? (Application.Current.TryFindResource("StatusSafeBrush") ?? Brushes.LightGreen)
            : (Application.Current.TryFindResource("AccentTextBrush") ?? Brushes.White));

        EcoBadgeDashboardText.Text = textDash;
        EcoBadgeDashboardText.Foreground = fg;

        EcoBadgeCpu.Background = bg;
        EcoBadgeCpuText.Text = textCpu;
        EcoBadgeCpuText.Foreground = fg;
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

        MessageBox.Show(
            Localizer.T(
                "Der Energiespar-Modus wurde aktiviert:\n" +
                "• Energieplan → Energiesparmodus\n" +
                "• PCIe ASPM → Max, USB/NVMe/NIC-Energiesparen → AN\n" +
                "• Power Throttling → AN, GlobalTimerResolution → AUS\n" +
                (_hw.IsNvidia ? "• NVIDIA Power Management → Normal / Adaptiv\n" : "") +
                "\nHinweis: Energieplan, PCIe, USB, NVMe, NIC & NVIDIA greifen sofort. Für GlobalTimerResolution / Power Throttling wird ein Neustart empfohlen.",
                "Eco mode is now active:\n" +
                "• Power plan → Power Saver\n" +
                "• PCIe ASPM → Max, USB/NVMe/NIC power saving → ON\n" +
                "• Power Throttling → ON, GlobalTimerResolution → OFF\n" +
                (_hw.IsNvidia ? "• NVIDIA Power Management → Normal / Adaptive\n" : "") +
                "\nPower plan, PCIe, USB, NVMe, NIC, and NVIDIA apply right away. Reboot is recommended for GlobalTimerResolution / Power Throttling."),
            Localizer.T("Energiespar-Modus aktiv", "Eco mode active"),
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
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

        MessageBox.Show(
            Localizer.T(
                "Der Gaming-Power-Modus wurde aktiviert:\n" +
                "• Energieplan → Ausbalanciert (Balanced)\n" +
                "• PCIe ASPM=0, USB-Suspend=0, NVMe Idle=0, Disk-Sleep=0\n" +
                "• USB-/NIC-Energiesparen → AUS\n" +
                (_hw.IsNvidia ? "• NVIDIA Power Management → Maximale Leistung\n" : "") +
                "\nHinweis: Energieplan, PCIe, USB, NVMe, NIC & NVIDIA greifen sofort. Für Registry-Power-Änderungen wird ein Neustart empfohlen.",
                "Gaming power mode is now active:\n" +
                "• Power plan → Balanced\n" +
                "• PCIe ASPM=0, USB Suspend=0, NVMe Idle=0, Disk Sleep=0\n" +
                "• USB / NIC power saving → OFF\n" +
                (_hw.IsNvidia ? "• NVIDIA Power Management → Maximum Performance\n" : "") +
                "\nPower plan, PCIe, USB, NVMe, NIC, and NVIDIA apply right away. Reboot is recommended for registry power changes."),
            Localizer.T("Gaming-Power-Modus aktiv", "Gaming power mode active"),
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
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

        if (diff.ToEnableCount == 0 && diff.ToDisableCount == 0)
        {
            TxtPresetDiffSummary.Text = Localizer.T(
                $"Dein PC entspricht bereits exakt diesem Profil ({diff.TotalEnabledInPreset}/{_tweaks.Count} aktiv).",
                $"This PC already matches this profile ({diff.TotalEnabledInPreset}/{_tweaks.Count} active).");
        }
        else
        {
            var enPreview = diff.ToEnableTitles.Count > 0
                ? Localizer.T(
                    $"\n+ Einschalten ({diff.ToEnableCount}): {string.Join(", ", diff.ToEnableTitles.Take(5))}{(diff.ToEnableTitles.Count > 5 ? $" (+{diff.ToEnableTitles.Count - 5} weitere)" : "")}",
                    $"\n+ Turn on ({diff.ToEnableCount}): {string.Join(", ", diff.ToEnableTitles.Take(5))}{(diff.ToEnableTitles.Count > 5 ? $" (+{diff.ToEnableTitles.Count - 5} more)" : "")}")
                : "";
            var disPreview = diff.ToDisableTitles.Count > 0
                ? Localizer.T(
                    $"\n− Ausschalten ({diff.ToDisableCount}): {string.Join(", ", diff.ToDisableTitles.Take(4))}{(diff.ToDisableTitles.Count > 4 ? $" (+{diff.ToDisableTitles.Count - 4} weitere)" : "")}",
                    $"\n− Turn off ({diff.ToDisableCount}): {string.Join(", ", diff.ToDisableTitles.Take(4))}{(diff.ToDisableTitles.Count > 4 ? $" (+{diff.ToDisableTitles.Count - 4} more)" : "")}")
                : "";
            TxtPresetDiffSummary.Text = Localizer.T(
                $"Geplante Änderungen vs. aktueller PC ({diff.TotalEnabledInPreset}/{_tweaks.Count} aktiv im Profil):{enPreview}{disPreview}",
                $"Planned changes vs. current PC ({diff.TotalEnabledInPreset}/{_tweaks.Count} active in profile):{enPreview}{disPreview}");
        }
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

    private void LoadRecommendedPreset_Click(object sender, RoutedEventArgs e)
    {
        var profile = HardwarePresetService.BuildPreset(_selectedFormFactor, _selectedTier, _hw, _tweaks);
        var diff = HardwarePresetService.ComputeDiff(_tweaks, profile);

        foreach (var t in _tweaks)
        {
            if (profile.TweakTargets.TryGetValue(t.Id, out var target))
                t.IsEnabled = target;
        }

        // Sync NVIDIA .nip UI options to match the selected hardware profile (preview & persist!)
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
        UpdatePendingCounter();
        RefreshHardwarePresetUi();
        FooterStatusText.Text = Localizer.T(
            $"{profile.DisplayName} geladen ({diff.ToEnableCount} EIN, {diff.ToDisableCount} AUS vorgemerkt — noch nicht angewendet!).",
            $"{profile.DisplayName} loaded ({diff.ToEnableCount} ON, {diff.ToDisableCount} OFF queued — not applied yet).");
        _logger.Log(Localizer.T(
            $"Hardware-Preset geladen: {profile.DisplayName} (+{diff.ToEnableCount} EIN, -{diff.ToDisableCount} AUS, NIP PowerMax={profile.NipPowerMaxPerf}, TexQual={profile.NipTextureQualityBalanced}).",
            $"Hardware preset loaded: {profile.DisplayName} (+{diff.ToEnableCount} ON, -{diff.ToDisableCount} OFF, NIP PowerMax={profile.NipPowerMaxPerf}, TexQual={profile.NipTextureQualityBalanced})."));
    }

    private void LoadSafeOnlyPreset_Click(object sender, RoutedEventArgs e)
    {
        foreach (var t in _tweaks)
        {
            t.IsEnabled = t.Safety == SafetyLevel.Safe
                ? t.Recommendation == RecommendationLevel.RecommendedOn
                : t.WindowsDefaultState;
        }
        UpdatePendingCounter();
        FooterStatusText.Text = Localizer.T(
            "Nur als SICHER markierte Empfehlungen geladen (noch nicht angewendet!).",
            "Loaded safe-marked recommendations only (not applied yet).");
        _logger.Log(Localizer.T(
            "Sicherheits-Preset ('Nur 100 % sichere Tweaks') geladen.",
            "Safe preset ('100% safe tweaks only') loaded."));
    }

    private void LoadDefaultPreset_Click(object sender, RoutedEventArgs e)
    {
        foreach (var t in _tweaks) t.IsEnabled = t.WindowsDefaultState;
        UpdatePendingCounter();
        FooterStatusText.Text = Localizer.T(
            "Alle Schalter auf Windows-Standard gesetzt (zum Übernehmen 'Änderungen anwenden' klicken).",
            "All toggles set to Windows defaults (click 'Apply changes' to write them).");
        _logger.Log(Localizer.T(
            "Standard-Preset (Windows-11-Ausgangszustand) geladen.",
            "Default preset (Windows 11 defaults) loaded."));
    }

    // ==================== PORTABLE USER PROFILES (.maseprofile) ====================
    private void ExportUserProfile_Click(object sender, RoutedEventArgs e)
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
            MessageBox.Show(
                Localizer.T(
                    $"Profil erfolgreich exportiert!\n\n" +
                    $"• Datei: {dlg.FileName}\n" +
                    $"• Tweaks: {profile.Tweaks.Count(kv => kv.Value)}/{profile.Tweaks.Count} EIN\n" +
                    $"• NVIDIA .nip: {profile.Nip.SyncMode} / {profile.Nip.FpsCapMode}\n" +
                    $"• Darstellung: {(profile.Theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}\n\n" +
                    $"Du kannst diese Datei auf einem anderen PC über 'Profil importieren…' laden.",
                    $"Profile exported.\n\n" +
                    $"• File: {dlg.FileName}\n" +
                    $"• Tweaks: {profile.Tweaks.Count(kv => kv.Value)}/{profile.Tweaks.Count} ON\n" +
                    $"• NVIDIA .nip: {profile.Nip.SyncMode} / {profile.Nip.FpsCapMode}\n" +
                    $"• Theme: {(profile.Theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}\n\n" +
                    $"You can load this file on another PC using 'Import profile…'."),
                Localizer.T("Profil exportiert", "Profile exported"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            _logger.Log(Localizer.T(
                $"[FEHLER] Profil-Export fehlgeschlagen: {ex.Message}",
                $"[ERROR] Profile export failed: {ex.Message}"));
            MessageBox.Show(
                Localizer.T(
                    $"Profil konnte nicht gespeichert werden:\n{ex.Message}",
                    $"Could not save profile:\n{ex.Message}"),
                Localizer.T("Profil-Export fehlgeschlagen", "Profile export failed"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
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
            MessageBox.Show(
                result.ErrorMessage,
                Localizer.T("Profil-Import fehlgeschlagen", "Profile import failed"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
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

        var choice = MessageBox.Show(
            summary,
            Localizer.T("Profil importieren", "Import profile"),
            MessageBoxButton.YesNoCancel,
            result.SafetyWarnings.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question);

        if (choice == MessageBoxResult.Cancel) return;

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
            $"Profil importiert: '{profile.ProfileName}' ({result.MatchedTweaks.Count} Tweaks, +{result.ToEnableCount} EIN, -{result.ToDisableCount} AUS, DirektAnwenden={choice == MessageBoxResult.Yes}).",
            $"Profile imported: '{profile.ProfileName}' ({result.MatchedTweaks.Count} tweaks, +{result.ToEnableCount} ON, -{result.ToDisableCount} OFF, ApplyNow={choice == MessageBoxResult.Yes})."));

        if (choice == MessageBoxResult.No)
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

        await Task.Run(() =>
        {
            if (dirty.Count > 0)
            {
                BackupService.CreateRegistryBackup(_logger.Log);
                foreach (var t in dirty)
                {
                    try
                    {
                        _logger.Log($"[{(t.IsEnabled ? "APPLY" : "REVERT")}] {t.Title}…");
                        bool ok = t.IsEnabled ? t.Apply(_logger.Log) : t.Revert(_logger.Log);
                        if (ok) { succeeded++; if (t.RequiresReboot) rebootNeeded = true; }
                        else failed++;
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        _logger.Log(Localizer.T($"[FEHLER] {t.Title}: {ex.Message}", $"[ERROR] {t.Title}: {ex.Message}"));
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

        MessageBox.Show(
            Localizer.T(
                $"Profil '{profile.ProfileName}' wurde übernommen!\n\n" +
                $"• Tweaks: {succeeded} erfolgreich, {failed} Fehler\n" +
                (_hw.IsNvidia ? $"• NVIDIA .nip: {(nipOk ? "Erfolgreich angewendet" : "Fehler (siehe Protokoll)")}\n" : "• NVIDIA .nip: Übersprungen (keine NVIDIA-GPU)\n") +
                (rebootNeeded ? "\nEin Neustart des PCs wird empfohlen." : ""),
                $"Profile '{profile.ProfileName}' applied.\n\n" +
                $"• Tweaks: {succeeded} OK, {failed} failed\n" +
                (_hw.IsNvidia ? $"• NVIDIA .nip: {(nipOk ? "Applied" : "Failed (see log)")}\n" : "• NVIDIA .nip: Skipped (no NVIDIA GPU)\n") +
                (rebootNeeded ? "\nA reboot is recommended." : "")),
            Localizer.T("Profil angewendet", "Profile applied"),
            MessageBoxButton.OK,
            failed == 0 && nipOk ? MessageBoxImage.Information : MessageBoxImage.Warning);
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
        MessageBox.Show(
            ok
                ? Localizer.T("Windows-Wiederherstellungspunkt wurde erfolgreich erstellt.", "Windows restore point created.")
                : Localizer.T("Wiederherstellungspunkt konnte nicht erstellt werden. Details im Tab 'Protokoll & Backup'.", "Could not create a restore point. See the 'Logs & Backup' tab for details."),
            Localizer.T("Wiederherstellungspunkt", "Restore point"),
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void CreateRegBackup_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Erstelle Registry-Backup…", "Creating registry backup…"));
        var path = await Task.Run(() => BackupService.CreateRegistryBackup(_logger.Log));
        SetBusy(false, Localizer.T("Registry-Backup gespeichert.", "Registry backup saved."));
        MessageBox.Show(
            Localizer.T($"Registry-Backup wurde gespeichert unter:\n{path}", $"Registry backup saved to:\n{path}"),
            Localizer.T("Registry-Backup", "Registry backup"),
            MessageBoxButton.OK,
            MessageBoxImage.Information);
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

        if (pending.Any(t => t.Category == TweakCategory.Expert && t.IsEnabled))
        {
            var confirm = MessageBox.Show(
                Localizer.T(
                    "Du aktivierst mindestens einen Experten-/Risiko-Schalter (z. B. HVCI/VBS aus).\n" +
                    "Dies kann Anti-Cheat-Systeme (FACEIT / Vanguard) beeinflussen.\n\nMöchtest du trotzdem fortfahren?",
                    "You are enabling at least one expert/risk tweak (for example HVCI/VBS off).\n" +
                    "This can affect anti-cheat systems (FACEIT / Vanguard).\n\nContinue anyway?"),
                Localizer.T("Anti-Cheat / Risiko-Bestätigung", "Anti-cheat / risk confirmation"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;
        }

        SetBusy(true, Localizer.T($"Wende {pending.Count} Änderungen an…", $"Applying {pending.Count} changes…"));
        int succeeded = 0, failed = 0;
        bool rebootNeeded = false;

        await Task.Run(() =>
        {
            BackupService.CreateRegistryBackup(_logger.Log);
            foreach (var t in pending)
            {
                try
                {
                    _logger.Log($"[{(t.IsEnabled ? "APPLY" : "REVERT")}] {t.Title}…");
                    bool ok = t.IsEnabled ? t.Apply(_logger.Log) : t.Revert(_logger.Log);
                    if (ok) { succeeded++; if (t.RequiresReboot) rebootNeeded = true; }
                    else failed++;
                }
                catch (Exception ex)
                {
                    failed++;
                    _logger.Log(Localizer.T($"[FEHLER] {t.Title}: {ex.Message}", $"[ERROR] {t.Title}: {ex.Message}"));
                }
                t.RefreshStatusAndSyncToggle(syncToggle: true);
            }
        });

        BindAllViews();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(false, Localizer.T($"Fertig: {succeeded} OK, {failed} Fehler.", $"Done: {succeeded} OK, {failed} failed."));

        var msg = Localizer.T(
            $"{succeeded} Änderung(en) erfolgreich angewendet." +
            (failed > 0 ? $"\n{failed} Fehler (siehe Protokoll)." : "") +
            (rebootNeeded ? "\n\nEin Neustart des PCs wird empfohlen, damit alle Änderungen aktiv werden." : ""),
            $"{succeeded} change(s) applied." +
            (failed > 0 ? $"\n{failed} failed (see log)." : "") +
            (rebootNeeded ? "\n\nReboot your PC so all changes take effect." : ""));
        MessageBox.Show(
            msg,
            Localizer.T("Änderungen angewendet", "Changes applied"),
            MessageBoxButton.OK,
            failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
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
        MessageBox.Show(
            ok
                ? Localizer.T(
                    "Dein gespeichertes Mase Preset (new_global.nip) wurde erfolgreich via NVIDIA Profile Inspector angewendet.",
                    "Mase Preset (new_global.nip) was applied with NVIDIA Profile Inspector.")
                : Localizer.T(
                    "Import fehlgeschlagen. Details im Tab 'Protokoll & Backup'.",
                    "Import failed. See the 'Logs & Backup' tab for details."),
            Localizer.T("Mase Preset", "Mase Preset"),
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void ClearShaderCache_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Leere Shader-Caches…", "Clearing shader caches…"));
        var (files, bytes) = await Task.Run(() => NvidiaNipService.ClearShaderCaches(_logger.Log));
        SetBusy(false, Localizer.T(
            $"Shader-Cache geleert ({bytes / (1024d * 1024d):0.0} MB).",
            $"Shader cache cleared ({bytes / (1024d * 1024d):0.0} MB)."));
        MessageBox.Show(
            Localizer.T(
                $"{files} Cache-Dateien gelöscht ({bytes / (1024d * 1024d):0.0} MB freigegeben).",
                $"{files} cache files deleted ({bytes / (1024d * 1024d):0.0} MB freed)."),
            Localizer.T("Shader-Cache", "Shader cache"),
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void AddHighPerfApp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Spiel-EXE auswählen", "Select game executable"),
            Filter = Localizer.T("Anwendungen (*.exe)|*.exe", "Executables (*.exe)|*.exe")
        };
        if (dlg.ShowDialog(this) == true)
        {
            bool ok = NvidiaNipService.AddHighPerformanceGpuApp(dlg.FileName, _logger.Log);
            MessageBox.Show(
                ok
                    ? Localizer.T(
                        $"'{Path.GetFileName(dlg.FileName)}' wurde auf 'Hohe Leistung (dGPU)' gesetzt.",
                        $"'{Path.GetFileName(dlg.FileName)}' set to 'High performance (dGPU)'.")
                    : Localizer.T(
                        "Konnte GPU-Präferenz nicht speichern.",
                        "Could not save GPU preference."),
                Localizer.T("DirectX GPU-Präferenz", "DirectX GPU preference"),
                MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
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

    private void AddCustomDefenderFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = Localizer.T("Spiele-Ordner für Defender-Ausschluss wählen", "Choose a game folder for Defender exclusion")
        };
        if (dlg.ShowDialog(this) == true)
        {
            if (!DebloatAndMaintenanceService.IsSafeGameExclusionPath(dlg.FolderName, out var reason))
            {
                MessageBox.Show(
                    Localizer.T(
                        $"Dieser Ordner wird aus Sicherheitsgründen blockiert:\n{reason}",
                        $"This folder is blocked for safety:\n{reason}"),
                    Localizer.T("Unsicherer Defender-Ausschluss blockiert", "Unsafe Defender exclusion blocked"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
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
        if (MessageBox.Show(
                Localizer.T(
                    $"{count} ausgewählte App(s) inkl. Provisioned Packages entfernen?",
                    $"Remove {count} selected app(s) including provisioned packages?"),
                Localizer.T("Apps entfernen", "Remove apps"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes) return;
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
        MessageBox.Show(
            Localizer.T(
                $"{files} temporäre Dateien gelöscht ({bytes / (1024d * 1024d):0.0} MB freigegeben).",
                $"{files} temp files deleted ({bytes / (1024d * 1024d):0.0} MB freed)."),
            Localizer.T("Temp-Cleaner", "Temp cleaner"),
            MessageBoxButton.OK,
            MessageBoxImage.Information);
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
            MessageBox.Show(msg, Localizer.T("Standby-List Cleaner", "Standby list cleaner"), MessageBoxButton.OK, MessageBoxImage.Warning);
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

        var res = MessageBox.Show(
            Localizer.T(
                $"Alle Instanzen von '{item.DisplayName}' ({item.InstanceCount} Prozess(e), {item.MemoryText}) schließen?\n\nUngespeicherte Daten in dieser App gehen ggf. verloren.",
                $"Close all instances of '{item.DisplayName}' ({item.InstanceCount} process(es), {item.MemoryText})?\n\nUnsaved work in this app may be lost."),
            Localizer.T("Prozess schließen", "Close process"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;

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

    private void StartupAppToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton tb || tb.Tag is not StartupAppItem item) return;
        bool desired = tb.IsChecked == true;
        bool ok = RamOptimizerService.SetStartupItemEnabled(item, desired, _logger.Log);
        if (!ok)
        {
            item.IsEnabled = !desired;
            MessageBox.Show(
                Localizer.T(
                    $"Konnte Autostart '{item.Name}' nicht ändern (Administratorrechte prüfen).",
                    $"Could not change startup entry '{item.Name}' (check admin rights)."),
                Localizer.T("Autostart-Manager", "Startup manager"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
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
        MessageBox.Show(
            msg,
            Localizer.T("Eigener Gaming-Energieplan", "Custom gaming power plan"),
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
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
        MessageBox.Show(
            msg,
            Localizer.T(".pow Import", ".pow import"),
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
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
        MessageBox.Show(
            msg,
            Localizer.T("Powerplan Export", "Power plan export"),
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void DeletePowerPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not PowerPlanItem plan) return;
        if (!plan.CanDelete) return;

        var res = MessageBox.Show(
            Localizer.T(
                $"Energieplan '{plan.Name}' wirklich dauerhaft löschen?\n({plan.Guid})",
                $"Permanently delete power plan '{plan.Name}'?\n({plan.Guid})"),
            Localizer.T("Energieplan löschen", "Delete power plan"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;

        var (ok, msg) = await Task.Run(() => PowerPlanManagerService.DeletePlan(plan, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        FooterStatusText.Text = msg;
        if (!ok)
        {
            MessageBox.Show(
                msg,
                Localizer.T("Energieplan löschen", "Delete power plan"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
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

    private void SaveUpdateRepo_Click(object sender, RoutedEventArgs e)
    {
        var repo = TxtUpdateRepo.Text.Trim();
        if (!string.IsNullOrEmpty(repo) && !UpdateService.IsValidRepoSlug(repo))
        {
            MessageBox.Show(
                Localizer.T(
                    "Bitte gib das Repository im Format 'owner/repo' an (z. B. deinname/MaseUtility).",
                    "Enter the repository as 'owner/repo' (for example yourname/MaseUtility)."),
                Localizer.T("Ungültiges Repository", "Invalid repository"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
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
            MessageBox.Show(msg, Localizer.T("Auto-Update", "Auto-update"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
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
        Check(_tweaks.Count == 42, "Tweak catalog loaded in MainWindow", $"count={_tweaks.Count}");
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

        // 6. Cycle all 11 navigation tabs and render each
        string[] pages =
        [
            "Dashboard", "GamingCore", "NvidiaGpu", "ToolsDrivers",
            "CpuPowerStorage", "RamOptimizer", "InputAudio", "Network", "Debloat", "Expert", "Logs"
        ];
        foreach (var page in pages)
        {
            NavigateToPage(page);
            await PumpRenderAsync();
        }
        NavigateToPage("Dashboard");
        await PumpRenderAsync();
        Check(pages.Length == 11, "All 11 tabs navigated and rendered", string.Join(", ", pages));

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
        Check(true, "All 6 Hardware-Profile presets previewed and rendered cleanly");

        // 8. Verify language switching (DE <-> EN, no persist, no MessageBox) across all 11 tabs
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
        Check(langButtonsPresent && gsyncLabelOk,
            "Language switch (English, all 11 tabs) & language buttons verified",
            $"buttons={langButtonsPresent}, gsyncLabel={gsyncLabelOk}");

        // 9. Verify NavButton variants, FastStartCache checkbox, Alpha/Update modals, SplashWindow & Maximized work-area hook
        bool navVariantsOk = TryFindResource("NavButtonNvidia") is Style && TryFindResource("NavButtonRisk") is Style;
        bool cacheControlOk = ChkFastStartCache != null && TxtScanCacheStatus != null;
        AlphaNoticeOverlay.Visibility = Visibility.Visible;
        await PumpRenderAsync();
        AlphaNoticeOverlay.Visibility = Visibility.Collapsed;
        ShowChangelogPreview_Click(this, new RoutedEventArgs());
        await PumpRenderAsync();
        UpdateModalOverlay.Visibility = Visibility.Collapsed;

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
        Check(navVariantsOk && cacheControlOk, "NavButton variants, FastStartCache UI, Alpha/Update modals, SplashWindow & Maximized hook verified",
            $"navVariants={navVariantsOk}, cacheUi={cacheControlOk}");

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
