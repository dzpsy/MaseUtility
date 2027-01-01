using System.IO;
using System.ServiceProcess;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static partial class TweakCatalogService
{
    private const string UltimatePowerGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    private const string BalancedPowerGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    private const string SubPciExpress = "501a4d13-42af-4429-9fd1-a8218c268e20";
    private const string GuidAspm = "ee12f906-d277-404b-b6da-e5fa1a576df5";
    private const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3";
    private const string GuidUsbSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
    private const string SubDisk = "0012ee47-9041-4b5d-9b77-535fba8b1442";
    private const string GuidDiskIdle = "6738e2c4-e8a5-4a42-b16a-e040e769756e";
    private const string GuidNvmeIdle = "d639518a-e56d-4345-8af2-b9f32fb26109";

    public static List<TweakItem> BuildCatalog(HardwareInfo hw)
    {
        return
        [
            ..BuildGamingAndGpuTweaks(hw),
            ..BuildCpuRamAndIoTweaks(hw),
            ..BuildDebloatAndExpertTweaks(hw)
        ];
    }

    private static bool? CheckPciMsiState(string wmiClass)
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher($"SELECT PNPDeviceID FROM {wmiClass}");
            int found = 0;
            int enabled = 0;
            foreach (System.Management.ManagementObject obj in searcher.Get())
            {
                var pnp = obj["PNPDeviceID"]?.ToString();
                if (string.IsNullOrEmpty(pnp) || !pnp.StartsWith(@"PCI\VEN_", StringComparison.OrdinalIgnoreCase))
                    continue;
                found++;
                var val = RegistryHelper.ReadDword(
                    RegistryHive.LocalMachine,
                    $@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties",
                    "MSISupported");
                if (val == 1) enabled++;
            }
            if (found == 0) return null;
            return enabled == found;
        }
        catch
        {
            return null;
        }
    }

    private static bool? CheckUsbMsiAndPowerState()
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher("SELECT PNPDeviceID FROM Win32_USBController");
            int found = 0;
            int optimized = 0;
            foreach (System.Management.ManagementObject obj in searcher.Get())
            {
                var pnp = obj["PNPDeviceID"]?.ToString();
                if (string.IsNullOrEmpty(pnp) || !pnp.StartsWith(@"PCI\VEN_", StringComparison.OrdinalIgnoreCase))
                    continue;
                found++;
                var msi = RegistryHelper.ReadDword(
                    RegistryHive.LocalMachine,
                    $@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties",
                    "MSISupported");
                var enhPm = RegistryHelper.ReadDword(
                    RegistryHive.LocalMachine,
                    $@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters",
                    "EnhancedPowerManagementEnabled");
                if (msi == 1 && (enhPm == null || enhPm == 0))
                    optimized++;
            }
            if (found == 0) return null;
            return optimized == found;
        }
        catch
        {
            return null;
        }
    }

    private static bool? CheckNicMsiAndPowerState()
    {
        try
        {
            var msiOk = CheckPciMsiState("Win32_NetworkAdapter");
            if (msiOk != true) return msiOk;

            // Check that no active physical NIC has *EEE or PowerSavingMode set to 1
            var res = CommandRunner.RunPowerShell(
                "$bad = Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Up' } | ForEach-Object { " +
                "Get-NetAdapterAdvancedProperty -Name $_.Name -RegistryKeyword '*EEE','EEE','PowerSavingMode' -ErrorAction SilentlyContinue | Where-Object { $_.RegistryValue -contains '1' } " +
                "}; if ($bad) { 'POWER_SAVING_ON' } else { 'OK' }",
                15000);
            if (!res.Success) return msiOk;
            return !res.StdOut.Contains("POWER_SAVING_ON", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return null;
        }
    }

    private static bool SetPciMsiState(string wmiClass, int value, Action<string> log)
    {
        var script = $@"
            Get-CimInstance {wmiClass} | Where-Object {{ $_.PNPDeviceID -like 'PCI\VEN_*' }} | ForEach-Object {{
                $p = ""HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.PNPDeviceID)\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties""
                New-Item -Path $p -Force | Out-Null
                Set-ItemProperty -Path $p -Name 'MSISupported' -Type DWord -Value {value}
            }}";
        var res = CommandRunner.RunPowerShell(script, 25000);
        log(res.Success
            ? Localizer.T($"{wmiClass} MSI-Mode auf {value} gesetzt (Neustart empfohlen).", $"{wmiClass} MSI mode set to {value} (reboot recommended).")
            : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
        return res.Success;
    }

    private static bool? CheckNvidiaDisablePstate()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var classKey = baseKey.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", false);
            if (classKey == null) return null;
            bool foundNvidia = false;
            foreach (var sub in classKey.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                using var sk = classKey.OpenSubKey(sub, false);
                var provider = sk?.GetValue("ProviderName")?.ToString() ?? "";
                if (!provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) continue;
                foundNvidia = true;
                var val = sk?.GetValue("DisableDynamicPstate");
                if (val is int i && i == 1) return true;
            }
            return foundNvidia ? false : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool SetNvidiaDisablePstate(bool disable, Action<string> log)
    {
        var action = disable
            ? "Set-ItemProperty -Path $_.PSPath -Name 'DisableDynamicPstate' -Type DWord -Value 1"
            : "Remove-ItemProperty -Path $_.PSPath -Name 'DisableDynamicPstate' -ErrorAction SilentlyContinue";
        var script = $@"
            Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{{4d36e968-e325-11ce-bfc1-08002be10318}}' -ErrorAction SilentlyContinue |
              Where-Object {{ $_.PSChildName -match '^\d{{4}}$' -and (Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue).ProviderName -like '*NVIDIA*' }} |
              ForEach-Object {{ {action} }}";
        var res = CommandRunner.RunPowerShell(script, 20000);
        log(res.Success
            ? (disable
                ? Localizer.T("NVIDIA DisableDynamicPstate=1 gesetzt (Neustart nötig).", "NVIDIA DisableDynamicPstate=1 applied (reboot required).")
                : Localizer.T("NVIDIA DisableDynamicPstate entfernt (Neustart nötig).", "NVIDIA DisableDynamicPstate removed (reboot required)."))
            : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
        return res.Success;
    }

    private static int? CheckPowerSettingAc(string subgroupGuid, string settingGuid)
    {
        try
        {
            var res = CommandRunner.Run("powercfg.exe", $"/q SCHEME_CURRENT {subgroupGuid} {settingGuid}", 10000);
            if (!res.Success) return null;
            foreach (var line in res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Contains("Current AC Power Setting Index:", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Aktueller Wechselstromindex:", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Index der aktuellen Wechselstrom", StringComparison.OrdinalIgnoreCase))
                {
                    var idx = line.LastIndexOf("0x", StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0)
                    {
                        var hex = line[(idx + 2)..].Trim();
                        if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var parsed))
                            return parsed;
                    }
                }
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsServiceDisabled(string serviceName)
    {
        try
        {
            var val = RegistryHelper.ReadDword(
                RegistryHive.LocalMachine,
                $@"SYSTEM\CurrentControlSet\Services\{serviceName}",
                "Start");
            return val == 4;
        }
        catch
        {
            return false;
        }
    }

    public static int ReadWin32PrioritySeparation()
    {
        try
        {
            return RegistryHelper.ReadDword(
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\PriorityControl",
                "Win32PrioritySeparation") ?? 2;
        }
        catch
        {
            return 2;
        }
    }

    public static bool WriteWin32PrioritySeparation(int value, Action<string> log)
    {
        int[] allowed = [2, 24, 26, 38, 42];
        if (!allowed.Contains(value))
        {
            log(Localizer.T(
                $"Ungültiger Win32PrioritySeparation-Wert blockiert: {value}.",
                $"Blocked invalid Win32PrioritySeparation value: {value}."));
            return false;
        }

        RegistryHelper.WriteDword(
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\PriorityControl",
            "Win32PrioritySeparation",
            value);
        log(Localizer.T(
            $"Win32PrioritySeparation auf 0x{value:X2} ({value}) gesetzt.",
            $"Win32PrioritySeparation set to 0x{value:X2} ({value})."));
        return true;
    }
}
