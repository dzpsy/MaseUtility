using System.Globalization;
using System.Windows;
using Microsoft.Win32;

namespace Win11GamingOptimizer.Services;

public enum AppLanguage
{
    German,
    English
}

/// <summary>
/// Central language switch for Mase Utility.
/// XAML text comes from Strings/Strings.{de|en}.xaml via {DynamicResource S.*}.
/// C# text uses T("deutsch", "english") so both translations live side by side.
/// </summary>
public static class Localizer
{
    public const string InstallerRegistryKey = @"SOFTWARE\Mase Utility";

    public static AppLanguage Current { get; private set; } = AppLanguage.German;

    public static bool IsEnglish => Current == AppLanguage.English;

    public static string Code => ToCode(Current);

    public static string T(string de, string en) => Current == AppLanguage.English ? en : de;

    public static void SetCurrent(AppLanguage language) => Current = language;

    public static string ToCode(AppLanguage language) => language == AppLanguage.English ? "en" : "de";

    public static AppLanguage? ParseCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var c = code.Trim().ToLowerInvariant();
        if (c.StartsWith("de", StringComparison.Ordinal) || c == "german") return AppLanguage.German;
        if (c.StartsWith("en", StringComparison.Ordinal) || c == "english") return AppLanguage.English;
        return null;
    }

    /// <summary>Language chosen in the setup wizard (written by the Inno Setup installer).</summary>
    public static AppLanguage? ReadInstallerLanguage()
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm.OpenSubKey(InstallerRegistryKey);
            return ParseCode(key?.GetValue("Language") as string);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Install directory written by the installer, or null for portable builds.</summary>
    public static string? ReadInstallPath()
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm.OpenSubKey(InstallerRegistryKey);
            var path = key?.GetValue("InstallPath") as string;
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Priority: saved user choice → installer choice → Windows display language.
    /// </summary>
    public static AppLanguage ResolveStartupLanguage()
    {
        var saved = ParseCode(ThemeManagerService.LoadLanguage());
        if (saved.HasValue) return saved.Value;

        var installer = ReadInstallerLanguage();
        if (installer.HasValue) return installer.Value;

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase)
            ? AppLanguage.German
            : AppLanguage.English;
    }

    public static string GetDictionaryUri(AppLanguage language) => language == AppLanguage.English
        ? "pack://application:,,,/Strings/Strings.en.xaml"
        : "pack://application:,,,/Strings/Strings.de.xaml";

    /// <summary>
    /// Sets the current language and swaps the XAML string dictionary.
    /// The theme dictionary stays at index 0, the strings dictionary is kept last.
    /// </summary>
    public static void Apply(AppLanguage language)
    {
        Current = language;

        var app = Application.Current;
        if (app == null) return;

        var dict = new ResourceDictionary { Source = new Uri(GetDictionaryUri(language), UriKind.Absolute) };
        var merged = app.Resources.MergedDictionaries;

        for (int i = merged.Count - 1; i >= 0; i--)
        {
            var src = merged[i].Source?.OriginalString ?? string.Empty;
            if (src.Contains("Strings/Strings.", StringComparison.OrdinalIgnoreCase))
            {
                merged.RemoveAt(i);
            }
        }

        merged.Add(dict);
    }

    /// <summary>Looks up a XAML string key from the active dictionary (falls back to the key).</summary>
    public static string S(string key)
        => Application.Current?.TryFindResource(key) as string ?? key;
}

