using System.IO;
using Microsoft.Win32;

namespace Win11GamingOptimizer.Services;

public static class BackupService
{
    public static string BackupsRootDirectory
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Win11GamingOptimizer",
                "Backups");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static bool CreateRestorePoint(Action<string> log)
    {
        log(Localizer.T(
            "Erstelle Windows-Wiederherstellungspunkt...",
            "Creating Windows restore point..."));
        try
        {
            RegistryHelper.WriteDword(
                RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore",
                "SystemRestorePointCreationFrequency",
                0);
        }
        catch (Exception ex)
        {
            log(Localizer.T(
                $"Warnung: SystemRestorePointCreationFrequency konnte nicht gesetzt werden: {ex.Message}",
                $"Warning: could not set SystemRestorePointCreationFrequency: {ex.Message}"));
        }

        var result = CommandRunner.RunPowerShell(
            "Enable-ComputerRestore -Drive \"$env:SystemDrive\\\" -ErrorAction SilentlyContinue; " +
            "Checkpoint-Computer -Description 'Mase Utility' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop",
            timeoutMs: 120000);

        if (result.Success)
        {
            log(Localizer.T(
                "Wiederherstellungspunkt 'Mase Utility' erfolgreich erstellt.",
                "Restore point 'Mase Utility' created."));
            return true;
        }

        log(Localizer.T(
            $"Fehler beim Erstellen des Wiederherstellungspunkts: {result.StdErr} {result.StdOut}".Trim(),
            $"Failed to create restore point: {result.StdErr} {result.StdOut}".Trim()));
        return false;
    }

    public static string CreateRegistryBackup(Action<string> log)
    {
        var folder = Path.Combine(BackupsRootDirectory, $"Backup_{DateTime.Now:yyyyMMdd_HHmmss}");
        Directory.CreateDirectory(folder);
        log(Localizer.T(
            $"Erstelle Registry-Backup in: {folder}",
            $"Creating registry backup in: {folder}"));

        var keys = new (string Name, string Path)[]
        {
            ("UserGpuPreferences", @"HKCU\SOFTWARE\Microsoft\DirectX\UserGpuPreferences"),
            ("GraphicsDrivers", @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers"),
            ("GameBar", @"HKCU\SOFTWARE\Microsoft\GameBar"),
            ("GameDVR", @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR"),
            ("GameConfigStore", @"HKCU\System\GameConfigStore"),
            ("MultimediaSystemProfile", @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile"),
            ("Kernel", @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel"),
            ("PriorityControl", @"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl"),
            ("Power", @"HKLM\SYSTEM\CurrentControlSet\Control\Power"),
            ("SessionPower", @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power"),
            ("Mouse", @"HKCU\Control Panel\Mouse"),
            ("Keyboard", @"HKCU\Control Panel\Keyboard"),
            ("Accessibility", @"HKCU\Control Panel\Accessibility"),
            ("Audio", @"HKCU\Software\Microsoft\Multimedia\Audio"),
            ("PoliciesWindows", @"HKLM\SOFTWARE\Policies\Microsoft\Windows"),
            ("PoliciesDsh", @"HKLM\SOFTWARE\Policies\Microsoft\Dsh"),
            ("PoliciesEdge", @"HKLM\SOFTWARE\Policies\Microsoft\Edge"),
            ("ExplorerAdvanced", @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced"),
            ("Personalize", @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize"),
            ("DeviceGuard", @"HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard"),
            ("Dwm", @"HKLM\SOFTWARE\Microsoft\Windows\Dwm"),
            ("MemoryManagement", @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management"),
            ("FileSystem", @"HKLM\SYSTEM\CurrentControlSet\Control\FileSystem")
        };

        int exported = 0;
        foreach (var (name, regPath) in keys)
        {
            var outFile = Path.Combine(folder, $"{name}.reg");
            var res = CommandRunner.Run("reg.exe", $"export \"{regPath}\" \"{outFile}\" /y", 15000);
            if (res.Success)
            {
                exported++;
            }
        }

        log(Localizer.T(
            $"Registry-Backup abgeschlossen ({exported}/{keys.Length} Schlüssel gesichert).",
            $"Registry backup finished ({exported}/{keys.Length} keys exported)."));
        return folder;
    }
}

