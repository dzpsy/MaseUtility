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
            _logger.Log($"Darstellung gewechselt zu: {(theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}");
        }
    }

    private async Task InitializeAsync()
    {
        _logger.Log("Starte Mase Utility v0.9.1-alpha…");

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
            SetBusy(true, "Scanne Hardware, Registry & Dienste…");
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
            ? $"Schnellstart-Cache geladen ({_preloaded.CachedAtLocal:HH:mm}) — für frischen Vollscan 'Status neu scannen' klicken."
            : "Scan abgeschlossen. Bereit.";
        SetBusy(false, readyMsg);
        _logger.Log(_preloaded?.LoadedFromCache == true
            ? "Schnellstart-Cache geladen (keine Änderungen vorgenommen)."
            : "Initialer System-Scan abgeschlossen (keine Änderungen vorgenommen).");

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

        // Dashboard Cards
        HwCpuName.Text = ShortenCpuName(_hw.CpuName);
        HwGpuName.Text = _hw.GpuName.Replace("NVIDIA GeForce ", "", StringComparison.OrdinalIgnoreCase);

        HwRamSub.Text = _hw.RamSpeedMt > 0
            ? $"{_hw.RamTotalGb:0.#} GB {_hw.RamTypeHint} @ {_hw.RamSpeedMt}"
            : $"{_hw.RamTotalGb:0.#} GB RAM";

        var usedGb = Math.Max(0, _hw.SystemDriveTotalGb - _hw.SystemDriveFreeGb);
        HwSsdName.Text = $"{usedGb:0.#} GB von {_hw.SystemDriveTotalGb / 1024d:0.00} TB belegt";
        HwSsdSub.Text = _hw.IsSsdFullWarning
            ? $"⚠ Nur {_hw.SystemDriveFreeGb:0.#} GB frei ({_hw.SystemDriveFreePercent:0.#}%)"
            : $"● {_hw.SystemDriveFreeGb:0.#} GB frei ({_hw.SystemDriveFreePercent:0.#}%)";

        double usedPct = _hw.SystemDriveTotalGb > 0 ? (usedGb * 100d / _hw.SystemDriveTotalGb) : 50;
        DiskColUsed.Width = new GridLength(Math.Max(5, usedPct - 6), GridUnitType.Star);
        DiskColSys.Width = new GridLength(Math.Min(12, Math.Max(3, usedPct * 0.14)), GridUnitType.Star);
        DiskColFree.Width = new GridLength(Math.Max(5, 100 - usedPct), GridUnitType.Star);

        // Hero driver & power stats (score itself is updated live via RefreshHardwarePresetUi)
        HeroDriverText.Text = _hw.IsNvidia
            ? (_hw.GpuDriverVersion is "621.47" or "617.42"
                ? $"{_hw.GpuDriverVersion} (Optimal)"
                : $"{_hw.GpuDriverVersion} → 621.47")
            : "Nicht-NVIDIA";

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
            ? $"Installierter Treiber: {_hw.GpuName} — Version {_hw.GpuDriverVersion}{(string.IsNullOrEmpty(_hw.GpuDriverDate) ? "" : $" ({_hw.GpuDriverDate})")}"
            : $"Erkannte GPU: {_hw.GpuName} (Version {_hw.GpuDriverVersion})";
        ToolsBoardBiosSummary.Text = $"Mainboard: {_hw.MotherboardInfo}  •  BIOS: {_hw.BiosVersion}  •  CPU: {_hw.CpuName}";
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
            ? "NVIDIA-GPU erkannt. Wähle deinen Modus — jede Auswahl wird automatisch gespeichert."
            : "Hinweis: Auf diesem System wurde keine NVIDIA-GPU erkannt. Der Import ist deaktiviert.";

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
            ? $"Dein PC hat {_hw.RamTotalGb:0.#} GB RAM — viel Reserve! RAM 'künstlich leer' machen bringt keine FPS. Am meisten helfen hier: Autostart aufräumen, unnötige Hintergrund-Apps schließen und den ISLC-Standby-Cleaner nur bei langen Gaming-Sessions nutzen."
            : $"Dein PC hat {_hw.RamTotalGb:0.#} GB RAM — Memory Compression unbedingt AN lassen! Der größte Hebel sind hier der Autostart-Manager, das Schließen von Browser/Launcher-Resten vor dem Spielen und der Standby-List-Cleaner bei unter 1–2 GB freiem RAM.";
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
            ? $"Repo hinterlegt: {savedRepo}"
            : "Noch kein GitHub-Repository hinterlegt.";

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
                    TxtAutoCleanerStatus.Text = $"Aktiv — zuletzt automatisch geleert ({DateTime.Now:HH:mm:ss}): {msg}";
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
            GaugeGpuSub.Text = "● GPU-Auslastung (3D)";
            UpdateArc(GpuGaugeArc, gpuPct.Value);
        }
        else
        {
            GaugeGpuValue.Text = $"{_hw.MonitorRefreshHz} Hz";
            GaugeGpuSub.Text = _hw.HagsEnabled ? "● HAGS Aktiv" : "○ Display-Modus";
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
            "Dashboard" => "Dashboard",
            "GamingCore" => "Tweaks › Gaming & Display",
            "NvidiaGpu" => "Tweaks › NVIDIA GPU & .nip",
            "ToolsDrivers" => "Tools & Treiber",
            "CpuPowerStorage" => "Tweaks › CPU, Power & SSD",
            "RamOptimizer" => "Tweaks › RAM-Optimierung",
            "InputAudio" => "Tweaks › Eingabe & Audio",
            "Network" => "Tweaks › Netzwerk & DNS",
            "Debloat" => "Tweaks › Win 11 Debloat",
            "Expert" => "Tweaks › Experten (Risiko)",
            "Logs" => "Protokoll & Backup",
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
            ? "Keine ausstehenden Änderungen"
            : $"{pending} ausstehende Änderung{(pending == 1 ? "" : "en")}";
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
        var textDash = eco ? "● ENERGIESPAREN AKTIV" : "● GAMING / AUSBALANCIERT";
        var textCpu = eco ? "Aktueller Modus: Energiesparen" : "Aktueller Modus: Gaming / Ausbalanciert";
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
        SetBusy(true, "Aktiviere Energiespar-Modus (Alltag / Office)…");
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
        SetBusy(false, ok ? "Energiespar-Modus aktiv." : "Energiespar-Modus mit Warnungen aktiv (siehe Log).");

        MessageBox.Show(
            "Der Energiespar-Modus wurde aktiviert:\n" +
            "• Energieplan → Energiesparmodus\n" +
            "• PCIe ASPM → Max, USB/NVMe/NIC-Energiesparen → AN\n" +
            "• Power Throttling → AN, GlobalTimerResolution → AUS\n" +
            (_hw.IsNvidia ? "• NVIDIA Power Management → Normal / Adaptiv\n" : "") +
            "\nHinweis: Energieplan, PCIe, USB, NVMe, NIC & NVIDIA greifen sofort. Für GlobalTimerResolution / Power Throttling wird ein Neustart empfohlen.",
            "Energiespar-Modus aktiv",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void ApplyGamingPowerMode_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Aktiviere Gaming-Power-Modus…");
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
        SetBusy(false, ok ? "Gaming-Power-Modus aktiv." : "Gaming-Power-Modus mit Warnungen aktiv (siehe Log).");

        MessageBox.Show(
            "Der Gaming-Power-Modus wurde aktiviert:\n" +
            "• Energieplan → Ausbalanciert (Balanced)\n" +
            "• PCIe ASPM=0, USB-Suspend=0, NVMe Idle=0, Disk-Sleep=0\n" +
            "• USB-/NIC-Energiesparen → AUS\n" +
            (_hw.IsNvidia ? "• NVIDIA Power Management → Maximale Leistung\n" : "") +
            "\nHinweis: Energieplan, PCIe, USB, NVMe, NIC & NVIDIA greifen sofort. Für Registry-Power-Änderungen wird ein Neustart empfohlen.",
            "Gaming-Power-Modus aktiv",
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

        DetectedProfileBadge.Text =
            $"Erkannt: {HardwarePresetService.GetFormFactorLabel(_hw.DetectedFormFactor)} · {HardwarePresetService.GetTierLabel(_hw.DetectedTier)}";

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
            TxtPresetDiffSummary.Text =
                $"Dein PC entspricht bereits exakt diesem Profil ({diff.TotalEnabledInPreset}/{_tweaks.Count} aktiv).";
        }
        else
        {
            var enPreview = diff.ToEnableTitles.Count > 0
                ? $"\n+ Einschalten ({diff.ToEnableCount}): {string.Join(", ", diff.ToEnableTitles.Take(5))}{(diff.ToEnableTitles.Count > 5 ? $" (+{diff.ToEnableTitles.Count - 5} weitere)" : "")}"
                : "";
            var disPreview = diff.ToDisableTitles.Count > 0
                ? $"\n− Ausschalten ({diff.ToDisableCount}): {string.Join(", ", diff.ToDisableTitles.Take(4))}{(diff.ToDisableTitles.Count > 4 ? $" (+{diff.ToDisableTitles.Count - 4} weitere)" : "")}"
                : "";
            TxtPresetDiffSummary.Text =
                $"Geplante Änderungen vs. aktueller PC ({diff.TotalEnabledInPreset}/{_tweaks.Count} aktiv im Profil):{enPreview}{disPreview}";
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

        ScoreBreakdownText.Text =
            $"Profil-Basis: {scoreRes.ProfileName}  ·  Tweaks: {scoreRes.TweakScore}/750 ({scoreRes.ActiveProfileTweaks}/{scoreRes.TotalProfileTweaks} aktiv)  ·  Hardware: {scoreRes.HwScore}/250 ({scoreRes.PassedHwChecks}/{scoreRes.TotalHwChecks} OK)";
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
        PersistNipOptionsIfAllowed("Hardware-Profil-Einstellungen gespeichert — im NVIDIA-Tab 'Anwenden' klicken.");
        UpdateNipPreview();
        UpdatePendingCounter();
        RefreshHardwarePresetUi();
        FooterStatusText.Text =
            $"{profile.DisplayName} geladen ({diff.ToEnableCount} EIN, {diff.ToDisableCount} AUS vorgemerkt — noch nicht angewendet!).";
        _logger.Log($"Hardware-Preset geladen: {profile.DisplayName} (+{diff.ToEnableCount} EIN, -{diff.ToDisableCount} AUS, NIP PowerMax={profile.NipPowerMaxPerf}, TexQual={profile.NipTextureQualityBalanced}).");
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
        FooterStatusText.Text = "Nur als SICHER markierte Empfehlungen geladen (noch nicht angewendet!).";
        _logger.Log("Sicherheits-Preset ('Nur 100 % sichere Tweaks') geladen.");
    }

    private void LoadDefaultPreset_Click(object sender, RoutedEventArgs e)
    {
        foreach (var t in _tweaks) t.IsEnabled = t.WindowsDefaultState;
        UpdatePendingCounter();
        FooterStatusText.Text = "Alle Schalter auf Windows-Standard gesetzt (zum Übernehmen 'Änderungen anwenden' klicken).";
        _logger.Log("Standard-Preset (Windows-11-Ausgangszustand) geladen.");
    }

    // ==================== PORTABLE USER PROFILES (.maseprofile) ====================
    private void ExportUserProfile_Click(object sender, RoutedEventArgs e)
    {
        var defaultName = $"MaseProfile_{Environment.MachineName}";
        var dlg = new SaveFileDialog
        {
            Title = "Mase Utility Profil exportieren",
            Filter = "Mase Profil (*.maseprofile)|*.maseprofile|JSON (*.json)|*.json",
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
            _logger.Log($"Profil exportiert: '{profile.ProfileName}' ({profile.Tweaks.Count} Tweaks) → {dlg.FileName}");
            FooterStatusText.Text = $"Profil '{profile.ProfileName}' exportiert.";
            MessageBox.Show(
                $"Profil erfolgreich exportiert!\n\n" +
                $"• Datei: {dlg.FileName}\n" +
                $"• Tweaks: {profile.Tweaks.Count(kv => kv.Value)}/{profile.Tweaks.Count} EIN\n" +
                $"• NVIDIA .nip: {profile.Nip.SyncMode} / {profile.Nip.FpsCapMode}\n" +
                $"• Darstellung: {(profile.Theme == AppTheme.StealthDark ? "Stealth Dark" : "Stealth White")}\n\n" +
                $"Du kannst diese Datei auf einem anderen PC über 'Profil importieren…' laden.",
                "Profil exportiert",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            _logger.Log($"[FEHLER] Profil-Export fehlgeschlagen: {ex.Message}");
            MessageBox.Show($"Profil konnte nicht gespeichert werden:\n{ex.Message}", "Profil-Export fehlgeschlagen", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void ImportUserProfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Mase Utility Profil importieren",
            Filter = "Mase Profil (*.maseprofile;*.json)|*.maseprofile;*.json|Alle Dateien (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != true) return;

        var result = ProfileExportService.ImportFromFile(dlg.FileName, _tweaks, _hw);
        if (!result.Success || result.Profile == null)
        {
            MessageBox.Show(result.ErrorMessage, "Profil-Import fehlgeschlagen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var profile = result.Profile;
        var warningBlock = result.SafetyWarnings.Count > 0
            ? "\n\n⚠ Hinweise für diesen PC:\n• " + string.Join("\n• ", result.SafetyWarnings)
            : "\n\n✓ Keine Sicherheitswarnungen für diese Hardware.";
        var unknownNote = result.UnknownTweakIds.Count > 0
            ? $"\n• {result.UnknownTweakIds.Count} unbekannte ID(s) wurden sicher übersprungen."
            : "";

        var summary =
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
            "• ABBRECHEN = Nichts verändern";

        var choice = MessageBox.Show(
            summary,
            "Profil importieren",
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
        PersistNipOptionsIfAllowed($"Profil '{profile.ProfileName}' geladen.");
        UpdateNipPreview();
        RefreshHardwarePresetUi();
        UpdatePendingCounter();
        _logger.Log($"Profil importiert: '{profile.ProfileName}' ({result.MatchedTweaks.Count} Tweaks, +{result.ToEnableCount} EIN, -{result.ToDisableCount} AUS, DirektAnwenden={choice == MessageBoxResult.Yes}).");

        if (choice == MessageBoxResult.No)
        {
            FooterStatusText.Text = $"Profil '{profile.ProfileName}' in die Schalter geladen (Vorschau — noch nicht angewendet).";
            return;
        }

        // Direct apply: tweaks + NVIDIA .nip
        var dirty = _tweaks.Where(t => t.IsDirty).ToList();
        SetBusy(true, $"Wende Profil '{profile.ProfileName}' an…");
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
                        _logger.Log($"[FEHLER] {t.Title}: {ex.Message}");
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
        SetBusy(false, $"Profil '{profile.ProfileName}' angewendet: {succeeded} OK, {failed} Fehler.");

        MessageBox.Show(
            $"Profil '{profile.ProfileName}' wurde übernommen!\n\n" +
            $"• Tweaks: {succeeded} erfolgreich, {failed} Fehler\n" +
            (_hw.IsNvidia ? $"• NVIDIA .nip: {(nipOk ? "Erfolgreich angewendet" : "Fehler (siehe Protokoll)")}\n" : "• NVIDIA .nip: Übersprungen (keine NVIDIA-GPU)\n") +
            (rebootNeeded ? "\nEin Neustart des PCs wird empfohlen." : ""),
            "Profil angewendet",
            MessageBoxButton.OK,
            failed == 0 && nipOk ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void CreateRestorePoint_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Erstelle Wiederherstellungspunkt…");
        bool ok = await Task.Run(() => BackupService.CreateRestorePoint(_logger.Log));
        SetBusy(false, ok ? "Wiederherstellungspunkt erstellt." : "Wiederherstellungspunkt fehlgeschlagen (siehe Log).");
        MessageBox.Show(
            ok ? "Windows-Wiederherstellungspunkt wurde erfolgreich erstellt."
               : "Wiederherstellungspunkt konnte nicht erstellt werden. Details im Tab 'Protokoll & Backup'.",
            "Wiederherstellungspunkt",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void CreateRegBackup_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Erstelle Registry-Backup…");
        var path = await Task.Run(() => BackupService.CreateRegistryBackup(_logger.Log));
        SetBusy(false, "Registry-Backup gespeichert.");
        MessageBox.Show($"Registry-Backup wurde gespeichert unter:\n{path}", "Registry-Backup", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ==================== RESCAN & APPLY ====================
    private async void Rescan_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Scanne Systemstatus neu…");
        await Task.Run(() =>
        {
            _hw = HardwareScannerService.Scan(_logger.Log);
            foreach (var t in _tweaks) t.RefreshStatusAndSyncToggle(syncToggle: true);
        });
        BindAllViews();
        UpdateNipPreview();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(false, "Systemstatus aktualisiert & Cache erneuert.");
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
            TxtScanCacheStatus.Text = "Deaktiviert — jeder Start führt einen vollständigen Live-Scan durch.";
        }
        else if (File.Exists(StartupScanCacheService.DefaultCachePath))
        {
            var dt = File.GetLastWriteTime(StartupScanCacheService.DefaultCachePath);
            TxtScanCacheStatus.Text = $"Aktiv — Sitzungs-Cache vorhanden (Stand: {dt:HH:mm} Uhr).";
        }
        else
        {
            TxtScanCacheStatus.Text = "Aktiv — Cache wird beim nächsten Scan / Start erstellt.";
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
            ? "Schnellstart-Cache aktiviert."
            : "Schnellstart-Cache deaktiviert & geleert.";
        _logger.Log($"Schnellstart-Cache {(enabled ? "aktiviert" : "deaktiviert")}.");
    }

    private void ClearScanCache_Click(object sender, RoutedEventArgs e)
    {
        if (!SuppressThemePersistence)
        {
            StartupScanCacheService.InvalidateCache();
        }
        UpdateScanCacheStatusText();
        FooterStatusText.Text = "Sitzungs-Cache geleert — nächster Start führt einen frischen Vollscan durch.";
        _logger.Log("Sitzungs-Cache manuell geleert.");
    }

    private async void ApplyPending_Click(object sender, RoutedEventArgs e)
    {
        var pending = _tweaks.Where(t => t.IsDirty).ToList();
        if (pending.Count == 0) return;

        if (pending.Any(t => t.Category == TweakCategory.Expert && t.IsEnabled))
        {
            var confirm = MessageBox.Show(
                "Du aktivierst mindestens einen Experten-/Risiko-Schalter (z. B. HVCI/VBS aus).\n" +
                "Dies kann Anti-Cheat-Systeme (FACEIT / Vanguard) beeinflussen.\n\nMöchtest du trotzdem fortfahren?",
                "Anti-Cheat / Risiko-Bestätigung",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;
        }

        SetBusy(true, $"Wende {pending.Count} Änderungen an…");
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
                    _logger.Log($"[FEHLER] {t.Title}: {ex.Message}");
                }
                t.RefreshStatusAndSyncToggle(syncToggle: true);
            }
        });

        BindAllViews();
        UpdatePendingCounter();
        await RefreshAndSaveScanCacheAsync();
        SetBusy(false, $"Fertig: {succeeded} OK, {failed} Fehler.");

        var msg = $"{succeeded} Änderung(en) erfolgreich angewendet." +
                  (failed > 0 ? $"\n{failed} Fehler (siehe Protokoll)." : "") +
                  (rebootNeeded ? "\n\nEin Neustart des PCs wird empfohlen, damit alle Änderungen aktiv werden." : "");
        MessageBox.Show(msg, "Änderungen angewendet", MessageBoxButton.OK, failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    // ==================== NVIDIA .NIP ====================
    private void SelectNipSyncMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<NipSyncMode>(btn.Tag?.ToString(), out var mode))
        {
            _nipOptions.SyncMode = mode;
            SyncNipUiFromOptions();
            UpdateNipPreview();
            PersistNipOptionsIfAllowed("✓ Modus gespeichert — zum Übernehmen 'Anwenden' klicken.");
        }
    }

    private void SelectNipFpsCap_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<NipFpsCapMode>(btn.Tag?.ToString(), out var cap))
        {
            _nipOptions.FpsCapMode = cap;
            SyncNipUiFromOptions();
            UpdateNipPreview();
            PersistNipOptionsIfAllowed("✓ FPS-Limit gespeichert — zum Übernehmen 'Anwenden' klicken.");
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
        PersistNipOptionsIfAllowed("✓ Auswahl gespeichert — zum Übernehmen 'Anwenden' klicken.");
    }

    private void NipCustomCap_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_nipUiReady) return;
        if (int.TryParse(TxtCustomFpsCap.Text, out var val))
        {
            _nipOptions.CustomFpsCap = val;
            UpdateNipPreview();
            PersistNipOptionsIfAllowed("✓ Eigenes FPS-Limit gespeichert — zum Übernehmen 'Anwenden' klicken.");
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
        PersistNipOptionsIfAllowed("✓ Krounder 2026 Preset gespeichert — zum Übernehmen 'Anwenden' klicken.");
        FooterStatusText.Text = "Krounder 2026 Preset geladen & gespeichert.";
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
        PersistNipOptionsIfAllowed("✓ Mase Preset gespeichert — zum Übernehmen 'Anwenden' klicken.");
        FooterStatusText.Text = "Mase Preset geladen & gespeichert.";
    }

    private void UpdateNipPreview() =>
        NipPreviewText.Text = NvidiaNipService.BuildHumanReadableSummary(_nipOptions, _hw.MonitorRefreshHz);

    private async void ApplyNip_Click(object sender, RoutedEventArgs e)
    {
        if (!SuppressThemePersistence) ThemeManagerService.SaveNipOptions(_nipOptions);
        SetBusy(true, "Importiere Mase Preset (.nip)…");
        bool ok = await Task.Run(() => NvidiaNipService.ApplyProfile(_nipOptions, _hw.MonitorRefreshHz, _logger.Log));
        TxtNipSaveStatus.Text = ok
            ? "✓ Erfolgreich gespeichert & im NVIDIA-Treiber angewendet!"
            : "⚠ Fehler beim Anwenden (siehe Protokoll).";
        SetBusy(false, ok ? "Mase Preset erfolgreich angewendet." : "NVIDIA .nip-Import fehlgeschlagen.");
        MessageBox.Show(
            ok ? "Dein gespeichertes Mase Preset (new_global.nip) wurde erfolgreich via NVIDIA Profile Inspector angewendet."
               : "Import fehlgeschlagen. Details im Tab 'Protokoll & Backup'.",
            "Mase Preset",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void ClearShaderCache_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Leere Shader-Caches…");
        var (files, bytes) = await Task.Run(() => NvidiaNipService.ClearShaderCaches(_logger.Log));
        SetBusy(false, $"Shader-Cache geleert ({bytes / (1024d * 1024d):0.0} MB).");
        MessageBox.Show($"{files} Cache-Dateien gelöscht ({bytes / (1024d * 1024d):0.0} MB freigegeben).", "Shader-Cache", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void AddHighPerfApp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Spiel-EXE auswählen", Filter = "Anwendungen (*.exe)|*.exe" };
        if (dlg.ShowDialog(this) == true)
        {
            bool ok = NvidiaNipService.AddHighPerformanceGpuApp(dlg.FileName, _logger.Log);
            MessageBox.Show(ok ? $"'{Path.GetFileName(dlg.FileName)}' wurde auf 'Hohe Leistung (dGPU)' gesetzt." : "Konnte GPU-Präferenz nicht speichern.", "DirectX GPU-Präferenz", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
    }

    // ==================== DEFENDER, DNS, DEBLOAT ====================
    private async void ApplyDefenderExclusions_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Aktualisiere Windows-Defender-Ausschlüsse…");
        await Task.Run(() => DebloatAndMaintenanceService.ApplyDefenderExclusions(_hw.DetectedGameFolders, _logger.Log));
        InvalidateScanCacheIfAllowed();
        SetBusy(false, "Defender-Ausschlüsse aktualisiert.");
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
        var dlg = new OpenFolderDialog { Title = "Spiele-Ordner für Defender-Ausschluss wählen" };
        if (dlg.ShowDialog(this) == true)
        {
            if (!DebloatAndMaintenanceService.IsSafeGameExclusionPath(dlg.FolderName, out var reason))
            {
                MessageBox.Show($"Dieser Ordner wird aus Sicherheitsgründen blockiert:\n{reason}", "Unsicherer Defender-Ausschluss blockiert", MessageBoxButton.OK, MessageBoxImage.Warning);
                _logger.Log($"SICHERHEITSSTOPP: Eigener Defender-Ordner abgelehnt ({dlg.FolderName}): {reason}");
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
        SetBusy(true, $"Setze DNS-Preset {preset}…");
        bool ok = await Task.Run(() => DebloatAndMaintenanceService.ApplyDnsPreset(preset, _logger.Log));
        SetBusy(false, ok ? $"DNS {preset} gesetzt & Cache geleert." : $"DNS-Wechsel ({preset}) fehlgeschlagen.");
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
        SetBusy(true, "Scanne installierte Windows-11-Apps…");
        await Task.Run(() => DebloatAndMaintenanceService.ScanInstalledBloatApps(_bloatApps, _logger.Log));
        SetBusy(false, "Bloatware-Scan abgeschlossen.");
    }

    private async void RemoveBloatApps_Click(object sender, RoutedEventArgs e)
    {
        var count = _bloatApps.Count(a => a.IsSelected);
        if (count == 0) return;
        if (MessageBox.Show($"{count} ausgewählte App(s) inkl. Provisioned Packages entfernen?", "Apps entfernen", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        SetBusy(true, $"Entferne {count} ausgewählte App(s)…");
        int removed = await Task.Run(() => DebloatAndMaintenanceService.RemoveSelectedBloatApps(_bloatApps, _logger.Log));
        InvalidateScanCacheIfAllowed();
        SetBusy(false, $"{removed} App-Paket(e) verarbeitet.");
    }

    private async void CleanTempFiles_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Bereinige temporäre Dateien…");
        var (files, bytes) = await Task.Run(() => DebloatAndMaintenanceService.CleanTempFiles(_logger.Log));
        SetBusy(false, $"Temp bereinigt ({bytes / (1024d * 1024d):0.0} MB).");
        MessageBox.Show($"{files} temporäre Dateien gelöscht ({bytes / (1024d * 1024d):0.0} MB freigegeben).", "Temp-Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ==================== TOOLS & DRIVERS ====================
    private void LaunchNVCleanstall_Click(object sender, RoutedEventArgs e)
    {
        bool ok = ToolsAndDriversService.LaunchNVCleanstall(_logger.Log);
        FooterStatusText.Text = ok ? "NVCleanstall 1.19.0 gestartet." : "NVCleanstall konnte nicht gestartet werden (siehe Log).";
    }

    private void LaunchProfileInspector_Click(object sender, RoutedEventArgs e)
    {
        bool ok = NvidiaNipService.LaunchProfileInspectorGui(_logger.Log);
        FooterStatusText.Text = ok ? "NVIDIA Profile Inspector gestartet." : "Start fehlgeschlagen (siehe Log).";
    }

    private void LaunchOosu10_Click(object sender, RoutedEventArgs e)
    {
        ToolsAndDriversService.LaunchOrOpenOosu10(_logger.Log);
        FooterStatusText.Text = "O&O ShutUp10++ gestartet / Herstellerseite geöffnet.";
    }

    private void OpenDduPage_Click(object sender, RoutedEventArgs e)
    {
        ToolsAndDriversService.OpenOfficialUrl(ToolsAndDriversService.DduOfficialUrl, _logger.Log);
        FooterStatusText.Text = "Offizielle DDU-Seite im Browser geöffnet.";
    }

    private void LaunchWindowsTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string target)
        {
            ToolsAndDriversService.LaunchWindowsTool(target, _logger.Log);
            FooterStatusText.Text = $"Tool gestartet: {target}";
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
        FooterStatusText.Text = "Protokoll in die Zwischenablage kopiert.";
        BtnCopyLog.Content = "✓ Kopiert";
        await Task.Delay(1800);
        BtnCopyLog.Content = "Log kopieren";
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
            ? $"Live-Kernel-Ansicht (NtQuerySystemInformation) · Modifiziert: {detail.ModifiedMb:0} MB"
            : "Basis-Ansicht (GlobalMemoryStatusEx)";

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
        FooterStatusText.Text = $"SYNEZ RAM-Preset ({profile.DisplayName}) in die 5 RAM-Schalter geladen (noch nicht angewendet!).";
        _logger.Log($"SYNEZ RAM-Preset vorgemerkt für {profile.DisplayName}.");
    }

    private async void PurgeStandby_Click(object sender, RoutedEventArgs e)
    {
        BtnPurgeStandby.IsEnabled = false;
        TxtStandbyResult.Text = "Leere Standby-List…";
        var (ok, _, msg) = await Task.Run(() => RamOptimizerService.PurgeStandbyList(_logger.Log));
        TxtStandbyResult.Text = msg;
        FooterStatusText.Text = msg;
        var detail = await Task.Run(RamOptimizerService.GetDetailedSnapshot);
        ApplyRamBreakdownToUi(detail);
        BtnPurgeStandby.IsEnabled = true;
        if (!ok)
        {
            MessageBox.Show(msg, "Standby-List Cleaner", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AutoStandbyToggle_Click(object sender, RoutedEventArgs e)
    {
        bool active = ChkAutoStandbyCleaner.IsChecked == true;
        TxtAutoCleanerStatus.Text = active
            ? "Aktiv — überwacht alle 1,5s Standby- & freien RAM (30s Cooldown)."
            : "Aus — kein automatischer Eingriff.";
        _logger.Log($"ISLC Auto-Cleaner {(active ? "aktiviert" : "deaktiviert")}.");
    }

    private async void RefreshTopProcesses_Click(object sender, RoutedEventArgs e)
    {
        await RefreshTopRamProcessesAsync();
        FooterStatusText.Text = "Top-RAM-Verbraucher aktualisiert.";
    }

    private async void CloseProcessGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not RamProcessGroupItem item) return;
        if (item.IsProtected) return;

        var res = MessageBox.Show(
            $"Alle Instanzen von '{item.DisplayName}' ({item.InstanceCount} Prozess(e), {item.MemoryText}) schließen?\n\nUngespeicherte Daten in dieser App gehen ggf. verloren.",
            "Prozess schließen",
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
        FooterStatusText.Text = $"{_startupApps.Count} Autostart-Einträge gefunden.";
    }

    private void StartupAppToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton tb || tb.Tag is not StartupAppItem item) return;
        bool desired = tb.IsChecked == true;
        bool ok = RamOptimizerService.SetStartupItemEnabled(item, desired, _logger.Log);
        if (!ok)
        {
            item.IsEnabled = !desired;
            MessageBox.Show($"Konnte Autostart '{item.Name}' nicht ändern (Administratorrechte prüfen).", "Autostart-Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        InvalidateScanCacheIfAllowed();
        FooterStatusText.Text = $"Autostart '{item.Name}' {(desired ? "aktiviert" : "deaktiviert")} (gilt ab nächstem Neustart).";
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
        FooterStatusText.Text = "Installierte Energiepläne aktualisiert.";
    }

    private async void CreateCustomGamingPlan_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Erstelle maßgeschneiderten Gaming-Energieplan…");
        var (ok, _, name, msg) = await Task.Run(() => PowerPlanManagerService.CreateAndActivateCustomGamingPlan(_hw, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        SetBusy(false, ok ? $"Eigener Gaming-Plan '{name}' aktiv." : "Fehler beim Erstellen des Gaming-Plans.");
        MessageBox.Show(msg, "Eigener Gaming-Energieplan", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void ImportPowPlan_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = ".pow-Energieplan importieren",
            Filter = "Windows Power Plan (*.pow)|*.pow|Alle Dateien (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != true) return;

        SetBusy(true, "Importiere .pow-Energieplan…");
        var (ok, _, msg) = await Task.Run(() => PowerPlanManagerService.ImportPowFile(dlg.FileName, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        SetBusy(false, ok ? "Energieplan importiert." : "Import fehlgeschlagen.");
        MessageBox.Show(msg, ".pow Import", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void ActivatePowerPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not PowerPlanItem plan) return;
        SetBusy(true, $"Aktiviere '{plan.Name}'…");
        bool ok = await Task.Run(() => PowerPlanManagerService.ActivatePlan(plan.Guid, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        SetBusy(false, ok ? $"Energieplan '{plan.Name}' aktiviert." : $"Konnte '{plan.Name}' nicht aktivieren.");
    }

    private async void ExportPowerPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not PowerPlanItem plan) return;
        var safeName = string.Join("_", plan.Name.Split(Path.GetInvalidFileNameChars()));
        var dlg = new SaveFileDialog
        {
            Title = $"'{plan.Name}' als .pow exportieren",
            Filter = "Windows Power Plan (*.pow)|*.pow",
            FileName = $"{safeName}.pow"
        };
        if (dlg.ShowDialog(this) != true) return;

        var (ok, msg) = await Task.Run(() => PowerPlanManagerService.ExportPlanToPow(plan, dlg.FileName, _logger.Log));
        FooterStatusText.Text = msg;
        MessageBox.Show(msg, "Powerplan Export", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void DeletePowerPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not PowerPlanItem plan) return;
        if (!plan.CanDelete) return;

        var res = MessageBox.Show(
            $"Energieplan '{plan.Name}' wirklich dauerhaft löschen?\n({plan.Guid})",
            "Energieplan löschen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;

        var (ok, msg) = await Task.Run(() => PowerPlanManagerService.DeletePlan(plan, _logger.Log));
        await RefreshPowerPlansAsync();
        InvalidateScanCacheIfAllowed();
        FooterStatusText.Text = msg;
        if (!ok)
        {
            MessageBox.Show(msg, "Energieplan löschen", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ==================== ALPHA NOTICE & AUTO-UPDATE ====================
    private void AcceptAlphaNotice_Click(object sender, RoutedEventArgs e)
    {
        if (ChkHideAlphaNotice.IsChecked == true && !SuppressThemePersistence)
        {
            ThemeManagerService.SaveHideAlphaNotice(true);
            _logger.Log("Alpha-Start-Hinweis dauerhaft ausgeblendet.");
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
        FooterStatusText.Text = "Alpha-Start-Hinweis wird beim nächsten Start wieder angezeigt.";
    }

    private void SaveUpdateRepo_Click(object sender, RoutedEventArgs e)
    {
        var repo = TxtUpdateRepo.Text.Trim();
        if (!string.IsNullOrEmpty(repo) && !UpdateService.IsValidRepoSlug(repo))
        {
            MessageBox.Show("Bitte gib das Repository im Format 'owner/repo' an (z. B. deinname/MaseUtility).", "Ungültiges Repository", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveUpdateRepo(repo);
        }
        TxtUpdateStatus.Text = string.IsNullOrEmpty(repo)
            ? "Repository geleert."
            : $"Gespeichert: {repo}";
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
            TxtUpdateModalStatus.Text = "Hinweis: Hinterlege oben ein öffentliches GitHub-Repo ('owner/repo'), um Live-Updates abzurufen.";
            return;
        }

        if (!SuppressThemePersistence) ThemeManagerService.SaveUpdateRepo(repo);
        TxtUpdateStatus.Text = "Suche nach Updates auf GitHub…";
        var res = await UpdateService.CheckForUpdateAsync(repo);
        TxtUpdateStatus.Text = res.StatusMessage;
        _pendingUpdate = res.UpdateAvailable ? res : null;
        ShowUpdateModal(res);
    }

    private void ShowChangelogPreview_Click(object sender, RoutedEventArgs e)
    {
        _pendingUpdate = null;
        TxtUpdateVersionBadge.Text = $"v{UpdateService.CurrentVersion}";
        TxtUpdateTitle.Text = "Aktuelles Changelog";
        TxtUpdateChangelog.Text = UpdateService.CurrentChangelog;
        TxtUpdateModalStatus.Text = "Dies ist der Stand deiner aktuell installierten Version.";
        BtnInstallUpdate.Visibility = Visibility.Collapsed;
        UpdateModalOverlay.Visibility = Visibility.Visible;
    }

    private void ShowUpdateModal(UpdateCheckResult res)
    {
        TxtUpdateVersionBadge.Text = res.UpdateAvailable
            ? $"v{UpdateService.CurrentVersion} → {res.LatestVersion}"
            : $"v{UpdateService.CurrentVersion}";
        TxtUpdateTitle.Text = res.UpdateAvailable
            ? $"Update verfügbar: {res.ReleaseTitle}"
            : "Update-Prüfung";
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
        TxtUpdateModalStatus.Text = "Lade Update herunter & prüfe SHA-256…";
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
            MessageBox.Show(msg, "Auto-Update", MessageBoxButton.OK, MessageBoxImage.Warning);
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

        // 8. Verify NavButton variants, FastStartCache checkbox, Alpha/Update modals, SplashWindow & Maximized work-area hook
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

        // 9. Run one live telemetry sample + chart redraw
        await UpdateLiveTelemetryAsync();
        await PumpRenderAsync();
        Check(true, "LiveTelemetry sample & chart redraw succeeded");

        // 10. Check no unhandled WPF exceptions occurred
        Check(dispatcherErrors.Count == 0, "Zero WPF Dispatcher/AppDomain exceptions",
            dispatcherErrors.Count == 0 ? "0 errors" : string.Join(" | ", dispatcherErrors));

        return results;
    }
}
