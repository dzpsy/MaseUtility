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
    // ==================== ALPHA NOTICE & AUTO-UPDATE ====================
    private int _wizardStep = 1;

    private void AcceptAlphaNotice_Click(object sender, RoutedEventArgs e)
    {
        if (ChkHideAlphaNotice.IsChecked == true && !SuppressThemePersistence)
        {
            ThemeManagerService.SaveHideAlphaNotice(true);
            _logger.Log(Localizer.T(
                "Beta-Hinweis dauerhaft ausgeblendet.",
                "Beta notice hidden permanently."));
        }
        AlphaNoticeOverlay.Visibility = Visibility.Collapsed;
        if (!SuppressThemePersistence && !ThemeManagerService.LoadOnboardingCompleted())
        {
            ShowOnboardingWizard();
        }
        else if (_pendingUpdate != null)
        {
            ShowUpdateModal(_pendingUpdate);
        }
    }

    internal void ShowOnboardingWizard()
    {
        _wizardStep = 1;
        TxtWizardHwSummary.Text = Localizer.T(
            $"CPU: {_hw.CpuName}\nGPU: {_hw.GpuName}\nRAM: {_hw.RamTotalGb:0.#} GB {_hw.RamTypeHint}{(_hw.RamSpeedMt > 0 ? $" @ {_hw.RamSpeedMt} MT/s" : "")}\nMonitor: {_hw.MonitorWidth}×{_hw.MonitorHeight} @ {_hw.MonitorRefreshHz} Hz\nOS: {_hw.OsCaption} (Build {_hw.OsBuild})",
            $"CPU: {_hw.CpuName}\nGPU: {_hw.GpuName}\nRAM: {_hw.RamTotalGb:0.#} GB {_hw.RamTypeHint}{(_hw.RamSpeedMt > 0 ? $" @ {_hw.RamSpeedMt} MT/s" : "")}\nDisplay: {_hw.MonitorWidth}x{_hw.MonitorHeight} @ {_hw.MonitorRefreshHz} Hz\nOS: {_hw.OsCaption} (Build {_hw.OsBuild})");

        if (TxtWizardStoragePaths != null)
        {
            TxtWizardStoragePaths.Text = BuildStoragePathsSummary();
        }

        var detectedProfile = HardwarePresetService.BuildPreset(_hw.DetectedFormFactor, _hw.DetectedTier, _hw, _tweaks);
        TxtWizardProfileNote.Text = Localizer.T(
            $"Empfohlene Basis für deinen PC: {detectedProfile.DisplayName}. Alle Änderungen werden erst nach deiner Vorschau angewendet.",
            $"Recommended base for this PC: {detectedProfile.DisplayName}. No changes are applied without your confirmation.");

        TxtWizardReadySummary.Text = Localizer.T(
            "• Auto-Game-Mode: Gaming & Display → Auto-Game-Mode (Eco ↔ Gaming pro Spiel)\n" +
            "• Ingame-Benchmark: F10 startet & stoppt Intel PresentMon direkt im Spiel (ohne Timer)\n" +
            "• Zeitreise (Snapshots): vor Änderungen wird automatisch eine Sicherung angelegt",
            "• Auto Game Mode: Gaming & Display -> Auto Game Mode (eco <-> gaming per game)\n" +
            "• In-game benchmark: F10 starts & stops Intel PresentMon directly in game (no timer)\n" +
            "• Time Travel (Snapshots): automatic before-state backup created before every change");

        ChkWizardTray.IsChecked = ThemeManagerService.LoadMinimizeToTray();
        SyncWizardProfileButtons();
        var wizGhost = (Style)FindResource("AccentGhostButton");
        var wizSec = (Style)FindResource("SecondaryButton");
        BtnWizModeSimple.Style = _uiMode == UiExperienceMode.Simple ? wizGhost : wizSec;
        BtnWizModePro.Style = _uiMode == UiExperienceMode.Pro ? wizGhost : wizSec;
        SyncWizardStepUi();
        OnboardingOverlay.Visibility = Visibility.Visible;
        if (!SuppressEntranceAnimations) MotionHelper.AnimatePageEntrance(OnboardingOverlay);
    }

    private void SyncWizardProfileButtons()
    {
        var ghost = (Style)FindResource("AccentGhostButton");
        var secondary = (Style)FindResource("SecondaryButton");
        BtnWizDesktop.Style = _selectedFormFactor == DeviceFormFactor.Desktop ? ghost : secondary;
        BtnWizLaptop.Style = _selectedFormFactor == DeviceFormFactor.Laptop ? ghost : secondary;
        BtnWizLow.Style = _selectedTier == PerformanceTier.LowEnd ? ghost : secondary;
        BtnWizMid.Style = _selectedTier == PerformanceTier.MidTier ? ghost : secondary;
        BtnWizHigh.Style = _selectedTier == PerformanceTier.HighEnd ? ghost : secondary;
    }

    private void SyncWizardStepUi()
    {
        WizardStep1.Visibility = _wizardStep == 1 ? Visibility.Visible : Visibility.Collapsed;
        WizardStep2.Visibility = _wizardStep == 2 ? Visibility.Visible : Visibility.Collapsed;
        WizardStep3.Visibility = _wizardStep == 3 ? Visibility.Visible : Visibility.Collapsed;
        TxtWizardStepBadge.Text = $"{_wizardStep} / 3";
        TxtWizardTitle.Text = _wizardStep switch
        {
            2 => Localizer.S("S.Wizard.Step2Title"),
            3 => Localizer.S("S.Wizard.Step3Title"),
            _ => Localizer.S("S.Wizard.Step1Title")
        };
        BtnWizardBack.Visibility = _wizardStep > 1 ? Visibility.Visible : Visibility.Collapsed;
        BtnWizardNext.Content = _wizardStep == 3
            ? Localizer.S("S.Wizard.Finish")
            : Localizer.S("S.Wizard.Next");
    }

    private void WizardSelectMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<UiExperienceMode>(btn.Tag?.ToString(), out var mode))
        {
            ApplyUiExperienceMode(mode, persist: true);
        }
    }

    private void WizardFormFactor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<DeviceFormFactor>(btn.Tag?.ToString(), out var ff))
        {
            _selectedFormFactor = ff;
            SyncWizardProfileButtons();
            RefreshHardwarePresetUi();
        }
    }

    private void WizardTier_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<PerformanceTier>(btn.Tag?.ToString(), out var tier))
        {
            _selectedTier = tier;
            SyncWizardProfileButtons();
            RefreshHardwarePresetUi();
        }
    }

    private void WizardBack_Click(object sender, RoutedEventArgs e)
    {
        if (_wizardStep > 1)
        {
            _wizardStep--;
            SyncWizardStepUi();
        }
    }

    private async void WizardNext_Click(object sender, RoutedEventArgs e)
    {
        if (_wizardStep == 2 && ChkWizardSnapshot.IsChecked == true && !SuppressThemePersistence && _snapshots.Count == 0)
        {
            var snap = PrepareAutoSnapshotOnUiThread(Localizer.T("Erststart-Baseline", "First-Run Baseline"));
            await Task.Run(() => FinalizeAndSaveAutoSnapshot(snap));
        }

        if (_wizardStep < 3)
        {
            _wizardStep++;
            SyncWizardStepUi();
            return;
        }

        if (!SuppressThemePersistence && ChkWizardTray.IsChecked == true)
        {
            ThemeManagerService.SaveMinimizeToTray(true);
            _trayAndHotkey?.ShowTrayIcon("Mase Utility");
            RefreshTrayAndAutoStartUi();
        }

        CompleteOnboardingAndClose();
    }

    private void WizardSkip_Click(object sender, RoutedEventArgs e) => CompleteOnboardingAndClose();

    private void CompleteOnboardingAndClose()
    {
        OnboardingOverlay.Visibility = Visibility.Collapsed;
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveOnboardingCompleted(true);
            ThemeManagerService.SaveHideAlphaNotice(true);
        }
        if (_pendingUpdate != null)
        {
            ShowUpdateModal(_pendingUpdate);
        }
    }

    private void WizardLoadSafe_Click(object sender, RoutedEventArgs e)
    {
        OnboardingOverlay.Visibility = Visibility.Collapsed;
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveOnboardingCompleted(true);
            ThemeManagerService.SaveHideAlphaNotice(true);
        }
        LoadSafeOnlyPreset_Click(this, new RoutedEventArgs());
    }

    private void WizardLoadProfile_Click(object sender, RoutedEventArgs e)
    {
        OnboardingOverlay.Visibility = Visibility.Collapsed;
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveOnboardingCompleted(true);
            ThemeManagerService.SaveHideAlphaNotice(true);
        }
        LoadRecommendedPreset_Click(this, new RoutedEventArgs());
    }

    private void WizardGoBenchmark_Click(object sender, RoutedEventArgs e)
    {
        CompleteOnboardingAndClose();
        NavigateToSection("Benchmark", "System");
    }

    private void OpenOnboardingWizard_Click(object sender, RoutedEventArgs e) => ShowOnboardingWizard();

    private void ResetAlphaNotice_Click(object sender, RoutedEventArgs e)
    {
        if (!SuppressThemePersistence)
        {
            ThemeManagerService.SaveHideAlphaNotice(false);
            ThemeManagerService.SaveHideCloseMinimizePrompt(false);
        }
        ChkHideAlphaNotice.IsChecked = false;
        AlphaNoticeOverlay.Visibility = Visibility.Visible;
        FooterStatusText.Text = Localizer.T(
            "Beta-Hinweis wird beim nächsten Start wieder angezeigt.",
            "Beta notice will show again on the next launch.");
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
            _isExplicitExit = true;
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
        if (e.Key == System.Windows.Input.Key.K &&
            (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == System.Windows.Input.ModifierKeys.Control)
        {
            if (QuickSearchOverlay.Visibility == Visibility.Visible)
                CloseQuickSearch();
            else
                OpenQuickSearch();
            e.Handled = true;
            return;
        }

        if (e.Key != System.Windows.Input.Key.Escape) return;

        if (QuickSearchOverlay.Visibility == Visibility.Visible)
        {
            CloseQuickSearch();
            e.Handled = true;
        }
        else if (AppDialogOverlay.Visibility == Visibility.Visible)
        {
            CompleteAppDialog(StealthDialogResult.Cancel);
            e.Handled = true;
        }
        else if (ClosePromptOverlay.Visibility == Visibility.Visible)
        {
            ClosePromptOverlay.Visibility = Visibility.Collapsed;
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

    internal void ShowCloseMinimizePrompt()
    {
        if (ClosePromptOverlay == null) return;
        ChkHideClosePrompt.IsChecked = false;
        ClosePromptOverlay.Visibility = Visibility.Visible;
        if (!SuppressEntranceAnimations) MotionHelper.AnimatePageEntrance(ClosePromptCard);
    }

    private void ClosePromptMinimize_Click(object sender, RoutedEventArgs e)
    {
        ClosePromptOverlay.Visibility = Visibility.Collapsed;
        if (ChkHideClosePrompt.IsChecked == true && !SuppressThemePersistence)
        {
            ThemeManagerService.SaveMinimizeToTray(true);
            ThemeManagerService.SaveHideCloseMinimizePrompt(true);
            RefreshTrayAndAutoStartUi();
        }
        HideToTray();
    }

    private void ClosePromptSettings_Click(object sender, RoutedEventArgs e)
    {
        ClosePromptOverlay.Visibility = Visibility.Collapsed;
        if (ChkHideClosePrompt.IsChecked == true && !SuppressThemePersistence)
        {
            ThemeManagerService.SaveHideCloseMinimizePrompt(true);
        }
        NavigateToSection("Logs", "Settings");
    }

    private void ClosePromptExit_Click(object sender, RoutedEventArgs e)
    {
        ClosePromptOverlay.Visibility = Visibility.Collapsed;
        if (ChkHideClosePrompt.IsChecked == true && !SuppressThemePersistence)
        {
            ThemeManagerService.SaveHideCloseMinimizePrompt(true);
        }
        _isExplicitExit = true;
        Close();
    }
}
