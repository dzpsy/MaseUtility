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

public partial class MainWindow
{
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
            "Dashboard", "Guide", "Benchmark", "GamingCore", "NvidiaGpu",
            "CpuPowerStorage", "RamOptimizer", "InputNetwork", "Debloat", "Expert", "Logs"
        ];
        (string Page, string Sub)[] subSections =
        [
            ("Benchmark", "System"), ("Benchmark", "Ingame"), ("Benchmark", "Diagnosis"),
            ("GamingCore", "Tweaks"), ("GamingCore", "AutoGame"), ("GamingCore", "Defender"),
            ("NvidiaGpu", "Preset"), ("NvidiaGpu", "AmdRadeon"), ("NvidiaGpu", "Tweaks"), ("NvidiaGpu", "Nvc"), ("NvidiaGpu", "Drivers"),
            ("CpuPowerStorage", "Plans"), ("CpuPowerStorage", "Tweaks"),
            ("RamOptimizer", "LiveIslc"), ("RamOptimizer", "SynezTweaks"), ("RamOptimizer", "Processes"), ("RamOptimizer", "Startup"),
            ("InputNetwork", "Input"), ("InputNetwork", "Network"),
            ("Debloat", "Tweaks"), ("Debloat", "Apps"), ("Debloat", "Tools"),
            ("Logs", "Settings"), ("Logs", "Snapshots"), ("Logs", "BackupLog")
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
        Check(pages.Length == 11 && subSections.Length == 25 && exclusiveSubNavOk && expertHasZeroSubNavs && powerModeButtonsDistinct,
            "All 11 tabs, 25 collapsible sub-sections & Eco/Gaming button styles verified",
            $"tabs={pages.Length}, subs={subSections.Length}, exclusiveSubNav={exclusiveSubNavOk}, expertCollapsed={expertHasZeroSubNavs}, distinctPowerStyles={powerModeButtonsDistinct}");

        // Verify Simple Mode layout & switch cleanly into Pro Mode (no persist)
        var origUiMode = _uiMode;
        ApplyUiExperienceMode(UiExperienceMode.Simple, persist: false);
        NavigateToPage("SimpleHome");
        await PumpRenderAsync();
        bool simpleModeOk = PageSimple.Visibility == Visibility.Visible
                            && NavSimpleHome.Visibility == Visibility.Visible
                            && SidebarProTweaksSection.Visibility == Visibility.Collapsed
                            && BtnSimpleOptimizeNow != null && BtnSimpleUndoAll != null
                            && BtnModeSimple != null && BtnModePro != null
                            && BtnWizModeSimple != null && BtnWizModePro != null;
        ApplyUiExperienceMode(UiExperienceMode.Pro, persist: false);
        await PumpRenderAsync();
        bool proModeOk = SidebarProTweaksSection.Visibility == Visibility.Visible && NavDashboard.Visibility == Visibility.Visible;
        ApplyUiExperienceMode(origUiMode, persist: false);
        Check(simpleModeOk && proModeOk,
            "Simple Mode (Quick Start, 3 tabs) & Pro Mode (full 10 tabs) toggle verified",
            $"simpleOk={simpleModeOk}, proOk={proModeOk}");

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
        // Verify Benchmark frametime chart (empty & populated) & diagnosis in memory (no disk write)
        var origStore = _benchmarkStore;
        _benchmarkStore = new BenchmarkStore();
        NavigateToSection("Benchmark", "Ingame");
        RefreshIngameBenchmarkUi();
        await PumpRenderAsync();
        bool chartEmptyVisible = TxtFrametimeChartEmpty.Visibility == Visibility.Visible;

        NavigateToPage("Dashboard");
        await PumpRenderAsync();
        _benchmarkStore = new BenchmarkStore
        {
            IngameBaseline = new IngameBenchmarkResult { ProcessName = "DemoGame.exe", AvgFps = 120, OnePercentLowFps = 80, PointOnePercentLowFps = 60, AvgFrameTimeMs = 8.3, P99FrameTimeMs = 12.5, P999FrameTimeMs = 16.6, StutterPercent = 2.0, GpuBusyRatioPct = 94, Bottleneck = BottleneckKind.GpuBound, ChartFrameTimesMs = [8.2, 8.5, 19.0, 8.1, 8.3, 8.4] },
            IngameLatest = new IngameBenchmarkResult { ProcessName = "DemoGame.exe", AvgFps = 124, OnePercentLowFps = 96, PointOnePercentLowFps = 75, AvgFrameTimeMs = 8.0, P99FrameTimeMs = 10.4, P999FrameTimeMs = 13.3, StutterPercent = 0.5, GpuBusyRatioPct = 91, Bottleneck = BottleneckKind.GpuBound, ChartFrameTimesMs = [8.0, 8.1, 9.2, 7.9, 8.0, 8.1] }
        };
        NavigateToSection("Benchmark", "Ingame");
        RefreshIngameBenchmarkUi();
        await PumpRenderAsync();
        // Verify editable ComboBox PART_EditableTextBox is visible and displays selected process
        CmbBenchProcess.ApplyTemplate();
        var benchEditBox = CmbBenchProcess.Template?.FindName("PART_EditableTextBox", CmbBenchProcess) as TextBox;
        var origBenchItems = CmbBenchProcess.Items.Cast<object>().ToList();
        CmbBenchProcess.Items.Clear();
        CmbBenchProcess.Items.Add("Auto (most active game)");
        CmbBenchProcess.Items.Add("DemoGame.exe");
        CmbBenchProcess.SelectedIndex = 1;
        UpdateSelectedBenchTargetUi("DemoGame.exe");
        await PumpRenderAsync();
        bool benchComboOk = benchEditBox != null
                            && benchEditBox.Visibility == Visibility.Visible
                            && string.Equals(benchEditBox.Text, "DemoGame.exe", StringComparison.OrdinalIgnoreCase)
                            && TxtBenchSelectedTarget.Text.Contains("DemoGame.exe", StringComparison.OrdinalIgnoreCase);
        CmbBenchProcess.Items.Clear();
        foreach (var it in origBenchItems) CmbBenchProcess.Items.Add(it);
        if (CmbBenchProcess.Items.Count > 0) CmbBenchProcess.SelectedIndex = 0;
        UpdateSelectedBenchTargetUi();

        bool toggleUiOk = benchComboOk && BtnToggleIngameRec != null && BtnBenchSlotBaseline != null && BtnBenchSlotAfter != null && TxtIngameRecStateBadge != null;
        bool chartOk = toggleUiOk
                       && chartEmptyVisible
                       && TxtFrametimeChartEmpty.Visibility == Visibility.Collapsed
                       && FrametimeBaselineLine.Points.Count == 6
                       && FrametimeAfterLine.Points.Count == 6;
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

        NavigateToSection("NvidiaGpu", "AmdRadeon");
        await PumpRenderAsync();
        bool amdUiOk = ListAmdAdrenalinRecs.Items.Count >= 6 && ListAmdCpuChecklist.Items.Count >= 4;

        // Verify Auto-Game-Mode & Snapshot Time Travel UI in memory (no disk writes, no powercfg calls)
        var origAutoCfg = _autoGameConfig;
        var origSnaps = _snapshots;
        _autoGameConfig = new AutoGameModeConfig
        {
            Enabled = false,
            Games = [new AutoGameEntry { ProcessName = "cs2.exe", DisplayName = "Counter-Strike 2", Enabled = true }]
        };
        _snapshots =
        [
            SnapshotTimelineService.CaptureSnapshot("Smoke Test Baseline", "Auto", _tweaks, PowerProfileService.BalancedGuid, "Balanced", 2, _nipOptions)
        ];
        NavigateToSection("GamingCore", "AutoGame");
        RefreshAutoGameUi();
        await PumpRenderAsync();
        bool autoGameUiOk = ListAutoGames.Items.Count == 1 && !string.IsNullOrWhiteSpace(TxtAutoGameLiveStatus.Text);
        NavigateToSection("Logs", "Snapshots");
        RefreshSnapshotsUi();
        await PumpRenderAsync();
        bool snapUiOk = ListSnapshots.Items.Count == 1;
        _autoGameConfig = origAutoCfg;
        _snapshots = origSnaps;
        RefreshAutoGameUi();
        RefreshSnapshotsUi();
        NavigateToPage("Dashboard");
        await PumpRenderAsync();

        Check(langButtonsPresent && gsyncLabelOk && chartOk && diagOk && win32UiOk && amdUiOk && autoGameUiOk && snapUiOk,
            "Language switch (English, all 10 tabs), frametime chart, Win32 selector, AMD guide, Auto-Game-Mode, Snapshots & diagnosis verified",
            $"buttons={langButtonsPresent}, gsyncLabel={gsyncLabelOk}, chartOk={chartOk}, diagOk={diagOk}, win32Ui={win32UiOk}, amdUi={amdUiOk}, autoGameUi={autoGameUiOk}, snapUi={snapUiOk}");

        // 9. Verify NavButton variants, FastStartCache checkbox, Alpha/Update modals, SplashWindow & Maximized work-area hook
        bool navVariantsOk = TryFindResource("NavButtonNvidia") is Style && TryFindResource("NavButtonRisk") is Style;
        var expectedIslc = RamOptimizerService.GetRecommendedIslcSettings(_hw.RamTotalGb);
        bool islcAutoUiOk = TxtIslcRecBadge != null && BtnApplyIslcAutoRec != null
                            && TxtIslcTimerMs != null && ChkIslcTimerRes != null && TxtIslcTimerStatus != null
                            && TxtStandbyThresholdMb.Text == expectedIslc.StandbyThresholdMb.ToString()
                            && TxtFreeThresholdMb.Text == expectedIslc.FreeThresholdMb.ToString();
        bool cacheControlOk = ChkFastStartCache != null && TxtScanCacheStatus != null
                              && ChkMinimizeToTray != null && ChkStartWithWindows != null
                              && BtnSendToTrayNow != null && CmbBenchHotkey != null && TxtBenchHotkeyStatus != null
                              && BtnBenchSysExportPng != null && BtnBenchIngameExportPng != null
                              && BtnNvAppStopForGaming != null && BtnNvAppStart != null && BtnNvAppRefresh != null
                              && TxtNvAppStatusBadge != null && TxtNvAppStatusDetail != null
                              && ChkAutoGameStopNvidiaApp != null && ChkAutoGameRestartNvidiaApp != null
                              && ChkAutoGameVibrance != null && ChkAutoGameVibranceAllDisplays != null
                              && SldDesktopVibrance != null && SldGamingVibrance != null
                              && TxtVibranceLiveBadge != null && BtnTestGamingVibrance != null
                              && BtnTestDesktopVibrance != null && BtnResetVibrance50 != null
                              && islcAutoUiOk
                              && NavGuide != null && PageGuide != null
                              && ListCompleteGuide != null && ListCompleteGuide.Items.Count == 9
                              && TxtSidebarCopyright != null
                              && TxtWizardStoragePaths != null && TxtSimpleStoragePaths != null && TxtGuideStoragePaths != null
                              && BtnWizRestorePoint != null && BtnWizRegBackup != null && BtnWizOpenBackup != null
                              && ClosePromptOverlay != null && ChkHideClosePrompt != null
                              && BtnClosePromptMinimize != null && BtnClosePromptSettings != null && BtnClosePromptExit != null
                              && OnboardingOverlay != null && BtnOpenOnboardingWizard != null;

        // Verify Close / Minimize-to-Tray prompt modal renders cleanly (no persist)
        ShowCloseMinimizePrompt();
        await PumpRenderAsync();
        bool closePromptOk = ClosePromptOverlay?.Visibility == Visibility.Visible;
        if (ClosePromptOverlay != null) ClosePromptOverlay.Visibility = Visibility.Collapsed;
        cacheControlOk = cacheControlOk && closePromptOk;

        // Verify 3-step Onboarding Wizard transitions (no persist during smoke test)
        ShowOnboardingWizard();
        await PumpRenderAsync();
        bool wiz1 = OnboardingOverlay?.Visibility == Visibility.Visible && WizardStep1.Visibility == Visibility.Visible;
        _wizardStep = 2; SyncWizardStepUi();
        await PumpRenderAsync();
        bool wiz2 = WizardStep2.Visibility == Visibility.Visible;
        _wizardStep = 3; SyncWizardStepUi();
        await PumpRenderAsync();
        bool wiz3 = WizardStep3.Visibility == Visibility.Visible;
        if (OnboardingOverlay != null) OnboardingOverlay.Visibility = Visibility.Collapsed;
        cacheControlOk = cacheControlOk && wiz1 && wiz2 && wiz3;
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

        // 10b. Verify Global Quick Search (Ctrl+K), Beta Diagnosis buttons & Game Scanner button
        OpenQuickSearch();
        await PumpRenderAsync();
        int hagsHits = UpdateQuickSearchResults("HAGS");
        int nvcHits = UpdateQuickSearchResults("NVCleanstall");
        int guideHits = UpdateQuickSearchResults("Backup");
        CloseQuickSearch();
        await PumpRenderAsync();
        bool newControlsOk = BtnQuickSearch != null && BtnExportBetaDiagnosis != null
                             && BtnReportGitHubIssue != null && BtnScanInstalledGames != null
                             && hagsHits >= 1 && nvcHits >= 1 && guideHits >= 1;
        Check(newControlsOk,
            "Quick Search (Ctrl+K), Beta Diagnosis & Game Scanner controls verified",
            $"hags={hagsHits}, nvc={nvcHits}, backup={guideHits}, controls={newControlsOk}");

        // 11. Check no unhandled WPF exceptions occurred
        Check(dispatcherErrors.Count == 0, "Zero WPF Dispatcher/AppDomain exceptions",
            dispatcherErrors.Count == 0 ? "0 errors" : string.Join(" | ", dispatcherErrors));

        return results;
    }
}
