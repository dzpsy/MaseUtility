using System.IO;
using System.Text.RegularExpressions;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static partial class PowerPlanManagerService
{
    private const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    private static readonly HashSet<string> BuiltInProtectedGuids = new(StringComparer.OrdinalIgnoreCase)
    {
        "381b4222-f694-41f0-9685-ff5bb260df2e", // Balanced
        "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", // High Performance
        "a1841308-3541-4fab-bc81-f71556f20b4a"  // Power Saver
    };

    private const string SubProcessor = "54533251-82be-4824-96c1-47b60b740d00";
    private const string SubPciExpress = "501a4d13-42af-4429-9fd1-a8218c268e20";
    private const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3";
    private const string SubDisk = "0012ee47-9041-4b5d-9b77-535fba8b1442";

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\((.+)\)\s*(\*)?\s*$")]
    private static partial Regex PowerPlanLineRegex();

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})")]
    private static partial Regex GuidRegex();

    private static readonly object CacheLock = new();
    private static List<PowerPlanItem>? _cachedPlans;
    private static DateTime _cacheExpiresUtc = DateTime.MinValue;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(4);

    public static void InvalidateCache()
    {
        lock (CacheLock)
        {
            _cachedPlans = null;
            _cacheExpiresUtc = DateTime.MinValue;
        }
    }

    public static PowerPlanItem? GetActivePlan(bool forceRefresh = false)
        => GetInstalledPlans(forceRefresh).FirstOrDefault(p => p.IsActive);

    public static List<PowerPlanItem> GetInstalledPlans() => GetInstalledPlans(forceRefresh: false);

    public static List<PowerPlanItem> GetInstalledPlans(bool forceRefresh)
    {
        if (!forceRefresh)
        {
            lock (CacheLock)
            {
                if (_cachedPlans != null && DateTime.UtcNow < _cacheExpiresUtc)
                {
                    return _cachedPlans.ToList();
                }
            }
        }

        var list = new List<PowerPlanItem>();
        var res = CommandRunner.Run("powercfg.exe", "/list", 10000);
        if (!res.Success || string.IsNullOrWhiteSpace(res.StdOut))
            return list;

        foreach (var rawLine in res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var m = PowerPlanLineRegex().Match(rawLine);
            if (!m.Success) continue;

            var guid = m.Groups[1].Value.ToLowerInvariant();
            var name = m.Groups[2].Value.Trim()
                .Replace("H\uFFFDchstleistung", "Höchstleistung", StringComparison.OrdinalIgnoreCase);
            if (name.Contains('\uFFFD'))
            {
                name = guid switch
                {
                    "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c" => "Höchstleistung",
                    _ => name.Replace('\uFFFD', 'ö')
                };
            }
            bool isActive = m.Groups[3].Success && m.Groups[3].Value == "*";

            list.Add(new PowerPlanItem
            {
                Guid = guid,
                Name = name,
                IsActive = isActive,
                IsBuiltInProtected = BuiltInProtectedGuids.Contains(guid)
            });
        }

        var sorted = list
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        lock (CacheLock)
        {
            _cachedPlans = sorted;
            _cacheExpiresUtc = DateTime.UtcNow.Add(CacheTtl);
        }

        return sorted.ToList();
    }

    public static bool ActivatePlan(string guid, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(guid) || !Guid.TryParse(guid, out var parsed))
        {
            log?.Invoke(Localizer.T(
                $"Ungültige Energieplan-GUID blockiert: '{guid}'",
                $"Blocked invalid power plan GUID: '{guid}'"));
            return false;
        }
        var normalized = parsed.ToString("D").ToLowerInvariant();
        var res = CommandRunner.Run("powercfg.exe", $"/setactive {normalized}", 10000);
        if (res.Success)
        {
            InvalidateCache();
            log?.Invoke(Localizer.T($"Energieplan aktiviert: {normalized}", $"Power plan activated: {normalized}"));
        }
        else
            log?.Invoke(Localizer.T(
                $"Energieplan-Aktivierung fehlgeschlagen ({normalized}): {res.StdErr} {res.StdOut}".Trim(),
                $"Failed to activate power plan ({normalized}): {res.StdErr} {res.StdOut}".Trim()));
        return res.Success;
    }

    public static (bool Success, string Message) DeletePlan(PowerPlanItem plan, Action<string>? log = null)
    {
        if (plan.IsActive)
            return (false, Localizer.T(
                "Der aktuell aktive Energieplan kann nicht gelöscht werden. Aktiviere zuerst einen anderen Plan.",
                "Cannot delete the active power plan. Activate another plan first."));

        if (!Guid.TryParse(plan.Guid, out var parsed))
            return (false, Localizer.T(
                $"Ungültige Energieplan-GUID blockiert: '{plan.Guid}'",
                $"Blocked invalid power plan GUID: '{plan.Guid}'"));

        var normalized = parsed.ToString("D").ToLowerInvariant();
        if (plan.IsBuiltInProtected || BuiltInProtectedGuids.Contains(normalized))
            return (false, Localizer.T(
                "Standard-Energiepläne von Windows sind geschützt und können nicht gelöscht werden.",
                "Built-in Windows power plans are protected and cannot be deleted."));

        var res = CommandRunner.Run("powercfg.exe", $"/delete {normalized}", 10000);
        if (res.Success)
        {
            InvalidateCache();
            var msg = Localizer.T(
                $"Energieplan gelöscht: {plan.Name} ({plan.Guid})",
                $"Power plan deleted: {plan.Name} ({plan.Guid})");
            log?.Invoke(msg);
            return (true, msg);
        }

        var err = Localizer.T(
            $"Fehler beim Löschen von '{plan.Name}': {res.StdErr} {res.StdOut}".Trim(),
            $"Failed to delete '{plan.Name}': {res.StdErr} {res.StdOut}".Trim());
        log?.Invoke(err);
        return (false, err);
    }

    public static (bool Success, string? ImportedGuid, string Message) ImportPowFile(string powFilePath, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(powFilePath) || !File.Exists(powFilePath))
            return (false, null, Localizer.T(
                "Die ausgewählte .pow-Datei existiert nicht.",
                "The selected .pow file does not exist."));

        var res = CommandRunner.Run("powercfg.exe", $"/import \"{powFilePath}\"", 15000);
        var combined = $"{res.StdOut} {res.StdErr}".Trim();
        if (res.Success)
        {
            InvalidateCache();
            var m = GuidRegex().Match(combined);
            var guid = m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
            var msg = Localizer.T(
                $"Energieplan importiert: {Path.GetFileName(powFilePath)}{(guid != null ? $" ({guid})" : "")}",
                $"Power plan imported: {Path.GetFileName(powFilePath)}{(guid != null ? $" ({guid})" : "")}");
            log?.Invoke(msg);
            return (true, guid, msg);
        }

        var err = Localizer.T(
            $".pow-Import fehlgeschlagen: {combined}",
            $".pow import failed: {combined}");
        log?.Invoke(err);
        return (false, null, err);
    }

    public static (bool Success, string Message) ExportPlanToPow(PowerPlanItem plan, string destFilePath, Action<string>? log = null)
    {
        if (!Guid.TryParse(plan.Guid, out var parsed))
            return (false, Localizer.T(
                $"Ungültige Energieplan-GUID blockiert: '{plan.Guid}'",
                $"Blocked invalid power plan GUID: '{plan.Guid}'"));

        var normalized = parsed.ToString("D").ToLowerInvariant();
        var res = CommandRunner.Run("powercfg.exe", $"/export \"{destFilePath}\" {normalized}", 15000);
        if (res.Success && File.Exists(destFilePath))
        {
            var msg = Localizer.T(
                $"Energieplan exportiert nach: {destFilePath}",
                $"Power plan exported to: {destFilePath}");
            log?.Invoke(msg);
            return (true, msg);
        }

        var err = Localizer.T(
            $"Export fehlgeschlagen: {res.StdErr} {res.StdOut}".Trim(),
            $"Export failed: {res.StdErr} {res.StdOut}".Trim());
        log?.Invoke(err);
        return (false, err);
    }

    public static (bool Success, string? NewGuid, string PlanName, string Message) CreateAndActivateCustomGamingPlan(
        HardwareInfo hw,
        Action<string>? log = null)
    {
        var dup = CommandRunner.Run("powercfg.exe", $"/duplicatescheme {BalancedGuid}", 10000);
        var m = GuidRegex().Match($"{dup.StdOut} {dup.StdErr}");
        if (!dup.Success || !m.Success)
        {
            var err = Localizer.T(
                $"Konnte Balanced-Basisplan nicht duplizieren: {dup.StdErr} {dup.StdOut}".Trim(),
                $"Could not duplicate the Balanced base plan: {dup.StdErr} {dup.StdOut}".Trim());
            log?.Invoke(err);
            return (false, null, string.Empty, err);
        }

        var newGuid = m.Groups[1].Value.ToLowerInvariant();
        string planName = hw.IsIntelHybrid
            ? "Mase Utility Gaming (Hybrid)"
            : hw.IsAmdX3D
                ? "Mase Utility Gaming (X3D)"
                : "Mase Utility Gaming";

        string desc = hw.IsIntelHybrid
            ? Localizer.T(
                "Optimiert fuer Intel P-/E-Cores (Thread Director aktiv, 5% Min / 15ms / P-Core Hetero=2 / ASPM=0 / NVMe=0)",
                "Tuned for Intel P-/E-cores (Thread Director on, 5% min / 15ms / P-core hetero=2 / ASPM=0 / NVMe=0)")
            : hw.IsAmdX3D
                ? Localizer.T(
                    "Optimiert fuer AMD 3D V-Cache (Core Parking unangetastet, 5% Min / 15ms / ASPM=0 / NVMe=0)",
                    "Tuned for AMD 3D V-Cache (core parking untouched, 5% min / 15ms / ASPM=0 / NVMe=0)")
                : Localizer.T(
                    "Balanced-Basis mit 5% Min / 15ms / Core Parking 100% / ASPM=0 / USB=0 / NVMe=0",
                    "Balanced base with 5% min / 15ms / core parking 100% / ASPM=0 / USB=0 / NVMe=0");

        CommandRunner.Run("powercfg.exe", $"/changename {newGuid} \"{planName}\" \"{desc}\"", 10000);

        void SetAc(string sub, string setting, int value) =>
            CommandRunner.Run("powercfg.exe", $"/setacvalueindex {newGuid} {sub} {setting} {value}", 10000);

        // I/O & Latency
        SetAc(SubPciExpress, "ee12f906-d277-404b-b6da-e5fa1a576df5", 0); // PCIe ASPM = Off
        SetAc(SubUsb, "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0);        // USB Selective Suspend = Off
        SetAc(SubDisk, "d639518a-e56d-4345-8af2-b9f32fb26109", 0);       // NVMe Primary Idle Timeout = 0 ms
        SetAc(SubDisk, "0b2d69d7-a2a1-449c-9680-f91c70521c60", 0);       // NVMe Primary Latency Tolerance = 0
        SetAc(SubDisk, "6738e2c4-e8a5-4a42-b16a-e040e769756e", 0);       // Turn Off Hard Disk = Never

        // CPU Responsiveness (cool at idle, max turbo in 15ms under load!)
        SetAc(SubProcessor, "893dee8e-2bef-41e0-89c6-b55d0929964c", 5);  // Min Processor State = 5%
        SetAc(SubProcessor, "bc5038f7-23e0-4960-96da-33abaf5935ec", 100);// Max Processor State = 100%
        SetAc(SubProcessor, "5d76a2ca-e8c0-402f-a133-2158492d58ad", 0);  // Idle Disable = 0 (C-States ON)
        SetAc(SubProcessor, "4d2b0152-7d5c-498b-88e2-34345392a2c5", 15); // Perf Time Check Interval = 15 ms
        SetAc(SubProcessor, "36687f9e-e3a5-4dbf-b1dc-15eb381c50a3", 0);  // EPP = 0 (max performance preference)
        SetAc(SubProcessor, "be337238-0d82-4146-a960-4f3749d470c7", 2);  // Boost Mode = Aggressive
        SetAc(SubProcessor, "94d3a615-a899-4ac5-ae2b-e4d8f634367f", 1);  // System Cooling = Active

        // Hybrid / Core Parking (NEVER touch Core Parking on AMD X3D!)
        if (!hw.IsAmdX3D)
        {
            SetAc(SubProcessor, "0cc5b647-c1df-4637-891a-dec35c318583", 100); // Min Cores Unparked = 100%
            SetAc(SubProcessor, "0cc5b647-c1df-4637-891a-dec35c318584", 100); // Min Cores Class1 (P-Cores) = 100%
            SetAc(SubProcessor, "93b8b6dc-0698-4d1c-9ee4-0644e900c85d", 2);   // Hetero Thread Scheduling = Prefer Performant
            SetAc(SubProcessor, "bae08b81-2d5e-4688-ad6a-132433566544", 2);   // Hetero Short-Running = Prefer Performant
        }

        bool activated = ActivatePlan(newGuid, log);
        if (activated) InvalidateCache();
        var msg = activated
            ? Localizer.T(
                $"Eigener Gaming-Plan '{planName}' erstellt & aktiviert ({newGuid}).",
                $"Custom gaming plan '{planName}' created and activated ({newGuid}).")
            : Localizer.T(
                $"Plan '{planName}' erstellt ({newGuid}), konnte aber nicht aktiviert werden.",
                $"Plan '{planName}' created ({newGuid}), but could not be activated.");
        log?.Invoke(msg);
        return (activated, newGuid, planName, msg);
    }
}

