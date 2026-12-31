using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class NvidiaNipService
{
    private const string ResNip = "Win11GamingOptimizer.Assets.new_global.nip";
    private const string ResNpiExe = "Win11GamingOptimizer.Assets.npi.nvidiaProfileInspector.exe";
    private const string ResNpiConfig = "Win11GamingOptimizer.Assets.npi.nvidiaProfileInspector.exe.config";
    private const string ResNpiRef = "Win11GamingOptimizer.Assets.npi.Reference.xml";

    private const string IdNegativeLodBias = "1686376";
    private const string IdGlobalReBar = "983226";
    private const string IdVSync = "11041231";
    private const string IdTextureQuality = "13510289";
    private const string IdPowerManagement = "274197361";
    private const string IdFrl = "277041154";
    private const string IdFrlNvcpl = "277041162";
    private const string IdVrrRequestedState = "278196727";
    private const string IdGSync = "279476687";
    private const string IdGSyncGlobal = "294973784";

    private const string VSyncForceOff = "138504007"; // 0x08416747
    private const string VSyncForceOn = "1199655232"; // 0x47814940

    public static string NpiDirectory
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Win11GamingOptimizer",
                "npi");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static (string ExePath, string BaseNipPath) EnsureExtracted(string? targetDir = null)
    {
        var dir = targetDir ?? NpiDirectory;
        Directory.CreateDirectory(dir);

        var baseNipPath = Path.Combine(dir, "new_global.nip");
        var exePath = Path.Combine(dir, "nvidiaProfileInspector.exe");
        var configPath = Path.Combine(dir, "nvidiaProfileInspector.exe.config");
        var refPath = Path.Combine(dir, "Reference.xml");

        ExtractResource(ResNip, baseNipPath);
        ExtractResource(ResNpiExe, exePath);
        ExtractResource(ResNpiConfig, configPath);
        ExtractResource(ResNpiRef, refPath);

        return (exePath, baseNipPath);
    }

    private static void ExtractResource(string resourceName, string outputPath)
    {
        var embeddedBytes = ReadResourceBytes(resourceName);
        var expectedHash = SHA256.HashData(embeddedBytes);

        // Overwrite if missing or SHA-256 hash differs (tamper/corruption protection)
        if (File.Exists(outputPath))
        {
            try
            {
                var existingBytes = File.ReadAllBytes(outputPath);
                var existingHash = SHA256.HashData(existingBytes);
                if (CryptographicOperations.FixedTimeEquals(expectedHash, existingHash))
                    return;
            }
            catch
            {
                // Fall through and overwrite
            }
        }

        File.WriteAllBytes(outputPath, embeddedBytes);
    }

    private static byte[] ReadResourceBytes(string resourceName)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded Resource fehlt: {resourceName}");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    public static bool VerifyExtractedExecutableIntegrity(string exePath)
    {
        try
        {
            if (!File.Exists(exePath)) return false;
            var expectedHash = SHA256.HashData(ReadResourceBytes(ResNpiExe));
            var actualHash = SHA256.HashData(File.ReadAllBytes(exePath));
            return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
        }
        catch
        {
            return false;
        }
    }

    public static int? ResolveEffectiveFpsCap(NvidiaProfileOptions options, int monitorHz)
    {
        if (options.SyncMode == NipSyncMode.CompetitiveUncapped)
            return null;

        return options.FpsCapMode switch
        {
            NipFpsCapMode.AutoMonitorMinus3 => Math.Max(60, (monitorHz > 0 ? monitorHz : 144) - 3),
            NipFpsCapMode.Original277 => 277,
            NipFpsCapMode.Uncapped => null,
            NipFpsCapMode.Custom => Math.Clamp(options.CustomFpsCap, 30, 1000),
            _ => 277
        };
    }

    public static string BuildPatchedNipXml(NvidiaProfileOptions options, int monitorHz)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(ResNip)
            ?? throw new InvalidOperationException($"Embedded Resource fehlt: {ResNip}");
        byte[] rawBytes;
        using (var ms = new MemoryStream())
        {
            stream.CopyTo(ms);
            rawBytes = ms.ToArray();
        }

        // Detect actual encoding (some .nip files declare utf-16 while stored as UTF-8 without BOM)
        string xmlText;
        if (rawBytes.Length >= 2 && rawBytes[0] == 0xFF && rawBytes[1] == 0xFE)
        {
            xmlText = Encoding.Unicode.GetString(rawBytes, 2, rawBytes.Length - 2);
        }
        else if (rawBytes.Length >= 2 && rawBytes[0] == 0xFE && rawBytes[1] == 0xFF)
        {
            xmlText = Encoding.BigEndianUnicode.GetString(rawBytes, 2, rawBytes.Length - 2);
        }
        else if (rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF)
        {
            xmlText = Encoding.UTF8.GetString(rawBytes, 3, rawBytes.Length - 3);
        }
        else
        {
            xmlText = Encoding.UTF8.GetString(rawBytes);
        }

        var doc = XDocument.Parse(xmlText);

        var settingsEl = doc.Descendants("Settings").FirstOrDefault()
            ?? throw new InvalidOperationException("Ungültiges .nip-XML: <Settings> fehlt.");

        // 1. Sync mode (G-Sync + VSync)
        switch (options.SyncMode)
        {
            case NipSyncMode.OriginalNip:
                SetSetting(settingsEl, IdGSync, "3", "G-SYNC");
                SetSetting(settingsEl, IdGSyncGlobal, "2", "Enable G-SYNC globally");
                SetSetting(settingsEl, IdVrrRequestedState, "2", "VRR requested state");
                SetSetting(settingsEl, IdVSync, VSyncForceOff, "Vertical Sync");
                break;

            case NipSyncMode.GSyncReflexOptimal:
                SetSetting(settingsEl, IdGSync, "3", "G-SYNC");
                SetSetting(settingsEl, IdGSyncGlobal, "2", "Enable G-SYNC globally");
                SetSetting(settingsEl, IdVrrRequestedState, "2", "VRR requested state");
                SetSetting(settingsEl, IdVSync, VSyncForceOn, "Vertical Sync");
                break;

            case NipSyncMode.CompetitiveUncapped:
                SetSetting(settingsEl, IdGSync, "0", "G-SYNC");
                SetSetting(settingsEl, IdGSyncGlobal, "0", "Enable G-SYNC globally");
                SetSetting(settingsEl, IdVrrRequestedState, "0", "VRR requested state");
                SetSetting(settingsEl, IdVSync, VSyncForceOff, "Vertical Sync");
                break;
        }

        // 2. FPS Cap
        var effectiveCap = ResolveEffectiveFpsCap(options, monitorHz);
        if (effectiveCap.HasValue)
        {
            var capStr = effectiveCap.Value.ToString();
            SetSetting(settingsEl, IdFrl, capStr, "Frame Rate Limiter");
            SetSetting(settingsEl, IdFrlNvcpl, capStr, "Frame Rate Limiter for NVCPL");
        }
        else
        {
            RemoveSetting(settingsEl, IdFrl);
            RemoveSetting(settingsEl, IdFrlNvcpl);
        }

        // 3. Global ReBAR
        if (options.GlobalReBarEnabled)
        {
            SetSetting(settingsEl, IdGlobalReBar, "1", string.Empty);
        }
        else
        {
            RemoveSetting(settingsEl, IdGlobalReBar);
        }

        // 4. Negative LOD Bias (Clamp for DLSS vs Allow)
        SetSetting(settingsEl, IdNegativeLodBias, options.DlssLodClamp ? "0" : "1", "Texture filtering - Negative LOD bias");

        // 5. Texture Filtering Quality (0 = Quality vs 20 = High Performance from original .nip)
        SetSetting(settingsEl, IdTextureQuality, options.TextureQualityBalanced ? "0" : "20", "Texture filtering - Quality");

        // 6. Power Management Mode (Max Perf vs Normal/Adaptive)
        SetSetting(settingsEl, IdPowerManagement, options.PowerMaxPerf ? "1" : "0", "Power management mode");

        // Serialize as UTF-16 XML matching NVIDIA Profile Inspector format
        using var sw = new Utf16StringWriter();
        var xmlSettings = new XmlWriterSettings
        {
            Encoding = Encoding.Unicode,
            Indent = true,
            OmitXmlDeclaration = false
        };
        using (var xw = XmlWriter.Create(sw, xmlSettings))
        {
            doc.Save(xw);
        }
        return sw.ToString();
    }

    private static void SetSetting(XElement settingsEl, string settingId, string value, string nameInfo)
    {
        var existing = settingsEl.Elements("ProfileSetting")
            .FirstOrDefault(e => string.Equals(e.Element("SettingID")?.Value, settingId, StringComparison.Ordinal));

        if (existing != null)
        {
            var valEl = existing.Element("SettingValue");
            if (valEl != null) valEl.Value = value;
            else existing.Add(new XElement("SettingValue", value));
            return;
        }

        settingsEl.Add(new XElement("ProfileSetting",
            new XElement("SettingNameInfo", nameInfo),
            new XElement("SettingID", settingId),
            new XElement("SettingValue", value),
            new XElement("ValueType", "Dword")));
    }

    private static void RemoveSetting(XElement settingsEl, string settingId)
    {
        settingsEl.Elements("ProfileSetting")
            .Where(e => string.Equals(e.Element("SettingID")?.Value, settingId, StringComparison.Ordinal))
            .Remove();
    }

    public static string BuildHumanReadableSummary(NvidiaProfileOptions options, int monitorHz)
    {
        var syncText = options.SyncMode switch
        {
            NipSyncMode.OriginalNip => "G-SYNC AN (Vollbild+Fenster) + VSync AUS (Original-NIP)",
            NipSyncMode.GSyncReflexOptimal => "G-SYNC AN + Treiber-VSync AN (Optimal für Reflex & 0 Tearing)",
            NipSyncMode.CompetitiveUncapped => "G-SYNC AUS + VSync AUS (Esports / Uncapped)",
            _ => "Unbekannt"
        };

        var cap = ResolveEffectiveFpsCap(options, monitorHz);
        var capText = cap.HasValue ? $"{cap.Value} FPS Limit" : "Kein FPS-Limit (Uncapped)";
        var rebarText = options.GlobalReBarEnabled ? "Global ReBAR: AN" : "Global ReBAR: Standard (Pro-Spiel)";
        var lodText = options.DlssLodClamp ? "Neg. LOD Bias: Clamp (DLSS-sauber)" : "Neg. LOD Bias: Allow (Original)";
        var texText = options.TextureQualityBalanced ? "Texturfilterung: Qualität" : "Texturfilterung: Hohe Leistung (Original)";
        var pwrText = options.PowerMaxPerf ? "Energie: Max. Leistung" : "Energie: Normal / Adaptiv";

        return $"• {syncText}\n• {capText}  |  Shader-Cache: 10 GB  |  Max Pre-Rendered Frames: 1\n• {rebarText}  |  {lodText}\n• {texText}  |  {pwrText}";
    }

    public static bool ApplyProfile(NvidiaProfileOptions options, int monitorHz, Action<string> log)
    {
        try
        {
            var (exePath, _) = EnsureExtracted();
            if (!VerifyExtractedExecutableIntegrity(exePath))
            {
                log("SICHERHEITSSTOPP: Integritätsprüfung (SHA-256) für nvidiaProfileInspector.exe fehlgeschlagen!");
                return false;
            }
            var patchedXml = BuildPatchedNipXml(options, monitorHz);
            var activeNipPath = Path.Combine(NpiDirectory, "active_profile.nip");
            File.WriteAllText(activeNipPath, patchedXml, Encoding.Unicode);

            log($"Importiere NVIDIA-Profil via NVIDIA Profile Inspector: {activeNipPath}");
            var res = CommandRunner.Run(exePath, $"-silentImport \"{activeNipPath}\"", 45000);
            if (res.Success)
            {
                log("NVIDIA .nip-Profil erfolgreich lautlos importiert.");
                return true;
            }

            log($"Fehler beim Import des NVIDIA-Profils (Exit {res.ExitCode}): {res.StdErr} {res.StdOut}".Trim());
            return false;
        }
        catch (Exception ex)
        {
            log($"Ausnahme beim NVIDIA-.nip-Import: {ex.Message}");
            return false;
        }
    }

    public static (int DeletedFiles, long FreedBytes) ClearShaderCaches(Action<string> log)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dirs = new[]
        {
            Path.Combine(localAppData, "D3DSCache"),
            Path.Combine(localAppData, "NVIDIA", "DXCache"),
            Path.Combine(localAppData, "NVIDIA", "GLCache")
        };

        int deleted = 0;
        long freed = 0;

        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            log($"Bereinige Shader-Cache: {dir}");
            var (d, f) = DebloatAndMaintenanceService.DeleteFilesInDirectorySafe(dir);
            deleted += d;
            freed += f;
        }

        log($"Shader-Cache bereinigt: {deleted} Dateien gelöscht ({freed / (1024d * 1024d):0.0} MB frei).");
        return (deleted, freed);
    }

    public static string BuildPowerModeOnlyNipXml(bool preferMaxPerformance)
    {
        var doc = new XDocument(
            new XDeclaration("1.0", "utf-16", null),
            new XElement("ArrayOfProfile",
                new XElement("Profile",
                    new XElement("Executeables"),
                    new XElement("Settings",
                        new XElement("ProfileSetting",
                            new XElement("SettingNameInfo", "Power management mode"),
                            new XElement("SettingID", IdPowerManagement),
                            new XElement("SettingValue", preferMaxPerformance ? "1" : "0"),
                            new XElement("ValueType", "Dword"))),
                    new XElement("ExecutableFindFiles"))));

        using var sw = new Utf16StringWriter();
        var xmlSettings = new XmlWriterSettings
        {
            Encoding = Encoding.Unicode,
            Indent = true,
            OmitXmlDeclaration = false
        };
        using (var xw = XmlWriter.Create(sw, xmlSettings))
        {
            doc.Save(xw);
        }
        return sw.ToString();
    }

    public static bool ApplyPowerModeOnly(bool preferMaxPerformance, Action<string> log)
    {
        try
        {
            var (exePath, _) = EnsureExtracted();
            if (!VerifyExtractedExecutableIntegrity(exePath))
            {
                log("SICHERHEITSSTOPP: Integritätsprüfung (SHA-256) für nvidiaProfileInspector.exe fehlgeschlagen!");
                return false;
            }
            var xml = BuildPowerModeOnlyNipXml(preferMaxPerformance);
            var outPath = Path.Combine(NpiDirectory, "power_mode_only.nip");
            File.WriteAllText(outPath, xml, Encoding.Unicode);

            var modeText = preferMaxPerformance ? "Maximale Leistung (1)" : "Normal / Adaptiv (0)";
            log($"Setze NVIDIA Power Management Mode auf: {modeText}");
            var res = CommandRunner.Run(exePath, $"-silentImport \"{outPath}\"", 45000);
            if (res.Success)
            {
                log($"NVIDIA Power Management Mode erfolgreich aktualisiert ({modeText}).");
                return true;
            }

            log($"Warnung beim Setzen des NVIDIA Power Management Mode (Exit {res.ExitCode}): {res.StdErr} {res.StdOut}".Trim());
            return false;
        }
        catch (Exception ex)
        {
            log($"Fehler beim Setzen des NVIDIA Power Management Mode: {ex.Message}");
            return false;
        }
    }

    public static bool LaunchProfileInspectorGui(Action<string> log)
    {
        try
        {
            var (exePath, _) = EnsureExtracted();
            if (!VerifyExtractedExecutableIntegrity(exePath))
            {
                log("SICHERHEITSSTOPP: Integritätsprüfung (SHA-256) für nvidiaProfileInspector.exe fehlgeschlagen!");
                return false;
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exePath)
            {
                UseShellExecute = true,
                WorkingDirectory = NpiDirectory
            });
            log("NVIDIA Profile Inspector GUI gestartet.");
            return true;
        }
        catch (Exception ex)
        {
            log($"Fehler beim Starten von NVIDIA Profile Inspector: {ex.Message}");
            return false;
        }
    }

    public static bool AddHighPerformanceGpuApp(string exePath, Action<string> log)
    {
        try
        {
            RegistryHelper.WriteString(
                RegistryHive.CurrentUser,
                @"SOFTWARE\Microsoft\DirectX\UserGpuPreferences",
                exePath,
                "GpuPreference=2;");
            log($"Spiel-EXE auf Hohe Leistung (dGPU) gesetzt: {exePath}");
            return true;
        }
        catch (Exception ex)
        {
            log($"Fehler beim Setzen der GPU-Präferenz: {ex.Message}");
            return false;
        }
    }

    private sealed class Utf16StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.Unicode;
    }
}

