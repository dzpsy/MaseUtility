using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Win11GamingOptimizer.Services;

public sealed class AutoGameEntry
{
    public string ProcessName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public int? VibrancePercent { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string VibranceChipText => VibrancePercent.HasValue
        ? $"Vibrance {VibrancePercent.Value}%"
        : Localizer.T("Vibrance: Std", "Vibrance: Default");
}

public sealed class AutoGameModeConfig
{
    public bool Enabled { get; set; }
    public bool RestoreEcoOnExit { get; set; } = true;
    public bool PurgeStandbyOnLaunch { get; set; } = true;
    public bool StopNvidiaAppOnLaunch { get; set; }
    public bool RestartNvidiaAppOnExit { get; set; }
    public bool AutoVibranceEnabled { get; set; }
    public int DesktopVibrancePercent { get; set; } = 50;
    public int GamingVibrancePercent { get; set; } = 75;
    public bool VibranceAllDisplays { get; set; }
    public string GamingPlanGuid { get; set; } = PowerProfileService.BalancedGuid;
    public string IdlePlanGuid { get; set; } = PowerProfileService.PowerSaverGuid;
    public List<AutoGameEntry> Games { get; set; } = [];
}

public static partial class AutoGameModeService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> BlockedSystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "maseutility.exe",
        "explorer.exe",
        "dwm.exe",
        "csrss.exe",
        "lsass.exe",
        "winlogon.exe",
        "wininit.exe",
        "services.exe",
        "smss.exe",
        "svchost.exe",
        "system.exe",
        "idle.exe",
        "registry.exe",
        "memory compression.exe",
        "sihost.exe",
        "taskmgr.exe",
        "conhost.exe",
        "cmd.exe",
        "powershell.exe",
        "pwsh.exe",
        "searchhost.exe",
        "startmenuexperiencehost.exe",
        "shellexperiencehost.exe",
        "runtimebroker.exe",
        "applicationframehost.exe",
        "textinputhost.exe",
        "ctfmon.exe",
        "fontdrvhost.exe",
        "spoolsv.exe",
        "audiodg.exe",
        "msmpeng.exe",
        "nissrv.exe",
        "securityhealthservice.exe",
        "taskhostw.exe",
        "dllhost.exe",
        "wmiprvse.exe",
        "ntoskrnl.exe",
        "mmc.exe",
        "regedit.exe",
        "msiexec.exe",
        "consent.exe"
    };

    public static IReadOnlyList<AutoGameEntry> PopularGames { get; } =
    [
        new AutoGameEntry { ProcessName = "cs2.exe", DisplayName = "Counter-Strike 2" },
        new AutoGameEntry { ProcessName = "VALORANT-Win64-Shipping.exe", DisplayName = "VALORANT" },
        new AutoGameEntry { ProcessName = "FortniteClient-Win64-Shipping.exe", DisplayName = "Fortnite" },
        new AutoGameEntry { ProcessName = "r5apex.exe", DisplayName = "Apex Legends" },
        new AutoGameEntry { ProcessName = "cod.exe", DisplayName = "Call of Duty" },
        new AutoGameEntry { ProcessName = "Cyberpunk2077.exe", DisplayName = "Cyberpunk 2077" }
    ];

    public static string ConfigFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Win11GamingOptimizer",
        "auto_game_mode.json");

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})")]
    private static partial Regex GuidRegex();

    public static AutoGameModeConfig LoadConfig(string? path = null)
    {
        var file = path ?? ConfigFilePath;
        try
        {
            if (File.Exists(file))
            {
                var json = File.ReadAllText(file);
                var cfg = JsonSerializer.Deserialize<AutoGameModeConfig>(json, JsonOpts);
                if (cfg != null)
                {
                    cfg.Games ??= [];
                    cfg.DesktopVibrancePercent = NvidiaVibranceService.ClampPercent(cfg.DesktopVibrancePercent);
                    cfg.GamingVibrancePercent = NvidiaVibranceService.ClampPercent(cfg.GamingVibrancePercent);
                    foreach (var g in cfg.Games)
                    {
                        if (g.VibrancePercent.HasValue)
                            g.VibrancePercent = NvidiaVibranceService.ClampPercent(g.VibrancePercent.Value);
                    }
                    if (!Guid.TryParse(cfg.GamingPlanGuid, out _))
                        cfg.GamingPlanGuid = PowerProfileService.BalancedGuid;
                    if (!Guid.TryParse(cfg.IdlePlanGuid, out _))
                        cfg.IdlePlanGuid = PowerProfileService.PowerSaverGuid;
                    return cfg;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AutoGameModeService] LoadConfig failed: {ex.Message}");
        }

        return new AutoGameModeConfig();
    }

    public static void SaveConfig(AutoGameModeConfig cfg, string? path = null)
    {
        var file = path ?? ConfigFilePath;
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(cfg, JsonOpts);
        AtomicFileHelper.WriteAllText(file, json);
    }

    public static string NormalizeProcessName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var trimmed = raw.Trim().Trim('"', '\'');
        if (trimmed.Length == 0)
            return string.Empty;

        string fileName;
        try
        {
            fileName = Path.GetFileName(trimmed);
        }
        catch
        {
            return string.Empty;
        }

        if (string.IsNullOrWhiteSpace(fileName))
            return string.Empty;

        // Strip trailing spaces or invalid chars
        if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return string.Empty;

        if (!fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            fileName += ".exe";

        if (fileName.Length <= 4)
            return string.Empty;

        if (BlockedSystemProcesses.Contains(fileName))
            return string.Empty;

        return fileName;
    }

    public static int ResolveGameVibrance(AutoGameModeConfig cfg, AutoGameEntry? game) =>
        NvidiaVibranceService.ClampPercent(game?.VibrancePercent ?? cfg.GamingVibrancePercent);

    public static int? CyclePerGameVibrance(int? current) => current switch
    {
        null => 65,
        65 => 75,
        75 => 80,
        80 => 85,
        85 => 90,
        90 => 100,
        100 => 50,
        50 => null,
        _ => null
    };

    public static AutoGameEntry? FindRunningWatchedGame(
        IEnumerable<AutoGameEntry> games,
        IEnumerable<string> runningNames)
    {
        var runningSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in runningNames)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var clean = name.Trim();
            runningSet.Add(clean);
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                runningSet.Add(clean[..^4]);
            else
                runningSet.Add(clean + ".exe");
        }

        foreach (var game in games)
        {
            if (!game.Enabled || string.IsNullOrWhiteSpace(game.ProcessName))
                continue;

            var target = game.ProcessName.Trim();
            var targetNoExt = target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? target[..^4]
                : target;

            if (runningSet.Contains(target) || runningSet.Contains(targetNoExt))
                return game;
        }

        return null;
    }

    /// <summary>
    /// Anti-cheat safe process listing: only reads ProcessName from Process.GetProcesses().
    /// Never opens process handles, never reads memory, never injects.
    /// </summary>
    public static HashSet<string> GetRunningProcessNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Process[] procs;
        try
        {
            procs = Process.GetProcesses();
        }
        catch
        {
            return names;
        }

        foreach (var p in procs)
        {
            try
            {
                var name = p.ProcessName;
                if (!string.IsNullOrWhiteSpace(name))
                    names.Add(name + ".exe");
            }
            catch
            {
                // Process exited or denied
            }
            finally
            {
                try { p.Dispose(); } catch { }
            }
        }

        return names;
    }

    public static List<string> GetRunningCandidateExecutables()
    {
        return GetRunningProcessNames()
            .Select(NormalizeProcessName)
            .Where(n => !string.IsNullOrEmpty(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string GetActivePowerPlanGuid()
    {
        try
        {
            var res = CommandRunner.Run("powercfg.exe", "/getactivescheme", 10000);
            if (!res.Success || string.IsNullOrWhiteSpace(res.StdOut))
                return string.Empty;

            var m = GuidRegex().Match(res.StdOut);
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static bool ActivatePowerPlanGuid(string guid, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(guid) || !Guid.TryParse(guid, out var parsed))
        {
            log?.Invoke(Localizer.T(
                $"Auto-Game-Mode: Ungültige Energieplan-GUID übersprungen: '{guid}'.",
                $"Auto Game Mode: Skipped invalid power plan GUID: '{guid}'."));
            return false;
        }

        var normalized = parsed.ToString("D").ToLowerInvariant();
        var res = CommandRunner.Run("powercfg.exe", $"/setactive {normalized}", 10000);
        if (res.Success)
        {
            PowerPlanManagerService.InvalidateCache();
            log?.Invoke(Localizer.T(
                $"Auto-Game-Mode: Energieplan umgeschaltet auf {normalized}.",
                $"Auto Game Mode: Switched power plan to {normalized}."));
            return true;
        }

        log?.Invoke(Localizer.T(
            $"Auto-Game-Mode: Energieplan-Wechsel fehlgeschlagen ({normalized}): {res.StdErr} {res.StdOut}".Trim(),
            $"Auto Game Mode: Failed to switch power plan ({normalized}): {res.StdErr} {res.StdOut}".Trim()));
        return false;
    }
}

