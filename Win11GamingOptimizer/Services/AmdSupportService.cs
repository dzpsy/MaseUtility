using System.IO;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public sealed class AmdSettingRecommendation
{
    public required string Setting { get; init; }
    public required string RecommendedValue { get; init; }
    public required string BadgeColorHex { get; init; }
    public required string BadgeBgHex { get; init; }
    public required string Reason { get; init; }
    public string SourceNote { get; init; } = string.Empty;
}

public static class AmdSupportService
{
    public const string AmdDriversOfficialUrl = "https://www.amd.com/en/support/download/drivers.html";
    public const string RadeonSlimmerOfficialUrl = "https://github.com/GSDragoon/RadeonSoftwareSlimmer/releases";

    public static (int DeletedFiles, long FreedBytes, List<string> CleanedDirs) ClearAmdShaderCaches(Action<string> log)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dirs = new[]
        {
            Path.Combine(localAppData, "D3DSCache"),
            Path.Combine(localAppData, "AMD", "DxCache"),
            Path.Combine(localAppData, "AMD", "DxcCache"),
            Path.Combine(localAppData, "AMD", "GLCache"),
            Path.Combine(localAppData, "AMD", "VkCache")
        };

        int deleted = 0;
        long freed = 0;
        var cleaned = new List<string>();

        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            log(Localizer.T($"Bereinige AMD-/DX-Shader-Cache: {dir}", $"Cleaning AMD/DX shader cache: {dir}"));
            var (d, f) = DebloatAndMaintenanceService.DeleteFilesInDirectorySafe(dir);
            deleted += d;
            freed += f;
            cleaned.Add(dir);
        }

        log(Localizer.T(
            $"AMD Shader-Cache bereinigt: {deleted} Dateien entfernt ({freed / (1024d * 1024d):0.0} MB frei).",
            $"AMD shader cache cleared: {deleted} files deleted ({freed / (1024d * 1024d):0.0} MB freed)."));
        return (deleted, freed, cleaned);
    }

    public static List<AmdSettingRecommendation> BuildAdrenalinRecommendations(HardwareInfo hw)
    {
        int cap = Math.Max(60, hw.MonitorRefreshHz > 60 ? hw.MonitorRefreshHz - 3 : 57);

        return
        [
            new()
            {
                Setting = Localizer.T("AMD Anti-Lag 2 / Anti-Lag (1)", "AMD Anti-Lag 2 / Anti-Lag (1)"),
                RecommendedValue = Localizer.T("Anti-Lag 2: AN (im Spiel)", "Anti-Lag 2: ON (in-game)"),
                BadgeColorHex = "#4ADE80",
                BadgeBgHex = "#0D261B",
                Reason = Localizer.T(
                    "Nutze Anti-Lag 2 direkt im Spiel, wenn unterstützt (z. B. CS2, Dota 2) — echtes Engine-Gegenstück zu NVIDIA Reflex. Den Treiber-Schalter Anti-Lag (1) nur bei ~99 % GPU-Limit aktivieren; bei CPU-Limit oder festem FPS-Cap bringt er kaum Vorteil.",
                    "Use Anti-Lag 2 inside supported games (e.g. CS2, Dota 2) -- true engine-level equivalent to NVIDIA Reflex. Only enable driver Anti-Lag (1) when GPU-bound (~99%); it adds little value under a CPU limit or strict FPS cap."),
                SourceNote = Localizer.T("Quelle: AMD / GPUOpen, Battle(non)sense, Hardware Unboxed", "Source: AMD / GPUOpen, Battle(non)sense, Hardware Unboxed")
            },
            new()
            {
                Setting = Localizer.T("FreeSync + FPS-Limit (VRR)", "FreeSync + FPS Cap (VRR)"),
                RecommendedValue = Localizer.T($"FreeSync AN · Cap {cap} FPS", $"FreeSync ON · Cap {cap} FPS"),
                BadgeColorHex = "#4ADE80",
                BadgeBgHex = "#0D261B",
                Reason = Localizer.T(
                    $"Bei {hw.MonitorRefreshHz} Hz das Limit knapp unter die Bildwiederholrate setzen ({cap} FPS = Monitor-Hz - 3). Beste Latenz-Reihenfolge: 1) Guter In-Game-Limiter → 2) Radeon Chill mit Min = Max = {cap} (geringerer Lag als altes FRTC) → 3) RTSS für maximal glatte Frametimes.",
                    $"At {hw.MonitorRefreshHz} Hz, cap just below refresh rate ({cap} FPS = Monitor Hz - 3). Best latency order: 1) Good in-game limiter -> 2) Radeon Chill with Min = Max = {cap} (lower lag than legacy FRTC) -> 3) RTSS for flattest frametimes."),
                SourceNote = Localizer.T("Quelle: Blur Busters, Battle(non)sense", "Source: Blur Busters, Battle(non)sense")
            },
            new()
            {
                Setting = Localizer.T("Radeon Boost, AFMF, HYPR-RX & Enhanced Sync", "Radeon Boost, AFMF, HYPR-RX & Enhanced Sync"),
                RecommendedValue = Localizer.T("AUS (Competitive)", "OFF (Competitive)"),
                BadgeColorHex = "#FBBF24",
                BadgeBgHex = "#422006",
                Reason = Localizer.T(
                    "Radeon Boost senkt die Auflösung bei schnellen Mausbewegungen, AFMF (Frame Gen) erhöht den Input-Lag, HYPR-RX bündelt beides und Enhanced Sync erzeugt oft Mikroruckler unterhalb der Monitor-Hz. Für ruhige Singleplayer-Spiele optional testen.",
                    "Radeon Boost drops resolution during fast camera motion, AFMF (Frame Gen) adds input lag, HYPR-RX bundles both, and Enhanced Sync often causes micro-stutter below refresh rate. Only consider for casual single-player games."),
                SourceNote = Localizer.T("Quelle: Krounder, Ancient Gameplays, Hardware Unboxed", "Source: Krounder, Ancient Gameplays, Hardware Unboxed")
            },
            new()
            {
                Setting = Localizer.T("Texturfilterung, Surface Format & Tessellation", "Texture Filtering, Surface Format & Tessellation"),
                RecommendedValue = Localizer.T("Standard/Perf · AN · AMD Opt.", "Standard/Perf · ON · AMD Opt."),
                BadgeColorHex = "#60A5FA",
                BadgeBgHex = "#172554",
                Reason = Localizer.T(
                    "Texturfilterung auf Standard oder Performance, Surface Format Optimization AN und Tessellation Mode auf AMD Optimized begrenzt unnötige GPU-Last bei praktisch identischer Bildqualität.",
                    "Texture Filtering on Standard or Performance, Surface Format Optimization ON, and Tessellation Mode on AMD Optimized trims wasted GPU load with virtually identical image quality."),
                SourceNote = Localizer.T("Quelle: Krounder, Ancient Gameplays", "Source: Krounder, Ancient Gameplays")
            },
            new()
            {
                Setting = "Shader Cache",
                RecommendedValue = Localizer.T("AN (AMD Optimized)", "ON (AMD Optimized)"),
                BadgeColorHex = "#4ADE80",
                BadgeBgHex = "#0D261B",
                Reason = Localizer.T(
                    "Niemals abschalten! Ohne Shader-Cache entstehen massive Nachladeruckler in DX12/Vulkan. Nur einmalig leeren, falls nach einem Treiber-Update plötzlich Stutter auftritt.",
                    "Never disable shader cache or DX12/Vulkan games will stutter heavily. Only clear it once if sudden stutters appear after a driver update."),
                SourceNote = Localizer.T("Quelle: AMD, Ancient Gameplays", "Source: AMD, Ancient Gameplays")
            },
            new()
            {
                Setting = Localizer.T("Registry-Mythen (ULPS & Thermal-Hacks)", "Registry Myths (ULPS & Thermal Hacks)"),
                RecommendedValue = Localizer.T("Nicht anfassen!", "Leave untouched!"),
                BadgeColorHex = "#F87171",
                BadgeBgHex = "#2E1215",
                Reason = Localizer.T(
                    "EnableUlps=0 bringt auf modernen Single-GPU-Desktops 0 % FPS (nur höherer Idle-Verbrauch). PP_ThermalAutoThrottlingEnable=0 deaktiviert den Überhitzungsschutz und ist gefährlich — deshalb bewusst nicht in Mase Utility enthalten.",
                    "EnableUlps=0 yields 0% FPS on modern single-GPU desktops (only raises idle draw). PP_ThermalAutoThrottlingEnable=0 disables thermal protection and is unsafe -- intentionally excluded from Mase Utility."),
                SourceNote = Localizer.T("Quelle: Windows 11 24H2/25H2 Sicherheits-Audit", "Source: Windows 11 24H2/25H2 safety audit")
            }
        ];
    }

    public static List<AmdSettingRecommendation> BuildRyzenX3DChecklist(HardwareInfo hw)
    {
        bool isBalanced = hw.ActivePowerPlanName.Contains("Balanced", StringComparison.OrdinalIgnoreCase)
                       || hw.ActivePowerPlanName.Contains("Ausbalanciert", StringComparison.OrdinalIgnoreCase);

        string planBadge;
        string planFg;
        string planBg;
        if (hw.IsAmdCpu && !isBalanced)
        {
            planBadge = hw.IsDualCcdX3D
                ? Localizer.T("⛔ KRITISCH: NICHT BALANCED", "⛔ CRITICAL: NOT BALANCED")
                : Localizer.T("⚠ AUF BALANCED STELLEN", "⚠ SWITCH TO BALANCED");
            planFg = hw.IsDualCcdX3D ? "#F87171" : "#FBBF24";
            planBg = hw.IsDualCcdX3D ? "#2E1215" : "#422006";
        }
        else
        {
            planBadge = isBalanced
                ? Localizer.T("✓ BALANCED AKTIV", "✓ BALANCED ACTIVE")
                : Localizer.T("EMPFOHLEN: BALANCED", "RECOMMENDED: BALANCED");
            planFg = "#4ADE80";
            planBg = "#0D261B";
        }

        string svcBadge;
        string svcFg;
        string svcBg;
        if (hw.IsDualCcdX3D && !hw.Amd3dVCacheServiceRunning)
        {
            svcBadge = Localizer.T("⛔ DIENST FEHLT / STOP", "⛔ SERVICE MISSING / STOPPED");
            svcFg = "#F87171";
            svcBg = "#2E1215";
        }
        else if (hw.Amd3dVCacheServiceRunning)
        {
            svcBadge = Localizer.T("✓ DIENST AKTIV", "✓ SERVICE RUNNING");
            svcFg = "#4ADE80";
            svcBg = "#0D261B";
        }
        else
        {
            svcBadge = Localizer.T("INFO (X3D CHIPSATZ)", "INFO (X3D CHIPSET)");
            svcFg = "#60A5FA";
            svcBg = "#172554";
        }

        string gmBadge = hw.GameModeEnabled
            ? Localizer.T("✓ GAME MODE AN", "✓ GAME MODE ON")
            : Localizer.T("⚠ GAME MODE AUS", "⚠ GAME MODE OFF");
        string gmFg = hw.GameModeEnabled ? "#4ADE80" : "#FBBF24";
        string gmBg = hw.GameModeEnabled ? "#0D261B" : "#422006";

        return
        [
            new()
            {
                Setting = Localizer.T("Windows-Energieplan: Ausbalanciert (Balanced)", "Windows Power Plan: Balanced"),
                RecommendedValue = planBadge,
                BadgeColorHex = planFg,
                BadgeBgHex = planBg,
                Reason = Localizer.T(
                    $"Aktiver Plan: {hw.ActivePowerPlanName}. AMD validiert Ryzen/X3D-Boost und Core Parking ausdrücklich auf Balanced. Höchstleistung oder Ultimate Performance brechen das CCD-Parking auf Dual-CCD X3D (7900X3D/7950X3D/9900X3D/9950X3D).",
                    $"Active plan: {hw.ActivePowerPlanName}. AMD validates Ryzen/X3D boost and core parking specifically on Balanced. High/Ultimate Performance breaks CCD parking on dual-CCD X3D (7900X3D/7950X3D/9900X3D/9950X3D)."),
                SourceNote = Localizer.T("Quelle: AMD offiziell, Igor's Lab, Bitsum", "Source: AMD official, Igor's Lab, Bitsum")
            },
            new()
            {
                Setting = Localizer.T("AMD 3D V-Cache Performance Optimizer (amd3dvcache)", "AMD 3D V-Cache Performance Optimizer (amd3dvcache)"),
                RecommendedValue = svcBadge,
                BadgeColorHex = svcFg,
                BadgeBgHex = svcBg,
                Reason = Localizer.T(
                    "Kommt mit dem aktuellen AMD Chipsatz-Treiber direkt von amd.com (nicht Windows Update). Unverzichtbar für Dual-CCD X3D, damit Spiele auf dem V-Cache-CCD0 laufen.",
                    "Installed via the latest AMD Chipset Driver from amd.com (not Windows Update). Essential on dual-CCD X3D so games stay pinned to the V-Cache CCD0."),
                SourceNote = Localizer.T("Quelle: AMD offiziell", "Source: AMD official")
            },
            new()
            {
                Setting = Localizer.T("Game Mode & Xbox Game Bar behalten", "Keep Game Mode & Xbox Game Bar"),
                RecommendedValue = gmBadge,
                BadgeColorHex = gmFg,
                BadgeBgHex = gmBg,
                Reason = Localizer.T(
                    "Niemals die Xbox Game Bar aggressiv entfernen! Sie meldet laufende Spiele an den AMD-Optimizer, damit der zweite CCD geparkt wird. Game DVR-Aufnahmen dürfen (und sollten) trotzdem AUS sein.",
                    "Never forcibly uninstall Xbox Game Bar on Ryzen X3D. It signals active games to the AMD optimizer so the secondary CCD is parked. Game DVR recording can (and should) stay OFF."),
                SourceNote = Localizer.T("Quelle: AMD offiziell, Hardware Unboxed", "Source: AMD official, Hardware Unboxed")
            },
            new()
            {
                Setting = Localizer.T("BIOS-Grundlagen (AGESA, EXPO, SAM/ReBAR & CPPC)", "BIOS Essentials (AGESA, EXPO, SAM/ReBAR & CPPC)"),
                RecommendedValue = hw.IsRamSpeedLowWarning
                    ? Localizer.T($"⚠ RAM PRÜFEN ({hw.RamSpeedMt} MT/s)", $"⚠ CHECK RAM ({hw.RamSpeedMt} MT/s)")
                    : Localizer.T("BIOS EMPFEHLUNG", "BIOS CHECKLIST"),
                BadgeColorHex = hw.IsRamSpeedLowWarning ? "#FBBF24" : "#60A5FA",
                BadgeBgHex = hw.IsRamSpeedLowWarning ? "#422006" : "#172554",
                Reason = Localizer.T(
                    "Aktuelles AGESA-BIOS einspielen, EXPO (RAM-Takt wirkt bei Ryzen stark auf 1%-Lows) und Smart Access Memory / ReBAR (UEFI ohne CSM) aktivieren. Auf Dual-CCD X3D zusätzlich CPPC & CPPC Dynamic Preferred Cores = Enabled setzen.",
                    "Update to the latest AGESA BIOS, enable EXPO (memory speed strongly boosts Ryzen 1% lows) and Smart Access Memory / ReBAR (UEFI with CSM off). On dual-CCD X3D, also set CPPC and CPPC Dynamic Preferred Cores = Enabled."),
                SourceNote = Localizer.T("Quelle: AMD offiziell, Krounder", "Source: AMD official, Krounder")
            }
        ];
    }
}

