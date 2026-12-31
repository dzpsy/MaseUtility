using System.IO;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class DebloatAndMaintenanceService
{
    public static List<BloatAppItem> GetDefaultBloatCatalog() =>
    [
        new() { Name = "Clipchamp", PackagePattern = "*Clipchamp.Clipchamp*", Description = "Microsoft Video-Editor", IsSelected = true },
        new() { Name = "Microsoft Teams (Consumer)", PackagePattern = "*MSTeams*", Description = "Autostart-Messenger / WebView2", IsSelected = true },
        new() { Name = "Microsoft Copilot", PackagePattern = "*Microsoft.Copilot*", Description = "Windows AI-App / WebView2", IsSelected = true },
        new() { Name = "Bing News", PackagePattern = "*Microsoft.BingNews*", Description = "Nachrichten-App", IsSelected = true },
        new() { Name = "Bing Weather", PackagePattern = "*Microsoft.BingWeather*", Description = "Wetter-App", IsSelected = false },
        new() { Name = "Bing Search", PackagePattern = "*Microsoft.BingSearch*", Description = "Bing-Integration", IsSelected = true },
        new() { Name = "New Outlook", PackagePattern = "*Microsoft.OutlookForWindows*", Description = "Web-basiertes Outlook", IsSelected = false },
        new() { Name = "Power Automate Desktop", PackagePattern = "*Microsoft.PowerAutomateDesktop*", Description = "Automatisierungs-Tool", IsSelected = true },
        new() { Name = "Microsoft To Do", PackagePattern = "*Microsoft.Todos*", Description = "Aufgaben-App", IsSelected = false },
        new() { Name = "Phone Link (Smartphone-Link)", PackagePattern = "*Microsoft.YourPhone*", Description = "Hintergrund-Handy-Sync", IsSelected = false },
        new() { Name = "Feedback Hub", PackagePattern = "*Microsoft.WindowsFeedbackHub*", Description = "Telemetrie-/Feedback-App", IsSelected = true },
        new() { Name = "Quick Assist", PackagePattern = "*MicrosoftCorporationII.QuickAssist*", Description = "Remotehilfe", IsSelected = true }
    ];

    public static void ScanInstalledBloatApps(List<BloatAppItem> items, Action<string>? log = null)
    {
        var res = CommandRunner.RunPowerShell(
            "Get-AppxPackage -AllUsers | Select-Object -ExpandProperty Name",
            30000);

        var installedNames = res.Success
            ? res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];

        foreach (var item in items)
        {
            var token = item.PackagePattern.Trim('*');
            item.IsInstalled = installedNames.Any(n => n.Contains(token, StringComparison.OrdinalIgnoreCase));
        }
        log?.Invoke($"Bloatware-Scan abgeschlossen: {items.Count(i => i.IsInstalled)} von {items.Count} Apps installiert.");
    }

    public static int RemoveSelectedBloatApps(IEnumerable<BloatAppItem> items, Action<string> log)
    {
        int removedCount = 0;
        foreach (var item in items.Where(i => i.IsSelected))
        {
            var pattern = item.PackagePattern.Replace("'", "''");
            log($"Entferne AppX + Provisioned: {item.Name} ({item.PackagePattern})");
            var script = $@"
                $pkgs = Get-AppxPackage -AllUsers -Name '{pattern}' -ErrorAction SilentlyContinue
                foreach ($p in $pkgs) {{ Remove-AppxPackage -Package $p.PackageFullName -AllUsers -ErrorAction SilentlyContinue }}
                $prov = Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object {{ $_.DisplayName -like '{pattern}' }}
                foreach ($pr in $prov) {{ Remove-AppxProvisionedPackage -Online -PackageName $pr.PackageName -ErrorAction SilentlyContinue | Out-Null }}
            ";
            var res = CommandRunner.RunPowerShell(script, 60000);
            if (res.Success)
            {
                item.IsInstalled = false;
                removedCount++;
            }
            else
            {
                log($"Warnung bei {item.Name}: {res.StdErr}".Trim());
            }
        }
        log($"AppX-Entfernung abgeschlossen ({removedCount} verarbeitet).");
        return removedCount;
    }

    public static (int DeletedFiles, long FreedBytes) CleanTempFiles(Action<string> log)
    {
        var dirs = new[]
        {
            Path.GetTempPath(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")
        };

        int totalFiles = 0;
        long totalBytes = 0;

        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(dir)) continue;
            log($"Bereinige Temp-Ordner: {dir}");
            var (d, f) = DeleteFilesInDirectorySafe(dir);
            totalFiles += d;
            totalBytes += f;
        }

        log($"Temp-Bereinigung abgeschlossen: {totalFiles} Dateien entfernt ({totalBytes / (1024d * 1024d):0.0} MB frei).");
        return (totalFiles, totalBytes);
    }

    public static (int DeletedFiles, long FreedBytes) DeleteFilesInDirectorySafe(string rootDir)
    {
        int deleted = 0;
        long freed = 0;

        var enumOpts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true
        };

        try
        {
            foreach (var file in Directory.EnumerateFiles(rootDir, "*", enumOpts))
            {
                try
                {
                    var fi = new FileInfo(file);
                    if ((fi.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    long len = fi.Length;
                    fi.Attributes = FileAttributes.Normal;
                    fi.Delete();
                    deleted++;
                    freed += len;
                }
                catch
                {
                    // Skip locked/in-use files safely
                }
            }
        }
        catch
        {
            // Skip inaccessible subdirectories safely
        }

        // Remove empty subfolders without touching rootDir or following junctions/symlinks
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(rootDir, "*", enumOpts)
                         .OrderByDescending(s => s.Length))
            {
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(sub).Any())
                        Directory.Delete(sub);
                }
                catch { }
            }
        }
        catch { }

        return (deleted, freed);
    }

    public static bool ApplyDnsPreset(DnsPreset preset, Action<string> log)
    {
        string script = preset switch
        {
            DnsPreset.Cloudflare => @"
                Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
                    Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses @('1.1.1.1','1.0.0.1') -ErrorAction Stop
                }",
            DnsPreset.Google => @"
                Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
                    Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses @('8.8.8.8','8.8.4.4') -ErrorAction Stop
                }",
            DnsPreset.Quad9 => @"
                Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
                    Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses @('9.9.9.9','149.112.112.112') -ErrorAction Stop
                }",
            DnsPreset.DhcpDefault => @"
                Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
                    Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ResetServerAddresses -ErrorAction Stop
                }",
            _ => throw new ArgumentOutOfRangeException(nameof(preset))
        };

        log($"Setze DNS-Preset: {preset}");
        var res = CommandRunner.RunPowerShell(script, 25000);
        var flush = CommandRunner.Run("ipconfig.exe", "/flushdns", 10000);
        if (res.Success)
        {
            log($"DNS-Preset {preset} angewendet & DNS-Cache geleert ({flush.ExitCode}).");
            return true;
        }
        log($"Fehler beim Setzen von DNS ({preset}): {res.StdErr}".Trim());
        return false;
    }

    public static bool IsSafeGameExclusionPath(string? path, out string reason)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            reason = "Pfad ist leer.";
            return false;
        }

        string normalized;
        try
        {
            normalized = Path.GetFullPath(path).TrimEnd('\\');
        }
        catch
        {
            reason = "Ungültiges Pfadformat.";
            return false;
        }

        var root = Path.GetPathRoot(normalized)?.TrimEnd('\\');
        if (string.IsNullOrEmpty(root) || string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase))
        {
            reason = "Laufwerks-Stammverzeichnisse (z. B. C:\\) dürfen nicht vom Defender ausgeschlossen werden.";
            return false;
        }

        if (!Directory.Exists(normalized))
        {
            reason = "Der Ordner existiert nicht.";
            return false;
        }

        var blockedPaths = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.GetTempPath(),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Path.Combine(root, "Users")
        }
        .Where(p => !string.IsNullOrWhiteSpace(p))
        .Select(p => Path.GetFullPath(p).TrimEnd('\\'))
        .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var blocked in blockedPaths)
        {
            if (string.Equals(normalized, blocked, StringComparison.OrdinalIgnoreCase))
            {
                reason = $"System- oder Benutzerordner darf nicht ausgeschlossen werden: {blocked}";
                return false;
            }
        }

        // Also block direct subfolders of Windows directory
        var winDir = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
        if (normalized.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase))
        {
            reason = "Unterordner von Windows dürfen nicht vom Defender ausgeschlossen werden.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public static void ApplyDefenderExclusions(IEnumerable<DefenderExclusionItem> items, Action<string> log)
    {
        var current = HardwareScannerService.GetCurrentDefenderExclusions();
        foreach (var item in items)
        {
            var escaped = item.Path.Replace("'", "''");
            if (item.IsSelected && !current.Contains(item.Path))
            {
                if (!IsSafeGameExclusionPath(item.Path, out var reason))
                {
                    log($"SICHERHEITSSTOPP: Defender-Ausschluss blockiert ({item.Path}): {reason}");
                    continue;
                }
                var res = CommandRunner.RunPowerShellPlain($"Add-MpPreference -ExclusionPath '{escaped}' -ErrorAction Stop", 20000);
                if (res.Success)
                {
                    item.IsExcluded = true;
                    log($"Defender-Ausschluss hinzugefügt: {item.Path}");
                }
                else
                {
                    log($"Warnung bei Defender-Ausschluss '{item.Path}': {res.StdErr}".Trim());
                }
            }
            else if (!item.IsSelected && current.Contains(item.Path))
            {
                var res = CommandRunner.RunPowerShellPlain($"Remove-MpPreference -ExclusionPath '{escaped}' -ErrorAction Stop", 20000);
                if (res.Success)
                {
                    item.IsExcluded = false;
                    log($"Defender-Ausschluss entfernt: {item.Path}");
                }
                else
                {
                    log($"Warnung beim Entfernen '{item.Path}': {res.StdErr}".Trim());
                }
            }
        }
    }
}

