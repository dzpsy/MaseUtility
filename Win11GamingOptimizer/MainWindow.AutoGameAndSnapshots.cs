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
    private void RefreshAutoGameUi()
    {
        if (ChkAutoGameEnabled == null) return;
        _autoGameUiReady = false;
        try
        {
            ChkAutoGameEnabled.IsChecked = _autoGameConfig.Enabled;
            ChkAutoGameRestoreEco.IsChecked = _autoGameConfig.RestoreEcoOnExit;
            ChkAutoGamePurgeStandby.IsChecked = _autoGameConfig.PurgeStandbyOnLaunch;
            ChkAutoGameStopNvidiaApp.IsChecked = _autoGameConfig.StopNvidiaAppOnLaunch;
            ChkAutoGameRestartNvidiaApp.IsChecked = _autoGameConfig.RestartNvidiaAppOnExit;
            ChkAutoGameRestartNvidiaApp.IsEnabled = _autoGameConfig.StopNvidiaAppOnLaunch;
            ChkAutoGameVibrance.IsChecked = _autoGameConfig.AutoVibranceEnabled;
            ChkAutoGameVibranceAllDisplays.IsChecked = _autoGameConfig.VibranceAllDisplays;
            ChkAutoGameVibranceAllDisplays.IsEnabled = _autoGameConfig.AutoVibranceEnabled;
            SldDesktopVibrance.Value = _autoGameConfig.DesktopVibrancePercent;
            TxtDesktopVibranceVal.Text = $"{_autoGameConfig.DesktopVibrancePercent} %";
            SldGamingVibrance.Value = _autoGameConfig.GamingVibrancePercent;
            TxtGamingVibranceVal.Text = $"{_autoGameConfig.GamingVibrancePercent} %";
            RefreshVibranceLiveBadge();

            var plans = _powerPlans.Count > 0 ? _powerPlans.ToList() : [];
            if (plans.Count == 0)
            {
                plans =
                [
                    new PowerPlanItem { Guid = PowerProfileService.BalancedGuid, Name = Localizer.T("Ausbalanciert (Balanced)", "Balanced"), IsActive = false, IsBuiltInProtected = true },
                    new PowerPlanItem { Guid = PowerProfileService.PowerSaverGuid, Name = Localizer.T("Energiesparmodus (Power Saver)", "Power Saver"), IsActive = false, IsBuiltInProtected = true }
                ];
            }

            ApplyAutoGamePlansToComboBoxes(plans);

            ListAutoGames.ItemsSource = null;
            ListAutoGames.ItemsSource = _autoGameConfig.Games;
            TxtAutoGameEmptyHint.Visibility = _autoGameConfig.Games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateAutoGameLiveStatusText();
        }
        finally
        {
            _autoGameUiReady = true;
        }

        if (!SuppressThemePersistence && (_powerPlans.Count == 0 || CmbAutoGameCandidate.Items.Count == 0))
        {
            _ = PopulateAutoGameAsyncDataAsync();
        }
    }

    private void ApplyAutoGamePlansToComboBoxes(List<PowerPlanItem> plans)
    {
        CmbAutoGameGamingPlan.ItemsSource = plans;
        CmbAutoGameIdlePlan.ItemsSource = plans;
        CmbAutoGameGamingPlan.SelectedValue = plans.Any(p => string.Equals(p.Guid, _autoGameConfig.GamingPlanGuid, StringComparison.OrdinalIgnoreCase))
            ? plans.First(p => string.Equals(p.Guid, _autoGameConfig.GamingPlanGuid, StringComparison.OrdinalIgnoreCase)).Guid
            : plans[0].Guid;
        CmbAutoGameIdlePlan.SelectedValue = plans.Any(p => string.Equals(p.Guid, _autoGameConfig.IdlePlanGuid, StringComparison.OrdinalIgnoreCase))
            ? plans.First(p => string.Equals(p.Guid, _autoGameConfig.IdlePlanGuid, StringComparison.OrdinalIgnoreCase)).Guid
            : plans[0].Guid;
    }

    private bool _autoGameAsyncLoading;
    private async Task PopulateAutoGameAsyncDataAsync()
    {
        if (_autoGameAsyncLoading || SuppressThemePersistence) return;
        _autoGameAsyncLoading = true;
        try
        {
            var plansTask = _powerPlans.Count == 0
                ? Task.Run(() => PowerPlanManagerService.GetInstalledPlans())
                : Task.FromResult(_powerPlans);
            var exesTask = CmbAutoGameCandidate.Items.Count == 0
                ? Task.Run(() => AutoGameModeService.GetRunningCandidateExecutables().Take(80).ToList())
                : Task.FromResult(new List<string>());

            await Task.WhenAll(plansTask, exesTask);

            var loadedPlans = plansTask.Result;
            var loadedExes = exesTask.Result;

            _autoGameUiReady = false;
            try
            {
                if (loadedPlans.Count > 0)
                {
                    _powerPlans = loadedPlans;
                    ApplyAutoGamePlansToComboBoxes(loadedPlans);
                }

                if (CmbAutoGameCandidate.Items.Count == 0 && loadedExes.Count > 0)
                {
                    foreach (var exe in loadedExes)
                    {
                        CmbAutoGameCandidate.Items.Add(exe);
                    }
                }
            }
            finally
            {
                _autoGameUiReady = true;
            }
        }
        catch { }
        finally
        {
            _autoGameAsyncLoading = false;
        }
    }

    private void UpdateAutoGameLiveStatusText()
    {
        if (TxtAutoGameLiveStatus == null) return;
        if (!_autoGameConfig.Enabled)
        {
            TxtAutoGameLiveStatus.Text = Localizer.T("○ Inaktiv", "○ Inactive");
            TxtAutoGameLiveStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        }
        else if (!string.IsNullOrEmpty(_autoGameActiveProcess))
        {
            TxtAutoGameLiveStatus.Text = Localizer.T(
                $"● Gaming aktiv: {_autoGameActiveProcess}",
                $"● Gaming active: {_autoGameActiveProcess}");
            TxtAutoGameLiveStatus.SetResourceReference(TextBlock.ForegroundProperty, "StatusOkBrush");
        }
        else
        {
            TxtAutoGameLiveStatus.Text = Localizer.T(
                $"● Überwacht ({_autoGameConfig.Games.Count(g => g.Enabled)} aktiv)",
                $"● Watching ({_autoGameConfig.Games.Count(g => g.Enabled)} active)");
            TxtAutoGameLiveStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
        }
    }

    private void UpdateAutoGameTimerState()
    {
        if (SuppressThemePersistence)
        {
            _autoGameTimer.Stop();
            return;
        }

        if (_autoGameConfig.Enabled)
        {
            if (!_autoGameTimer.IsEnabled)
                _autoGameTimer.Start();
        }
        else
        {
            _autoGameTimer.Stop();
            _autoGameActiveProcess = null;
            _autoGameExitedSinceUtc = null;
        }
        UpdateAutoGameLiveStatusText();
    }

    private void PersistAutoGameConfig()
    {
        if (SuppressThemePersistence) return;
        try
        {
            AutoGameModeService.SaveConfig(_autoGameConfig);
        }
        catch (Exception ex)
        {
            _logger.Log(Localizer.T(
                $"Auto-Game-Mode konnte nicht gespeichert werden: {ex.Message}",
                $"Could not save Auto Game Mode config: {ex.Message}"));
        }
    }

    private void AutoGameOptionChanged_Click(object sender, RoutedEventArgs e)
    {
        if (!_autoGameUiReady) return;
        _autoGameConfig.Enabled = ChkAutoGameEnabled.IsChecked == true;
        _autoGameConfig.RestoreEcoOnExit = ChkAutoGameRestoreEco.IsChecked == true;
        _autoGameConfig.PurgeStandbyOnLaunch = ChkAutoGamePurgeStandby.IsChecked == true;
        _autoGameConfig.StopNvidiaAppOnLaunch = ChkAutoGameStopNvidiaApp.IsChecked == true;
        _autoGameConfig.RestartNvidiaAppOnExit = ChkAutoGameRestartNvidiaApp.IsChecked == true;
        ChkAutoGameRestartNvidiaApp.IsEnabled = _autoGameConfig.StopNvidiaAppOnLaunch;
        _autoGameConfig.AutoVibranceEnabled = ChkAutoGameVibrance.IsChecked == true;
        _autoGameConfig.VibranceAllDisplays = ChkAutoGameVibranceAllDisplays.IsChecked == true;
        ChkAutoGameVibranceAllDisplays.IsEnabled = _autoGameConfig.AutoVibranceEnabled;
        PersistAutoGameConfig();
        UpdateAutoGameTimerState();
        _logger.Log(_autoGameConfig.Enabled
            ? Localizer.T("Auto-Game-Mode aktiviert.", "Auto Game Mode enabled.")
            : Localizer.T("Auto-Game-Mode deaktiviert.", "Auto Game Mode disabled."));
    }

    private void RefreshVibranceLiveBadge()
    {
        if (TxtVibranceLiveBadge == null) return;
        if (SuppressThemePersistence)
        {
            TxtVibranceLiveBadge.Text = Localizer.T("● Smoke-Test", "● Smoke Test");
            return;
        }
        _ = RefreshVibranceLiveBadgeAsync();
    }

    private async Task RefreshVibranceLiveBadgeAsync()
    {
        if (TxtVibranceLiveBadge == null) return;
        try
        {
            var snap = await Task.Run(NvidiaVibranceService.GetStatus);
            if (!snap.Available)
            {
                TxtVibranceLiveBadge.Text = Localizer.T("Nicht verfügbar", "Unavailable");
                TxtVibranceLiveBadge.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                ChkAutoGameVibrance.IsEnabled = false;
                ChkAutoGameVibranceAllDisplays.IsEnabled = false;
                BtnTestGamingVibrance.IsEnabled = false;
                BtnTestDesktopVibrance.IsEnabled = false;
                BtnResetVibrance50.IsEnabled = false;
                TxtVibranceLiveBadge.ToolTip = snap.Reason;
                return;
            }

            TxtVibranceLiveBadge.Text = Localizer.T(
                $"● Aktiv: {snap.PrimaryPercent} % ({snap.Displays.Count} Display{(snap.Displays.Count == 1 ? "" : "s")})",
                $"● Current: {snap.PrimaryPercent}% ({snap.Displays.Count} display{(snap.Displays.Count == 1 ? "" : "s")})");
            TxtVibranceLiveBadge.SetResourceReference(TextBlock.ForegroundProperty, "StatusSafeBrush");
            TxtVibranceLiveBadge.ToolTip = string.Join("\n", snap.Displays.Select(d => $"{d.DisplayName}: {d.CurrentPercent}%"));
            ChkAutoGameVibrance.IsEnabled = true;
            ChkAutoGameVibranceAllDisplays.IsEnabled = _autoGameConfig.AutoVibranceEnabled;
            BtnTestGamingVibrance.IsEnabled = true;
            BtnTestDesktopVibrance.IsEnabled = true;
            BtnResetVibrance50.IsEnabled = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AutoGame] RefreshVibranceLiveBadge failed: {ex.Message}");
        }
    }

    private void AutoGameVibranceSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_autoGameUiReady || TxtDesktopVibranceVal == null || TxtGamingVibranceVal == null) return;
        if (ReferenceEquals(sender, SldDesktopVibrance))
        {
            _autoGameConfig.DesktopVibrancePercent = NvidiaVibranceService.ClampPercent((int)Math.Round(e.NewValue));
            TxtDesktopVibranceVal.Text = $"{_autoGameConfig.DesktopVibrancePercent} %";
        }
        else if (ReferenceEquals(sender, SldGamingVibrance))
        {
            _autoGameConfig.GamingVibrancePercent = NvidiaVibranceService.ClampPercent((int)Math.Round(e.NewValue));
            TxtGamingVibranceVal.Text = $"{_autoGameConfig.GamingVibrancePercent} %";
        }
        PersistAutoGameConfig();
    }

    private async void TestGamingVibrance_Click(object sender, RoutedEventArgs e)
    {
        int target = _autoGameConfig.GamingVibrancePercent;
        bool all = _autoGameConfig.VibranceAllDisplays;
        var (_, msg) = await Task.Run(() => NvidiaVibranceService.SetVibrancePercent(target, all, _logger.Log));
        FooterStatusText.Text = msg;
        await RefreshVibranceLiveBadgeAsync();
    }

    private async void TestDesktopVibrance_Click(object sender, RoutedEventArgs e)
    {
        int target = _autoGameConfig.DesktopVibrancePercent;
        bool all = _autoGameConfig.VibranceAllDisplays;
        var (_, msg) = await Task.Run(() => NvidiaVibranceService.SetVibrancePercent(target, all, _logger.Log));
        FooterStatusText.Text = msg;
        await RefreshVibranceLiveBadgeAsync();
    }

    private async void ResetVibrance50_Click(object sender, RoutedEventArgs e)
    {
        bool all = _autoGameConfig.VibranceAllDisplays;
        var (_, msg) = await Task.Run(() => NvidiaVibranceService.SetVibrancePercent(50, all, _logger.Log));
        FooterStatusText.Text = msg;
        await RefreshVibranceLiveBadgeAsync();
    }

    private void CycleAutoGameVibrance_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not AutoGameEntry entry) return;
        entry.VibrancePercent = AutoGameModeService.CyclePerGameVibrance(entry.VibrancePercent);
        PersistAutoGameConfig();
        RefreshAutoGameUi();
    }

    private void AutoGamePlan_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_autoGameUiReady) return;
        if (CmbAutoGameGamingPlan.SelectedValue is string gamingGuid && Guid.TryParse(gamingGuid, out _))
            _autoGameConfig.GamingPlanGuid = gamingGuid;
        if (CmbAutoGameIdlePlan.SelectedValue is string idleGuid && Guid.TryParse(idleGuid, out _))
            _autoGameConfig.IdlePlanGuid = idleGuid;
        PersistAutoGameConfig();
    }

    private async void AddAutoGame_Click(object sender, RoutedEventArgs e)
    {
        var raw = !string.IsNullOrWhiteSpace(CmbAutoGameCandidate.Text)
            ? CmbAutoGameCandidate.Text
            : CmbAutoGameCandidate.SelectedItem?.ToString();
        await AddAutoGameProcessAsync(raw, null);
    }

    private async void BrowseAutoGameExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Spiel-EXE auswählen", "Select game executable"),
            Filter = Localizer.T("Programme (*.exe)|*.exe|Alle Dateien (*.*)|*.*", "Executables (*.exe)|*.exe|All files (*.*)|*.*")
        };
        if (dlg.ShowDialog(this) != true) return;
        await AddAutoGameProcessAsync(dlg.FileName, Path.GetFileNameWithoutExtension(dlg.FileName));
    }

    private async void QuickAddAutoGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string raw) return;
        var parts = raw.Split('|');
        await AddAutoGameProcessAsync(parts[0], parts.Length > 1 ? parts[1] : null);
    }

    private async void ScanInstalledGames_Click(object sender, RoutedEventArgs e)
    {
        if (BtnScanInstalledGames == null || ListDetectedGames == null || TxtDetectedGamesStatus == null) return;
        BtnScanInstalledGames.IsEnabled = false;
        TxtDetectedGamesStatus.Text = Localizer.T("Scanne Steam, Epic & Riot…", "Scanning Steam, Epic & Riot…");
        try
        {
            var detected = await Task.Run(() => AutoGameModeService.DetectInstalledGames());
            ListDetectedGames.ItemsSource = detected;
            TxtDetectedGamesStatus.Text = detected.Count > 0
                ? Localizer.T(
                    $"{detected.Count} installierte(s) Spiel(e) gefunden — anklicken zum Hinzufügen.",
                    $"Found {detected.Count} installed game(s) — click one to add it.")
                : Localizer.T(
                    "Keine Steam-, Epic- oder Riot-Spiele gefunden.",
                    "No Steam, Epic, or Riot games found.");
        }
        catch (Exception ex)
        {
            TxtDetectedGamesStatus.Text = ex.Message;
        }
        finally
        {
            BtnScanInstalledGames.IsEnabled = true;
        }
    }

    private async void AddDetectedGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not DetectedInstalledGame game) return;
        await AddAutoGameProcessAsync(game.ProcessName, game.DisplayName);
    }

    private async Task AddAutoGameProcessAsync(string? rawProcess, string? displayName)
    {
        var normalized = AutoGameModeService.NormalizeProcessName(rawProcess);
        if (string.IsNullOrEmpty(normalized))
        {
            await ShowStealthDialogAsync(
                Localizer.T("Ungültiger Prozess", "Invalid process"),
                Localizer.T(
                    "Bitte eine gültige Spiel-.exe angeben. Windows-Systemprozesse und MaseUtility.exe sind geschützt.",
                    "Please enter a valid game executable. Windows system processes and MaseUtility.exe are blocked."),
                StealthDialogTone.Warning);
            return;
        }

        if (_autoGameConfig.Games.Any(g => string.Equals(g.ProcessName, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            FooterStatusText.Text = Localizer.T(
                $"{normalized} wird bereits überwacht.",
                $"{normalized} is already in the watch list.");
            return;
        }

        var friendly = string.IsNullOrWhiteSpace(displayName)
            ? Path.GetFileNameWithoutExtension(normalized)
            : displayName.Trim();

        _autoGameConfig.Games.Add(new AutoGameEntry
        {
            ProcessName = normalized,
            DisplayName = friendly,
            Enabled = true
        });
        PersistAutoGameConfig();
        CmbAutoGameCandidate.Text = string.Empty;
        RefreshAutoGameUi();
        FooterStatusText.Text = Localizer.T(
            $"Auto-Game-Mode: {friendly} ({normalized}) hinzugefügt.",
            $"Auto Game Mode: added {friendly} ({normalized}).");
    }

    private void ToggleAutoGameEntry_Click(object sender, RoutedEventArgs e)
    {
        PersistAutoGameConfig();
        UpdateAutoGameLiveStatusText();
    }

    private void RemoveAutoGame_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not AutoGameEntry entry) return;
        _autoGameConfig.Games.Remove(entry);
        PersistAutoGameConfig();
        RefreshAutoGameUi();
    }

    private async Task AutoGameWatcher_TickAsync()
    {
        if (!_autoGameConfig.Enabled || _autoGameTickRunning || SuppressThemePersistence)
            return;

        _autoGameTickRunning = true;
        try
        {
            var running = await Task.Run(AutoGameModeService.GetRunningProcessNames);
            var matched = AutoGameModeService.FindRunningWatchedGame(_autoGameConfig.Games, running);

            if (matched != null)
            {
                _autoGameExitedSinceUtc = null;
                if (!string.Equals(_autoGameActiveProcess, matched.ProcessName, StringComparison.OrdinalIgnoreCase))
                {
                    bool wasIdle = string.IsNullOrEmpty(_autoGameActiveProcess);
                    _autoGameActiveProcess = matched.ProcessName;

                    if (wasIdle)
                    {
                        _logger.Log(Localizer.T(
                            $"Auto-Game-Mode: Spiel erkannt ({matched.DisplayName} / {matched.ProcessName}).",
                            $"Auto Game Mode: game detected ({matched.DisplayName} / {matched.ProcessName})."));

                        var targetGamingGuid = _autoGameConfig.GamingPlanGuid;
                        bool purgeStandby = _autoGameConfig.PurgeStandbyOnLaunch;
                        bool stopNvApp = _autoGameConfig.StopNvidiaAppOnLaunch;
                        bool stoppedNv = false;
                        var newPlanName = await Task.Run(() =>
                        {
                            _autoGameSavedPlanGuid = AutoGameModeService.GetActivePowerPlanGuid();
                            if (!string.Equals(_autoGameSavedPlanGuid, targetGamingGuid, StringComparison.OrdinalIgnoreCase))
                            {
                                AutoGameModeService.ActivatePowerPlanGuid(targetGamingGuid, _logger.Log);
                            }
                            if (purgeStandby)
                            {
                                RamOptimizerService.PurgeStandbyList(_logger.Log);
                            }
                            if (stopNvApp)
                            {
                                var nvStatus = NvidiaAppControlService.GetStatus();
                                if (nvStatus.ServiceRunning || nvStatus.ActiveProcessCount > 0)
                                {
                                    NvidiaAppControlService.StopForGaming(setManualStartup: true, _logger.Log);
                                    stoppedNv = true;
                                }
                            }
                            return PowerPlanManagerService.GetActivePlan(forceRefresh: true)?.Name;
                        });
                        if (stoppedNv)
                        {
                            _autoGameStoppedNvidiaApp = true;
                            RefreshNvidiaAppControlUi();
                        }
                        if (!string.IsNullOrWhiteSpace(newPlanName))
                        {
                            _hw.ActivePowerPlanName = newPlanName;
                            HeroPowerText.Text = newPlanName;
                        }
                        UpdateEcoModeBadge();
                    }

                    if (_autoGameConfig.AutoVibranceEnabled)
                    {
                        int targetVib = AutoGameModeService.ResolveGameVibrance(_autoGameConfig, matched);
                        bool allDisplays = _autoGameConfig.VibranceAllDisplays;
                        var (vibOk, _) = await Task.Run(() => NvidiaVibranceService.SetVibrancePercent(targetVib, allDisplays, _logger.Log));
                        if (vibOk)
                        {
                            _autoGameVibranceApplied = true;
                            RefreshVibranceLiveBadge();
                        }
                    }

                    UpdateAutoGameLiveStatusText();
                }
            }
            else if (!string.IsNullOrEmpty(_autoGameActiveProcess))
            {
                _autoGameExitedSinceUtc ??= DateTime.UtcNow;
                if ((DateTime.UtcNow - _autoGameExitedSinceUtc.Value).TotalSeconds >= 5.0)
                {
                    var exited = _autoGameActiveProcess;
                    _autoGameActiveProcess = null;
                    _autoGameExitedSinceUtc = null;

                    _logger.Log(Localizer.T(
                        $"Auto-Game-Mode: Spiel beendet ({exited}).",
                        $"Auto Game Mode: game exited ({exited})."));

                    if (_autoGameConfig.RestoreEcoOnExit)
                    {
                        var restoreGuid = !string.IsNullOrWhiteSpace(_autoGameConfig.IdlePlanGuid)
                            ? _autoGameConfig.IdlePlanGuid
                            : _autoGameSavedPlanGuid ?? PowerProfileService.BalancedGuid;

                        var restoredName = await Task.Run(() =>
                        {
                            AutoGameModeService.ActivatePowerPlanGuid(restoreGuid, _logger.Log);
                            return PowerPlanManagerService.GetActivePlan(forceRefresh: true)?.Name;
                        });
                        if (!string.IsNullOrWhiteSpace(restoredName))
                        {
                            _hw.ActivePowerPlanName = restoredName;
                            HeroPowerText.Text = restoredName;
                        }
                        UpdateEcoModeBadge();
                    }

                    if (_autoGameStoppedNvidiaApp && _autoGameConfig.RestartNvidiaAppOnExit)
                    {
                        await Task.Run(() => NvidiaAppControlService.StartNvidiaApp(launchUi: false, restoreAutoStart: false, _logger.Log));
                        RefreshNvidiaAppControlUi();
                    }
                    _autoGameStoppedNvidiaApp = false;

                    if (_autoGameVibranceApplied && _autoGameConfig.AutoVibranceEnabled)
                    {
                        int desktopVib = _autoGameConfig.DesktopVibrancePercent;
                        bool allDisplays = _autoGameConfig.VibranceAllDisplays;
                        await Task.Run(() => NvidiaVibranceService.SetVibrancePercent(desktopVib, allDisplays, _logger.Log));
                        _autoGameVibranceApplied = false;
                        RefreshVibranceLiveBadge();
                    }

                    _autoGameSavedPlanGuid = null;
                    UpdateAutoGameLiveStatusText();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Log(Localizer.T(
                $"Auto-Game-Mode Hinweis: {ex.Message}",
                $"Auto Game Mode note: {ex.Message}"));
        }
        finally
        {
            _autoGameTickRunning = false;
        }
    }

    private void RefreshSnapshotsUi()
    {
        if (ListSnapshots == null) return;
        List<SystemSnapshot> copy;
        lock (_snapshotLock)
        {
            copy = _snapshots.ToList();
        }
        ListSnapshots.ItemsSource = null;
        ListSnapshots.ItemsSource = copy;
        TxtSnapshotsEmptyHint.Visibility = copy.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private SystemSnapshot PrepareAutoSnapshotOnUiThread(string name)
    {
        return SnapshotTimelineService.CaptureSnapshot(
            name,
            "Auto",
            _tweaks,
            string.Empty,
            _hw.ActivePowerPlanName,
            2,
            _nipOptions);
    }

    private void FinalizeAndSaveAutoSnapshot(SystemSnapshot snap)
    {
        try
        {
            snap.ActivePowerPlanGuid = AutoGameModeService.GetActivePowerPlanGuid();
            var activePlan = PowerPlanManagerService.GetActivePlan();
            if (activePlan != null && !string.IsNullOrWhiteSpace(activePlan.Name))
            {
                snap.ActivePowerPlanName = activePlan.Name;
            }
            snap.Win32PrioritySeparation = TweakCatalogService.ReadWin32PrioritySeparation();

            List<SystemSnapshot> updated;
            lock (_snapshotLock)
            {
                _snapshots = SnapshotTimelineService.AddAndPrune(_snapshots, snap);
                updated = _snapshots.ToList();
            }
            SnapshotTimelineService.SaveSnapshots(updated);
            _ = Dispatcher.BeginInvoke(RefreshSnapshotsUi);
            _logger.Log(Localizer.T(
                $"Auto-Snapshot gespeichert: '{snap.Name}'.",
                $"Auto snapshot saved: '{snap.Name}'."));
        }
        catch (Exception ex)
        {
            _logger.Log(Localizer.T(
                $"Auto-Snapshot konnte nicht erstellt werden: {ex.Message}",
                $"Could not create auto snapshot: {ex.Message}"));
        }
    }

    private async void CreateManualSnapshot_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtNewSnapshotName.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            name = Localizer.T(
                $"Manueller Snapshot ({DateTime.Now:dd.MM. HH:mm})",
                $"Manual Snapshot ({DateTime.Now:yyyy-MM-dd HH:mm})");
        }

        SetBusy(true, Localizer.T("Erstelle Snapshot…", "Creating snapshot…"));
        try
        {
            var snap = SnapshotTimelineService.CaptureSnapshot(
                name,
                "Manual",
                _tweaks,
                string.Empty,
                _hw.ActivePowerPlanName,
                2,
                _nipOptions);

            var updated = await Task.Run(() =>
            {
                snap.ActivePowerPlanGuid = AutoGameModeService.GetActivePowerPlanGuid();
                var activePlan = PowerPlanManagerService.GetActivePlan();
                if (activePlan != null && !string.IsNullOrWhiteSpace(activePlan.Name))
                    snap.ActivePowerPlanName = activePlan.Name;
                snap.Win32PrioritySeparation = TweakCatalogService.ReadWin32PrioritySeparation();

                List<SystemSnapshot> list;
                lock (_snapshotLock)
                {
                    _snapshots = SnapshotTimelineService.AddAndPrune(_snapshots, snap);
                    list = _snapshots.ToList();
                }
                SnapshotTimelineService.SaveSnapshots(list);
                return list;
            });
            _ = updated;
            TxtNewSnapshotName.Text = string.Empty;
            RefreshSnapshotsUi();
            _logger.Log(Localizer.T($"Manueller Snapshot erstellt: '{snap.Name}'.", $"Manual snapshot created: '{snap.Name}'."));
            SetBusy(false, Localizer.T($"Snapshot '{snap.Name}' gespeichert.", $"Snapshot '{snap.Name}' saved."));
        }
        catch (Exception ex)
        {
            SetBusy(false, ex.Message);
            await ShowStealthDialogAsync(
                Localizer.T("Snapshot-Fehler", "Snapshot error"),
                ex.Message,
                StealthDialogTone.Warning);
        }
    }

    private async void RestoreSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not SystemSnapshot snap) return;

        var currentGuid = await Task.Run(AutoGameModeService.GetActivePowerPlanGuid);
        var currentWin32 = TweakCatalogService.ReadWin32PrioritySeparation();
        var diff = SnapshotTimelineService.ComputeDiff(snap, _tweaks, currentGuid, currentWin32);

        if (diff.TweakChanges.Count == 0 && !diff.PowerPlanDiffers && !diff.Win32Differs)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Bereits identisch", "Already matches"),
                Localizer.T(
                    $"Dein aktuelles System entspricht bereits dem Snapshot '{snap.Name}'.",
                    $"Your current system already matches snapshot '{snap.Name}'."),
                StealthDialogTone.Info);
            return;
        }

        // Temporarily preview the target tweak states in the Change-Preview dialog
        var prevStates = _tweaks.ToDictionary(t => t.Id, t => t.IsEnabled, StringComparer.Ordinal);
        var previewItems = new List<TweakItem>();
        foreach (var (tweak, targetEnabled) in diff.TweakChanges)
        {
            tweak.IsEnabled = targetEnabled;
            previewItems.Add(tweak);
        }

        StealthDialogResult choice;
        if (previewItems.Count > 0)
        {
            var extraBadge = diff.PowerPlanDiffers || diff.Win32Differs
                ? Localizer.T(" · +Plan/Win32", " · +Plan/Win32")
                : "";
            choice = await ShowChangePreviewAsync(
                Localizer.T($"ZEITREISE{extraBadge}", $"TIME TRAVEL{extraBadge}"),
                Localizer.T($"Snapshot '{snap.Name}' wiederherstellen", $"Restore snapshot '{snap.Name}'"),
                previewItems,
                allowQueueOnly: false);
        }
        else
        {
            var extraLines = new List<string>();
            if (diff.PowerPlanDiffers)
                extraLines.Add(Localizer.T($"• Energieplan → {snap.ActivePowerPlanName} ({snap.ActivePowerPlanGuid})", $"• Power plan → {snap.ActivePowerPlanName} ({snap.ActivePowerPlanGuid})"));
            if (diff.Win32Differs)
                extraLines.Add(Localizer.T($"• Win32PrioritySeparation → 0x{snap.Win32PrioritySeparation:X2} ({snap.Win32PrioritySeparation})", $"• Win32PrioritySeparation → 0x{snap.Win32PrioritySeparation:X2} ({snap.Win32PrioritySeparation})"));

            choice = await ShowStealthDialogAsync(
                Localizer.T("Snapshot wiederherstellen", "Restore snapshot"),
                Localizer.T(
                    $"Folgende Einstellungen werden auf '{snap.Name}' zurückgesetzt:",
                    $"The following settings will be restored to '{snap.Name}':"),
                StealthDialogTone.Info,
                primaryText: Localizer.T("Jetzt wiederherstellen", "Restore now"),
                cancelText: Localizer.T("Abbrechen", "Cancel"),
                badgeText: Localizer.T("ZEITREISE", "TIME TRAVEL"),
                detailsText: string.Join("\n", extraLines));
        }

        if (choice != StealthDialogResult.Primary)
        {
            foreach (var t in _tweaks)
            {
                if (prevStates.TryGetValue(t.Id, out var oldVal))
                    t.IsEnabled = oldVal;
            }
            UpdatePendingCounter();
            return;
        }

        if (previewItems.Count > 0)
        {
            await ApplyPendingTweaksInternalAsync(previewItems);
        }

        if (diff.PowerPlanDiffers)
        {
            var restoredPlanName = await Task.Run(() =>
            {
                AutoGameModeService.ActivatePowerPlanGuid(snap.ActivePowerPlanGuid, _logger.Log);
                return PowerPlanManagerService.GetActivePlan(forceRefresh: true)?.Name;
            });
            if (!string.IsNullOrWhiteSpace(restoredPlanName))
            {
                _hw.ActivePowerPlanName = restoredPlanName;
                HeroPowerText.Text = restoredPlanName;
            }
        }

        if (diff.Win32Differs)
        {
            await Task.Run(() => TweakCatalogService.WriteWin32PrioritySeparation(snap.Win32PrioritySeparation, _logger.Log));
            _selectedWin32Mode = snap.Win32PrioritySeparation;
            RefreshWin32PriorityUi();
        }

        // Restore saved NVIDIA .nip UI options (non-destructive)
        if (snap.NipOptions != null)
        {
            _nipOptions.SyncMode = snap.NipOptions.SyncMode;
            _nipOptions.FpsCapMode = snap.NipOptions.FpsCapMode;
            _nipOptions.CustomFpsCap = Math.Clamp(snap.NipOptions.CustomFpsCap, 30, 1000);
            _nipOptions.GlobalReBarEnabled = snap.NipOptions.GlobalReBarEnabled;
            _nipOptions.DlssLodClamp = snap.NipOptions.DlssLodClamp;
            _nipOptions.TextureQualityBalanced = snap.NipOptions.TextureQualityBalanced;
            _nipOptions.PowerMaxPerf = snap.NipOptions.PowerMaxPerf;
            SyncNipUiFromOptions();
            PersistNipOptionsIfAllowed(Localizer.T($"Snapshot '{snap.Name}' wiederhergestellt.", $"Restored snapshot '{snap.Name}'."));
            UpdateNipPreview();
        }

        UpdateEcoModeBadge();
        UpdatePendingCounter();
        FooterStatusText.Text = Localizer.T(
            $"Snapshot '{snap.Name}' wiederhergestellt.",
            $"Snapshot '{snap.Name}' restored.");
    }

    private async void DeleteSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not SystemSnapshot snap) return;
        var res = await ShowStealthDialogAsync(
            Localizer.T("Snapshot löschen?", "Delete snapshot?"),
            Localizer.T(
                $"Snapshot '{snap.Name}' ({snap.TimestampText}) dauerhaft aus der lokalen Liste entfernen?",
                $"Permanently remove snapshot '{snap.Name}' ({snap.TimestampText}) from the local list?"),
            StealthDialogTone.Warning,
            primaryText: Localizer.T("Löschen", "Delete"),
            cancelText: Localizer.T("Abbrechen", "Cancel"));
        if (res != StealthDialogResult.Primary) return;

        List<SystemSnapshot> updated;
        lock (_snapshotLock)
        {
            _snapshots.Remove(snap);
            updated = _snapshots.ToList();
        }
        SnapshotTimelineService.SaveSnapshots(updated);
        RefreshSnapshotsUi();
    }
}
