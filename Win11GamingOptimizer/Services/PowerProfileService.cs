using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class PowerProfileService
{
    public const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";

    private const string SubPciExpress = "501a4d13-42af-4429-9fd1-a8218c268e20";
    private const string GuidAspm = "ee12f906-d277-404b-b6da-e5fa1a576df5";

    private const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3";
    private const string GuidUsbSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";

    private const string SubDisk = "0012ee47-9041-4b5d-9b77-535fba8b1442";
    private const string GuidDiskIdle = "6738e2c4-e8a5-4a42-b16a-e040e769756e";
    private const string GuidNvmeIdle = "d639518a-e56d-4345-8af2-b9f32fb26109";

    private const string SubProcessor = "54533251-82be-4824-96c1-47b60b740d00";
    private const string GuidProcMin = "893dee8e-2bef-41e0-89c6-b55d0929964c";
    private const string GuidProcMax = "bc5038f7-23e0-4960-96da-33abaf5935ec";

    public static bool IsEcoModeActive()
    {
        try
        {
            var active = PowerPlanManagerService.GetActivePlan();
            if (active != null)
            {
                return active.Guid.Equals(PowerSaverGuid, StringComparison.OrdinalIgnoreCase)
                    || active.Name.Contains("Energiesparmodus", StringComparison.OrdinalIgnoreCase)
                    || active.Name.Contains("Power saver", StringComparison.OrdinalIgnoreCase);
            }

            var res = CommandRunner.Run("powercfg.exe", "/getactivescheme", 10000);
            if (!res.Success) return false;
            var outText = res.StdOut;
            return outText.Contains(PowerSaverGuid, StringComparison.OrdinalIgnoreCase)
                || outText.Contains("Energiesparmodus", StringComparison.OrdinalIgnoreCase)
                || outText.Contains("Power saver", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool ApplyEcoPowerMode(HardwareInfo hw, Action<string> log)
    {
        bool allOk = true;
        log(Localizer.T(
            "=== Aktiviere Energiespar-Modus (Alltag / Office) ===",
            "=== Enabling Power Saver Mode (Daily / Office) ==="));

        // 1. Activate Power Saver scheme (duplicate if missing, fallback to Balanced)
        var activate = CommandRunner.Run("powercfg.exe", $"/setactive {PowerSaverGuid}", 10000);
        if (!activate.Success)
        {
            log(Localizer.T(
                "Energiesparmodus-Plan nicht gefunden — versuche Wiederherstellung...",
                "Power Saver plan not found — attempting to restore..."));
            var dup = CommandRunner.Run("powercfg.exe", $"/duplicatescheme {PowerSaverGuid}", 10000);
            if (dup.Success)
            {
                var guid = dup.StdOut.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault(p => Guid.TryParse(p, out _));
                if (guid != null)
                {
                    activate = CommandRunner.Run("powercfg.exe", $"/setactive {guid}", 10000);
                }
            }
            if (!activate.Success)
            {
                log(Localizer.T(
                    "Fallback auf Ausbalanciert (Balanced), da Energiesparmodus nicht aktiviert werden konnte.",
                    "Falling back to Balanced because Power Saver could not be activated."));
                CommandRunner.Run("powercfg.exe", $"/setactive {BalancedGuid}", 10000);
                allOk = false;
            }
        }
        else
        {
            log(Localizer.T(
                "Windows-Energieplan auf 'Energiesparmodus' umgestellt.",
                "Windows power plan switched to 'Power Saver'."));
        }

        // 2. AC power-saving sub-settings
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubPciExpress} {GuidAspm} 2", 10000);
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubUsb} {GuidUsbSuspend} 1", 10000);
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidNvmeIdle} 100", 10000);
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidDiskIdle} 600", 10000);
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubProcessor} {GuidProcMin} 5", 10000);
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubProcessor} {GuidProcMax} 100", 10000);
        CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
        log(Localizer.T(
            "Power-Subsettings: PCIe ASPM=Max, USB-Suspend=AN, NVMe Idle=100ms, Disk-Sleep=10min, CPU Min=5%.",
            "Power sub-settings: PCIe ASPM=Max, USB suspend=ON, NVMe idle=100ms, disk sleep=10m, CPU min=5%."));

        // 3. Enable Power Throttling
        try
        {
            RegistryHelper.WriteDword(
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling",
                "PowerThrottlingOff",
                0);
            log(Localizer.T(
                "Windows Power Throttling aktiviert (Hintergrundprozesse sparen Strom / nutzen E-Cores).",
                "Windows Power Throttling enabled (background processes save power and use E-cores)."));
        }
        catch (Exception ex)
        {
            log(Localizer.T($"Warnung bei PowerThrottling: {ex.Message}", $"PowerThrottling warning: {ex.Message}"));
            allOk = false;
        }

        // 4. Remove GlobalTimerResolutionRequests for deep CPU C-states
        try
        {
            RegistryHelper.DeleteValue(
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel",
                "GlobalTimerResolutionRequests");
            log(Localizer.T(
                "GlobalTimerResolutionRequests entfernt (tiefe CPU-C-States möglich, Neustart empfohlen).",
                "GlobalTimerResolutionRequests removed (deep CPU C-states allowed, reboot recommended)."));
        }
        catch (Exception ex)
        {
            log(Localizer.T(
                $"Warnung bei GlobalTimerResolutionRequests: {ex.Message}",
                $"GlobalTimerResolutionRequests warning: {ex.Message}"));
            allOk = false;
        }

        // 5. Re-enable USB Controller Power Management
        var usbScript = @"
            Get-CimInstance Win32_USBController | Where-Object { $_.PNPDeviceID -like 'PCI\VEN_*' } | ForEach-Object {
                $base = ""HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.PNPDeviceID)\Device Parameters""
                foreach ($n in @('AllowIdleIrpInD3','D3ColdSupported','DeviceSelectiveSuspended','EnableSelectiveSuspend','EnhancedPowerManagementEnabled','SelectiveSuspendEnabled','SelectiveSuspendOn')) {
                    Set-ItemProperty -Path $base -Name $n -Type DWord -Value 1 -ErrorAction SilentlyContinue
                }
            }";
        var usbRes = CommandRunner.RunPowerShell(usbScript, 25000);
        log(usbRes.Success
            ? Localizer.T("USB-Controller-Energiesparen wieder aktiviert.", "USB controller power saving re-enabled.")
            : Localizer.T($"USB-Warnung: {usbRes.StdErr}".Trim(), $"USB warning: {usbRes.StdErr}".Trim()));
        if (!usbRes.Success) allOk = false;

        // 6. Re-enable NIC Power Saving
        var nicScript = @"
            $props = @('*EEE','EEE','EnableGreenEthernet','PowerSavingMode')
            Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
                foreach ($p in $props) {
                    Set-NetAdapterAdvancedProperty -Name $_.Name -RegistryKeyword $p -RegistryValue 1 -NoRestart -ErrorAction SilentlyContinue
                }
            }";
        var nicRes = CommandRunner.RunPowerShell(nicScript, 20000);
        log(nicRes.Success
            ? Localizer.T(
                "NIC-Energiesparfunktionen (EEE/Green Ethernet) wieder aktiviert.",
                "NIC power-saving features (EEE/Green Ethernet) re-enabled.")
            : Localizer.T($"NIC-Warnung: {nicRes.StdErr}".Trim(), $"NIC warning: {nicRes.StdErr}".Trim()));
        if (!nicRes.Success) allOk = false;

        // 7. NVIDIA GPU: remove DisableDynamicPstate + set Power Management Mode = Normal/Adaptive (0)
        if (hw.IsNvidia)
        {
            var nvScript = @"
                Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}' -ErrorAction SilentlyContinue |
                  Where-Object { $_.PSChildName -match '^\d{4}$' -and (Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue).ProviderName -like '*NVIDIA*' } |
                  ForEach-Object { Remove-ItemProperty -Path $_.PSPath -Name 'DisableDynamicPstate' -ErrorAction SilentlyContinue }";
            CommandRunner.RunPowerShell(nvScript, 20000);
            if (!NvidiaNipService.ApplyPowerModeOnly(preferMaxPerformance: false, log))
            {
                allOk = false;
            }
        }

        PowerPlanManagerService.InvalidateCache();
        log(allOk
            ? Localizer.T(
                "=== Energiespar-Modus vollständig aktiviert ===",
                "=== Power Saver mode enabled ===")
            : Localizer.T(
                "=== Energiespar-Modus mit Warnungen aktiviert (siehe oben) ===",
                "=== Power Saver mode enabled with warnings (see above) ==="));
        return allOk;
    }

    public static bool ApplyGamingPowerMode(HardwareInfo hw, Action<string> log)
    {
        bool allOk = true;
        log(Localizer.T("=== Aktiviere Gaming-Power-Modus ===", "=== Enabling Gaming Power Mode ==="));

        // 1. Activate Balanced scheme (optimal for AMD X3D & Intel Hybrid!)
        var activate = CommandRunner.Run("powercfg.exe", $"/setactive {BalancedGuid}", 10000);
        if (activate.Success)
        {
            log(Localizer.T(
                "Windows-Energieplan auf 'Ausbalanciert (Balanced)' umgestellt (optimal für X3D & Intel Hybrid).",
                "Windows power plan switched to 'Balanced' (recommended for X3D and Intel Hybrid)."));
        }
        else
        {
            log(Localizer.T(
                $"Warnung: Balanced-Plan konnte nicht aktiviert werden ({activate.StdErr}).",
                $"Warning: could not activate Balanced plan ({activate.StdErr})."));
            allOk = false;
        }

        // 2. Gaming AC sub-settings
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubPciExpress} {GuidAspm} 0", 10000);
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubUsb} {GuidUsbSuspend} 0", 10000);
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidNvmeIdle} 0", 10000);
        CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidDiskIdle} 0", 10000);
        CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
        log(Localizer.T(
            "Gaming-Subsettings: PCIe ASPM=0, USB-Suspend=0, NVMe Idle=0, Disk-Sleep=0.",
            "Gaming sub-settings: PCIe ASPM=0, USB suspend=0, NVMe idle=0, disk sleep=0."));

        // 3. Desktop-aware Registry power settings
        try
        {
            if (!hw.IsLaptop)
            {
                RegistryHelper.WriteDword(
                    RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel",
                    "GlobalTimerResolutionRequests",
                    1);
                log(Localizer.T(
                    "GlobalTimerResolutionRequests=1 gesetzt (Desktop, Neustart empfohlen).",
                    "GlobalTimerResolutionRequests=1 set (desktop, reboot recommended)."));
            }
            else
            {
                log(Localizer.T(
                    "Laptop erkannt: GlobalTimerResolutionRequests unverändert belassen.",
                    "Laptop detected: GlobalTimerResolutionRequests left unchanged."));
            }

            if (!hw.IsLaptop && !hw.IsIntelHybrid)
            {
                RegistryHelper.WriteDword(
                    RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling",
                    "PowerThrottlingOff",
                    1);
                log(Localizer.T(
                    "PowerThrottlingOff=1 gesetzt (Neustart empfohlen).",
                    "PowerThrottlingOff=1 set (reboot recommended)."));
            }
            else
            {
                RegistryHelper.WriteDword(
                    RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling",
                    "PowerThrottlingOff",
                    0);
                log(Localizer.T(
                    "Intel Hybrid / Laptop erkannt: Power Throttling bleibt aktiv (sauberes E-Core-/Akku-Verhalten).",
                    "Intel Hybrid / laptop detected: Power Throttling stays on (proper E-core and battery behavior)."));
            }
        }
        catch (Exception ex)
        {
            log(Localizer.T(
                $"Warnung bei Registry-Power-Settings: {ex.Message}",
                $"Registry power settings warning: {ex.Message}"));
            allOk = false;
        }

        // 4. Disable USB Controller Power Management
        var usbScript = @"
            Get-CimInstance Win32_USBController | Where-Object { $_.PNPDeviceID -like 'PCI\VEN_*' } | ForEach-Object {
                $base = ""HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.PNPDeviceID)\Device Parameters""
                foreach ($n in @('AllowIdleIrpInD3','D3ColdSupported','DeviceSelectiveSuspended','EnableSelectiveSuspend','EnhancedPowerManagementEnabled','SelectiveSuspendEnabled','SelectiveSuspendOn')) {
                    Set-ItemProperty -Path $base -Name $n -Type DWord -Value 0 -ErrorAction SilentlyContinue
                }
            }";
        var usbRes = CommandRunner.RunPowerShell(usbScript, 25000);
        log(usbRes.Success
            ? Localizer.T("USB-Controller-Energiesparen deaktiviert.", "USB controller power saving disabled.")
            : Localizer.T($"USB-Warnung: {usbRes.StdErr}".Trim(), $"USB warning: {usbRes.StdErr}".Trim()));
        if (!usbRes.Success) allOk = false;

        // 5. Disable NIC Power Saving
        var nicScript = @"
            $props = @('*EEE','EEE','AdvancedEEE','EnableGreenEthernet','PowerSavingMode','GigaLite','AutoDisableGigabit','ULPMode')
            Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
                foreach ($p in $props) {
                    Set-NetAdapterAdvancedProperty -Name $_.Name -RegistryKeyword $p -RegistryValue 0 -NoRestart -ErrorAction SilentlyContinue
                }
            }";
        var nicRes = CommandRunner.RunPowerShell(nicScript, 20000);
        log(nicRes.Success
            ? Localizer.T("NIC-Energiesparfunktionen deaktiviert.", "NIC power-saving features disabled.")
            : Localizer.T($"NIC-Warnung: {nicRes.StdErr}".Trim(), $"NIC warning: {nicRes.StdErr}".Trim()));
        if (!nicRes.Success) allOk = false;

        // 6. NVIDIA GPU: Power Management Mode = Prefer Max Performance (1)
        if (hw.IsNvidia)
        {
            if (!NvidiaNipService.ApplyPowerModeOnly(preferMaxPerformance: true, log))
            {
                allOk = false;
            }
        }

        PowerPlanManagerService.InvalidateCache();
        log(allOk
            ? Localizer.T(
                "=== Gaming-Power-Modus vollständig aktiviert ===",
                "=== Gaming power mode enabled ===")
            : Localizer.T(
                "=== Gaming-Power-Modus mit Warnungen aktiviert (siehe oben) ===",
                "=== Gaming power mode enabled with warnings (see above) ==="));
        return allOk;
    }
}

