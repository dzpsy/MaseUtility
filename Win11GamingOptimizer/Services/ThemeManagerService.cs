using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public enum AppTheme
{
    StealthDark,
    StealthLight
}

public enum UiExperienceMode
{
    Simple,
    Pro
}

public sealed class IslcSettingsData
{
    public bool AutoCleanerEnabled { get; set; }
    public bool UserCustomized { get; set; }
    public int StandbyThresholdMb { get; set; } = 2048;
    public int FreeThresholdMb { get; set; } = 4096;
    public bool TimerResolutionEnabled { get; set; }
    public double TimerResolutionMs { get; set; } = 0.5;
}

public static class ThemeManagerService
{
    private sealed class SavedIslcSettings
    {
        public bool AutoCleanerEnabled { get; set; }
        public bool UserCustomized { get; set; }
        public int StandbyThresholdMb { get; set; } = 2048;
        public int FreeThresholdMb { get; set; } = 4096;
        public bool TimerResolutionEnabled { get; set; }
        public double TimerResolutionMs { get; set; } = 0.5;
    }

    private sealed class SavedNipSettings
    {
        public string SyncMode { get; set; } = nameof(NipSyncMode.GSyncReflexOptimal);
        public string FpsCapMode { get; set; } = nameof(NipFpsCapMode.AutoMonitorMinus3);
        public int CustomFpsCap { get; set; } = 237;
        public bool GlobalReBarEnabled { get; set; } = true;
        public bool DlssLodClamp { get; set; } = true;
        public bool TextureQualityBalanced { get; set; }
        public bool PowerMaxPerf { get; set; } = true;
    }

    private sealed class UiSettings
    {
        public string Theme { get; set; } = nameof(AppTheme.StealthDark);
        public string UiMode { get; set; } = nameof(UiExperienceMode.Simple);
        public bool HideAlphaNotice { get; set; }
        public bool HideCloseMinimizePrompt { get; set; }
        public bool OnboardingCompleted { get; set; }
        public bool FastStartCacheEnabled { get; set; } = true;
        public bool MinimizeToTray { get; set; }
        public string BenchmarkHotkey { get; set; } = nameof(BenchmarkHotkeyPreset.F10);
        public string Language { get; set; } = string.Empty;
        public string UpdateRepo { get; set; } = UpdateService.DefaultUpdateRepo;
        public SavedNipSettings? Nip { get; set; }
        public SavedIslcSettings? Islc { get; set; }
    }

    private static readonly object SettingsLock = new();
    private static readonly JsonSerializerOptions WriteJsonOptions = new() { WriteIndented = true };
    private static UiSettings? _cachedSettings;

