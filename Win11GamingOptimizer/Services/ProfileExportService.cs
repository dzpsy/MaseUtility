using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public sealed class MaseProfileNipDto
{
    public NipSyncMode SyncMode { get; set; } = NipSyncMode.GSyncReflexOptimal;
    public NipFpsCapMode FpsCapMode { get; set; } = NipFpsCapMode.AutoMonitorMinus3;
    public int CustomFpsCap { get; set; } = 237;
    public bool GlobalReBarEnabled { get; set; } = true;
    public bool DlssLodClamp { get; set; } = true;
    public bool TextureQualityBalanced { get; set; }
    public bool PowerMaxPerf { get; set; } = true;
}

public sealed class MaseUserProfile
{
    public int FormatVersion { get; set; } = 1;
    public string ProfileName { get; set; } = string.Empty;
    public DateTime ExportedAtUtc { get; set; }
    public string AppVersion { get; set; } = string.Empty;
    public string SourceHardwareSummary { get; set; } = string.Empty;
    public DeviceFormFactor FormFactor { get; set; } = DeviceFormFactor.Desktop;
    public PerformanceTier Tier { get; set; } = PerformanceTier.MidTier;
    public AppTheme Theme { get; set; } = AppTheme.StealthDark;
    public int IslcStandbyThresholdMb { get; set; } = 1024;
    public int IslcFreeThresholdMb { get; set; } = 1024;
    public MaseProfileNipDto Nip { get; set; } = new();
    public Dictionary<string, bool> Tweaks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ProfileImportResult
{
    public bool Success { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;
    public MaseUserProfile? Profile { get; init; }
    public Dictionary<string, bool> MatchedTweaks { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> UnknownTweakIds { get; init; } = [];
    public int ToEnableCount { get; init; }
    public int ToDisableCount { get; init; }
    public List<string> SafetyWarnings { get; init; } = [];
}

public static class ProfileExportService
{
    public const int CurrentFormatVersion = 1;
    public const long MaxProfileFileBytes = 512 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly string[] LowRamUnsafeTweakIds =
    [
        "memory_compression_off",
        "ram_page_combining_off",
        "ram_kernel_in_ram"
    ];

    private static readonly string[] LaptopUnsafeTweakIds =
    [
        "ram_hibernation_off",
        "global_timer_res",
        "nvme_idle_timeout",
        "power_throttling_off",
        "nvidia_disable_pstates"
    ];

    public static MaseUserProfile BuildProfile(
        string profileName,
        HardwareInfo hw,
        IReadOnlyList<TweakItem> tweaks,
        NvidiaProfileOptions nip,
        DeviceFormFactor formFactor,
        PerformanceTier tier,
        AppTheme theme,
        int islcStandbyMb,
        int islcFreeMb)
    {
        var tweakMap = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tweaks)
        {
            tweakMap[t.Id] = t.IsEnabled;
        }

        var cpuShort = string.IsNullOrWhiteSpace(hw.CpuName) ? "CPU" : hw.CpuName.Trim();
        var gpuShort = string.IsNullOrWhiteSpace(hw.GpuName) ? "GPU" : hw.GpuName.Trim();
        var ramShort = hw.RamTotalGb > 0 ? $"{hw.RamTotalGb:0.#} GB RAM" : "RAM unbekannt";
        var formShort = formFactor == DeviceFormFactor.Laptop ? "Laptop" : "Desktop";

        return new MaseUserProfile
        {
            FormatVersion = CurrentFormatVersion,
            ProfileName = string.IsNullOrWhiteSpace(profileName) ? $"Mase Profil ({Environment.MachineName})" : profileName.Trim(),
            ExportedAtUtc = DateTime.UtcNow,
            AppVersion = UpdateService.CurrentVersion,
            SourceHardwareSummary = $"{formShort} · {cpuShort} · {gpuShort} · {ramShort}",
            FormFactor = formFactor,
            Tier = tier,
            Theme = theme,
            IslcStandbyThresholdMb = Math.Clamp(islcStandbyMb, 256, 65536),
            IslcFreeThresholdMb = Math.Clamp(islcFreeMb, 64, 32768),
            Nip = new MaseProfileNipDto
            {
                SyncMode = nip.SyncMode,
                FpsCapMode = nip.FpsCapMode,
                CustomFpsCap = Math.Clamp(nip.CustomFpsCap, 30, 1000),
                GlobalReBarEnabled = nip.GlobalReBarEnabled,
                DlssLodClamp = nip.DlssLodClamp,
                TextureQualityBalanced = nip.TextureQualityBalanced,
                PowerMaxPerf = nip.PowerMaxPerf
            },
            Tweaks = tweakMap
        };
    }

    public static void ExportToFile(string filePath, MaseUserProfile profile)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(profile, JsonOptions);
        File.WriteAllText(filePath, json, Encoding.UTF8);
    }

    public static ProfileImportResult ImportFromFile(
        string filePath,
        IReadOnlyList<TweakItem> catalog,
        HardwareInfo targetHw)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return new ProfileImportResult
            {
                Success = false,
                ErrorMessage = "Die ausgewählte Profil-Datei wurde nicht gefunden."
            };
        }

