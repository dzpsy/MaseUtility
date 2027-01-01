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
    // ==================== BENCHMARK & BOTTLENECK DIAGNOSIS ====================
    private void RefreshBenchmarkAllUi()
    {
        _ingameSaveAsBaseline = _benchmarkStore.IngameBaseline == null;
        SyncIngameSlotButtons();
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
        try
        {
            BenchmarkService.SaveStore(_benchmarkStore);
        }
        catch (Exception ex)
        {
            _logger.Log($"Benchmark save failed: {ex.Message}");
        }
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
        TxtBenchTimerSub.Text = lastRes.IdleTimerResolutionMs > 0
            ? $"1ms {lastRes.TimerResolutionMs:0.00} · Idle {lastRes.IdleTimerResolutionMs:0.00} · P99 {lastRes.P99WakeupMs:0.0} ms"
            : $"Res {lastRes.TimerResolutionMs:0.00} · P99 {lastRes.P99WakeupMs:0.0} ms";

        TxtBenchCpuVal.Text = $"{lastRes.CpuConsistencyPct:0.0}%";
        TxtBenchCpuSub.Text = $"1T {lastRes.CpuSingleScore:0} · MT {lastRes.CpuMultiScore:0}";

        double dpcTotal = lastRes.AvgDpcPercent + lastRes.AvgInterruptPercent;
        TxtBenchDpcVal.Text = $"{dpcTotal:0.00}%";
        TxtBenchDpcSub.Text = lastRes.InterruptsPerSec > 0
            ? $"DPC {lastRes.AvgDpcPercent:0.00}% · INT {lastRes.AvgInterruptPercent:0.00}% ({lastRes.InterruptsPerSec / 1000.0:0.0}k/s)"
            : $"DPC {lastRes.AvgDpcPercent:0.00}% · INT {lastRes.AvgInterruptPercent:0.00}%";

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

    private bool IsAnyBenchmarkRunning => _sysBenchCts != null || _ingameBenchCts != null;

    private async Task RunSystemBenchmarkInternalAsync(bool saveAsBaseline)
    {
        if (IsAnyBenchmarkRunning)
        {
            TxtBenchSysStatus.Text = Localizer.T("Ein anderer Benchmark läuft bereits.", "Another benchmark is already running.");
            return;
        }
        _sysBenchCts = new CancellationTokenSource();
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
                _sysBenchCts.Token);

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
                $"System-Test ({result.Label}) fertig: Jitter={result.JitterMs:0.00} ms, CPU-Konstanz={result.CpuConsistencyPct:0.0}%, DPC={result.AvgDpcPercent:0.00}%, INT={result.AvgInterruptPercent:0.00}%.",
                $"System test ({result.Label}) complete: Jitter={result.JitterMs:0.00} ms, CPU consistency={result.CpuConsistencyPct:0.0}%, DPC={result.AvgDpcPercent:0.00}%, INT={result.AvgInterruptPercent:0.00}%."));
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
            _sysBenchCts?.Dispose();
            _sysBenchCts = null;
            SetBenchSysRunningState(false);
        }
    }

    private void SetBenchSysRunningState(bool running)
    {
        BtnBenchSysBaseline.IsEnabled = !running;
        BtnBenchSysAfter.IsEnabled = !running;
        BtnBenchSysReset.IsEnabled = !running;
        BtnBenchSysCancel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        RefreshPresentMonStatusUi();
    }

    private void CancelSystemBenchmark_Click(object sender, RoutedEventArgs e) => _sysBenchCts?.Cancel();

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

    private async void ExportSystemShareCardPng_Click(object sender, RoutedEventArgs e)
        => await ExportShareCardInternalAsync(preferIngame: false);

    private async void ExportIngameShareCardPng_Click(object sender, RoutedEventArgs e)
        => await ExportShareCardInternalAsync(preferIngame: true);

    private async Task ExportShareCardInternalAsync(bool preferIngame)
    {
        bool hasAny = _benchmarkStore.IngameBaseline != null || _benchmarkStore.IngameLatest != null
                      || _benchmarkStore.SystemBaseline != null || _benchmarkStore.SystemLatest != null;
        if (!hasAny)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Keine Messwerte vorhanden", "No results yet"),
                Localizer.T(
                    "Führe zuerst einen System-Test oder eine PresentMon-Aufnahme durch, bevor du eine Share-Card exportierst.",
                    "Run a system benchmark or PresentMon capture first before exporting a share card."),
                StealthDialogTone.Info);
            return;
        }

        var dlg = new SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png",
            FileName = $"MaseUtility_Benchmark_{(preferIngame ? "Ingame" : "System")}_{DateTime.Now:yyyyMMdd_HHmm}.png"
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            BenchmarkShareCardService.ExportShareCardPng(_benchmarkStore, _hw, preferIngame, dlg.FileName);
            _logger.Log(Localizer.T(
                $"Benchmark-Share-Card gespeichert: {dlg.FileName}",
                $"Benchmark share card saved: {dlg.FileName}"));
            await ShowStealthDialogAsync(
                Localizer.T("Share-Card gespeichert", "Share card saved"),
                Localizer.T(
                    "Die 1200×675 PNG-Grafik ist fertig zum Teilen (Discord, Reddit, YouTube).",
                    "The 1200x675 PNG image is ready to share (Discord, Reddit, YouTube)."),
                StealthDialogTone.Success,
                detailsText: dlg.FileName);
        }
        catch (Exception ex)
        {
            await ShowStealthDialogAsync(
                Localizer.T("PNG-Export fehlgeschlagen", "PNG export failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
    }

    private async void ResetBenchmarks_Click(object sender, RoutedEventArgs e)
    {
        var confirm = await ShowStealthDialogAsync(
            Localizer.T("Benchmarks zurücksetzen?", "Reset benchmarks?"),
            Localizer.T(
                "Alle gespeicherten System- und Ingame-Baselines werden entfernt (CSV-Dateien im Ordner bleiben erhalten).",
                "All saved system and in-game baselines will be cleared (CSV files in the folder remain intact)."),
            StealthDialogTone.Warning,
            primaryText: Localizer.T("Zurücksetzen", "Reset"),
            cancelText: Localizer.T("Abbrechen", "Cancel"));
        if (confirm != StealthDialogResult.Primary) return;

        _benchmarkStore = new BenchmarkStore { CustomPresentMonPath = _benchmarkStore.CustomPresentMonPath };
        SaveBenchmarkStoreIfAllowed();
        ProgBenchSys.Value = 0;
        ProgBenchIngame.Value = 0;
        TxtBenchSysStatus.Text = Localizer.T("Alle Messwerte zurückgesetzt.", "All benchmark results cleared.");
        TxtBenchIngameStatus.Text = "—";
        RefreshBenchmarkAllUi();
    }

    private void OpenBenchCsvFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = BenchmarkService.BenchmarksDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            TxtBenchIngameStatus.Text = ex.Message;
        }
    }

    private void RefreshPresentMonStatusUi()
    {
        var exe = PresentMonService.ResolvePresentMonPath(_benchmarkStore.CustomPresentMonPath);
        bool isRec = _ingameBenchCts != null;

        if (exe != null)
        {
            TxtPresentMonStatus.Text = Localizer.T(
                $"✓ Intel PresentMon bereit: {exe}",
                $"✓ Intel PresentMon ready: {exe}");
            TxtPresentMonStatus.Foreground = (Brush)FindResource("StatusSafeBrush");
            BtnToggleIngameRec.IsEnabled = isRec || _sysBenchCts == null;
        }
        else
        {
            TxtPresentMonStatus.Text = Localizer.T(
                "Intel PresentMon ist noch nicht geladen. Klicke 'PresentMon laden (v2.6.1)' oder wähle eine vorhandene EXE.",
                "Intel PresentMon is not installed yet. Click 'Download PresentMon (v2.6.1)' or select an existing executable.");
            TxtPresentMonStatus.Foreground = (Brush)FindResource("TextSecondaryBrush");
            BtnToggleIngameRec.IsEnabled = false;
        }

        if (isRec)
        {
            BtnToggleIngameRec.Content = Localizer.S("S.Bench.ToggleStop");
            BtnToggleIngameRec.Style = (Style)FindResource("DangerButton");
            TxtIngameRecStateBadge.Text = Localizer.T("● EIN", "● ON");
            TxtIngameRecStateBadge.SetResourceReference(TextBlock.ForegroundProperty, "StatusOkBrush");
            BorderIngameRecState.SetResourceReference(Border.BorderBrushProperty, "StatusOkBrush");
            BorderIngameRecState.SetResourceReference(Border.BackgroundProperty, "StatusOkBgBrush");
        }
        else
        {
            BtnToggleIngameRec.Content = Localizer.S("S.Bench.ToggleStart");
            BtnToggleIngameRec.Style = (Style)FindResource("PrimaryButton");
            TxtIngameRecStateBadge.Text = Localizer.T("○ AUS", "○ OFF");
            TxtIngameRecStateBadge.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            BorderIngameRecState.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");
            BorderIngameRecState.SetResourceReference(Border.BackgroundProperty, "CodeSurfaceBrush");
        }

        CmbBenchProcess.IsEnabled = !isRec;
        BtnRefreshBenchProcesses.IsEnabled = !isRec;
        BtnBenchSlotBaseline.IsEnabled = !isRec;
        BtnBenchSlotAfter.IsEnabled = !isRec;
        SyncIngameSlotButtons();
        UpdateSelectedBenchTargetUi();
    }

    private void SyncIngameSlotButtons()
    {
        if (BtnBenchSlotBaseline == null || BtnBenchSlotAfter == null) return;
        var ghost = (Style)FindResource("AccentGhostButton");
        var secondary = (Style)FindResource("SecondaryButton");
        BtnBenchSlotBaseline.Style = _ingameSaveAsBaseline ? ghost : secondary;
        BtnBenchSlotAfter.Style = !_ingameSaveAsBaseline ? ghost : secondary;
    }

    private void SelectBenchSlot_Click(object sender, RoutedEventArgs e)
    {
        if (_ingameBenchCts != null) return;
        if (sender is Button btn && btn.Tag is string slot)
        {
            _ingameSaveAsBaseline = string.Equals(slot, "Baseline", StringComparison.OrdinalIgnoreCase);
            SyncIngameSlotButtons();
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
        if (SuppressThemePersistence)
        {
            var autoLabel = Localizer.T("Auto (aktivstes Spiel)", "Auto (most active game)");
            CmbBenchProcess.Items.Clear();
            CmbBenchProcess.Items.Add(autoLabel);
            CmbBenchProcess.SelectedIndex = 0;
            UpdateSelectedBenchTargetUi();
            return;
        }
        _ = PopulateBenchProcessListAsync();
    }

    private bool _benchProcLoading;
    private async Task PopulateBenchProcessListAsync()
    {
        if (_benchProcLoading) return;
        _benchProcLoading = true;
        try
        {
            var autoLabel = Localizer.T("Auto (aktivstes Spiel)", "Auto (most active game)");
            var current = GetSelectedBenchProcess();
            var procs = await Task.Run(PresentMonService.GetCandidateGameProcesses);

            CmbBenchProcess.Items.Clear();
            CmbBenchProcess.Items.Add(autoLabel);
            int matchIdx = 0;
            for (int i = 0; i < procs.Count; i++)
            {
                CmbBenchProcess.Items.Add(procs[i]);
                if (!string.IsNullOrWhiteSpace(current) &&
                    string.Equals(procs[i], current, StringComparison.OrdinalIgnoreCase))
                {
                    matchIdx = i + 1;
                }
            }

            if (matchIdx > 0)
            {
                CmbBenchProcess.SelectedIndex = matchIdx;
            }
            else if (!string.IsNullOrWhiteSpace(current))
            {
                CmbBenchProcess.SelectedIndex = -1;
                CmbBenchProcess.Text = current;
            }
            else
            {
                CmbBenchProcess.SelectedIndex = 0;
            }
            UpdateSelectedBenchTargetUi();
        }
        catch { }
        finally
        {
            _benchProcLoading = false;
        }
    }

    private void BenchProcess_SelectionChanged(object sender, RoutedEventArgs e)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            string? picked = null;
            if (e is SelectionChangedEventArgs sce && sce.AddedItems.Count > 0)
                picked = sce.AddedItems[0]?.ToString();
            UpdateSelectedBenchTargetUi(picked);
        }, DispatcherPriority.Input);
    }

    private void BenchProcess_KeyUp(object sender, System.Windows.Input.KeyEventArgs e)
        => UpdateSelectedBenchTargetUi();

    private void UpdateSelectedBenchTargetUi(string? overrideText = null)
    {
        if (TxtBenchSelectedTarget == null) return;
        var raw = !string.IsNullOrWhiteSpace(overrideText)
            ? overrideText.Trim()
            : GetSelectedBenchProcess();

        if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("Auto", StringComparison.OrdinalIgnoreCase))
        {
            TxtBenchSelectedTarget.Text = Localizer.T(
                "Ziel: Auto (aktivstes Spiel — Browser/Discord/Launcher werden ignoriert)",
                "Target: Auto (most active game -- browsers/Discord/launchers ignored)");
            TxtBenchSelectedTarget.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        }
        else
        {
            TxtBenchSelectedTarget.Text = Localizer.T(
                $"Ziel: {raw} (wird gezielt aufgenommen)",
                $"Target: {raw} (targeted capture)");
            TxtBenchSelectedTarget.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
        }
    }

    private void RefreshBenchProcesses_Click(object sender, RoutedEventArgs e) => PopulateBenchProcessList();

    private string? GetSelectedBenchProcess()
    {
        var txt = !string.IsNullOrWhiteSpace(CmbBenchProcess.Text)
            ? CmbBenchProcess.Text.Trim()
            : CmbBenchProcess.SelectedItem?.ToString()?.Trim();
        if (string.IsNullOrWhiteSpace(txt) || txt.StartsWith("Auto", StringComparison.OrdinalIgnoreCase))
            return null;
        return txt;
    }

    private async void ToggleIngameCapture_Click(object sender, RoutedEventArgs e)
    {
        if (_ingameBenchCts != null)
        {
            // Recording is ON -> flush CSV cleanly & analyze
            BtnToggleIngameRec.IsEnabled = false;
            _ingameStopEarlyCts?.Cancel();
            return;
        }

        await RunIngameToggleCaptureAsync(_ingameSaveAsBaseline);
    }

    private async Task RunIngameToggleCaptureAsync(bool saveAsBaseline)
    {
        if (_sysBenchCts != null)
        {
            TxtBenchIngameStatus.Text = Localizer.T("Ein anderer Benchmark läuft bereits.", "Another benchmark is already running.");
            return;
        }
        var exe = PresentMonService.ResolvePresentMonPath(_benchmarkStore.CustomPresentMonPath);
        if (exe == null)
        {
            await ShowStealthDialogAsync(
                Localizer.T("PresentMon fehlt", "PresentMon missing"),
                Localizer.T("Bitte lade zuerst Intel PresentMon (v2.6.1) herunter oder wähle die EXE aus.", "Please download Intel PresentMon (v2.6.1) or select the executable first."),
                StealthDialogTone.Info);
            return;
        }

        bool beep = ChkBenchBeep.IsChecked == true;
        string? proc = GetSelectedBenchProcess();

        _ingameBenchCts = new CancellationTokenSource();
        _ingameStopEarlyCts = new CancellationTokenSource();
        ProgBenchIngame.IsIndeterminate = true;
        _trayAndHotkey?.UpdateTooltip(Localizer.T("Mase Utility — ● Aufnahme EIN", "Mase Utility -- ● Recording ON"));
        RefreshPresentMonStatusUi();

        var prog = new Progress<(bool IsRecording, string Status)>(p =>
        {
            ProgBenchIngame.IsIndeterminate = p.IsRecording;
            TxtBenchIngameStatus.Text = p.Status;
        });

        try
        {
            var res = await PresentMonService.RunCaptureAsync(
                exe, proc, beep, _hw.MonitorRefreshHz,
                saveAsBaseline ? "Baseline" : "After", prog, _logger.Log,
                _ingameStopEarlyCts.Token,
                _ingameBenchCts.Token);

            if (saveAsBaseline)
            {
                _benchmarkStore.IngameBaseline = res;
                _benchmarkStore.IngameLatest = null;
                _ingameSaveAsBaseline = false; // Next toggle defaults to "After"
            }
            else
            {
                if (_benchmarkStore.IngameBaseline == null)
                {
                    _benchmarkStore.IngameBaseline = res;
                    _ingameSaveAsBaseline = false;
                }
                else
                {
                    _benchmarkStore.IngameLatest = res;
                }
            }

            ProgBenchIngame.IsIndeterminate = false;
            ProgBenchIngame.Value = 100;
            SaveBenchmarkStoreIfAllowed();
            RefreshIngameBenchmarkUi();
            RefreshDiagnosisUi();
        }
        catch (OperationCanceledException)
        {
            ProgBenchIngame.IsIndeterminate = false;
            ProgBenchIngame.Value = 0;
            TxtBenchIngameStatus.Text = Localizer.T("Aufnahme abgebrochen.", "Capture canceled.");
        }
        catch (Exception ex)
        {
            ProgBenchIngame.IsIndeterminate = false;
            ProgBenchIngame.Value = 0;
            TxtBenchIngameStatus.Text = ex.Message;
            await ShowStealthDialogAsync(
                Localizer.T("Ingame-Messung fehlgeschlagen", "In-game capture failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
        finally
        {
            _ingameBenchCts?.Dispose();
            _ingameBenchCts = null;
            _ingameStopEarlyCts?.Dispose();
            _ingameStopEarlyCts = null;
            ProgBenchIngame.IsIndeterminate = false;
            _trayAndHotkey?.UpdateTooltip("Mase Utility");
            RefreshPresentMonStatusUi();
        }
    }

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
                "Lade Intel PresentMon, schalte die Aufnahme EIN, spiele kurz und schalte sie wieder AUS — so vergleichst du Vorher vs. Nachher ohne festen Timer.",
                "Download Intel PresentMon, toggle recording ON, play briefly, and toggle OFF to compare before vs. after without a fixed timer.");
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
        _ = Dispatcher.InvokeAsync(RedrawFrametimeChart, DispatcherPriority.Loaded);
    }

    private void FrametimeChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RedrawFrametimeChart();

    private void RedrawFrametimeChart()
    {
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
            TxtFrametimeChartEmpty.Visibility = Visibility.Visible;
            return;
        }

        TxtFrametimeChartEmpty.Visibility = Visibility.Collapsed;

        double w = FrametimeChartCanvas.ActualWidth;
        double h = FrametimeChartCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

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

    private void InitBenchmarkHotkeyUi()
    {
        if (CmbBenchHotkey == null) return;
        _benchHotkeyUiReady = false;
        try
        {
            foreach (var item in CmbBenchHotkey.Items.OfType<ComboBoxItem>())
            {
                if (item.Tag is string tag)
                {
                    item.Content = TrayAndHotkeyService.GetPresetLabel(TrayAndHotkeyService.ParsePreset(tag));
                }
            }
            var saved = ThemeManagerService.LoadBenchmarkHotkey();
            CmbBenchHotkey.SelectedValue = saved.ToString();
            if (_trayAndHotkey == null)
            {
                var (_, _, lbl) = TrayAndHotkeyService.GetHotkeySpec(saved);
                TxtBenchHotkeyStatus.Text = saved == BenchmarkHotkeyPreset.Disabled
                    ? Localizer.T("Hotkey deaktiviert.", "Hotkey disabled.")
                    : Localizer.T($"Gespeichert: {lbl} (anti-cheat-sicher)", $"Saved: {lbl} (anti-cheat safe)");
            }
        }
        finally
        {
            _benchHotkeyUiReady = true;
        }
    }

    private void BenchHotkey_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_benchHotkeyUiReady || SuppressThemePersistence) return;
        if (CmbBenchHotkey.SelectedValue is string raw)
        {
            ApplyBenchmarkHotkey(TrayAndHotkeyService.ParsePreset(raw), persist: true);
        }
    }

    private void ApplyBenchmarkHotkey(BenchmarkHotkeyPreset preset, bool persist)
    {
        if (persist && !SuppressThemePersistence)
        {
            ThemeManagerService.SaveBenchmarkHotkey(preset);
        }
        if (_trayAndHotkey == null) return;

        var (ok, status) = _trayAndHotkey.ApplyHotkey(preset);
        if (TxtBenchHotkeyStatus != null)
        {
            TxtBenchHotkeyStatus.Text = status;
            TxtBenchHotkeyStatus.SetResourceReference(
                TextBlock.ForegroundProperty,
                ok && preset != BenchmarkHotkeyPreset.Disabled ? "StatusOkBrush" : (ok ? "TextMutedBrush" : "StatusCondBrush"));
        }
    }

    private void HandleGlobalBenchmarkHotkey()
    {
        if (SuppressThemePersistence) return;
        var exe = PresentMonService.ResolvePresentMonPath(_benchmarkStore.CustomPresentMonPath);
        if (exe == null)
        {
            try { Console.Beep(440, 140); } catch { }
            TxtBenchIngameStatus.Text = Localizer.T(
                "Hotkey gedrückt, aber Intel PresentMon ist noch nicht geladen.",
                "Hotkey pressed, but Intel PresentMon is not installed yet.");
            return;
        }
        ToggleIngameCapture_Click(this, new RoutedEventArgs());
    }
}
