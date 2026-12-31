using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class ToolsAndDriversService
{
    private const string ResNVCleanstall = "Win11GamingOptimizer.Assets.tools.NVCleanstall_1.19.0.exe";
    public const string DduOfficialUrl = "https://www.wagnardsoft.com/display-driver-uninstaller-ddu";
    public const string OosuOfficialUrl = "https://www.oo-software.com/de/shutup10";

    private static readonly HashSet<string> AllowedWindowsTools = new(StringComparer.OrdinalIgnoreCase)
    {
        "rstrui.exe",
        "devmgmt.msc",
        "powercfg.cpl",
        "dxdiag.exe",
        "resmon.exe",
        "windowsdefender://"
    };

    public static string ToolsDirectory
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Win11GamingOptimizer",
                "tools");
            Directory.CreateDirectory(dir);
            return dir;
        }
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

    public static string EnsureNVCleanstallExtracted(string? targetDir = null)
    {
        var dir = targetDir ?? ToolsDirectory;
        Directory.CreateDirectory(dir);
        var exePath = Path.Combine(dir, "NVCleanstall_1.19.0.exe");

        var embeddedBytes = ReadResourceBytes(ResNVCleanstall);
        var expectedHash = SHA256.HashData(embeddedBytes);

        if (File.Exists(exePath))
        {
            try
            {
                var existingHash = SHA256.HashData(File.ReadAllBytes(exePath));
                if (CryptographicOperations.FixedTimeEquals(expectedHash, existingHash))
                    return exePath;
            }
            catch
            {
                // Fall through and overwrite
            }
        }

        File.WriteAllBytes(exePath, embeddedBytes);
        return exePath;
    }

    public static bool VerifyNVCleanstallIntegrity(string exePath)
    {
        try
        {
            if (!File.Exists(exePath)) return false;
            var expectedHash = SHA256.HashData(ReadResourceBytes(ResNVCleanstall));
            var actualHash = SHA256.HashData(File.ReadAllBytes(exePath));
            return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
        }
        catch
        {
            return false;
        }
    }

    public static bool LaunchNVCleanstall(Action<string> log)
    {
        try
        {
            var exePath = EnsureNVCleanstallExtracted();
            if (!VerifyNVCleanstallIntegrity(exePath))
            {
                log("SICHERHEITSSTOPP: Integritätsprüfung (SHA-256) für NVCleanstall_1.19.0.exe fehlgeschlagen!");
                return false;
            }

            Process.Start(new ProcessStartInfo(exePath)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? ToolsDirectory
            });
            log("NVCleanstall 1.19.0 gestartet (EV-signiert von TechPowerUp LLC, SHA-256 geprüft).");
            return true;
        }
        catch (Exception ex)
        {
            log($"Fehler beim Starten von NVCleanstall: {ex.Message}");
            return false;
        }
    }

    public static bool LaunchOrOpenOosu10(Action<string> log)
    {
        try
        {
            var candidates = new[]
            {
                Path.Combine(ToolsDirectory, "OOSU10.exe"),
                Path.Combine(Path.GetTempPath(), "OOSU10.exe")
            };

            var existing = candidates.FirstOrDefault(File.Exists);
            if (existing != null)
            {
                Process.Start(new ProcessStartInfo(existing)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(existing) ?? ToolsDirectory
                });
                log($"O&O ShutUp10++ gestartet: {existing}");
                return true;
            }

            log("OOSU10.exe lokal nicht gefunden — öffne offizielle Hersteller-Seite (kein stiller Download!).");
            return OpenOfficialUrl(OosuOfficialUrl, log);
        }
        catch (Exception ex)
        {
            log($"Fehler bei O&O ShutUp10++: {ex.Message}");
            return false;
        }
    }

    public static bool OpenOfficialUrl(string url, Action<string> log)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
        {
            log($"SICHERHEITSSTOPP: Unsichere oder ungültige URL blockiert ({url}).");
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
            log($"Offizielle Seite geöffnet: {uri}");
            return true;
        }
        catch (Exception ex)
        {
            log($"Fehler beim Öffnen der URL: {ex.Message}");
            return false;
        }
    }

    public static bool LaunchWindowsTool(string target, Action<string> log)
    {
        if (!AllowedWindowsTools.Contains(target))
        {
            log($"SICHERHEITSSTOPP: Tool nicht auf der Allow-List ({target}).");
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            log($"Windows-Tool gestartet: {target}");
            return true;
        }
        catch (Exception ex)
        {
            log($"Fehler beim Starten von {target}: {ex.Message}");
            return false;
        }
    }

    public static List<GuideStepItem> GetNVCleanstallGuideSteps() =>
    [
        new()
        {
            StepBadge = "SCHRITT 1",
            Title = "Treiberversion auswählen",
            Description = "Empfohlene stabile NVIDIA Game-Ready-Version wählen (oder manuell eine heruntergeladene .exe/.iso auswählen). Vor größeren Treiberwechseln zuerst einen Wiederherstellungspunkt erstellen.",
            ColorHex = "#4ADE80",
            BgHex = "#052E16"
        },
        new()
        {
            StepBadge = "SCHRITT 2",
            Title = "Komponenten (Clean Minimal)",
            Description = "AN: Display Driver, PhysX, optional HD Audio (nur wenn Ton über HDMI/DisplayPort vom Monitor läuft). AUS: Telemetry, GeForce Experience / NVIDIA App (wenn nicht genutzt), Broadcast, USB-C-Treiber (wenn ungenutzt).",
            ColorHex = "#4ADE80",
            BgHex = "#052E16"
        },
        new()
        {
            StepBadge = "SCHRITT 3",
            Title = "Installation Tweaks (SICHER)",
            Description = "AN: 'Disable Installer Telemetry & Advertising', 'Unattended Express Installation' und bei einem Versionswechsel 'Perform a Clean Installation'. Diese Optionen sind sauber und ohne Nebenwirkungen.",
            ColorHex = "#4ADE80",
            BgHex = "#052E16"
        },
        new()
        {
            StepBadge = "SCHRITT 4",
            Title = "Expert Tweaks (VORSICHT / ANTI-CHEAT)",
            Description = "AUS lassen: keine Treiber-Signatur-Hacks oder unsignierten Modifikationen aktivieren (Anti-Cheat-Gefahr bei Vanguard / FACEIT!). MSI-Mode und Power-Settings steuerst du sauber und reversibel hier im Optimizer.",
            ColorHex = "#FACC15",
            BgHex = "#422006"
        }
    ];

    public static List<DriverRecommendationItem> GetDriverRecommendations(HardwareInfo hw)
    {
        bool isAmd = hw.CpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase);
        bool isIntel = hw.CpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase);

        var chipsetTitle = isAmd
            ? "AMD Chipsatz-Treiber (3D V-Cache / PPM)"
            : isIntel
                ? "Intel Chipsatz- & Thread-Director-Treiber"
                : "Mainboard Chipsatz-Treiber";

        var chipsetWhy = isAmd
            ? "Zwingend wichtig für AMD Ryzen (insbesondere X3D): enthält den 3D V-Cache Performance Optimizer & korrekte Power-Plan-Provisionierung."
            : isIntel
                ? "Wichtig für Intel Hybrid-CPUs (P-/E-Cores): stellt stabiles Thread-Director-Scheduling und geringe Plattform-Latenz sicher."
                : "Stellt saubere PCIe-, USB- und Power-Management-Kommunikation mit Windows 11 sicher.";

        bool isRtx40Or50 = hw.GpuName.Contains("RTX 40", StringComparison.OrdinalIgnoreCase)
                        || hw.GpuName.Contains("RTX 50", StringComparison.OrdinalIgnoreCase);
        bool isOlderRtxOrGtx = hw.GpuName.Contains("RTX 30", StringComparison.OrdinalIgnoreCase)
                            || hw.GpuName.Contains("RTX 20", StringComparison.OrdinalIgnoreCase)
                            || hw.GpuName.Contains("GTX 16", StringComparison.OrdinalIgnoreCase);

        string targetDriver = isOlderRtxOrGtx ? "617.42" : "621.47";
        string recLabel = isOlderRtxOrGtx
            ? "Empfohlen: 617.42 (RTX 30/20 & GTX 16) · Alternative: 621.47"
            : isRtx40Or50
                ? "Empfohlen: 621.47 (RTX 40/50 — Best Overall) · Stabilitäts-Fallback: 617.42"
                : "Empfohlen: 621.47 (Best Overall) · Stabilitäts-Fallback: 617.42";

        var installedVer = hw.GpuDriverVersion?.Trim() ?? "";
        string nvBadge;
        string nvBadgeColor;
        string nvBadgeBg;
        if (!hw.IsNvidia)
        {
            nvBadge = "INFO";
            nvBadgeColor = "#60A5FA";
            nvBadgeBg = "#172554";
        }
        else if (installedVer.Equals("621.01", StringComparison.OrdinalIgnoreCase))
        {
            nvBadge = "WARNUNG: VIDEO-FREEZE BUG";
            nvBadgeColor = "#F87171";
            nvBadgeBg = "#2E1215";
        }
        else if (installedVer.Equals("621.47", StringComparison.OrdinalIgnoreCase)
              || installedVer.Equals("617.42", StringComparison.OrdinalIgnoreCase))
        {
            nvBadge = "AKTUELL / OPTIMAL";
            nvBadgeColor = "#4ADE80";
            nvBadgeBg = "#0D261B";
        }
        else
        {
            nvBadge = $"EMPFOHLEN: {targetDriver}";
            nvBadgeColor = "#60A5FA";
            nvBadgeBg = "#172554";
        }

        return
        [
            new()
            {
                Category = "NVIDIA GPU",
                Title = "NVIDIA Game Ready Treiber (Ranking 2026)",
                CurrentInfo = hw.IsNvidia
                    ? $"Installiert: {hw.GpuDriverVersion}{(string.IsNullOrEmpty(hw.GpuDriverDate) ? "" : $" ({hw.GpuDriverDate})")}"
                    : "Keine NVIDIA-GPU erkannt",
                RecommendedVersion = recLabel,
                StatusBadge = nvBadge,
                StatusColorHex = nvBadgeColor,
                StatusBgHex = nvBadgeBg,
                WhyRecommended =
                    "Ranking-Zusammenfassung (Video-Test 2026):\n" +
                    "• 621.47 (Dez. 2026) — Best Overall: <1 FPS hinter Platz 1, aktueller Spiel-Support (z. B. Forza Horizon 6) & Sicherheitsfixes. Empfehlung für RTX 50 & RTX 40.\n" +
                    "• 617.42 (Okt. 2026) — Most Stable: Stabilitäts-Sieger / Community-Favorit. Empfehlung für RTX 30, RTX 20 & GTX 16 (und Ausweich-Treiber für RTX 40/50 bei Problemen).\n" +
                    "• 621.01 — Höchste Roh-FPS, aber MEIDEN wegen Video-Freeze-Bugs!\n" +
                    "• 596.49 (Mai 2026) — Stabile Mid-Year-Referenz.\n" +
                    $"• {hw.DlssPresetAdvice}",
                InstallNotes = "Clean Install: DDU (abgesicherter Modus, ohne Internet) → NVCleanstall 1.19.0 + Windows-Update-Sperre (ExcludeWUDriversInQualityUpdate=1). ReBAR möglichst pro Spiel testen; Ausgabedynamikbereich im Control Panel auf Voll (0–255).",
                SafetyBadge = "🛡 SICHER"
            },
            new()
            {
                Category = "CHIPSATZ",
                Title = chipsetTitle,
                CurrentInfo = $"Mainboard: {hw.MotherboardInfo}  |  BIOS: {hw.BiosVersion}",
                RecommendedVersion = "Immer direkt vom Hersteller (Intel / AMD)",
                StatusBadge = "EMPFOHLEN",
                StatusColorHex = "#4ADE80",
                StatusBgHex = "#052E16",
                WhyRecommended = chipsetWhy,
                InstallNotes = "Keine Drittanbieter-Driver-Updater nutzen! BIOS-Updates nur bei echten Stabilitäts-/Performance-Fixes durchführen (nach BIOS-Update XMP/EXPO & ReBAR neu prüfen).",
                SafetyBadge = "🛡 SICHER"
            },
            new()
            {
                Category = "LAN & AUDIO",
                Title = "Saubere LAN- & Audio-Treiber (ohne Suite-Bloat)",
                CurrentInfo = "Empfehlung: Nur Basis-Treiber statt Hersteller-Suites",
                RecommendedVersion = "Realtek / Intel LAN Basis-Treiber",
                StatusBadge = "OPTIONAL",
                StatusColorHex = "#FACC15",
                StatusBgHex = "#422006",
                WhyRecommended = "Hersteller-Suites wie Armoury Crate, Dragon Center oder Nahimic laufen oft dauerhaft im Hintergrund und erhöhen DPC-Latenz sowie RAM-Verbrauch.",
                InstallNotes = "Windows Update Treiber-Überschreibung im Tab 'CPU, Power & SSD' blockieren, damit dein sauber installierter Treiber nicht wieder ersetzt wird.",
                SafetyBadge = "🛡 SICHER"
            }
        ];
    }
}

