using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Win11GamingOptimizer.Services;

public sealed class DetectedInstalledGame
{
    public string DisplayName { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;
    public string Launcher { get; set; } = string.Empty;
    public string InstallDir { get; set; } = string.Empty;
    public string ChipLabel => $"+ {DisplayName} ({Launcher})";
}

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

    // ==================== INSTALLED GAMES DETECTOR (READ-ONLY) ====================
    private static readonly string[] IgnoredExeSubstrings =
    [
        "crash", "unins", "setup", "redist", "vcredist", "dxsetup", "ue4prereq", "ueprereq",
        "easyanticheat", "battleye", "beservice", "updater", "launcher", "helper", "webhelper",
        "cef", "server", "editor", "tool", "config", "modmanager", "report", "benchmark",
        "cleanup", "bootstrap", "riotclient", "epicwebhelper"
    ];

    private static readonly string[] IgnoredGameNames =
    [
        "Steamworks Common Redistributables",
        "Proton ",
        "Steam Linux Runtime",
        "Wallpaper Engine",
        "Unreal Engine",
        "DirectX"
    ];

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex SteamPathVdfRegex();

    [GeneratedRegex("\"name\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex SteamNameAcfRegex();

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex SteamInstallDirAcfRegex();

    public static List<string> ParseSteamLibraryPaths(string? vdfContent)
    {
        var paths = new List<string>();
        if (string.IsNullOrWhiteSpace(vdfContent)) return paths;

        foreach (Match m in SteamPathVdfRegex().Matches(vdfContent))
        {
            var raw = m.Groups[1].Value.Replace(@"\\", @"\").Trim();
            if (!string.IsNullOrWhiteSpace(raw) && !paths.Contains(raw, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(raw);
            }
        }
        return paths;
    }

    public static string? PickBestGameExecutable(
        IEnumerable<(string FullPath, long SizeBytes)> candidates,
        string gameName)
    {
        var nameTokens = Regex.Split(gameName ?? string.Empty, @"[^A-Za-z0-9]+")
            .Where(t => t.Length >= 3)
            .ToArray();

        string? bestExe = null;
        int bestScore = int.MinValue;
        long bestSize = -1;

        foreach (var (fullPath, sizeBytes) in candidates)
        {
            if (string.IsNullOrWhiteSpace(fullPath) || sizeBytes < 200_000)
                continue;

            var fileName = Path.GetFileName(fullPath);
            if (!fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                continue;

            var lower = fileName.ToLowerInvariant();
            if (IgnoredExeSubstrings.Any(s => lower.Contains(s, StringComparison.Ordinal)))
                continue;

            var normalized = NormalizeProcessName(fileName);
            if (string.IsNullOrEmpty(normalized))
                continue;

            int score = 0;
            if (lower.EndsWith("-win64-shipping.exe", StringComparison.Ordinal))
                score += 60;

            var baseName = Path.GetFileNameWithoutExtension(lower);
            if (nameTokens.Any(t => baseName.Contains(t, StringComparison.OrdinalIgnoreCase)))
                score += 40;

            int depth = fullPath.Count(c => c is '\\' or '/');
            score -= Math.Min(depth, 10) * 2;

            if (sizeBytes > 10_000_000) score += 15;
            else if (sizeBytes > 2_000_000) score += 8;

            if (score > bestScore || (score == bestScore && sizeBytes > bestSize))
            {
                bestScore = score;
                bestSize = sizeBytes;
                bestExe = normalized;
            }
        }

        return bestExe;
    }

    private static List<(string FullPath, long SizeBytes)> EnumerateCandidateExes(string rootDir, int maxDepth = 3, int maxFiles = 120)
    {
        var results = new List<(string FullPath, long SizeBytes)>();
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir))
            return results;

        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((rootDir, 0));

        while (queue.Count > 0 && results.Count < maxFiles)
        {
            var (dir, depth) = queue.Dequeue();
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*.exe"))
                {
                    if (results.Count >= maxFiles) break;
                    try
                    {
                        var info = new FileInfo(file);
                        results.Add((file, info.Length));
                    }
                    catch { }
                }

                if (depth < maxDepth)
                {
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        var subName = Path.GetFileName(sub);
                        if (subName.StartsWith("_", StringComparison.Ordinal)
                            || subName.Contains("Redist", StringComparison.OrdinalIgnoreCase)
                            || subName.Contains("Crash", StringComparison.OrdinalIgnoreCase)
                            || subName.Contains("EasyAntiCheat", StringComparison.OrdinalIgnoreCase)
                            || subName.Contains("BattlEye", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        queue.Enqueue((sub, depth + 1));
                    }
                }
            }
            catch { }
        }

        return results;
    }

    public static List<DetectedInstalledGame> DetectInstalledGames(int maxResults = 32)
    {
        var found = new List<DetectedInstalledGame>();
        var seenExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string displayName, string exe, string launcher, string installDir)
        {
            var norm = NormalizeProcessName(exe);
            if (string.IsNullOrEmpty(norm) || !seenExes.Add(norm))
                return;

            found.Add(new DetectedInstalledGame
            {
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? Path.GetFileNameWithoutExtension(norm) : displayName.Trim(),
                ProcessName = norm,
                Launcher = launcher,
                InstallDir = installDir
            });
        }

        // 1. Steam
        try
        {
            var steamRoots = new List<string>();
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
            {
                var regPath = key?.GetValue("SteamPath")?.ToString();
                if (!string.IsNullOrWhiteSpace(regPath))
                    steamRoots.Add(regPath.Replace('/', '\\'));
            }
            var defaultSteam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            if (!steamRoots.Contains(defaultSteam, StringComparer.OrdinalIgnoreCase))
                steamRoots.Add(defaultSteam);

            var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sr in steamRoots)
            {
                if (!Directory.Exists(sr)) continue;
                libraries.Add(sr);
                var vdfPath = Path.Combine(sr, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdfPath))
                {
                    foreach (var lib in ParseSteamLibraryPaths(File.ReadAllText(vdfPath)))
                    {
                        if (Directory.Exists(lib)) libraries.Add(lib);
                    }
                }
            }

            foreach (var lib in libraries)
            {
                var steamApps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(steamApps)) continue;

                foreach (var acf in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
                {
                    try
                    {
                        var text = File.ReadAllText(acf);
                        var nameMatch = SteamNameAcfRegex().Match(text);
                        var dirMatch = SteamInstallDirAcfRegex().Match(text);
                        if (!nameMatch.Success || !dirMatch.Success) continue;

                        var gameName = nameMatch.Groups[1].Value.Trim();
                        var installSub = dirMatch.Groups[1].Value.Trim();
                        if (IgnoredGameNames.Any(ig => gameName.Contains(ig, StringComparison.OrdinalIgnoreCase)))
                            continue;

                        var fullDir = Path.Combine(steamApps, "common", installSub);
                        if (!Directory.Exists(fullDir)) continue;

                        var best = PickBestGameExecutable(EnumerateCandidateExes(fullDir), gameName);
                        if (!string.IsNullOrEmpty(best))
                            TryAdd(gameName, best, "Steam", fullDir);
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AutoGameModeService] Steam scan failed: {ex.Message}");
        }

        // 2. Epic Games
        try
        {
            var epicManifests = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (Directory.Exists(epicManifests))
            {
                foreach (var itemFile in Directory.EnumerateFiles(epicManifests, "*.item"))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(itemFile));
                        var root = doc.RootElement;
                        var displayName = root.TryGetProperty("DisplayName", out var dn) ? dn.GetString() ?? "" : "";
                        var installLoc = root.TryGetProperty("InstallLocation", out var il) ? il.GetString() ?? "" : "";
                        var launchExe = root.TryGetProperty("LaunchExecutable", out var le) ? le.GetString() ?? "" : "";
                        if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(installLoc) || !Directory.Exists(installLoc))
                            continue;
                        if (IgnoredGameNames.Any(ig => displayName.Contains(ig, StringComparison.OrdinalIgnoreCase)))
                            continue;

                        var best = PickBestGameExecutable(EnumerateCandidateExes(installLoc), displayName)
                                   ?? NormalizeProcessName(launchExe);
                        if (!string.IsNullOrEmpty(best))
                            TryAdd(displayName, best, "Epic", installLoc);
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AutoGameModeService] Epic scan failed: {ex.Message}");
        }

        // 3. Riot Games
        try
        {
            var riotRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                var candidate = Path.Combine(d.RootDirectory.FullName, "Riot Games");
                if (Directory.Exists(candidate)) riotRoots.Add(candidate);
            }

            var installsJson = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Riot Games", "RiotClientInstalls.json");
            if (File.Exists(installsJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(installsJson));
                    if (doc.RootElement.TryGetProperty("associated_client", out var assoc) && assoc.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in assoc.EnumerateObject())
                        {
                            var p = prop.Name.Replace('/', '\\');
                            var parent = Path.GetDirectoryName(p.TrimEnd('\\'));
                            if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
                                riotRoots.Add(parent);
                        }
                    }
                }
                catch { }
            }

            (string Name, string RelExe)[] riotGames =
            [
                ("VALORANT", @"VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe"),
                ("League of Legends", @"League of Legends\Game\League of Legends.exe"),
                ("Legends of Runeterra", @"LoR\live\Game\LoR.exe")
            ];

            foreach (var rr in riotRoots)
            {
                foreach (var (name, rel) in riotGames)
                {
                    var full = Path.Combine(rr, rel);
                    if (File.Exists(full))
                    {
                        TryAdd(name, Path.GetFileName(full), "Riot", Path.GetDirectoryName(full) ?? rr);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AutoGameModeService] Riot scan failed: {ex.Message}");
        }

        return found
            .OrderBy(g => g.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();
    }
}

