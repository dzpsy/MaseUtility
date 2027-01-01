using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public sealed class SnapshotNipState
{
    public NipSyncMode SyncMode { get; set; } = NipSyncMode.GSyncReflexOptimal;
    public NipFpsCapMode FpsCapMode { get; set; } = NipFpsCapMode.AutoMonitorMinus3;
    public int CustomFpsCap { get; set; } = 237;
    public bool GlobalReBarEnabled { get; set; } = true;
    public bool DlssLodClamp { get; set; } = true;
    public bool TextureQualityBalanced { get; set; }
    public bool PowerMaxPerf { get; set; } = true;
}

public sealed class SystemSnapshot
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Name { get; set; } = string.Empty;
    public string TriggerKind { get; set; } = "Manual"; // "Auto" | "Manual"
    public string ActivePowerPlanGuid { get; set; } = string.Empty;
    public string ActivePowerPlanName { get; set; } = string.Empty;
    public int Win32PrioritySeparation { get; set; } = 2;
    public SnapshotNipState NipOptions { get; set; } = new();
    public Dictionary<string, bool> TweakStates { get; set; } = [];

    [JsonIgnore]
    public string TimestampText => CreatedAtUtc.ToLocalTime().ToString("dd.MM.yyyy · HH:mm:ss");

    [JsonIgnore]
    public string TriggerBadge => string.Equals(TriggerKind, "Auto", StringComparison.OrdinalIgnoreCase)
        ? Localizer.T("AUTO-BACKUP", "AUTO BACKUP")
        : Localizer.T("MANUELL", "MANUAL");

    [JsonIgnore]
    public string TriggerColorHex => string.Equals(TriggerKind, "Auto", StringComparison.OrdinalIgnoreCase)
        ? "#60A5FA"
        : "#34D399";

    [JsonIgnore]
    public string TriggerBgHex => string.Equals(TriggerKind, "Auto", StringComparison.OrdinalIgnoreCase)
        ? "#11223A"
        : "#0F2F28";

    [JsonIgnore]
    public string SummaryLine
    {
        get
        {
            int activeCount = TweakStates.Values.Count(v => v);
            var plan = string.IsNullOrWhiteSpace(ActivePowerPlanName)
                ? Localizer.T("Unbekannt", "Unknown")
                : ActivePowerPlanName;
            return Localizer.T(
                $"{activeCount}/{TweakStates.Count} Tweaks aktiv · Plan: {plan} · Win32: 0x{Win32PrioritySeparation:X2}",
                $"{activeCount}/{TweakStates.Count} tweaks active · Plan: {plan} · Win32: 0x{Win32PrioritySeparation:X2}");
        }
    }
}

public sealed record SnapshotDiffResult(
    List<(TweakItem Tweak, bool TargetEnabled)> TweakChanges,
    bool PowerPlanDiffers,
    bool Win32Differs);

public static class SnapshotTimelineService
{
    public const int MaxSnapshots = 25;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string SnapshotsFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Win11GamingOptimizer",
        "Snapshots",
        "snapshots.json");

    public static List<SystemSnapshot> LoadSnapshots(string? path = null)
    {
        var file = path ?? SnapshotsFilePath;
        try
        {
            if (File.Exists(file))
            {
                var json = File.ReadAllText(file);
                var list = JsonSerializer.Deserialize<List<SystemSnapshot>>(json, JsonOpts);
                if (list != null)
                {
                    return list
                        .OrderByDescending(s => s.CreatedAtUtc)
                        .Take(MaxSnapshots)
                        .ToList();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SnapshotTimelineService] LoadSnapshots failed: {ex.Message}");
        }

        return [];
    }

    public static void SaveSnapshots(List<SystemSnapshot> list, string? path = null)
    {
        var file = path ?? SnapshotsFilePath;
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var pruned = list
            .OrderByDescending(s => s.CreatedAtUtc)
            .Take(MaxSnapshots)
            .ToList();

        var json = JsonSerializer.Serialize(pruned, JsonOpts);
        AtomicFileHelper.WriteAllText(file, json);
    }

    public static SystemSnapshot CaptureSnapshot(
        string name,
        string triggerKind,
        IEnumerable<TweakItem> tweaks,
        string activePlanGuid,
        string activePlanName,
        int win32Priority,
        NvidiaProfileOptions nip)
    {
        var states = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var t in tweaks)
        {
            states[t.Id] = t.SystemState ?? t.IsEnabled;
        }

        return new SystemSnapshot
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            CreatedAtUtc = DateTime.UtcNow,
            Name = string.IsNullOrWhiteSpace(name)
                ? Localizer.T("Snapshot", "Snapshot")
                : name.Trim(),
            TriggerKind = string.Equals(triggerKind, "Auto", StringComparison.OrdinalIgnoreCase)
                ? "Auto"
                : "Manual",
            ActivePowerPlanGuid = activePlanGuid?.Trim().ToLowerInvariant() ?? string.Empty,
            ActivePowerPlanName = activePlanName?.Trim() ?? string.Empty,
            Win32PrioritySeparation = win32Priority,
            NipOptions = new SnapshotNipState
            {
                SyncMode = nip.SyncMode,
                FpsCapMode = nip.FpsCapMode,
                CustomFpsCap = nip.CustomFpsCap,
                GlobalReBarEnabled = nip.GlobalReBarEnabled,
                DlssLodClamp = nip.DlssLodClamp,
                TextureQualityBalanced = nip.TextureQualityBalanced,
                PowerMaxPerf = nip.PowerMaxPerf
            },
            TweakStates = states
        };
    }

    public static List<SystemSnapshot> AddAndPrune(
        IEnumerable<SystemSnapshot> existing,
        SystemSnapshot added,
        int maxCount = MaxSnapshots)
    {
        int cap = Math.Max(1, maxCount);
        var combined = new List<SystemSnapshot> { added };
        combined.AddRange(existing.Where(s => !string.Equals(s.Id, added.Id, StringComparison.Ordinal)));
        return combined
            .OrderByDescending(s => s.CreatedAtUtc)
            .Take(cap)
            .ToList();
    }

    public static SnapshotDiffResult ComputeDiff(
        SystemSnapshot snapshot,
        IEnumerable<TweakItem> currentTweaks,
        string currentPlanGuid,
        int currentWin32)
    {
        var changes = new List<(TweakItem Tweak, bool TargetEnabled)>();
        foreach (var t in currentTweaks)
        {
            if (!snapshot.TweakStates.TryGetValue(t.Id, out bool targetEnabled))
                continue;

            bool currentState = t.SystemState ?? t.IsEnabled;
            if (currentState != targetEnabled)
            {
                changes.Add((t, targetEnabled));
            }
        }

        bool planDiffers = !string.IsNullOrWhiteSpace(snapshot.ActivePowerPlanGuid)
                           && Guid.TryParse(snapshot.ActivePowerPlanGuid, out _)
                           && !string.Equals(
                               snapshot.ActivePowerPlanGuid.Trim(),
                               (currentPlanGuid ?? string.Empty).Trim(),
                               StringComparison.OrdinalIgnoreCase);

        bool win32Differs = snapshot.Win32PrioritySeparation != currentWin32;

        return new SnapshotDiffResult(changes, planDiffers, win32Differs);
    }
}

