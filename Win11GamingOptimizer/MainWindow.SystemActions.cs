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

    private async void AddCustomDefenderFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = Localizer.T("Spiele-Ordner für Defender-Ausschluss wählen", "Choose a game folder for Defender exclusion")
        };
        if (dlg.ShowDialog(this) == true)
        {
            if (!DebloatAndMaintenanceService.IsSafeGameExclusionPath(dlg.FolderName, out var reason))
            {
                await ShowStealthDialogAsync(
                    Localizer.T("Unsicherer Defender-Ausschluss blockiert", "Unsafe Defender exclusion blocked"),
                    Localizer.T(
                        $"Dieser Ordner wird aus Sicherheitsgründen blockiert:\n{reason}",
                        $"This folder is blocked for safety:\n{reason}"),
                    StealthDialogTone.Danger,
                    badgeText: Localizer.T("⛔ BLOCKIERT", "⛔ BLOCKED"));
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
        var selectedNames = string.Join("\n", _bloatApps.Where(a => a.IsSelected).Select(a => $"• {a.Name} ({a.PackagePattern})"));
        var confirm = await ShowStealthDialogAsync(
            Localizer.T("Apps entfernen", "Remove apps"),
            Localizer.T(
                $"{count} ausgewählte App(s) inkl. Provisioned Packages entfernen?",
                $"Remove {count} selected app(s) including provisioned packages?"),
            StealthDialogTone.Warning,
            primaryText: Localizer.T("Jetzt entfernen", "Remove now"),
            cancelText: Localizer.T("Abbrechen", "Cancel"),
            detailsText: selectedNames);
        if (confirm != StealthDialogResult.Primary) return;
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
        await ShowStealthDialogAsync(
            Localizer.T("Temp-Cleaner", "Temp cleaner"),
            Localizer.T(
                $"{files} temporäre Dateien gelöscht ({bytes / (1024d * 1024d):0.0} MB freigegeben).",
                $"{files} temp files deleted ({bytes / (1024d * 1024d):0.0} MB freed)."),
            StealthDialogTone.Success,
            badgeText: Localizer.T("✓ BEREINIGT", "✓ CLEANED"),
            detailsText: "%TEMP%\nC:\\Windows\\Temp");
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
}
