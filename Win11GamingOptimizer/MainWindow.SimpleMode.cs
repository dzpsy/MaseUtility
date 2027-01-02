using System.Windows;
using System.Windows.Controls;
using Win11GamingOptimizer.Models;
using Win11GamingOptimizer.Services;

namespace Win11GamingOptimizer;

public partial class MainWindow
{
    private UiExperienceMode _uiMode = UiExperienceMode.Simple;

    internal void ApplyUiExperienceMode(UiExperienceMode mode, bool persist = true)
    {
        _uiMode = mode;
        if (persist && !SuppressThemePersistence)
        {
            ThemeManagerService.SaveUiExperienceMode(mode);
        }

        if (BtnModeSimple == null || BtnModePro == null || NavSimpleHome == null || SidebarProTweaksSection == null)
            return;

        var ghost = (Style)FindResource("AccentGhostButton");
        var secondary = (Style)FindResource("SecondaryButton");
        BtnModeSimple.Style = mode == UiExperienceMode.Simple ? ghost : secondary;
        BtnModePro.Style = mode == UiExperienceMode.Pro ? ghost : secondary;

        if (BtnWizModeSimple != null && BtnWizModePro != null)
        {
            BtnWizModeSimple.Style = mode == UiExperienceMode.Simple ? ghost : secondary;
            BtnWizModePro.Style = mode == UiExperienceMode.Pro ? ghost : secondary;
        }

        NavSimpleHome.Visibility = mode == UiExperienceMode.Simple ? Visibility.Visible : Visibility.Collapsed;
        NavDashboard.Visibility = mode == UiExperienceMode.Pro ? Visibility.Visible : Visibility.Collapsed;
        SidebarProTweaksSection.Visibility = mode == UiExperienceMode.Pro ? Visibility.Visible : Visibility.Collapsed;

        if (mode == UiExperienceMode.Simple)
        {
            if (_currentPageTag is not ("SimpleHome" or "Guide" or "Benchmark" or "Logs" or "GamingCore"))
            {
                NavigateToPage("SimpleHome");
            }
        }
        else if (_currentPageTag == "SimpleHome")
        {
            NavigateToPage("Dashboard");
        }

        RefreshSimpleModeUi();
    }

