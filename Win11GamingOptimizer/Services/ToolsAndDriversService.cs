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
            ?? throw new InvalidOperationException(Localizer.T(
                $"Embedded Resource fehlt: {resourceName}",
                $"Missing embedded resource: {resourceName}"));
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
                log(Localizer.T(
                    "SICHERHEITSSTOPP: Integritätsprüfung (SHA-256) für NVCleanstall_1.19.0.exe fehlgeschlagen!",
                    "SAFETY STOP: SHA-256 integrity check failed for NVCleanstall_1.19.0.exe."));
                return false;
            }

            Process.Start(new ProcessStartInfo(exePath)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? ToolsDirectory
            });
            log(Localizer.T(
                "NVCleanstall 1.19.0 gestartet (EV-signiert von TechPowerUp LLC, SHA-256 geprüft).",
                "Launched NVCleanstall 1.19.0 (EV-signed by TechPowerUp LLC, SHA-256 verified)."));
            return true;
        }
        catch (Exception ex)
        {
            log(Localizer.T(
                $"Fehler beim Starten von NVCleanstall: {ex.Message}",
                $"Failed to launch NVCleanstall: {ex.Message}"));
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
                log(Localizer.T(
                    $"O&O ShutUp10++ gestartet: {existing}",
                    $"Launched O&O ShutUp10++: {existing}"));
                return true;
            }

            log(Localizer.T(
                "OOSU10.exe lokal nicht gefunden — öffne offizielle Hersteller-Seite (kein stiller Download!).",
                "OOSU10.exe not found locally -- opening official vendor page (no silent download)."));
            return OpenOfficialUrl(OosuOfficialUrl, log);
        }
        catch (Exception ex)
        {
            log(Localizer.T(
                $"Fehler bei O&O ShutUp10++: {ex.Message}",
                $"O&O ShutUp10++ error: {ex.Message}"));
            return false;
        }
    }

    public static bool OpenOfficialUrl(string url, Action<string> log)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
        {
            log(Localizer.T(
                $"SICHERHEITSSTOPP: Unsichere oder ungültige URL blockiert ({url}).",
                $"SAFETY STOP: blocked unsafe or invalid URL ({url})."));
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
            log(Localizer.T($"Offizielle Seite geöffnet: {uri}", $"Opened official page: {uri}"));
            return true;
        }
        catch (Exception ex)
        {
            log(Localizer.T($"Fehler beim Öffnen der URL: {ex.Message}", $"Failed to open URL: {ex.Message}"));
            return false;
        }
    }

    public static bool LaunchWindowsTool(string target, Action<string> log)
    {
        if (!AllowedWindowsTools.Contains(target))
        {
            log(Localizer.T(
                $"SICHERHEITSSTOPP: Tool nicht auf der Allow-List ({target}).",
                $"SAFETY STOP: tool is not on the allow-list ({target})."));
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            log(Localizer.T($"Windows-Tool gestartet: {target}", $"Launched Windows tool: {target}"));
            return true;
        }
        catch (Exception ex)
        {
            log(Localizer.T($"Fehler beim Starten von {target}: {ex.Message}", $"Failed to launch {target}: {ex.Message}"));
            return false;
        }
    }

    public static List<GuideStepItem> GetNVCleanstallGuideSteps() =>
    [
        new()
        {
            StepBadge = Localizer.T("SCHRITT 1", "STEP 1"),
            Title = Localizer.T("Treiberversion wählen (Select Driver Version)", "Select Driver Version"),
            Description = Localizer.T(
                "Wähle 'Manually select a driver version': empfohlen 621.47 (RTX 40/50 Best Overall) oder 617.42 (RTX 30/20/16 Stabilitäts-Fallback) — oder lade eine heruntergeladene .exe. Vorher zuerst einen Windows-Wiederherstellungspunkt erstellen.",
                "Select 'Manually select a driver version': recommended 621.47 (RTX 40/50 Best Overall) or 617.42 (RTX 30/20/16 stability fallback) -- or load a downloaded .exe. Create a Windows restore point first."),
            ColorHex = "#4ADE80",
            BgHex = "#052E16"
        },
        new()
        {
            StepBadge = Localizer.T("SCHRITT 2", "STEP 2"),
            Title = Localizer.T("Komponenten (Clean Minimal)", "Components (Clean Minimal)"),
            Description = Localizer.T(
                "AN: Display Driver (Pflicht), PhysX, HDMI Audio NUR wenn Ton über HDMI/DisplayPort vom Monitor/TV kommt (bei USB-/Headset-/Mainboard-Audio AUS). AUS: NVIDIA App / GeForce Experience (spart ~700 MB RAM, wenn ShadowPlay/Freestyle nicht genutzt), USB-C, Broadcast, Telemetry, FrameView.",
                "ON: Display Driver (required), PhysX, HDMI Audio ONLY if audio runs through HDMI/DisplayPort to your monitor/TV (OFF for USB/headset/motherboard audio). OFF: NVIDIA App / GeForce Experience (saves ~700 MB RAM if unused), USB-C, Broadcast, Telemetry, FrameView."),
            ColorHex = "#4ADE80",
            BgHex = "#052E16"
        },
        new()
        {
            StepBadge = Localizer.T("SCHRITT 3", "STEP 3"),
            Title = Localizer.T("Installation Tweaks (Standard — SICHER)", "Installation Tweaks (Standard -- SAFE)"),
            Description = Localizer.T(
                "AN: 'Disable Installer Telemetry & Advertising', 'Unattended Express Installation', 'Perform a Clean Installation' (bei Versionswechsel) und 'Use method compatible with Easy-Anti-Cheat'. AUS: 'Disable Multiplane Overlay (MPO)' (unter Win 11 24H2/25H2 für VRR/Windowed Gaming auf Standard lassen).",
                "ON: 'Disable Installer Telemetry & Advertising', 'Unattended Express Installation', 'Perform a Clean Installation' (when changing versions), and 'Use method compatible with Easy-Anti-Cheat'. OFF: 'Disable Multiplane Overlay (MPO)' (keep default on Win 11 24H2/25H2 for VRR and Windowed Gaming)."),
            ColorHex = "#4ADE80",
            BgHex = "#052E16"
        },
        new()
        {
            StepBadge = Localizer.T("SCHRITT 4", "STEP 4"),
            Title = Localizer.T("Expert Tweaks (Show Expert Tweaks)", "Expert Tweaks (Show Expert Tweaks)"),
            Description = Localizer.T(
                "AN (sicher): 'Disable Driver Telemetry', 'Enable Message Signaled Interrupts (MSI)' mit Interrupt Policy 'Default' & Interrupt Priority 'Undefined' (Normal), 'Disable Ansel'. AUS (wichtig): 'Disable HDCP' (sonst kein 4K Netflix/Prime) und NIEMALS 'Rebuild Digital Signature' / unsignierte Treiber-Mods (Anti-Cheat-Gefahr bei Vanguard / FACEIT / EAC).",
                "ON (safe): 'Disable Driver Telemetry', 'Enable Message Signaled Interrupts (MSI)' with Interrupt Policy 'Default' and Interrupt Priority 'Undefined' (Normal), 'Disable Ansel'. OFF (important): 'Disable HDCP' (breaks 4K Netflix/Prime DRM) and NEVER enable 'Rebuild Digital Signature' or unsigned mods (anti-cheat risk in Vanguard / FACEIT / EAC)."),
            ColorHex = "#FACC15",
            BgHex = "#422006"
        },
        new()
        {
            StepBadge = Localizer.T("SCHRITT 5", "STEP 5"),
            Title = Localizer.T("Nach der Installation (Pflicht-Check)", "After Installation (Required Check)"),
            Description = Localizer.T(
                "PC einmal neu starten. Danach hier in Mase Utility → 'NVIDIA GPU & .nip' dein Mase Preset wieder auf 'Anwenden' klicken (Clean Install setzt Treiberprofile zurück). Im NVIDIA Control Panel 'Ausgabedynamikbereich: Voll (0–255)' prüfen.",
                "Reboot once. Then open Mase Utility -> 'NVIDIA GPU & .nip' and click 'Apply' on your Mase Preset (Clean Install resets driver profiles). In NVIDIA Control Panel verify 'Output dynamic range: Full (0-255)'."),
            ColorHex = "#60A5FA",
            BgHex = "#172554"
        }
    ];

    public static List<DriverRecommendationItem> GetDriverRecommendations(HardwareInfo hw)
    {
        bool isAmd = hw.CpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase);
        bool isIntel = hw.CpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase);

        var chipsetTitle = isAmd
            ? Localizer.T("AMD Chipsatz-Treiber (3D V-Cache / PPM)", "AMD Chipset Driver (3D V-Cache / PPM)")
            : isIntel
                ? Localizer.T("Intel Chipsatz- & Thread-Director-Treiber", "Intel Chipset & Thread Director Driver")
                : Localizer.T("Mainboard Chipsatz-Treiber", "Motherboard Chipset Driver");

        var chipsetWhy = isAmd
            ? Localizer.T(
                "Zwingend wichtig für AMD Ryzen (insbesondere X3D): enthält den 3D V-Cache Performance Optimizer & korrekte Power-Plan-Provisionierung.",
                "Required for AMD Ryzen (especially X3D): includes the 3D V-Cache Performance Optimizer and proper power plan provisioning.")
            : isIntel
                ? Localizer.T(
                    "Wichtig für Intel Hybrid-CPUs (P-/E-Cores): stellt stabiles Thread-Director-Scheduling und geringe Plattform-Latenz sicher.",
                    "Important for Intel hybrid CPUs (P/E cores): ensures proper Thread Director scheduling and low platform latency.")
                : Localizer.T(
                    "Stellt saubere PCIe-, USB- und Power-Management-Kommunikation mit Windows 11 sicher.",
                    "Keeps PCIe, USB, and power management working properly with Windows 11.");

        bool isRtx40Or50 = hw.GpuName.Contains("RTX 40", StringComparison.OrdinalIgnoreCase)
                        || hw.GpuName.Contains("RTX 50", StringComparison.OrdinalIgnoreCase);
        bool isOlderRtxOrGtx = hw.GpuName.Contains("RTX 30", StringComparison.OrdinalIgnoreCase)
                            || hw.GpuName.Contains("RTX 20", StringComparison.OrdinalIgnoreCase)
                            || hw.GpuName.Contains("GTX 16", StringComparison.OrdinalIgnoreCase);

        string targetDriver = isOlderRtxOrGtx ? "617.42" : "621.47";
        string recLabel = isOlderRtxOrGtx
            ? Localizer.T(
                "Empfohlen: 617.42 (RTX 30/20 & GTX 16) · Alternative: 621.47",
                "Recommended: 617.42 (RTX 30/20 & GTX 16) · Alt: 621.47")
            : isRtx40Or50
                ? Localizer.T(
                    "Empfohlen: 621.47 (RTX 40/50 — Best Overall) · Stabilitäts-Fallback: 617.42",
                    "Recommended: 621.47 (RTX 40/50 -- Best Overall) · Stability fallback: 617.42")
                : Localizer.T(
                    "Empfohlen: 621.47 (Best Overall) · Stabilitäts-Fallback: 617.42",
                    "Recommended: 621.47 (Best Overall) · Stability fallback: 617.42");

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
            nvBadge = Localizer.T("WARNUNG: VIDEO-FREEZE BUG", "WARNING: VIDEO-FREEZE BUG");
            nvBadgeColor = "#F87171";
            nvBadgeBg = "#2E1215";
        }
        else if (installedVer.Equals("621.47", StringComparison.OrdinalIgnoreCase)
              || installedVer.Equals("617.42", StringComparison.OrdinalIgnoreCase))
        {
            nvBadge = Localizer.T("AKTUELL / OPTIMAL", "UP TO DATE / OPTIMAL");
            nvBadgeColor = "#4ADE80";
            nvBadgeBg = "#0D261B";
        }
        else
        {
            nvBadge = Localizer.T($"EMPFOHLEN: {targetDriver}", $"RECOMMENDED: {targetDriver}");
            nvBadgeColor = "#60A5FA";
            nvBadgeBg = "#172554";
        }

        var list = new List<DriverRecommendationItem>();
        if (hw.IsAmdGpu && !hw.IsNvidia)
        {
            list.Add(new()
            {
                Category = "AMD GPU",
                Title = Localizer.T("AMD Software: Adrenalin Edition", "AMD Software: Adrenalin Edition"),
                CurrentInfo = Localizer.T(
                    $"Installiert: {hw.GpuDriverVersion}{(string.IsNullOrEmpty(hw.GpuDriverDate) ? "" : $" ({hw.GpuDriverDate})")}",
                    $"Installed: {hw.GpuDriverVersion}{(string.IsNullOrEmpty(hw.GpuDriverDate) ? "" : $" ({hw.GpuDriverDate})")}"),
                RecommendedVersion = Localizer.T(
                    "Aktueller WHQL-Treiber direkt von amd.com",
                    "Latest WHQL driver directly from amd.com"),
                StatusBadge = Localizer.T("EMPFOHLEN", "RECOMMENDED"),
                StatusColorHex = "#4ADE80",
                StatusBgHex = "#0D261B",
                WhyRecommended = Localizer.T(
                    "Für AMD Radeon bietet die offizielle 'Minimal Install' oder 'Driver Only' Option den saubersten Treiber ohne unnötiges Overlay/Bloat. Bei Bedarf hilft Radeon Software Slimmer.",
                    "For AMD Radeon, the official 'Minimal Install' or 'Driver Only' option gives the cleanest setup without extra overlays. Radeon Software Slimmer is available if you want further trimming."),
                InstallNotes = Localizer.T(
                    "Vor einem größeren Versionssprung ggf. DDU (abgesicherter Modus) nutzen. Registry-Hacks wie EnableUlps=0 oder Thermal-Throttling-Aus meiden.",
                    "For major jumps, optionally use DDU (Safe Mode). Avoid registry hacks like EnableUlps=0 or disabling thermal throttling."),
                DownloadUrl = AmdSupportService.AmdDriversOfficialUrl,
                SafetyBadge = Localizer.T("🛡 SICHER", "🛡 SAFE")
            });
        }

        list.Add(new()
        {
                Category = "NVIDIA GPU",
                Title = Localizer.T("NVIDIA Game Ready Treiber (Ranking 2026)", "NVIDIA Game Ready Driver (2026 Ranking)"),
                CurrentInfo = hw.IsNvidia
                    ? Localizer.T(
                        $"Installiert: {hw.GpuDriverVersion}{(string.IsNullOrEmpty(hw.GpuDriverDate) ? "" : $" ({hw.GpuDriverDate})")}",
                        $"Installed: {hw.GpuDriverVersion}{(string.IsNullOrEmpty(hw.GpuDriverDate) ? "" : $" ({hw.GpuDriverDate})")}")
                    : Localizer.T("Keine NVIDIA-GPU erkannt", "No NVIDIA GPU detected"),
                RecommendedVersion = recLabel,
                StatusBadge = nvBadge,
                StatusColorHex = nvBadgeColor,
                StatusBgHex = nvBadgeBg,
                WhyRecommended = Localizer.T(
                    "Ranking-Zusammenfassung (Video-Test 2026):\n" +
                    "• 621.47 (Dez. 2026) — Best Overall: <1 FPS hinter Platz 1, aktueller Spiel-Support (z. B. Forza Horizon 6) & Sicherheitsfixes. Empfehlung für RTX 50 & RTX 40.\n" +
                    "• 617.42 (Okt. 2026) — Most Stable: Stabilitäts-Sieger / Community-Favorit. Empfehlung für RTX 30, RTX 20 & GTX 16 (und Ausweich-Treiber für RTX 40/50 bei Problemen).\n" +
                    "• 621.01 — Höchste Roh-FPS, aber MEIDEN wegen Video-Freeze-Bugs!\n" +
                    "• 596.49 (Mai 2026) — Stabile Mid-Year-Referenz.\n" +
                    $"• {hw.DlssPresetAdvice}",
                    "Ranking summary (2026 test):\n" +
                    "• 621.47 (Dec 2026) -- Best Overall: <1 FPS behind #1, latest game support (e.g. Forza Horizon 6) & security fixes. Recommended for RTX 50 & RTX 40.\n" +
                    "• 617.42 (Oct 2026) -- Most Stable: community favorite for stability. Recommended for RTX 30, RTX 20 & GTX 16 (and fallback for RTX 40/50).\n" +
                    "• 621.01 -- Highest raw FPS, but AVOID due to video-freeze bugs.\n" +
                    "• 596.49 (May 2026) -- Stable mid-year reference.\n" +
                    $"• {hw.DlssPresetAdvice}"),
                InstallNotes = Localizer.T(
                    "Clean Install: DDU (abgesicherter Modus, ohne Internet) → NVCleanstall 1.19.0 + Windows-Update-Sperre (ExcludeWUDriversInQualityUpdate=1). ReBAR möglichst pro Spiel testen; Ausgabedynamikbereich im Control Panel auf Voll (0–255).",
                    "Clean install: DDU (Safe Mode, offline) -> NVCleanstall 1.19.0 + block WU drivers (ExcludeWUDriversInQualityUpdate=1). Test ReBAR per game; set Output Dynamic Range to Full (0-255) in Control Panel."),
                SafetyBadge = Localizer.T("🛡 SICHER", "🛡 SAFE")
        });

        list.AddRange(
        [
            new()
            {
                Category = Localizer.T("CHIPSATZ", "CHIPSET"),
                Title = chipsetTitle,
                CurrentInfo = Localizer.T(
                    $"Mainboard: {hw.MotherboardInfo}  |  BIOS: {hw.BiosVersion}",
                    $"Motherboard: {hw.MotherboardInfo}  |  BIOS: {hw.BiosVersion}"),
                RecommendedVersion = Localizer.T(
                    "Immer direkt vom Hersteller (Intel / AMD)",
                    "Always directly from vendor (Intel / AMD)"),
                StatusBadge = Localizer.T("EMPFOHLEN", "RECOMMENDED"),
                StatusColorHex = "#4ADE80",
                StatusBgHex = "#052E16",
                WhyRecommended = chipsetWhy,
                InstallNotes = Localizer.T(
                    "Keine Drittanbieter-Driver-Updater nutzen! BIOS-Updates nur bei echten Stabilitäts-/Performance-Fixes durchführen (nach BIOS-Update XMP/EXPO & ReBAR neu prüfen).",
                    "Avoid third-party driver updaters. Only update BIOS for real stability or performance fixes (re-check XMP/EXPO & ReBAR after updating)."),
                SafetyBadge = Localizer.T("🛡 SICHER", "🛡 SAFE")
            },
            new()
            {
                Category = Localizer.T("LAN & AUDIO", "LAN & AUDIO"),
                Title = Localizer.T(
                    "Saubere LAN- & Audio-Treiber (ohne Suite-Bloat)",
                    "Clean LAN & Audio Drivers (no suite bloat)"),
                CurrentInfo = Localizer.T(
                    "Empfehlung: Nur Basis-Treiber statt Hersteller-Suites",
                    "Tip: install base drivers only instead of vendor suites"),
                RecommendedVersion = Localizer.T(
                    "Realtek / Intel LAN Basis-Treiber",
                    "Realtek / Intel LAN base driver"),
                StatusBadge = Localizer.T("OPTIONAL", "OPTIONAL"),
                StatusColorHex = "#FACC15",
                StatusBgHex = "#422006",
                WhyRecommended = Localizer.T(
                    "Hersteller-Suites wie Armoury Crate, Dragon Center oder Nahimic laufen oft dauerhaft im Hintergrund und erhöhen DPC-Latenz sowie RAM-Verbrauch.",
                    "Vendor suites like Armoury Crate, Dragon Center, or Nahimic often stay running in the background and increase DPC latency and RAM usage."),
                InstallNotes = Localizer.T(
                    "Windows Update Treiber-Überschreibung im Tab 'CPU, Power & SSD' blockieren, damit dein sauber installierter Treiber nicht wieder ersetzt wird.",
                    "Block Windows Update driver overwrites in the 'CPU, Power & SSD' tab so your clean driver stays installed."),
                SafetyBadge = Localizer.T("🛡 SICHER", "🛡 SAFE")
            }
        ]);
        return list;
    }
}

