using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public sealed class ScanCachePayload
{
    public int CacheVersion { get; set; } = StartupScanCacheService.CurrentCacheVersion;
    public string AppVersion { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public DateTime BootTimeUtc { get; set; }
    public DateTime CachedAtUtc { get; set; }
    public HardwareInfo Hardware { get; set; } = new();
    public Dictionary<string, bool?> TweakStates { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public SynezRamScoreSnapshot SynezScore { get; set; } = new();
    public List<PowerPlanItem> PowerPlans { get; set; } = [];
    public List<StartupAppItem> StartupApps { get; set; } = [];
}

public static class StartupScanCacheService
{
    public const int CurrentCacheVersion = 3;
    public const int ExpectedTweakCount = 44;
    public const double MaxCacheAgeHours = 12.0;
    public const double BootTimeToleranceMinutes = 5.0;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DefaultCachePath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Win11GamingOptimizer");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "scan_cache.json");
        }
    }

    public static DateTime GetCurrentBootTimeUtc()
        => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);

    public static bool IsBootSessionMatch(DateTime cachedBootUtc, DateTime currentBootUtc)
        => Math.Abs((currentBootUtc - cachedBootUtc).TotalMinutes) <= BootTimeToleranceMinutes;

    public static bool TryLoadValidCache(out ScanCachePayload? payload, string? customPath = null)
    {
        payload = null;
        try
        {
            var path = customPath ?? DefaultCachePath;
            if (!File.Exists(path)) return false;

            var json = File.ReadAllText(path, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<ScanCachePayload>(json, JsonOptions);
            if (parsed == null) return false;
            if (parsed.CacheVersion != CurrentCacheVersion) return false;
            if (!string.Equals(parsed.AppVersion, UpdateService.CurrentVersion, StringComparison.Ordinal)) return false;
            if (!string.Equals(parsed.Language, Localizer.Code, StringComparison.OrdinalIgnoreCase)) return false;
            if (!IsBootSessionMatch(parsed.BootTimeUtc, GetCurrentBootTimeUtc())) return false;

            var ageHours = (DateTime.UtcNow - parsed.CachedAtUtc).TotalHours;
            if (ageHours < -0.5 || ageHours >= MaxCacheAgeHours) return false;

            if (parsed.Hardware == null || string.IsNullOrWhiteSpace(parsed.Hardware.OsCaption)) return false;
            if (parsed.TweakStates == null || parsed.TweakStates.Count != ExpectedTweakCount) return false;

            payload = parsed;
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[StartupScanCacheService] TryLoadValidCache failed: {ex.Message}");
            payload = null;
            return false;
        }
    }

    public static void SaveCache(
        HardwareInfo hw,
        IReadOnlyList<TweakItem> tweaks,
        SynezRamScoreSnapshot synez,
        List<PowerPlanItem> powerPlans,
        List<StartupAppItem> startupApps,
        string? customPath = null)
    {
        try
        {
            if (tweaks.Count != ExpectedTweakCount) return;

            var states = new Dictionary<string, bool?>(tweaks.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var t in tweaks)
            {
                states[t.Id] = t.SystemState;
            }

            var payload = new ScanCachePayload
            {
                CacheVersion = CurrentCacheVersion,
                AppVersion = UpdateService.CurrentVersion,
                Language = Localizer.Code,
                BootTimeUtc = GetCurrentBootTimeUtc(),
                CachedAtUtc = DateTime.UtcNow,
                Hardware = hw,
                TweakStates = states,
                SynezScore = synez,
                PowerPlans = powerPlans,
                StartupApps = startupApps
            };

            var path = customPath ?? DefaultCachePath;
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);

            var json = JsonSerializer.Serialize(payload, JsonOptions);
            AtomicFileHelper.WriteAllText(path, json, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[StartupScanCacheService] SaveCache failed: {ex.Message}");
        }
    }

    public static void InvalidateCache(string? customPath = null)
    {
        try
        {
            var path = customPath ?? DefaultCachePath;
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Non-fatal
        }
    }
}