    internal void RefreshSimpleModeUi()
    {
        if (TxtSimplePcBadge == null || TxtSimpleSafeStatus == null)
            return;

        string formLabel = _hw.DetectedFormFactor == DeviceFormFactor.Laptop
            ? Localizer.T("Laptop", "Laptop")
            : Localizer.T("Desktop PC", "Desktop PC");
        TxtSimplePcBadge.Text = $"{formLabel} · {_hw.RamTotalGb:0.#} GB RAM";

        var profile = HardwarePresetService.BuildPreset(_hw.DetectedFormFactor, _hw.DetectedTier, _hw, _tweaks);
        var safeTweaks = _tweaks.Where(t => t.Safety == SafetyLevel.Safe).ToList();
        int needChange = safeTweaks.Count(t =>
            profile.TweakTargets.TryGetValue(t.Id, out var target)
            && target
            && t.SystemState != true);
        int activeSafe = safeTweaks.Count(t =>
            profile.TweakTargets.TryGetValue(t.Id, out var target)
            && target
            && t.SystemState == true);
        int totalRecommendedSafe = activeSafe + needChange;

        if (needChange == 0)
        {
            TxtSimpleSafeStatus.Text = Localizer.T(
                $"✓ Alles erledigt: {activeSafe} / {totalRecommendedSafe} sichere Gaming-Einstellungen sind bereits aktiv.",
                $"✓ All set: {activeSafe} / {totalRecommendedSafe} safe gaming settings are already active.");
            TxtSimpleSafeStatus.SetResourceReference(TextBlock.ForegroundProperty, "StatusSafeBrush");
        }
        else
        {
            TxtSimpleSafeStatus.Text = Localizer.T(
                $"Bereit: {needChange} sichere Verbesserungen gefunden ({activeSafe} / {totalRecommendedSafe} bereits aktiv). Vor dem Anwenden siehst du eine Vorschau.",
                $"Ready: {needChange} safe improvements found ({activeSafe} / {totalRecommendedSafe} already active). You'll see a preview before applying.");
            TxtSimpleSafeStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
        }

        if (TxtSimplePowerBadge != null && BtnSimpleEco != null && BtnSimpleGaming != null)
        {
            bool isEco = _isEcoModeCached;
            TxtSimplePowerBadge.Text = isEco
                ? Localizer.T("● Aktiv: Alltag (Energiesparen)", "● Active: Everyday (Power Saver)")
                : Localizer.T("● Aktiv: Gaming-Leistung", "● Active: Gaming Performance");
            var ecoStyle = (Style)FindResource("EcoButton");
            var secStyle = (Style)FindResource("SecondaryButton");
            var priStyle = (Style)FindResource("PrimaryButton");
            BtnSimpleEco.Style = isEco ? ecoStyle : secStyle;
            BtnSimpleGaming.Style = isEco ? secStyle : priStyle;
        }

        if (ChkSimpleAutoGame != null)
        {
            bool prev = _autoGameUiReady;
            _autoGameUiReady = false;
            try { ChkSimpleAutoGame.IsChecked = _autoGameConfig.Enabled; }
            finally { _autoGameUiReady = prev; }
        }

        if (TxtSimpleGpuCardTitle != null && TxtSimpleGpuCardDesc != null && BtnSimpleNvStop != null && BtnSimpleNvStart != null)
        {
            if (_hw.IsNvidia)
            {
                TxtSimpleGpuCardTitle.Text = Localizer.T("NVIDIA App pausieren", "Pause NVIDIA App");
                TxtSimpleGpuCardDesc.Text = Localizer.T(
                    "Schließt die NVIDIA App & das Overlay für mehr freien RAM. Treiber, G-SYNC & Digital Vibrance laufen weiter.",
                    "Closes NVIDIA App & Overlay to free background RAM. Driver, G-SYNC, and Digital Vibrance stay active.");
                BtnSimpleNvStop.Visibility = Visibility.Visible;
                BtnSimpleNvStart.Visibility = Visibility.Visible;
                BtnSimpleAmdHelper.Visibility = Visibility.Collapsed;
            }
            else
            {
                TxtSimpleGpuCardTitle.Text = Localizer.T("AMD Grafik-Tipps", "AMD Graphics Guide");
                TxtSimpleGpuCardDesc.Text = Localizer.T(
                    "Empfohlene Adrenalin-Einstellungen und 1-Klick Shader-Cache-Bereinigung für deine GPU.",
                    "Recommended Adrenalin settings and one-click shader cache cleanup for your GPU.");
                BtnSimpleNvStop.Visibility = Visibility.Collapsed;
                BtnSimpleNvStart.Visibility = Visibility.Collapsed;
                BtnSimpleAmdHelper.Visibility = Visibility.Visible;
            }
        }

        string pathsText = BuildStoragePathsSummary();
        if (TxtSimpleStoragePaths != null) TxtSimpleStoragePaths.Text = pathsText;
        if (TxtGuideStoragePaths != null) TxtGuideStoragePaths.Text = pathsText;
    }

    private string BuildStoragePathsSummary()
    {
        var dataRoot = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11GamingOptimizer");
        var backupsDir = BackupService.BackupsRootDirectory;
        var logsDir = _logger.LogsDirectory;
        return Localizer.T(
            $"• Daten, Snapshots & Benchmarks: {dataRoot}\n" +
            $"• Automatische Registry-Backups (.reg): {backupsDir}\n" +
            $"• Protokolle (Logs): {logsDir}\n" +
            $"• Windows-Systemwiederherstellung: rstrui.exe",
            $"• Data, Snapshots & Benchmarks: {dataRoot}\n" +
            $"• Automatic registry backups (.reg): {backupsDir}\n" +
            $"• Logs: {logsDir}\n" +
            $"• Windows System Restore: rstrui.exe");
    }

