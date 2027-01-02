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

    private void InitIslcAutoSettingsUi()
    {
        if (TxtStandbyThresholdMb == null || TxtFreeThresholdMb == null || TxtIslcTimerMs == null) return;

        var rec = RamOptimizerService.GetRecommendedIslcSettings(_hw.RamTotalGb);
        if (TxtIslcRecBadge != null)
        {
            TxtIslcRecBadge.Text = Localizer.T(
                $"Auto erkannt ({_hw.RamTotalGb:0.#} GB RAM → {rec.TierLabel}-Profil, Wagnardsoft): Standby ≥ {rec.StandbyThresholdMb} MB · Frei < {rec.FreeThresholdMb} MB · Timer {rec.TimerResolutionMs:0.#} ms",
                $"Auto-detected ({_hw.RamTotalGb:0.#} GB RAM -> {rec.TierLabel} tier, Wagnardsoft): Standby >= {rec.StandbyThresholdMb} MB · Free < {rec.FreeThresholdMb} MB · Timer {rec.TimerResolutionMs:0.#} ms");
        }

        var saved = SuppressThemePersistence ? null : ThemeManagerService.LoadIslcSettings();

        _islcUiReady = false;
        try
        {
            if (saved != null && saved.UserCustomized)
            {
                TxtStandbyThresholdMb.Text = saved.StandbyThresholdMb.ToString();
                TxtFreeThresholdMb.Text = saved.FreeThresholdMb.ToString();
                TxtIslcTimerMs.Text = saved.TimerResolutionMs.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            }
            else
            {
                TxtStandbyThresholdMb.Text = rec.StandbyThresholdMb.ToString();
                TxtFreeThresholdMb.Text = rec.FreeThresholdMb.ToString();
                TxtIslcTimerMs.Text = rec.TimerResolutionMs.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            }

            bool autoClean = saved?.AutoCleanerEnabled ?? false;
            ChkAutoStandbyCleaner.IsChecked = autoClean;
            TxtAutoCleanerStatus.Text = autoClean
                ? Localizer.T(
                    "Aktiv — überwacht alle 10s Standby- & freien RAM, auch im System-Tray (30s Cooldown).",
                    "Active — checks standby and free RAM every 10s, including in System Tray (30s cooldown).")
                : Localizer.T(
                    "Aus — kein automatischer Eingriff.",
                    "Off — no automatic purging.");

            bool timerOn = saved?.TimerResolutionEnabled ?? false;
            if (ChkIslcTimerRes != null)
                ChkIslcTimerRes.IsChecked = timerOn;

            if (!SuppressThemePersistence && timerOn)
            {
                ApplyIslcTimerResolution(enable: true, persist: false);
            }
            else if (TxtIslcTimerStatus != null)
            {
                var (ok, _, _, curMs) = RamOptimizerService.QueryTimerResolution();
                TxtIslcTimerStatus.Text = ok
                    ? Localizer.T(
                        $"Aus — aktueller System-Timer: {curMs:0.00} ms (Ziel-Empfehlung: 0,5 ms).",
                        $"Off -- current system timer: {curMs:0.00} ms (recommended target: 0.5 ms).")
                    : Localizer.S("S.Ram.TimerResOff");
            }
        }
        finally
        {
            _islcUiReady = true;
        }
        UpdateIslcTimerState();
    }

    private void UpdateIslcTimerState()
    {
        if (!SuppressThemePersistence && ChkAutoStandbyCleaner?.IsChecked == true)
        {
            if (!_islcTimer.IsEnabled)
                _islcTimer.Start();
        }
        else
        {
            _islcTimer.Stop();
        }
    }

    private double ParseIslcTimerMs(double fallback = 0.5)
    {
        if (TxtIslcTimerMs == null) return fallback;
        var normalized = TxtIslcTimerMs.Text.Trim().Replace(',', '.');
        if (double.TryParse(normalized, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms))
            return Math.Clamp(ms, 0.5, 15.6);
        return fallback;
    }

    private void PersistIslcSettings(bool? setCustomized = null)
    {
        if (SuppressThemePersistence) return;
        var prev = ThemeManagerService.LoadIslcSettings();
        var rec = RamOptimizerService.GetRecommendedIslcSettings(_hw.RamTotalGb);
        int sb = int.TryParse(TxtStandbyThresholdMb?.Text.Trim(), out var sbVal) ? sbVal : rec.StandbyThresholdMb;
        int fr = int.TryParse(TxtFreeThresholdMb?.Text.Trim(), out var frVal) ? frVal : rec.FreeThresholdMb;
        double timerMs = ParseIslcTimerMs(rec.TimerResolutionMs);

        ThemeManagerService.SaveIslcSettings(new IslcSettingsData
        {
            AutoCleanerEnabled = ChkAutoStandbyCleaner?.IsChecked == true,
            UserCustomized = setCustomized ?? (prev?.UserCustomized ?? false),
            StandbyThresholdMb = sb,
            FreeThresholdMb = fr,
            TimerResolutionEnabled = ChkIslcTimerRes?.IsChecked == true,
            TimerResolutionMs = timerMs
        });
    }

    private void IslcThreshold_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_islcUiReady) return;
        PersistIslcSettings(setCustomized: true);

        if (_islcTimerActive && ReferenceEquals(sender, TxtIslcTimerMs) && !SuppressThemePersistence)
        {
            var normalized = TxtIslcTimerMs.Text.Trim().Replace(',', '.');
            if (double.TryParse(normalized, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms)
                && ms >= 0.5 && ms <= 15.6)
            {
                ApplyIslcTimerResolution(enable: true, persist: false);
            }
        }
    }

    private void ApplyIslcAutoRecommendation_Click(object sender, RoutedEventArgs e)
    {
        var rec = RamOptimizerService.GetRecommendedIslcSettings(_hw.RamTotalGb);
        _islcUiReady = false;
        try
        {
            TxtStandbyThresholdMb.Text = rec.StandbyThresholdMb.ToString();
            TxtFreeThresholdMb.Text = rec.FreeThresholdMb.ToString();
            TxtIslcTimerMs.Text = rec.TimerResolutionMs.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }
        finally
        {
            _islcUiReady = true;
        }

        if (_islcTimerActive && !SuppressThemePersistence)
        {
            ApplyIslcTimerResolution(enable: true, persist: false);
        }

        PersistIslcSettings(setCustomized: false);
        var msg = Localizer.T(
            $"Wagnardsoft-Empfehlung ({rec.TierLabel}) übernommen: Standby ≥ {rec.StandbyThresholdMb} MB, Frei < {rec.FreeThresholdMb} MB, Timer {rec.TimerResolutionMs:0.#} ms.",
            $"Applied Wagnardsoft defaults ({rec.TierLabel}): Standby >= {rec.StandbyThresholdMb} MB, Free < {rec.FreeThresholdMb} MB, Timer {rec.TimerResolutionMs:0.#} ms.");
        FooterStatusText.Text = msg;
        _logger.Log(msg);
    }

    private void IslcTimerResToggle_Click(object sender, RoutedEventArgs e)
    {
        bool enable = ChkIslcTimerRes.IsChecked == true;
        ApplyIslcTimerResolution(enable, persist: true);
    }

    private void ApplyIslcTimerResolution(bool enable, bool persist)
    {
        double targetMs = ParseIslcTimerMs(0.5);
        if (SuppressThemePersistence)
        {
            if (TxtIslcTimerStatus != null)
            {
                TxtIslcTimerStatus.Text = enable
                    ? Localizer.T($"Aktiv (Smoke-Test): {targetMs:0.##} ms", $"Active (Smoke Test): {targetMs:0.##} ms")
                    : Localizer.S("S.Ram.TimerResOff");
            }
            return;
        }

        if (enable)
        {
            var (ok, actualMs, msg) = RamOptimizerService.SetProcessTimerResolution(targetMs, enable: true, _logger.Log);
            _islcTimerActive = ok;
            _islcActiveTimerMs = targetMs;
            if (TxtIslcTimerStatus != null)
            {
                bool globalTimerOn = _tweaks.Any(t => t.Id == "global_timer_res" && t.SystemState == true);
                string note = globalTimerOn
                    ? string.Empty
                    : Localizer.T(" · Hinweis: unter Win11 'Global Timer Resolution' aktivieren, damit alle Spiele profitieren.",
                                  " · Tip: on Win11 enable 'Global Timer Resolution' so all games see this value.");
                TxtIslcTimerStatus.Text = ok ? msg + note : msg;
            }
            if (!ok && ChkIslcTimerRes != null)
                ChkIslcTimerRes.IsChecked = false;
        }
        else
        {
            var (_, actualMs, msg) = RamOptimizerService.SetProcessTimerResolution(_islcActiveTimerMs, enable: false, _logger.Log);
            _islcTimerActive = false;
            if (TxtIslcTimerStatus != null)
            {
                TxtIslcTimerStatus.Text = Localizer.T(
                    $"Aus — aktueller System-Timer: {actualMs:0.00} ms (Ziel-Empfehlung: 0,5 ms).",
                    $"Off -- current system timer: {actualMs:0.00} ms (recommended target: 0.5 ms).");
            }
            FooterStatusText.Text = msg;
        }

        if (persist)
            PersistIslcSettings(setCustomized: null);
    }

    private void AutoStandbyToggle_Click(object sender, RoutedEventArgs e)
    {
        bool active = ChkAutoStandbyCleaner.IsChecked == true;
        TxtAutoCleanerStatus.Text = active
            ? Localizer.T(
                "Aktiv — überwacht alle 10s Standby- & freien RAM, auch im System-Tray (30s Cooldown).",
                "Active — checks standby and free RAM every 10s, including in System Tray (30s cooldown).")
            : Localizer.T(
                "Aus — kein automatischer Eingriff.",
                "Off — no automatic purging.");
        UpdateIslcTimerState();
        PersistIslcSettings(setCustomized: null);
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
}