        try
        {
            var info = new FileInfo(filePath);
            if (info.Length == 0)
            {
                return new ProfileImportResult
                {
                    Success = false,
                    ErrorMessage = "Die Profil-Datei ist leer."
                };
            }

            if (info.Length > MaxProfileFileBytes)
            {
                return new ProfileImportResult
                {
                    Success = false,
                    ErrorMessage = $"Die Datei ist zu groß ({info.Length / 1024} KB). Erlaubt sind maximal {MaxProfileFileBytes / 1024} KB."
                };
            }

            var json = File.ReadAllText(filePath, Encoding.UTF8);
            var profile = JsonSerializer.Deserialize<MaseUserProfile>(json, JsonOptions);
            if (profile == null)
            {
                return new ProfileImportResult
                {
                    Success = false,
                    ErrorMessage = "Die Profil-Datei konnte nicht gelesen werden (ungültiges JSON)."
                };
            }

            if (profile.FormatVersion != CurrentFormatVersion)
            {
                return new ProfileImportResult
                {
                    Success = false,
                    ErrorMessage = $"Nicht unterstützte Profil-Formatversion ({profile.FormatVersion}). Erwartet wird Version {CurrentFormatVersion}."
                };
            }

            if (profile.Tweaks == null || profile.Tweaks.Count == 0)
            {
                return new ProfileImportResult
                {
                    Success = false,
                    ErrorMessage = "Das Profil enthält keine Tweak-Einstellungen."
                };
            }

            profile.Nip ??= new MaseProfileNipDto();
            profile.Nip.CustomFpsCap = Math.Clamp(profile.Nip.CustomFpsCap, 30, 1000);
            profile.IslcStandbyThresholdMb = Math.Clamp(profile.IslcStandbyThresholdMb, 256, 65536);
            profile.IslcFreeThresholdMb = Math.Clamp(profile.IslcFreeThresholdMb, 64, 32768);

            var catalogById = catalog.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
            var matched = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var unknown = new List<string>();
            int toEnable = 0;
            int toDisable = 0;

            foreach (var kv in profile.Tweaks)
            {
                if (catalogById.TryGetValue(kv.Key, out var item))
                {
                    matched[item.Id] = kv.Value;
                    bool current = item.SystemState ?? item.WindowsDefaultState;
                    if (kv.Value && !current) toEnable++;
                    else if (!kv.Value && current) toDisable++;
                }
                else
                {
                    unknown.Add(kv.Key);
                }
            }

            if (matched.Count == 0)
            {
                return new ProfileImportResult
                {
                    Success = false,
                    ErrorMessage = "Keine bekannten Mase-Utility-Tweaks in dieser Datei gefunden."
                };
            }

            var warnings = new List<string>();

            // <16 GB RAM warning
            if (targetHw.RamTotalGb > 0 && targetHw.RamTotalGb < 15.5)
            {
                var flagged = LowRamUnsafeTweakIds
                    .Where(id => matched.TryGetValue(id, out var on) && on)
                    .ToList();
                if (flagged.Count > 0)
                {
                    warnings.Add($"Wenig RAM ({targetHw.RamTotalGb:0.#} GB < 16 GB): Aktiviert {string.Join(", ", flagged)} — kann unter Last zu Rucklern oder Abstürzen führen.");
                }
            }

            // Laptop safety warning
            if (targetHw.IsLaptop)
            {
                var flagged = LaptopUnsafeTweakIds
                    .Where(id => matched.TryGetValue(id, out var on) && on)
                    .ToList();
                if (flagged.Count > 0)
                {
                    warnings.Add($"Laptop erkannt: Aktiviert {string.Join(", ", flagged)} — kann Akku-Laufzeit, Temperaturen oder Standby deutlich verschlechtern.");
                }
            }

            // Expert / Anti-Cheat warning
            var expertEnabled = catalog
                .Where(t => t.Category == TweakCategory.Expert && matched.TryGetValue(t.Id, out var on) && on)
                .Select(t => t.Title)
                .ToList();
            if (expertEnabled.Count > 0)
            {
                warnings.Add($"Experten-/Anti-Cheat-Risiko: Aktiviert {string.Join(", ", expertEnabled)}.");
            }

            // Non-NVIDIA target note
            if (!targetHw.IsNvidia)
            {
                warnings.Add("Keine NVIDIA-GPU erkannt: Die gespeicherten NVIDIA-.nip-Einstellungen werden auf diesem PC übersprungen.");
            }

            return new ProfileImportResult
            {
                Success = true,
                Profile = profile,
                MatchedTweaks = matched,
                UnknownTweakIds = unknown,
                ToEnableCount = toEnable,
                ToDisableCount = toDisable,
                SafetyWarnings = warnings
            };
        }
        catch (JsonException ex)
        {
            return new ProfileImportResult
            {
                Success = false,
                ErrorMessage = $"Ungültiges JSON-Format: {ex.Message}"
            };
        }
        catch (Exception ex)
        {
            return new ProfileImportResult
            {
                Success = false,
                ErrorMessage = $"Fehler beim Laden der Datei: {ex.Message}"
            };
        }
    }
}

