using Microsoft.Win32;

namespace Win11GamingOptimizer.Services;

public static class RegistryHelper
{
    private static RegistryKey OpenBase(RegistryHive hive) =>
        RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);

    public static int? ReadDword(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using var baseKey = OpenBase(hive);
            using var key = baseKey.OpenSubKey(subKey, false);
            var val = key?.GetValue(valueName);
            if (val is int i) return i;
            if (val is uint u) return unchecked((int)u);
            if (val is string s && int.TryParse(s, out var parsed)) return parsed;
            return null;
        }
        catch
        {
            return null;
        }
    }

    public static uint? ReadDwordUnsigned(RegistryHive hive, string subKey, string valueName)
    {
        var val = ReadDword(hive, subKey, valueName);
        return val.HasValue ? unchecked((uint)val.Value) : null;
    }

    public static void WriteDword(RegistryHive hive, string subKey, string valueName, int value)
    {
        using var baseKey = OpenBase(hive);
        using var key = baseKey.CreateSubKey(subKey, true);
        key.SetValue(valueName, value, RegistryValueKind.DWord);
    }

    public static void WriteDwordUnsigned(RegistryHive hive, string subKey, string valueName, uint value)
    {
        using var baseKey = OpenBase(hive);
        using var key = baseKey.CreateSubKey(subKey, true);
        key.SetValue(valueName, unchecked((int)value), RegistryValueKind.DWord);
    }

    public static string? ReadString(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using var baseKey = OpenBase(hive);
            using var key = baseKey.OpenSubKey(subKey, false);
            return key?.GetValue(valueName)?.ToString();
        }
        catch
        {
            return null;
        }
    }

    public static void WriteString(RegistryHive hive, string subKey, string valueName, string value)
    {
        using var baseKey = OpenBase(hive);
        using var key = baseKey.CreateSubKey(subKey, true);
        key.SetValue(valueName, value, RegistryValueKind.String);
    }

    public static void DeleteValue(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using var baseKey = OpenBase(hive);
            using var key = baseKey.OpenSubKey(subKey, true);
            key?.DeleteValue(valueName, false);
        }
        catch
        {
            // Ignore missing values
        }
    }

    public static bool KeyExists(RegistryHive hive, string subKey)
    {
        try
        {
            using var baseKey = OpenBase(hive);
            using var key = baseKey.OpenSubKey(subKey, false);
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    public static void DeleteSubKeyTreeSafe(RegistryHive hive, string subKey)
    {
        try
        {
            using var baseKey = OpenBase(hive);
            baseKey.DeleteSubKeyTree(subKey, false);
        }
        catch
        {
            // Ignore if missing
        }
    }

    public static Dictionary<string, string> GetDirectXGlobalSettings()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var raw = ReadString(
            RegistryHive.CurrentUser,
            @"SOFTWARE\Microsoft\DirectX\UserGpuPreferences",
            "DirectXUserGlobalSettings");

        if (string.IsNullOrWhiteSpace(raw))
            return result;

        foreach (var part in raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var idx = part.IndexOf('=');
            if (idx > 0 && idx < part.Length - 1)
            {
                result[part[..idx].Trim()] = part[(idx + 1)..].Trim();
            }
        }
        return result;
    }

    public static void SetDirectXGlobalSettings(bool swapEffectUpgrade, bool vrrOptimize)
    {
        var settings = GetDirectXGlobalSettings();
        settings["SwapEffectUpgradeEnable"] = swapEffectUpgrade ? "1" : "0";
        settings["VRROptimizeEnable"] = vrrOptimize ? "1" : "0";

        var merged = string.Join(";", settings.Select(kv => $"{kv.Key}={kv.Value}")) + ";";
        WriteString(
            RegistryHive.CurrentUser,
            @"SOFTWARE\Microsoft\DirectX\UserGpuPreferences",
            "DirectXUserGlobalSettings",
            merged);
    }
}