    private void SelectUiMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<UiExperienceMode>(btn.Tag?.ToString(), out var mode))
        {
            ApplyUiExperienceMode(mode, persist: true);
            _logger.Log(Localizer.T(
                $"Ansicht gewechselt zu: {(mode == UiExperienceMode.Simple ? "Einfach-Modus" : "Profi-Modus")}",
                $"UI mode switched to: {(mode == UiExperienceMode.Simple ? "Simple Mode" : "Pro Mode")}"));
        }
    }

    private void SimpleSwitchToPro_Click(object sender, RoutedEventArgs e)
    {
        ApplyUiExperienceMode(UiExperienceMode.Pro, persist: true);
        NavigateToPage("Dashboard");
    }

    private void SimpleGoBenchmark_Click(object sender, RoutedEventArgs e) =>
        NavigateToSection("Benchmark", "System");

    private void SimpleGoGuide_Click(object sender, RoutedEventArgs e) =>
        NavigateToPage("Guide");

    private void SimpleOpenAutoGame_Click(object sender, RoutedEventArgs e) =>
        NavigateToSection("GamingCore", "AutoGame");

    private void SimpleOpenAmd_Click(object sender, RoutedEventArgs e) =>
        NavigateToSection("NvidiaGpu", "AmdRadeon");

    private void SimpleAutoGameToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_autoGameUiReady) return;
        _autoGameConfig.Enabled = ChkSimpleAutoGame.IsChecked == true;
        PersistAutoGameConfig();
        UpdateAutoGameTimerState();
        RefreshAutoGameUi();
    }

    private async void SimpleOptimizeNow_Click(object sender, RoutedEventArgs e)
    {
        var profile = HardwarePresetService.BuildPreset(_hw.DetectedFormFactor, _hw.DetectedTier, _hw, _tweaks);
        var changed = new List<TweakItem>();
        var prevStates = _tweaks.ToDictionary(t => t.Id, t => t.IsEnabled, StringComparer.Ordinal);

        foreach (var t in _tweaks.Where(t => t.Safety == SafetyLevel.Safe))
        {
            if (profile.TweakTargets.TryGetValue(t.Id, out var target) && target && t.SystemState != true)
            {
                t.IsEnabled = true;
                changed.Add(t);
            }
        }

        if (changed.Count == 0)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Alles optimal", "Already optimized"),
                Localizer.T(
                    "Alle 100 % sicheren Gaming-Einstellungen für deinen PC sind bereits aktiv. Du musst nichts weiter tun.",
                    "All 100% safe gaming settings for your PC are already active. Nothing else is needed."),
                StealthDialogTone.Success,
                badgeText: Localizer.T("✓ BEREIT", "✓ READY"));
            RefreshSimpleModeUi();
            return;
        }

        var choice = await ShowChangePreviewAsync(
            Localizer.T("100 % SICHER · EINFACH-MODUS", "100% SAFE · SIMPLE MODE"),
            Localizer.T(
                $"{changed.Count} sichere Gaming-Verbesserungen für deinen PC anwenden?",
                $"Apply {changed.Count} safe gaming improvements for your PC?"),
            changed,
            allowQueueOnly: false);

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

        await ApplyPendingTweaksInternalAsync(changed);
        RefreshSimpleModeUi();
    }

    private async void SimpleUndoAll_Click(object sender, RoutedEventArgs e)
    {
        if (_snapshots.Count > 0)
        {
            NavigateToSection("Logs", "Snapshots");
            FooterStatusText.Text = Localizer.T(
                "Wähle hier einfach eine frühere Sicherung aus und klicke 'Wiederherstellen'.",
                "Pick any previous backup here and click 'Restore'.");
            return;
        }

        await ShowStealthDialogAsync(
            Localizer.T("Zurücksetzen", "Reset"),
            Localizer.T(
                "Es wurde noch keine eigene Sicherung erstellt — die Standard-Schalter werden für die Vorschau auf Windows-Standard gesetzt.",
                "No snapshot exists yet -- default switches will be queued back to Windows defaults for preview."),
            StealthDialogTone.Info);
        LoadDefaultPreset_Click(sender, e);
    }
}

