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

        SystemSnapshot? preChangeSnap = !SuppressThemePersistence
            ? PrepareAutoSnapshotOnUiThread(Localizer.T(
                $"Vor Profil-Import ({profile.ProfileName})",
                $"Before profile import ({profile.ProfileName})"))
            : null;

        await Task.Run(() =>
        {
            if (dirty.Count > 0)
            {
                if (preChangeSnap != null)
                {
                    FinalizeAndSaveAutoSnapshot(preChangeSnap);
                }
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
}
