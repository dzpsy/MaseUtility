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
        await ShowStealthDialogAsync(
            Localizer.T("Mase Preset", "Mase Preset"),
            ok
                ? Localizer.T(
                    "Dein gespeichertes Mase Preset (new_global.nip) wurde via NVIDIA Profile Inspector im Treiber gespeichert.",
                    "Mase Preset (new_global.nip) was saved into the NVIDIA driver via NVIDIA Profile Inspector.")
                : Localizer.T(
                    "Import fehlgeschlagen. Details findest du unter 'Einstellungen & Log'.",
                    "Import failed. Check 'Settings & Logs' for details."),
            ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
            badgeText: ok ? Localizer.T("✓ ANGEWENDET", "✓ APPLIED") : Localizer.T("⚠ FEHLER", "⚠ FAILED"),
            detailsText: NvidiaNipService.BuildHumanReadableSummary(_nipOptions, _hw.MonitorRefreshHz));
    }

    private async void ClearShaderCache_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Leere Shader-Caches…", "Clearing shader caches…"));
        var (files, bytes) = await Task.Run(() => NvidiaNipService.ClearShaderCaches(_logger.Log));
        SetBusy(false, Localizer.T(
            $"Shader-Cache geleert ({bytes / (1024d * 1024d):0.0} MB).",
            $"Shader cache cleared ({bytes / (1024d * 1024d):0.0} MB)."));
        await ShowStealthDialogAsync(
            Localizer.T("Shader-Cache", "Shader cache"),
            Localizer.T(
                $"{files} Cache-Dateien gelöscht ({bytes / (1024d * 1024d):0.0} MB freigegeben).",
                $"{files} cache files deleted ({bytes / (1024d * 1024d):0.0} MB freed)."),
            StealthDialogTone.Success,
            badgeText: Localizer.T("✓ BEREINIGT", "✓ CLEARED"));
    }

    private async void AddHighPerfApp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Spiel-EXE auswählen", "Select game executable"),
            Filter = Localizer.T("Anwendungen (*.exe)|*.exe", "Executables (*.exe)|*.exe")
        };
        if (dlg.ShowDialog(this) == true)
        {
            bool ok = NvidiaNipService.AddHighPerformanceGpuApp(dlg.FileName, _logger.Log);
            await ShowStealthDialogAsync(
                Localizer.T("DirectX GPU-Präferenz", "DirectX GPU preference"),
                ok
                    ? Localizer.T(
                        $"'{Path.GetFileName(dlg.FileName)}' wurde auf 'Hohe Leistung (dGPU)' gesetzt.",
                        $"'{Path.GetFileName(dlg.FileName)}' set to 'High performance (dGPU)'.")
                    : Localizer.T(
                        "Konnte GPU-Präferenz nicht speichern.",
                        "Could not save GPU preference."),
                ok ? StealthDialogTone.Success : StealthDialogTone.Warning,
                detailsText: $"HKCU\\SOFTWARE\\Microsoft\\DirectX\\UserGpuPreferences\n{dlg.FileName} = GpuPreference=2;");
        }
    }

    // ==================== NVIDIA APP GAMING PAUSE ====================
    private void RefreshNvidiaAppControlUi()
    {
        if (TxtNvAppStatusBadge == null || TxtNvAppStatusDetail == null) return;

        if (SuppressThemePersistence)
        {
            TxtNvAppStatusBadge.Text = Localizer.T("● Bereit (Smoke-Test)", "● Ready (Smoke Test)");
            TxtNvAppStatusDetail.Text = Localizer.T(
                "Status wird im Live-Betrieb geprüft (NvContainerLocalSystem).",
                "Status is checked live at runtime (NvContainerLocalSystem).");
            return;
        }

        _ = RefreshNvidiaAppControlUiAsync();
    }

    private async Task RefreshNvidiaAppControlUiAsync()
    {
        if (TxtNvAppStatusBadge == null || TxtNvAppStatusDetail == null) return;

        try
        {
            var status = await Task.Run(NvidiaAppControlService.GetStatus);

            if (!status.IsInstalled)
            {
                TxtNvAppStatusBadge.Text = Localizer.T("Nicht installiert", "Not installed");
                TxtNvAppStatusBadge.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                TxtNvAppStatusDetail.Text = Localizer.T(
                    "NVIDIA App / NvContainerLocalSystem nicht auf diesem PC gefunden.",
                    "NVIDIA App / NvContainerLocalSystem not found on this PC.");
                BtnNvAppStopForGaming.IsEnabled = false;
                BtnNvAppStart.IsEnabled = false;
                return;
            }

            string startModeLabel = status.ServiceStartMode switch
            {
                "Automatic" => Localizer.T("Automatisch", "Automatic"),
                "Manual" => Localizer.T("Manuell", "Manual"),
                "Disabled" => Localizer.T("Deaktiviert", "Disabled"),
                _ => status.ServiceStartMode
            };
            string driverLabel = status.DisplayDriverRunning
                ? Localizer.T("Treiber aktiv", "Driver active")
                : Localizer.T("Treiber unbekannt", "Driver unknown");

            if (status.IsFullyStopped)
            {
                TxtNvAppStatusBadge.Text = Localizer.T("○ Gestoppt (Gaming-frei)", "○ Stopped (Gaming-ready)");
                TxtNvAppStatusBadge.SetResourceReference(TextBlock.ForegroundProperty, "StatusSafeBrush");
            }
            else
            {
                TxtNvAppStatusBadge.Text = Localizer.T(
                    $"● Läuft ({status.ActiveRamMb:0} MB)",
                    $"● Running ({status.ActiveRamMb:0} MB)");
                TxtNvAppStatusBadge.SetResourceReference(TextBlock.ForegroundProperty, "StatusCondBrush");
            }

            TxtNvAppStatusDetail.Text = Localizer.T(
                $"Prozesse: {status.ActiveProcessCount}  ·  RAM: {status.ActiveRamMb:0} MB  ·  Starttyp: {startModeLabel}  ·  NVDisplay: {driverLabel}",
                $"Processes: {status.ActiveProcessCount}  ·  RAM: {status.ActiveRamMb:0} MB  ·  Startup: {startModeLabel}  ·  NVDisplay: {driverLabel}");
            BtnNvAppStopForGaming.IsEnabled = !status.IsFullyStopped;
            BtnNvAppStart.IsEnabled = true;

            if (TxtSimpleGpuStatus != null && _hw.IsNvidia)
            {
                TxtSimpleGpuStatus.Text = status.IsFullyStopped
                    ? Localizer.T("○ Gestoppt — bereit fürs Zocken", "○ Stopped -- ready for gaming")
                    : Localizer.T($"● Läuft ({status.ActiveRamMb:0} MB RAM)", $"● Running ({status.ActiveRamMb:0} MB RAM)");
            }
            if (BtnSimpleNvStop != null && BtnSimpleNvStart != null && _hw.IsNvidia)
            {
                BtnSimpleNvStop.IsEnabled = !status.IsFullyStopped;
                BtnSimpleNvStart.IsEnabled = true;
            }
        }
        catch (Exception ex)
        {
            TxtNvAppStatusDetail.Text = Localizer.T(
                $"Status konnte nicht gelesen werden: {ex.Message}",
                $"Could not read status: {ex.Message}");
        }
    }

    private async void StopNvidiaAppForGaming_Click(object sender, RoutedEventArgs e)
    {
        if (BtnNvAppStopForGaming != null) BtnNvAppStopForGaming.IsEnabled = false;
        SetBusy(true, Localizer.T("Stoppe NVIDIA App & Overlay…", "Stopping NVIDIA App & Overlay…"));
        var (ok, msg, _) = await Task.Run(() => NvidiaAppControlService.StopForGaming(setManualStartup: true, _logger.Log));
        SetBusy(false, msg);
        await RefreshNvidiaAppControlUiAsync();
        if (!ok)
        {
            await ShowStealthDialogAsync(
                Localizer.T("NVIDIA App Gaming-Pause", "NVIDIA App Gaming Pause"),
                msg,
                StealthDialogTone.Warning);
        }
    }

    private async void StartNvidiaApp_Click(object sender, RoutedEventArgs e)
    {
        if (BtnNvAppStart != null) BtnNvAppStart.IsEnabled = false;
        SetBusy(true, Localizer.T("Starte NVIDIA-Dienst & App…", "Starting NVIDIA service & App…"));
        var (ok, msg) = await Task.Run(() => NvidiaAppControlService.StartNvidiaApp(launchUi: true, restoreAutoStart: false, _logger.Log));
        SetBusy(false, msg);
        await RefreshNvidiaAppControlUiAsync();
        if (!ok)
        {
            await ShowStealthDialogAsync(
                Localizer.T("NVIDIA App starten", "Start NVIDIA App"),
                msg,
                StealthDialogTone.Warning);
        }
    }

    private async void RefreshNvidiaAppStatus_Click(object sender, RoutedEventArgs e)
    {
        await RefreshNvidiaAppControlUiAsync();
        FooterStatusText.Text = Localizer.T("NVIDIA App Status aktualisiert.", "NVIDIA App status refreshed.");
    }

    private async Task StopNvidiaAppFromTrayAsync()
    {
        var (_, msg, _) = await Task.Run(() => NvidiaAppControlService.StopForGaming(setManualStartup: true, _logger.Log));
        FooterStatusText.Text = msg;
        await RefreshNvidiaAppControlUiAsync();
    }

    private async Task StartNvidiaAppFromTrayAsync()
    {
        var (_, msg) = await Task.Run(() => NvidiaAppControlService.StartNvidiaApp(launchUi: true, restoreAutoStart: false, _logger.Log));
        FooterStatusText.Text = msg;
        await RefreshNvidiaAppControlUiAsync();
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

    private void RefreshAmdSupportUi()
    {
        if (ListAmdAdrenalinRecs == null || ListAmdCpuChecklist == null) return;

        int cap = Math.Max(60, _hw.MonitorRefreshHz > 60 ? _hw.MonitorRefreshHz - 3 : 57);
        string gpuStatus = _hw.IsAmdGpu
            ? Localizer.T($"AMD Radeon erkannt: {_hw.GpuName} (Treiber {_hw.GpuDriverVersion})", $"AMD Radeon detected: {_hw.GpuName} (driver {_hw.GpuDriverVersion})")
            : Localizer.T($"Aktuelle GPU: {_hw.GpuName} (AMD-Guide als Referenz verfügbar)", $"Current GPU: {_hw.GpuName} (AMD guide available as reference)");
        string cpuStatus = _hw.IsDualCcdX3D
            ? Localizer.T($"Dual-CCD X3D: {_hw.CpuName}", $"Dual-CCD X3D: {_hw.CpuName}")
            : _hw.IsAmdX3D
                ? Localizer.T($"Ryzen X3D: {_hw.CpuName}", $"Ryzen X3D: {_hw.CpuName}")
                : _hw.IsAmdCpu
                    ? Localizer.T($"AMD Ryzen: {_hw.CpuName}", $"AMD Ryzen: {_hw.CpuName}")
                    : Localizer.T($"CPU: {_hw.CpuName}", $"CPU: {_hw.CpuName}");

        TxtAmdHardwareBanner.Text = $"{gpuStatus}  ·  {cpuStatus}";
        TxtAmdFreeSyncCapBanner.Text = Localizer.T(
            $"Empfohlenes FreeSync-Limit für deinen {_hw.MonitorRefreshHz}-Hz-Monitor: {cap} FPS (Monitor-Hz − 3). Keine riskanten ULPS- oder Thermal-Registry-Hacks.",
            $"Recommended FreeSync cap for your {_hw.MonitorRefreshHz} Hz display: {cap} FPS (Monitor Hz - 3). Zero risky ULPS or thermal registry hacks.");

        ListAmdAdrenalinRecs.ItemsSource = AmdSupportService.BuildAdrenalinRecommendations(_hw);
        ListAmdCpuChecklist.ItemsSource = AmdSupportService.BuildRyzenX3DChecklist(_hw);
    }

    private async void ClearAmdShaderCache_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, Localizer.T("Leere AMD-/DX-Shader-Caches…", "Clearing AMD/DX shader caches…"));
        var (deleted, freed, dirs) = await Task.Run(() => AmdSupportService.ClearAmdShaderCaches(_logger.Log));
        SetBusy(false, Localizer.T(
            $"AMD Shader-Cache geleert ({deleted} Dateien, {freed / (1024d * 1024d):0.0} MB).",
            $"AMD shader cache cleared ({deleted} files, {freed / (1024d * 1024d):0.0} MB)."));

        string details = dirs.Count > 0
            ? string.Join("\n", dirs.Select(d => $"• {d}"))
            : Localizer.T("Keine AMD-/DX-Cache-Ordner gefunden.", "No AMD/DX cache directories found.");
        await ShowStealthDialogAsync(
            Localizer.T("AMD Shader-Cache geleert", "AMD shader cache cleared"),
            Localizer.T(
                $"{deleted} Dateien entfernt ({freed / (1024d * 1024d):0.0} MB freigegeben). Spiele bauen die Shader beim nächsten Start sauber neu auf.",
                $"{deleted} files removed ({freed / (1024d * 1024d):0.0} MB freed). Games will rebuild shaders cleanly on next launch."),
            StealthDialogTone.Success,
            badgeText: Localizer.T("✓ BEREINIGT", "✓ CLEARED"),
            detailsText: details);
    }

    private void OpenAmdDriversPage_Click(object sender, RoutedEventArgs e)
    {
        ToolsAndDriversService.OpenOfficialUrl(AmdSupportService.AmdDriversOfficialUrl, _logger.Log);
        FooterStatusText.Text = Localizer.T(
            "Offizielle AMD-Treiber- & Chipsatz-Seite geöffnet.",
            "Opened official AMD drivers & chipset page.");
    }

    private void OpenRadeonSlimmerPage_Click(object sender, RoutedEventArgs e)
    {
        ToolsAndDriversService.OpenOfficialUrl(AmdSupportService.RadeonSlimmerOfficialUrl, _logger.Log);
        FooterStatusText.Text = Localizer.T(
            "Radeon Software Slimmer (GitHub) im Browser geöffnet.",
            "Opened Radeon Software Slimmer (GitHub) in browser.");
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
}