    private static string SettingsPath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Win11GamingOptimizer");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "ui_settings.json");
        }
    }

    private static UiSettings LoadSettings()
    {
        lock (SettingsLock)
        {
            if (_cachedSettings != null)
                return _cachedSettings;

            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    _cachedSettings = JsonSerializer.Deserialize<UiSettings>(json) ?? new UiSettings();
                    return _cachedSettings;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ThemeManagerService] LoadSettings failed: {ex.Message}");
            }

            _cachedSettings = new UiSettings();
            return _cachedSettings;
        }
    }

    private static void SaveSettings(Action<UiSettings> mutator)
    {
        lock (SettingsLock)
        {
            try
            {
                var settings = LoadSettings();
                mutator(settings);
                var json = JsonSerializer.Serialize(settings, WriteJsonOptions);
                AtomicFileHelper.WriteAllText(SettingsPath, json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ThemeManagerService] SaveSettings failed: {ex.Message}");
            }
        }
    }

    public static string GetThemeUriString(AppTheme theme) => theme switch
    {
        AppTheme.StealthLight => "pack://application:,,,/Styles/Themes/StealthLight.xaml",
        _ => "pack://application:,,,/Styles/Themes/StealthDark.xaml"
    };

    public static AppTheme LoadSavedTheme()
    {
        var saved = LoadSettings().Theme;
        if (saved != null && saved.Equals(nameof(AppTheme.StealthLight), StringComparison.OrdinalIgnoreCase))
            return AppTheme.StealthLight;
        return AppTheme.StealthDark;
    }

    public static void SaveTheme(AppTheme theme) => SaveSettings(s => s.Theme = theme.ToString());

    public static UiExperienceMode LoadUiExperienceMode()
    {
        var saved = LoadSettings().UiMode;
        if (saved != null && saved.Equals(nameof(UiExperienceMode.Pro), StringComparison.OrdinalIgnoreCase))
            return UiExperienceMode.Pro;
        return UiExperienceMode.Simple;
    }

    public static void SaveUiExperienceMode(UiExperienceMode mode) => SaveSettings(s => s.UiMode = mode.ToString());

    public static bool LoadHideAlphaNotice() => LoadSettings().HideAlphaNotice;

    public static void SaveHideAlphaNotice(bool hide) => SaveSettings(s => s.HideAlphaNotice = hide);

    public static bool LoadHideCloseMinimizePrompt() => LoadSettings().HideCloseMinimizePrompt;

    public static void SaveHideCloseMinimizePrompt(bool hide) => SaveSettings(s => s.HideCloseMinimizePrompt = hide);

    public static bool LoadOnboardingCompleted() => LoadSettings().OnboardingCompleted;

    public static void SaveOnboardingCompleted(bool completed) => SaveSettings(s => s.OnboardingCompleted = completed);

    public static string LoadLanguage() => LoadSettings().Language ?? string.Empty;

    public static void SaveLanguage(string code) => SaveSettings(s => s.Language = code);

    public static bool LoadFastStartCacheEnabled() => LoadSettings().FastStartCacheEnabled;

    public static void SaveFastStartCacheEnabled(bool enabled) => SaveSettings(s => s.FastStartCacheEnabled = enabled);

    public static bool LoadMinimizeToTray() => LoadSettings().MinimizeToTray;

    public static void SaveMinimizeToTray(bool enabled) => SaveSettings(s => s.MinimizeToTray = enabled);

    public static BenchmarkHotkeyPreset LoadBenchmarkHotkey() => TrayAndHotkeyService.ParsePreset(LoadSettings().BenchmarkHotkey);

    public static void SaveBenchmarkHotkey(BenchmarkHotkeyPreset preset) => SaveSettings(s => s.BenchmarkHotkey = preset.ToString());

    public static string LoadUpdateRepo()
    {
        var saved = LoadSettings().UpdateRepo;
        return string.IsNullOrWhiteSpace(saved) ? UpdateService.DefaultUpdateRepo : saved.Trim();
    }

    public static void SaveUpdateRepo(string repo) => SaveSettings(s => s.UpdateRepo = repo.Trim());

    public static IslcSettingsData? LoadIslcSettings()
    {
        var islc = LoadSettings().Islc;
        if (islc == null) return null;

        return new IslcSettingsData
        {
            AutoCleanerEnabled = islc.AutoCleanerEnabled,
            UserCustomized = islc.UserCustomized,
            StandbyThresholdMb = Math.Clamp(islc.StandbyThresholdMb, 256, 65536),
            FreeThresholdMb = Math.Clamp(islc.FreeThresholdMb, 64, 32768),
            TimerResolutionEnabled = islc.TimerResolutionEnabled,
            TimerResolutionMs = Math.Clamp(islc.TimerResolutionMs, 0.5, 15.6)
        };
    }

    public static void SaveIslcSettings(IslcSettingsData data)
    {
        SaveSettings(s => s.Islc = new SavedIslcSettings
        {
            AutoCleanerEnabled = data.AutoCleanerEnabled,
            UserCustomized = data.UserCustomized,
            StandbyThresholdMb = Math.Clamp(data.StandbyThresholdMb, 256, 65536),
            FreeThresholdMb = Math.Clamp(data.FreeThresholdMb, 64, 32768),
            TimerResolutionEnabled = data.TimerResolutionEnabled,
            TimerResolutionMs = Math.Clamp(data.TimerResolutionMs, 0.5, 15.6)
        });
    }

    public static bool LoadSavedNipOptions(NvidiaProfileOptions target)
    {
        var nip = LoadSettings().Nip;
        if (nip == null) return false;

        if (Enum.TryParse<NipSyncMode>(nip.SyncMode, out var sync))
            target.SyncMode = sync;
        if (Enum.TryParse<NipFpsCapMode>(nip.FpsCapMode, out var cap))
            target.FpsCapMode = cap;

        target.CustomFpsCap = Math.Clamp(nip.CustomFpsCap, 30, 1000);
        target.GlobalReBarEnabled = nip.GlobalReBarEnabled;
        target.DlssLodClamp = nip.DlssLodClamp;
        target.TextureQualityBalanced = nip.TextureQualityBalanced;
        target.PowerMaxPerf = nip.PowerMaxPerf;
        return true;
    }

    public static void SaveNipOptions(NvidiaProfileOptions source)
    {
        SaveSettings(s => s.Nip = new SavedNipSettings
        {
            SyncMode = source.SyncMode.ToString(),
            FpsCapMode = source.FpsCapMode.ToString(),
            CustomFpsCap = source.CustomFpsCap,
            GlobalReBarEnabled = source.GlobalReBarEnabled,
            DlssLodClamp = source.DlssLodClamp,
            TextureQualityBalanced = source.TextureQualityBalanced,
            PowerMaxPerf = source.PowerMaxPerf
        });
    }

    public static void ApplyTheme(AppTheme theme, bool persist = true)
    {
        var app = Application.Current;
        if (app == null) return;

        var dict = new ResourceDictionary
        {
            Source = new Uri(GetThemeUriString(theme), UriKind.Absolute)
        };

        var merged = app.Resources.MergedDictionaries;
        if (merged.Count > 0)
        {
            merged[0] = dict;
        }
        else
        {
            merged.Insert(0, dict);
        }

        if (persist)
        {
            SaveTheme(theme);
        }
    }
}
