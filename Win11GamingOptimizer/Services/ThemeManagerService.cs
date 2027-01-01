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

public static class ThemeManagerService
{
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
        public bool HideAlphaNotice { get; set; }
        public bool OnboardingCompleted { get; set; }
        public bool FastStartCacheEnabled { get; set; } = true;
        public bool MinimizeToTray { get; set; }
        public string BenchmarkHotkey { get; set; } = nameof(BenchmarkHotkeyPreset.F10);
        public string Language { get; set; } = string.Empty;
        public string UpdateRepo { get; set; } = UpdateService.DefaultUpdateRepo;
        public SavedNipSettings? Nip { get; set; }
    }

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
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<UiSettings>(json) ?? new UiSettings();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ThemeManagerService] LoadSettings failed: {ex.Message}");
        }
        return new UiSettings();
    }

    private static void SaveSettings(Action<UiSettings> mutator)
    {
        try
        {
            var settings = LoadSettings();
            mutator(settings);
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            AtomicFileHelper.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ThemeManagerService] SaveSettings failed: {ex.Message}");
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

    public static bool LoadHideAlphaNotice() => LoadSettings().HideAlphaNotice;

    public static void SaveHideAlphaNotice(bool hide) => SaveSettings(s => s.HideAlphaNotice = hide);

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
