using System.IO;
using System.ServiceProcess;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class TweakCatalogService
{
    private const string UltimatePowerGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    private const string BalancedPowerGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    private const string SubPciExpress = "501a4d13-42af-4429-9fd1-a8218c268e20";
    private const string GuidAspm = "ee12f906-d277-404b-b6da-e5fa1a576df5";
    private const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3";
    private const string GuidUsbSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
    private const string SubDisk = "0012ee47-9041-4b5d-9b77-535fba8b1442";
    private const string GuidDiskIdle = "6738e2c4-e8a5-4a42-b16a-e040e769756e";
    private const string GuidNvmeIdle = "d639518a-e56d-4345-8af2-b9f32fb26109";

    public static List<TweakItem> BuildCatalog(HardwareInfo hw)
    {
        return
        [
            // ==================== 1. GAMING CORE (8) ====================
            new()
            {
                Id = "windowed_vrr",
                Category = TweakCategory.GamingCore,
                Title = "Windowed Game Optimizations & VRR",
                ShortDescription = Localizer.T(
                    "Upgradet DX10/11-Fensterspiele auf modernes Flip-Model und aktiviert VRR für ältere Spiele.",
                    "Upgrades DX10/11 windowed games to flip model and enables VRR for older titles."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Windows-11-Grafikeinstellung (System → Anzeige → Grafik), vollständig reversibel.",
                    "Official Windows 11 graphics setting (System → Display → Graphics), fully reversible."),
                WhyOn = Localizer.T(
                    "Wandelt ältere DX10/11-Spiele im rahmenlosen Fenster ins moderne Flip-Model um (ca. 1 Frame weniger Latenz gegenüber DWM-Composition) und aktiviert G-Sync/FreeSync-Optimierung (VRROptimizeEnable=1). Die alte Ancels-Batch hatte VRR fälschlich auf 0 gesetzt!",
                    "Upgrades older DX10/11 borderless windowed games to modern flip model (about 1 frame less latency vs. DWM composition) and enables G-Sync/FreeSync optimization (VRROptimizeEnable=1). The old Ancels batch wrongly set VRR to 0!"),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, falls ein sehr altes DX10-Spiel im Fenstermodus Darstellungsfehler zeigt.",
                    "Only disable if a very old DX10 game shows rendering glitches in windowed mode."),
                TechnicalSummary = @"HKCU\SOFTWARE\Microsoft\DirectX\UserGpuPreferences → SwapEffectUpgradeEnable=1;VRROptimizeEnable=1;",
                CheckState = () =>
                {
                    var d = RegistryHelper.GetDirectXGlobalSettings();
                    return d.TryGetValue("SwapEffectUpgradeEnable", out var s) && s == "1"
                        && d.TryGetValue("VRROptimizeEnable", out var v) && v == "1";
                },
                Apply = log => { RegistryHelper.SetDirectXGlobalSettings(true, true); log(Localizer.T("Windowed Game Opt + VRR aktiviert.", "Windowed Game Opt + VRR enabled.")); return true; },
                Revert = log => { RegistryHelper.SetDirectXGlobalSettings(false, false); log(Localizer.T("Windowed Game Opt + VRR deaktiviert.", "Windowed Game Opt + VRR disabled.")); return true; }
            },
            new()
            {
                Id = "hags",
                Category = TweakCategory.GamingCore,
                Title = "Hardware-Accelerated GPU Scheduling (HAGS)",
                ShortDescription = Localizer.T(
                    "Lagert GPU-Scheduling von der CPU direkt auf den Grafikprozessor aus.",
                    "Moves GPU scheduling from the CPU directly to the GPU."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Windows-11-Grafikeinstellung; Standard auf modernen WDDM-3.x-Systemen.",
                    "Official Windows 11 graphics setting; default on modern WDDM 3.x systems."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Entlastet die CPU beim Scheduling und ist Voraussetzung für NVIDIA DLSS 3/4 Frame Generation sowie moderne WDDM-3.x-Features.",
                    "Reduces CPU scheduling overhead and is required for NVIDIA DLSS 3/4 Frame Generation and modern WDDM 3.x features."),
                WhyOff = Localizer.T(
                    "Nur ausschalten bei älteren GPUs (z. B. GTX-1000-Serie) oder falls OBS beim Streaming unter 99 % GPU-Last ruckelt.",
                    "Only turn off on older GPUs (e.g. GTX 1000 series) or if OBS stutters when streaming at 99% GPU load."),
                TechnicalSummary = Localizer.T(
                    @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers → HwSchMode = 2 (AUS: 1)",
                    @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers → HwSchMode = 2 (OFF: 1)"),
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") == 2,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2); log(Localizer.T("HAGS aktiviert (Neustart nötig).", "HAGS enabled (reboot required).")); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1); log(Localizer.T("HAGS deaktiviert (Neustart nötig).", "HAGS disabled (reboot required).")); return true; }
            },
            new()
            {
                Id = "gamemode_dvr",
                Category = TweakCategory.GamingCore,
                Title = Localizer.T(
                    "Game Mode AN + Game DVR Aufnahme AUS",
                    "Game Mode ON + Game DVR Recording OFF"),
                ShortDescription = Localizer.T(
                    "Stoppt Hintergrund-Recording, behält aber die Xbox Game Bar für AMD X3D bei.",
                    "Stops background recording while keeping Xbox Game Bar for AMD X3D."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Nutzt ausschließlich offizielle GameBar/GameDVR-Benutzereinstellungen.",
                    "Uses only official GameBar/GameDVR user settings."),
                WhyOn = Localizer.T(
                    "Game Mode blockiert Windows-Update-Treiberinstallationen während des Spielens. Game DVR AUS verhindert dauerhaftes Hintergrund-Encoding. Die Game Bar bleibt bewusst erhalten, damit AMD Ryzen X3D Spiele korrekt erkennt.",
                    "Game Mode blocks Windows Update driver installs while gaming. Game DVR OFF stops constant background encoding. Game Bar stays intact so AMD Ryzen X3D detects games correctly."),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, wenn du aktiv Clips mit der eingebauten Xbox Game Bar aufnimmst.",
                    "Only disable if you actively record clips with the built-in Xbox Game Bar."),
                TechnicalSummary = @"GameBar\AllowAutoGameMode=1, AutoGameModeEnabled=1; GameDVR\AppCaptureEnabled=0; GameConfigStore\GameDVR_Enabled=0",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\GameBar", "AutoGameModeEnabled") == 1 &&
                    RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\GameBar", "AllowAutoGameMode", 1);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\GameBar", "AutoGameModeEnabled", 1);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0);
                    log(Localizer.T("Game Mode aktiviert & Game DVR Hintergrundaufnahme deaktiviert.", "Game Mode enabled & Game DVR background recording disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 1);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1);
                    log(Localizer.T("Game DVR Hintergrundaufnahme wieder aktiviert.", "Game DVR background recording re-enabled."));
                    return true;
                }
            },
            new()
            {
                Id = "mmcss_games",
                Category = TweakCategory.GamingCore,
                Title = Localizer.T(
                    "MMCSS Gaming-Priorität & SystemResponsiveness",
                    "MMCSS Gaming Priority & SystemResponsiveness"),
                ShortDescription = Localizer.T(
                    "Priorisiert Spiele im Windows-Multimedia-Scheduler und hebt Netzwerk-Drosselung auf.",
                    "Prioritizes games in the Windows multimedia scheduler and removes network throttling."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Dokumentierter Windows-MMCSS-Parameter ohne Stabilitäts- oder Anti-Cheat-Risiko.",
                    "Documented Windows MMCSS parameter with no stability or anti-cheat risk."),
                WhyOn = Localizer.T(
                    "Senkt die reservierte Hintergrund-CPU von 20 % auf 10 %, deaktiviert MMCSS-NetworkThrottling und gibt Spielen hohe GPU-/I/O-Priorität — stabil und ohne Nebenwirkungen.",
                    "Lowers reserved background CPU from 20% to 10%, disables MMCSS NetworkThrottling, and gives games high GPU/I/O priority — stable with no side effects."),
                WhyOff = Localizer.T(
                    "Nur auf reinen Workstations/Audio-Servern nötig, wenn Hintergrundprozesse maximale Bandbreite brauchen.",
                    "Only needed on dedicated workstations or audio servers where background tasks need full bandwidth."),
                TechnicalSummary = @"Multimedia\SystemProfile: SystemResponsiveness=10, NetworkThrottlingIndex=0xFFFFFFFF; Tasks\Games: Priority=6, High",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness") == 10 &&
                    RegistryHelper.ReadDwordUnsigned(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex") == 0xFFFFFFFFu &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority") == 6,
                Apply = log =>
                {
                    const string basePath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                    const string gamesPath = basePath + @"\Tasks\Games";
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, basePath, "SystemResponsiveness", 10);
                    RegistryHelper.WriteDwordUnsigned(RegistryHive.LocalMachine, basePath, "NetworkThrottlingIndex", 0xFFFFFFFFu);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, gamesPath, "GPU Priority", 8);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, gamesPath, "Priority", 6);
                    RegistryHelper.WriteString(RegistryHive.LocalMachine, gamesPath, "Scheduling Category", "High");
                    RegistryHelper.WriteString(RegistryHive.LocalMachine, gamesPath, "SFIO Priority", "High");
                    log(Localizer.T("MMCSS Gaming-Priorität & NetworkThrottlingIndex gesetzt.", "MMCSS gaming priority & NetworkThrottlingIndex applied."));
                    return true;
                },
                Revert = log =>
                {
                    const string basePath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                    const string gamesPath = basePath + @"\Tasks\Games";
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, basePath, "SystemResponsiveness", 20);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, basePath, "NetworkThrottlingIndex", 10);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, gamesPath, "GPU Priority", 8);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, gamesPath, "Priority", 2);
                    RegistryHelper.WriteString(RegistryHive.LocalMachine, gamesPath, "Scheduling Category", "Medium");
                    RegistryHelper.WriteString(RegistryHive.LocalMachine, gamesPath, "SFIO Priority", "Normal");
                    log(Localizer.T("MMCSS auf Windows-Standard zurückgesetzt.", "MMCSS reset to Windows defaults."));
                    return true;
                }
            },
            new()
            {
                Id = "bcdedit_clean",
                Category = TweakCategory.GamingCore,
                Title = Localizer.T(
                    "bcdedit Timer-Overrides bereinigen (Invariant TSC)",
                    "Clean up bcdedit timer overrides (Invariant TSC)"),
                ShortDescription = Localizer.T(
                    "Entfernt veraltete HPET-/Tick-Overrides aus dem Bootloader.",
                    "Removes outdated HPET/tick overrides from the bootloader."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                WindowsDefaultState = true,
                SafetyNote = Localizer.T(
                    "Stellt den sauberen Windows-11-Standard (Invariant TSC) wieder her; entfernt nur Fremd-Overrides.",
                    "Restores the clean Windows 11 default (Invariant TSC); only removes third-party overrides."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Moderne CPUs nutzen den schnellen Hardware-TSC (Invariant TSC). Alte Tweaker erzwingen oft useplatformclock / useplatformtick / disabledynamictick, was auf Windows 11 DPC-Latenz und FPS verschlechtern kann.",
                    "Modern CPUs use the fast hardware TSC (Invariant TSC). Old tweakers often force useplatformclock / useplatformtick / disabledynamictick, which can hurt DPC latency and FPS on Windows 11."),
                WhyOff = Localizer.T(
                    "Nur relevant, wenn du explizit für ein Diagnose-Setup einen synthetischen Timer erzwingen willst.",
                    "Only relevant if you explicitly need to force a synthetic timer for diagnostics."),
                TechnicalSummary = "bcdedit /deletevalue useplatformclock | useplatformtick | disabledynamictick",
                CheckState = () =>
                {
                    var res = CommandRunner.Run("bcdedit.exe", "/enum {current}", 10000);
                    if (!res.Success) return null;
                    var t = res.StdOut;
                    return !t.Contains("useplatformclock", StringComparison.OrdinalIgnoreCase)
                        && !t.Contains("useplatformtick", StringComparison.OrdinalIgnoreCase)
                        && !t.Contains("disabledynamictick", StringComparison.OrdinalIgnoreCase);
                },
                Apply = log =>
                {
                    foreach (var v in new[] { "useplatformclock", "useplatformtick", "disabledynamictick" })
                        CommandRunner.Run("bcdedit.exe", $"/deletevalue {v}", 10000);
                    log(Localizer.T("bcdedit Timer-Overrides bereinigt (Windows 11 Standard / Invariant TSC).", "bcdedit timer overrides removed (Windows 11 default / Invariant TSC)."));
                    return true;
                },
                Revert = log =>
                {
                    log(Localizer.T("bcdedit ist bereits im sauberen Windows-Standard (kein Rollback nötig).", "bcdedit is already at clean Windows defaults (no rollback needed)."));
                    return true;
                }
            },
            new()
            {
                Id = "global_timer_res",
                Category = TweakCategory.GamingCore,
                Title = "Windows 11 Global Timer Resolution",
                ShortDescription = Localizer.T(
                    "Stellt globale timeBeginPeriod-Auflösung (0,5 / 1 ms) wieder her.",
                    "Restores global timeBeginPeriod resolution (0.5 / 1 ms)."),
                Recommendation = hw.IsLaptop ? RecommendationLevel.RecommendedOff : RecommendationLevel.Optional,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Stabil auf Desktop-PCs; auf Laptops erhöhter Akkuverbrauch durch weniger tiefe Idle-States.",
                    "Stable on desktops; higher battery drain on laptops due to fewer deep idle states."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Seit Windows 11 drosselt Microsoft Timer-Anfragen pro Prozess (und fällt bei verdeckten Fenstern auf 15,6 ms zurück). Mit =1 gilt die feine Auflösung systemweit → ruhigeres Frame-Pacing.",
                    "Since Windows 11, timer requests are scoped per process (falling back to 15.6 ms for occluded windows). Setting =1 applies the fine resolution system-wide for smoother frame pacing."),
                WhyOff = Localizer.T(
                    "Auf Laptops ausschalten: CPUs wachen öfter aus tiefen Idle-States auf (etwas höherer Akkuverbrauch).",
                    "Disable on laptops: CPUs wake more often from deep idle states (slightly higher battery draw)."),
                TechnicalSummary = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel → GlobalTimerResolutionRequests = 1",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests") == 1,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests", 1); log(Localizer.T("GlobalTimerResolutionRequests aktiviert (Neustart nötig).", "GlobalTimerResolutionRequests enabled (reboot required).")); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests"); log(Localizer.T("GlobalTimerResolutionRequests entfernt (Neustart nötig).", "GlobalTimerResolutionRequests removed (reboot required).")); return true; }
            },
            new()
            {
                Id = "win32_priority",
                Category = TweakCategory.GamingCore,
                Title = "Win32PrioritySeparation (Gaming 0x26)",
                ShortDescription = Localizer.T(
                    "Kurze, variable CPU-Zeitscheiben mit 3:1 Vordergrund-Boost.",
                    "Short, variable CPU quanta with 3:1 foreground boost."),
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Sicher, aber Wirkung ist je nach Spiel/Multitasking systemabhängig (Standard: 2).",
                    "Safe, though impact depends on the game and multitasking workload (default: 2)."),
                WhyOn = Localizer.T(
                    "Wert 38 (0x26) priorisiert das aktive Spiel mit schnellen Zeitscheiben und verbessert oft 1%-Lows sowie Maus-Direktheit.",
                    "Value 38 (0x26) prioritizes the active game with short quanta and often improves 1% lows and mouse feel."),
                WhyOff = Localizer.T(
                    "Windows-Standard (2) ist für Multitasking/Rendering ausgewogener; bei Bedarf direkt vergleichbar.",
                    "Windows default (2) is more balanced for multitasking and rendering; easy to compare."),
                TechnicalSummary = Localizer.T(
                    @"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl → Win32PrioritySeparation = 38 / 0x26 (auch 0x2A / 0x18 wählbar, Standard: 2)",
                    @"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl → Win32PrioritySeparation = 38 / 0x26 (also 0x2A / 0x18 selectable, default: 2)"),
                CheckState = () =>
                {
                    var cur = ReadWin32PrioritySeparation();
                    return cur is 38 or 42 or 26 or 24;
                },
                Apply = log => WriteWin32PrioritySeparation(38, log),
                Revert = log => WriteWin32PrioritySeparation(2, log)
            },
            new()
            {
                Id = "disable_mpo",
                Category = TweakCategory.GamingCore,
                Title = Localizer.T(
                    "Multiplane Overlay (MPO) deaktivieren (Stutter-Fix)",
                    "Disable Multiplane Overlay (MPO) (stutter fix)"),
                ShortDescription = Localizer.T(
                    "Nur einschalten bei Multi-Monitor-/Alt-Tab-Flackern unter 24H2/25H2.",
                    "Only enable for multi-monitor or Alt-Tab flicker on 24H2/25H2."),
                Recommendation = RecommendationLevel.RecommendedOff,
                Safety = SafetyLevel.UnsafeRisk,
                SafetyNote = Localizer.T(
                    "Umgeht Hardware-Overlay-Pfad von DWM; kann Latenz erhöhen oder VRR-/HDR-Verhalten stören.",
                    "Bypasses DWM hardware overlays; can increase latency or affect VRR/HDR behavior."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Kann auf Windows 11 24H2/25H2 bei Multi-Monitor + VRR + Discord/Chrome mit Hardwarebeschleunigung schwarzes Flackern oder Stutter beheben.",
                    "Can fix black flicker or stutter on Windows 11 24H2/25H2 with multi-monitor + VRR + hardware-accelerated Discord/Chrome."),
                WhyOff = Localizer.T(
                    "Standardmäßig AUS lassen (= MPO bleibt AN)! Aktives MPO senkt die Render-Latenz und spart GPU-Overhead im Fenstermodus.",
                    "Leave OFF by default (= MPO stays ON)! Active MPO lowers render latency and reduces GPU overhead in windowed mode."),
                TechnicalSummary = Localizer.T(
                    @"HKLM\SOFTWARE\Microsoft\Windows\Dwm → OverlayTestMode = 5 (Standard: Wert fehlt)",
                    @"HKLM\SOFTWARE\Microsoft\Windows\Dwm → OverlayTestMode = 5 (default: value absent)"),
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode") == 5,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5); log(Localizer.T("MPO deaktiviert (OverlayTestMode=5, Neustart nötig).", "MPO disabled (OverlayTestMode=5, reboot required).")); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode"); log(Localizer.T("MPO wieder aktiviert (Standard, Neustart nötig).", "MPO re-enabled (default, reboot required).")); return true; }
            },

            // ==================== 2. NVIDIA GPU (3) ====================
            new()
            {
                Id = "gpu_msi",
                Category = TweakCategory.NvidiaGpu,
                Title = "GPU MSI-Mode (Message Signaled Interrupts)",
                ShortDescription = Localizer.T(
                    "Aktiviert latenzarme MSI-Interrupts für alle PCIe-GPUs (WMIC-frei).",
                    "Enables low-latency MSI interrupts for all PCIe GPUs (no WMIC)."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                WindowsDefaultState = true,
                SafetyNote = Localizer.T(
                    "Windows-11-Standard für moderne PCIe-GPUs. Revert lässt MSISupported sicher auf 1 (kein Legacy-INTx-Downgrade!).",
                    "Windows 11 default for modern PCIe GPUs. Revert safely keeps MSISupported at 1 (no legacy INTx downgrade!)."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Ersetzt geteilte Legacy-IRQs durch moderne PCIe-MSI-Interrupts → geringere DPC-Latenz. Nutzt PowerShell/CIM statt entferntem wmic.exe.",
                    "Replaces shared legacy IRQs with modern PCIe MSI interrupts for lower DPC latency. Uses PowerShell/CIM instead of removed wmic.exe."),
                WhyOff = Localizer.T(
                    "Standardmäßig auf modernen GPUs ohnehin aktiv; kein Grund auszuschalten.",
                    "Already enabled by default on modern GPUs; no reason to disable."),
                TechnicalSummary = @"Win32_VideoController → HKLM\SYSTEM\CurrentControlSet\Enum\<PNPDeviceID>\...\MSISupported = 1",
                CheckState = () => CheckPciMsiState("Win32_VideoController"),
                Apply = log => SetPciMsiState("Win32_VideoController", 1, log),
                Revert = log =>
                {
                    log(Localizer.T(
                        "GPU MSI-Mode bleibt aus Sicherheitsgründen auf 1 (Windows-11-Standard für PCIe-GPUs; Legacy-INTx würde Instabilität riskieren).",
                        "GPU MSI mode kept at 1 for safety (Windows 11 default for PCIe GPUs; legacy INTx risks instability)."));
                    return true;
                }
            },
            new()
            {
                Id = "nvidia_telemetry",
                Category = TweakCategory.NvidiaGpu,
                Title = Localizer.T(
                    "NVIDIA Telemetrie-Tasks deaktivieren",
                    "Disable NVIDIA telemetry tasks"),
                ShortDescription = Localizer.T(
                    "Stoppt NvTmRep/NvTmMon Crash- & Telemetrie-Aufgaben sicher.",
                    "Safely stops NvTmRep/NvTmMon crash & telemetry tasks."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Deaktiviert nur Crash-/Telemetrie-Uploads; NVIDIA-Treiber, TDR & ShadowPlay bleiben unangetastet.",
                    "Only disables crash/telemetry uploads; NVIDIA driver, TDR & ShadowPlay stay untouched."),
                WhyOn = Localizer.T(
                    "Verhindert Hintergrund-Telemetrie-Uploads, ohne Treiberstabilität (TDR), WriteCombining oder die NVIDIA App zu beschädigen.",
                    "Stops background telemetry uploads without affecting driver stability (TDR), WriteCombining, or the NVIDIA App."),
                WhyOff = Localizer.T(
                    "Nur anlassen, wenn du automatische Crash-Berichte an NVIDIA senden möchtest.",
                    "Only leave on if you want to send automatic crash reports to NVIDIA."),
                TechnicalSummary = "Disable-ScheduledTask NvTmRep*, NvTmMon* + NvControlPanel2 OptInOrOutPreference=0",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\NVIDIA Corporation\NvControlPanel2\Client", "OptInOrOutPreference") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\NVIDIA Corporation\NvControlPanel2\Client", "OptInOrOutPreference", 0);
                    CommandRunner.RunPowerShell("Get-ScheduledTask -TaskName 'NvTmRep*','NvTmMon*' -ErrorAction SilentlyContinue | Disable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null", 20000);
                    log(Localizer.T("NVIDIA Telemetrie-Tasks & Opt-In deaktiviert.", "NVIDIA telemetry tasks & opt-in disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\NVIDIA Corporation\NvControlPanel2\Client", "OptInOrOutPreference", 1);
                    CommandRunner.RunPowerShell("Get-ScheduledTask -TaskName 'NvTmRep*','NvTmMon*' -ErrorAction SilentlyContinue | Enable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null", 20000);
                    log(Localizer.T("NVIDIA Telemetrie-Tasks wieder aktiviert.", "NVIDIA telemetry tasks re-enabled."));
                    return true;
                }
            },
            new()
            {
                Id = "nvidia_disable_pstates",
                Category = TweakCategory.NvidiaGpu,
                Title = Localizer.T(
                    "NVIDIA Dynamic P-States deaktivieren (KBoost)",
                    "Disable NVIDIA Dynamic P-States (KBoost)"),
                ShortDescription = Localizer.T(
                    "Zwingt die GPU permanent in den höchsten Taktzustand (dynamische Suche statt \\0000).",
                    "Locks the GPU to its highest clock state (dynamic lookup instead of \\0000)."),
                Recommendation = RecommendationLevel.RecommendedOff,
                Safety = SafetyLevel.UnsafeRisk,
                SafetyNote = Localizer.T(
                    "Dauerhafte Maximal-Taktrate: 30–60 W höherer Idle-Verbrauch, höhere Temperaturen & Lüfterlärm.",
                    "Constant max clocks: 30-60 W higher idle power draw, warmer GPU & louder fans."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Kann in sehr CPU-limitierten Low-GPU-Load-Spielen (z. B. CS2 1080p Low) minimale Taktsprünge verhindern.",
                    "Can prevent minor clock dips in very CPU-bound low-GPU-load games (e.g. CS2 1080p Low)."),
                WhyOff = Localizer.T(
                    "Deutlich höherer Idle-Stromverbrauch (30–60 W), wärmere GPU & lauterer Lüfter. Besser über 'Maximale Leistung bevorzugen' in deiner .nip regeln!",
                    "Much higher idle power draw (30-60 W), hotter GPU & louder fans. Better handled via 'Prefer maximum performance' in your .nip profile!"),
                TechnicalSummary = @"HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-...}\<NVIDIA> → DisableDynamicPstate = 1",
                CheckState = () => CheckNvidiaDisablePstate(),
                Apply = log => SetNvidiaDisablePstate(true, log),
                Revert = log => SetNvidiaDisablePstate(false, log)
            },

            // ==================== 3. CPU, POWER & STORAGE (8) ====================
            new()
            {
                Id = "powerplan_tune",
                Category = TweakCategory.CpuPowerStorage,
                Title = Localizer.T(
                    "Aktiven Energieplan tunen (Balanced bleibt erhalten!)",
                    "Tune active power plan (keeps Balanced!)"),
                ShortDescription = Localizer.T(
                    "Schaltet PCIe ASPM, USB Selective Suspend & HDD-Sleep im aktiven Plan aus.",
                    "Disables PCIe ASPM, USB Selective Suspend & HDD sleep in the active plan."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Löscht keine Energiepläne und erhält AMD-X3D- & Intel-Hybrid-Scheduling vollständig.",
                    "Does not delete power plans and keeps AMD X3D & Intel hybrid scheduling intact."),
                WhyOn = Localizer.T(
                    "Löscht KEINE Windows-Standardpläne! Erhält Balanced (zwingend für AMD Ryzen X3D Core Parking & Intel Thread Director), verhindert aber PCIe-, USB- und Laufwerks-Aufwachlatenzen.",
                    "Does NOT delete default Windows plans! Keeps Balanced (required for AMD Ryzen X3D Core Parking & Intel Thread Director), while avoiding PCIe, USB, and disk wake latency."),
                WhyOff = Localizer.T(
                    "Auf Laptops im Akkubetrieb sollten PCIe ASPM und USB Selective Suspend aktiv bleiben.",
                    "On laptops running on battery, PCIe ASPM and USB Selective Suspend should stay enabled."),
                TechnicalSummary = "powercfg /setacvalueindex SCHEME_CURRENT → PCIe ASPM=0, USB Suspend=0, Disk Idle=0",
                CheckState = () => CheckPowerSettingAc(SubPciExpress, GuidAspm) == 0
                                && CheckPowerSettingAc(SubUsb, GuidUsbSuspend) == 0
                                && CheckPowerSettingAc(SubDisk, GuidDiskIdle) == 0,
                Apply = log =>
                {
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubPciExpress} {GuidAspm} 0", 10000);
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubUsb} {GuidUsbSuspend} 0", 10000);
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidDiskIdle} 0", 10000);
                    CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
                    log(Localizer.T("Aktiver Energieplan getunt (ASPM=0, USB-Suspend=0, Disk-Sleep=0).", "Active power plan tuned (ASPM=0, USB-Suspend=0, Disk-Sleep=0)."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubPciExpress} {GuidAspm} 1", 10000);
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubUsb} {GuidUsbSuspend} 1", 10000);
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidDiskIdle} 1200", 10000);
                    CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
                    log(Localizer.T("Energieplan-Subsettings auf Windows-Standard zurückgesetzt.", "Power plan subsettings reset to Windows defaults."));
                    return true;
                }
            },
            new()
            {
                Id = "nvme_idle_timeout",
                Category = TweakCategory.CpuPowerStorage,
                Title = Localizer.T(
                    "NVMe Idle Timeout auf Netzbetrieb deaktivieren",
                    "Disable NVMe idle timeout on AC power"),
                ShortDescription = Localizer.T(
                    "Verhindert aggressives APST-Schlafengehen der SSD beim Textur-/Map-Streaming.",
                    "Prevents aggressive SSD APST sleep during texture and map streaming."),
                Recommendation = hw.IsLaptop ? RecommendationLevel.Optional : RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Auf Desktop-PCs sicher; auf Laptops oder kompakten Mini-PCs leicht höhere SSD-Leerlauftemperatur.",
                    "Safe on desktops; slightly higher idle SSD temperature on laptops or compact mini-PCs."),
                WhyOn = Localizer.T(
                    "Manche NVMe-SSDs wechseln nach wenigen Millisekunden in tiefe Stromsparmodi; beim Nachladen von Spiel-Assets entsteht sonst ein kurzer Frame-Time-Spike.",
                    "Some NVMe SSDs drop into deep sleep after a few milliseconds, causing short frame-time spikes when streaming game assets."),
                WhyOff = Localizer.T(
                    "Auf Laptops senkt das Standard-Timeout (100 ms) leicht die SSD-Temperatur und schont den Akku.",
                    "On laptops, the default timeout (100 ms) slightly lowers SSD temps and saves battery."),
                TechnicalSummary = @"powercfg /setacvalueindex SCHEME_CURRENT SUB_DISK d639518a-e56d-4345-8af2-b9f32fb26109 0",
                CheckState = () => CheckPowerSettingAc(SubDisk, GuidNvmeIdle) == 0,
                Apply = log =>
                {
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidNvmeIdle} 0", 10000);
                    CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
                    log(Localizer.T("NVMe Primary Idle Timeout (AC) auf 0 ms gesetzt.", "NVMe primary idle timeout (AC) set to 0 ms."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidNvmeIdle} 100", 10000);
                    CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
                    log(Localizer.T("NVMe Primary Idle Timeout (AC) auf 100 ms zurückgesetzt.", "NVMe primary idle timeout (AC) reset to 100 ms."));
                    return true;
                }
            },
            new()
            {
                Id = "fast_startup_off",
                Category = TweakCategory.CpuPowerStorage,
                Title = Localizer.T(
                    "Windows Schnellstart (Fast Startup) deaktivieren",
                    "Disable Windows Fast Startup"),
                ShortDescription = Localizer.T(
                    "Erzwingt sauberen Kaltstart statt Hybrid-Ruhezustand.",
                    "Forces a clean cold boot instead of hybrid hibernation."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Erhöht sogar die Langzeit-Stabilität, da Kernel & Treiber bei jedem Boot frisch initialisiert werden.",
                    "Improves long-term stability since kernel & drivers initialize fresh on every boot."),
                WhyOn = Localizer.T(
                    "Fast Startup konserviert Kernel- und Treiberzustände auf der SSD. Das führt oft zu mitgeschleppten RAM-Leaks, Stuttern oder BSODs. Auf NVMe-SSDs kostet ein echter Kaltstart <2 Sekunden.",
                    "Fast Startup saves kernel and driver state to the SSD, often carrying over RAM leaks, stutters, or BSODs. On NVMe SSDs a true cold boot adds <2 seconds."),
                WhyOff = Localizer.T(
                    "Nur anlassen, falls jede Boot-Sekunde auf einem älteren Laptop zählt.",
                    "Only leave on if every boot second matters on an older laptop."),
                TechnicalSummary = Localizer.T(
                    @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power → HiberbootEnabled = 0 (Standard: 1)",
                    @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power → HiberbootEnabled = 0 (default: 1)"),
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled") == 0,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0); log(Localizer.T("Fast Startup deaktiviert.", "Fast Startup disabled.")); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1); log(Localizer.T("Fast Startup aktiviert.", "Fast Startup enabled.")); return true; }
            },
            new()
            {
                Id = "power_throttling_off",
                Category = TweakCategory.CpuPowerStorage,
                Title = Localizer.T(
                    "Windows Power Throttling deaktivieren",
                    "Disable Windows Power Throttling"),
                ShortDescription = Localizer.T(
                    "Verhindert aggressives Drosseln von Begleitprozessen (Discord, Audio, Anti-Cheat).",
                    "Prevents aggressive throttling of helper apps (Discord, audio, anti-cheat)."),
                Recommendation = hw.IsLaptop ? RecommendationLevel.RecommendedOff : RecommendationLevel.Optional,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Auf Intel-Hybrid-CPUs (P-/E-Cores) & Laptops besser auf Standard (AUS) lassen.",
                    "Better left at default (OFF) on Intel hybrid CPUs (P-/E-cores) & laptops."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Hält Discord, Voice-Tools, Streaming-Software und Anti-Cheat-Helfer ohne künstliches CPU-Limit.",
                    "Keeps Discord, voice apps, streaming tools, and anti-cheat helpers free of artificial CPU limits."),
                WhyOff = Localizer.T(
                    "Auf Laptops spart Power Throttling Akku; auf Intel Hybrid-CPUs kann es Hintergrundlast effizient auf E-Cores lenken.",
                    "Saves battery on laptops; on Intel hybrid CPUs it can steer background load onto E-cores."),
                TechnicalSummary = @"HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling → PowerThrottlingOff = 1",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff") == 1,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1); log(Localizer.T("Power Throttling deaktiviert.", "Power Throttling disabled.")); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 0); log(Localizer.T("Power Throttling auf Standard aktiviert.", "Power Throttling reset to default (enabled).")); return true; }
            },
            new()
            {
                Id = "ntfs_ssd",
                Category = TweakCategory.CpuPowerStorage,
                Title = Localizer.T(
                    "NTFS & SSD-TRIM Optimierung",
                    "NTFS & SSD TRIM optimization"),
                ShortDescription = Localizer.T(
                    "Deaktiviert LastAccess-Zeitstempel und stellt TRIM sicher (ohne schädliches mftzone 4).",
                    "Disables LastAccess timestamps and ensures TRIM is active (without harmful mftzone 4)."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle fsutil-Standardoption; reduziert unnötige Schreiblast auf NVMe-SSDs.",
                    "Official fsutil option; reduces unnecessary write load on NVMe SSDs."),
                WhyOn = Localizer.T(
                    "Spart unnötige SSD-Schreibvorgänge bei jedem Dateilesen und garantiert aktives SSD-TRIM.",
                    "Avoids unnecessary SSD writes on file reads and ensures SSD TRIM is active."),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, falls spezielle Backup-Software NTFS LastAccess-Timestamps benötigt.",
                    "Only disable if specialized backup software needs NTFS LastAccess timestamps."),
                TechnicalSummary = "fsutil behavior set disablelastaccess 1 | disabledeletenotify 0 | encryptpagingfile 0",
                CheckState = () =>
                {
                    var res = CommandRunner.Run("fsutil.exe", "behavior query disablelastaccess", 10000);
                    return res.Success && res.StdOut.Contains("= 1", StringComparison.Ordinal);
                },
                Apply = log =>
                {
                    CommandRunner.Run("fsutil.exe", "behavior set disablelastaccess 1", 10000);
                    CommandRunner.Run("fsutil.exe", "behavior set disabledeletenotify 0", 10000);
                    CommandRunner.Run("fsutil.exe", "behavior set encryptpagingfile 0", 10000);
                    log(Localizer.T("NTFS LastAccess deaktiviert & TRIM/Pagefile-Crypto geprüft.", "NTFS LastAccess disabled & TRIM/pagefile encryption checked."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("fsutil.exe", "behavior set disablelastaccess 2", 10000);
                    log(Localizer.T("NTFS LastAccess auf Windows-Standard (2 = Systemverwaltet) zurückgesetzt.", "NTFS LastAccess reset to Windows default (2 = system managed)."));
                    return true;
                }
            },
            new()
            {
                Id = "memory_compression_off",
                Category = TweakCategory.Ram,
                Title = Localizer.T(
                    "RAM Memory Compression deaktivieren",
                    "Disable RAM Memory Compression"),
                ShortDescription = hw.RamTotalGb >= 32
                    ? Localizer.T($"Bei dir sinnvoll ({hw.RamTotalGb:0.#} GB RAM erkannt).", $"Sensible on your PC ({hw.RamTotalGb:0.#} GB RAM detected).")
                    : Localizer.T($"Bei dir NICHT empfohlen ({hw.RamTotalGb:0.#} GB RAM < 32 GB).", $"NOT recommended on your PC ({hw.RamTotalGb:0.#} GB RAM < 32 GB)."),
                Recommendation = hw.RamTotalGb >= 32 ? RecommendationLevel.Optional : RecommendationLevel.RecommendedOff,
                Safety = hw.RamTotalGb >= 32 ? SafetyLevel.Conditional : SafetyLevel.UnsafeRisk,
                SafetyNote = hw.RamTotalGb >= 32
                    ? Localizer.T("Mit ≥32 GB RAM vertretbar, bei sehr RAM-hungrigem Multitasking ggf. wieder einschalten.", "Acceptable with ≥32 GB RAM; re-enable if you run heavy RAM multitasking.")
                    : Localizer.T("Bei <32 GB RAM drohen Auslagerungs-Ruckler (Pagefile-Stutter) und OOM-Fehler!", "Under 32 GB RAM this can cause pagefile stutter and out-of-memory errors!"),
                WhyOn = Localizer.T(
                    "Ab 32 GB+ RAM spart das Abschalten minimale CPU-Last bei der Speicherverwaltung, da genug freier physischer Speicher vorhanden ist.",
                    "With 32 GB+ RAM, turning this off saves minor memory-management CPU load since plenty of physical RAM is free."),
                WhyOff = Localizer.T(
                    "Bei 16 GB RAM verhindert Memory Compression teure SSD-Pagefile-Zugriffe (Mikroruckler).",
                    "On 16 GB RAM, Memory Compression avoids costly SSD pagefile reads (micro-stutters)."),
                TechnicalSummary = "Disable-MMAgent -MemoryCompression (Revert: Enable-MMAgent -MemoryCompression)",
                RequiresReboot = true,
                CheckState = () =>
                {
                    var mm = RamOptimizerService.GetMmAgentState();
                    if (!mm.SysMainRunning) return true;
                    return mm.MemoryCompression.HasValue ? !mm.MemoryCompression.Value : null;
                },
                Apply = log =>
                {
                    var res = CommandRunner.RunPowerShell("Disable-MMAgent -MemoryCompression -ErrorAction Stop", 20000);
                    log(res.Success
                        ? Localizer.T("Memory Compression deaktiviert.", "Memory Compression disabled.")
                        : Localizer.T($"Hinweis/Fehler: {res.StdErr}", $"Note/error: {res.StdErr}"));
                    return res.Success || !RamOptimizerService.GetMmAgentState().SysMainRunning;
                },
                Revert = log =>
                {
                    var res = CommandRunner.RunPowerShell("Enable-MMAgent -MemoryCompression -ErrorAction Stop", 20000);
                    log(res.Success
                        ? Localizer.T("Memory Compression aktiviert.", "Memory Compression enabled.")
                        : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
                    return res.Success;
                }
            },
            new()
            {
                Id = "ram_page_combining_off",
                Category = TweakCategory.Ram,
                Title = Localizer.T(
                    "RAM Page Combining deaktivieren (SYNEZ)",
                    "Disable RAM Page Combining (SYNEZ)"),
                ShortDescription = Localizer.T(
                    "Stoppt periodische Hintergrund-RAM-Scans nach doppelten Speicherseiten.",
                    "Stops periodic background RAM scans for duplicate memory pages."),
                Recommendation = hw.RamTotalGb >= 15.5 ? RecommendationLevel.Optional : RecommendationLevel.RecommendedOff,
                Safety = hw.RamTotalGb >= 15.5 ? SafetyLevel.Conditional : SafetyLevel.UnsafeRisk,
                SafetyNote = hw.RamTotalGb >= 15.5
                    ? Localizer.T("Ab 16 GB RAM unbedenklich und jederzeit umkehrbar (Neustart erforderlich).", "Safe at 16 GB RAM or more and reversible anytime (reboot required).")
                    : Localizer.T("Bei unter 16 GB RAM hilft Page Combining, knappen Speicher einzusparen.", "Below 16 GB RAM, Page Combining helps save tight memory."),
                WhyOn = Localizer.T(
                    "Verhindert, dass Windows während des Spielens deinen gesamten RAM nach Duplikaten scannt (spart Hintergrund-CPU-Zyklen).",
                    "Stops Windows from scanning all of RAM for duplicate pages while gaming (saves background CPU cycles)."),
                WhyOff = Localizer.T(
                    "Auf PCs mit wenig RAM (≤8–12 GB) kann Page Combining einige hundert MB sparen.",
                    "On low-RAM PCs (≤8-12 GB), Page Combining can save a few hundred MB."),
                TechnicalSummary = "HKLM\\...\\Memory Management\\DisablePageCombining=1 + Disable-MMAgent -PageCombining",
                RequiresReboot = true,
                CheckState = () =>
                {
                    var v = RegistryHelper.ReadDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
                        "DisablePageCombining");
                    return v == 1;
                },
                Apply = log =>
                {
                    RegistryHelper.WriteDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
                        "DisablePageCombining",
                        1);
                    if (RamOptimizerService.GetMmAgentState().SysMainRunning)
                    {
                        CommandRunner.RunPowerShell("Disable-MMAgent -PageCombining -ErrorAction SilentlyContinue", 15000);
                    }
                    log(Localizer.T("RAM Page Combining deaktiviert (DisablePageCombining=1).", "RAM Page Combining disabled (DisablePageCombining=1)."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
                        "DisablePageCombining");
                    if (RamOptimizerService.GetMmAgentState().SysMainRunning)
                    {
                        CommandRunner.RunPowerShell("Enable-MMAgent -PageCombining -ErrorAction SilentlyContinue", 15000);
                    }
                    log(Localizer.T("RAM Page Combining auf Windows-Standard zurückgesetzt.", "RAM Page Combining reset to Windows defaults."));
                    return true;
                }
            },
            new()
            {
                Id = "ram_app_preloading_off",
                Category = TweakCategory.Ram,
                Title = Localizer.T(
                    "App-Prelaunch & Launch-Prefetching aus (SYNEZ)",
                    "Disable app prelaunch & launch prefetching (SYNEZ)"),
                ShortDescription = Localizer.T(
                    "Stoppt das Vorab-Laden von Apps in den RAM — lässt SysMain dabei unangetastet.",
                    "Stops preloading apps into RAM while leaving SysMain untouched."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Sicherer als blindes SysMain-Abschalten: Memory Compression bleibt unabhängig steuerbar.",
                    "Safer than disabling SysMain blindly: Memory Compression stays independently controllable."),
                WhyOn = Localizer.T(
                    "Auf NVMe/SATA-SSDs öffnen Apps auch ohne Preloading sofort, während kein unnötiger RAM vorab belegt wird.",
                    "On NVMe/SATA SSDs, apps open fast without preloading while avoiding wasted RAM."),
                WhyOff = Localizer.T(
                    "Nur auf sehr langsamen mechanischen HDDs kann Vorab-Prefetching spürbar helfen.",
                    "Only noticeably helps on very slow mechanical HDDs."),
                TechnicalSummary = "Disable-MMAgent -ApplicationPreLaunch; Disable-MMAgent -ApplicationLaunchPrefetching",
                RequiresReboot = true,
                CheckState = () =>
                {
                    var mm = RamOptimizerService.GetMmAgentState();
                    if (!mm.SysMainRunning) return true;
                    if (!mm.ApplicationPreLaunch.HasValue || !mm.ApplicationLaunchPrefetching.HasValue) return null;
                    return !mm.ApplicationPreLaunch.Value && !mm.ApplicationLaunchPrefetching.Value;
                },
                Apply = log =>
                {
                    if (!RamOptimizerService.GetMmAgentState().SysMainRunning)
                    {
                        log(Localizer.T("SysMain läuft nicht — App-Preloading ist bereits inaktiv.", "SysMain is not running — app preloading is already inactive."));
                        return true;
                    }
                    var res = CommandRunner.RunPowerShell(
                        "Disable-MMAgent -ApplicationPreLaunch -ErrorAction Stop; Disable-MMAgent -ApplicationLaunchPrefetching -ErrorAction Stop",
                        20000);
                    log(res.Success
                        ? Localizer.T("App-Prelaunch & Launch-Prefetching deaktiviert.", "App prelaunch & launch prefetching disabled.")
                        : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
                    return res.Success;
                },
                Revert = log =>
                {
                    if (!RamOptimizerService.GetMmAgentState().SysMainRunning)
                    {
                        log(Localizer.T("SysMain läuft nicht — Preloading-Standard erst nach Aktivierung von SysMain wirksam.", "SysMain is not running — preloading default takes effect once SysMain is enabled."));
                        return true;
                    }
                    var res = CommandRunner.RunPowerShell(
                        "Enable-MMAgent -ApplicationPreLaunch -ErrorAction Stop; Enable-MMAgent -ApplicationLaunchPrefetching -ErrorAction Stop",
                        20000);
                    log(res.Success
                        ? Localizer.T("App-Prelaunch & Launch-Prefetching aktiviert.", "App prelaunch & launch prefetching enabled.")
                        : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
                    return res.Success;
                }
            },
            new()
            {
                Id = "ram_kernel_in_ram",
                Category = TweakCategory.Ram,
                Title = Localizer.T(
                    "Kernel im RAM halten & NTFS-File-Lookups (SYNEZ)",
                    "Keep kernel in RAM & NTFS file lookups (SYNEZ)"),
                ShortDescription = Localizer.T(
                    "Hält Windows-Kern & Treiber dauerhaft im RAM und vergrößert den NTFS-Metadaten-Cache.",
                    "Keeps Windows kernel & drivers in RAM and grows the NTFS metadata cache."),
                Recommendation = hw.RamTotalGb >= 15.5 ? RecommendationLevel.Optional : RecommendationLevel.RecommendedOff,
                Safety = hw.RamTotalGb >= 15.5 ? SafetyLevel.Conditional : SafetyLevel.UnsafeRisk,
                SafetyNote = hw.RamTotalGb >= 15.5
                    ? Localizer.T("Empfohlen ab 16 GB RAM (benötigt etwas mehr RAM, reduziert aber Kern-/Treiber-Auslagerung).", "Recommended at 16 GB RAM or more (uses slightly more RAM, reduces kernel/driver paging).")
                    : Localizer.T("Bei unter 16 GB RAM überspringen — belegt fest mehr Arbeitsspeicher!", "Skip below 16 GB RAM — reserves more memory permanently!"),
                WhyOn = Localizer.T(
                    "Windows-Kern & Treiber werden nicht auf die SSD ausgelagert, und NTFS-Dateizugriffe beim Streaming in Spielen bleiben reaktionsschnell.",
                    "Windows kernel & drivers are not paged to SSD, and NTFS file lookups during game streaming stay responsive."),
                WhyOff = Localizer.T(
                    "Standard auf Geräten mit wenig RAM (≤8–12 GB), damit jeder freie Megabyte für Programme bleibt.",
                    "Default on low-RAM PCs (≤8-12 GB) so every free megabyte stays available for apps."),
                TechnicalSummary = "DisablePagingExecutive=1 + fsutil behavior set memoryusage 2 (Revert: 0 + 1)",
                RequiresReboot = true,
                CheckState = () =>
                {
                    var dpe = RegistryHelper.ReadDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
                        "DisablePagingExecutive");
                    var nmu = RegistryHelper.ReadDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\FileSystem",
                        "NtfsMemoryUsage");
                    return dpe == 1 && nmu == 2;
                },
                Apply = log =>
                {
                    RegistryHelper.WriteDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
                        "DisablePagingExecutive",
                        1);
                    CommandRunner.Run("fsutil.exe", "behavior set memoryusage 2", 10000);
                    log(Localizer.T("Kernel in RAM aktiviert (DisablePagingExecutive=1) & NTFS memoryusage=2 gesetzt.", "Kernel in RAM enabled (DisablePagingExecutive=1) & NTFS memoryusage=2 applied."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
                        "DisablePagingExecutive",
                        0);
                    CommandRunner.Run("fsutil.exe", "behavior set memoryusage 1", 10000);
                    log(Localizer.T("DisablePagingExecutive=0 & NTFS memoryusage=1 (Standard) wiederhergestellt.", "DisablePagingExecutive=0 & NTFS memoryusage=1 (default) restored."));
                    return true;
                }
            },
            new()
            {
                Id = "ram_hibernation_off",
                Category = TweakCategory.Ram,
                Title = Localizer.T(
                    "Ruhezustand & hiberfil.sys komplett deaktivieren (SYNEZ)",
                    "Disable hibernation & hiberfil.sys (SYNEZ)"),
                ShortDescription = hw.IsLaptop
                    ? Localizer.T("Auf Laptops NICHT empfohlen — entfernt den Ruhezustand (Sleep bleibt).", "NOT recommended on laptops — removes hibernation (Sleep stays).")
                    : Localizer.T("Erzwingt echte Neustarts beim Herunterfahren und gibt oft 6–16 GB SSD-Speicher frei.", "Forces true cold boots on shutdown and often frees 6-16 GB of SSD space."),
                Recommendation = hw.IsLaptop ? RecommendationLevel.RecommendedOff : RecommendationLevel.Optional,
                Safety = hw.IsLaptop ? SafetyLevel.UnsafeRisk : SafetyLevel.Conditional,
                SafetyNote = hw.IsLaptop
                    ? Localizer.T("Laptops verlieren den Ruhezustand (Hibernate), wenn der Akku leerläuft!", "Laptops lose hibernation (Hibernate) when the battery runs out!")
                    : Localizer.T("Auf Desktop-PCs sicher; Schlafmodus (Sleep) funktioniert weiterhin normal.", "Safe on desktops; Sleep mode still works normally."),
                WhyOn = Localizer.T(
                    "Löscht hiberfil.sys, verhindert übernommene RAM-/Treiber-Reste nach dem Herunterfahren und spart Gigabyte an SSD-Platz.",
                    "Deletes hiberfil.sys, avoids stale RAM/driver state after shutdown, and frees gigabytes of SSD space."),
                WhyOff = Localizer.T(
                    "Auf Laptops oder wenn du den Ruhezustand (Hibernate) aktiv nutzt, unbedingt eingeschaltet lassen.",
                    "Keep enabled on laptops or if you actively use hibernation (Hibernate)."),
                TechnicalSummary = "HiberbootEnabled=0 + powercfg /h off (Revert: powercfg /h on)",
                CheckState = () =>
                {
                    var hb = RegistryHelper.ReadDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Power",
                        "HiberbootEnabled");
                    var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
                    bool hfExists = File.Exists(Path.Combine(sysRoot, "hiberfil.sys"));
                    return hb == 0 && !hfExists;
                },
                Apply = log =>
                {
                    RegistryHelper.WriteDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\Session Manager\Power",
                        "HiberbootEnabled",
                        0);
                    var res = CommandRunner.Run("powercfg.exe", "/h off", 10000);
                    log(res.Success
                        ? Localizer.T("Ruhezustand & hiberfil.sys deaktiviert (powercfg /h off).", "Hibernation & hiberfil.sys disabled (powercfg /h off).")
                        : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
                    return res.Success;
                },
                Revert = log =>
                {
                    var res = CommandRunner.Run("powercfg.exe", "/h on", 10000);
                    log(res.Success
                        ? Localizer.T("Ruhezustand wieder aktiviert (powercfg /h on).", "Hibernation re-enabled (powercfg /h on).")
                        : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
                    return res.Success;
                }
            },
            new()
            {
                Id = "wu_no_drivers",
                Category = TweakCategory.CpuPowerStorage,
                Title = Localizer.T(
                    "Windows Update Treiber-Überschreibung blockieren",
                    "Block Windows Update driver overwrites"),
                ShortDescription = Localizer.T(
                    "Sicherheitsupdates bleiben aktiv, aber WU überschreibt keinen GPU-/Audio-Treiber.",
                    "Security updates stay active, while WU stops overwriting GPU/audio drivers."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Windows-Group-Policy; Sicherheitsupdates werden weiterhin normal installiert.",
                    "Official Windows Group Policy; security updates still install normally."),
                WhyOn = Localizer.T(
                    "Windows 11 installiert über Windows Update manchmal ältere WHQL-Treiber über deinen aktuellen NVIDIA-Treiber und zerschießt Profil-Settings. Sicherheitsupdates bleiben 100 % unberührt!",
                    "Windows 11 sometimes installs older WHQL drivers over your current NVIDIA driver via Windows Update, wiping profile settings. Security updates stay 100% untouched!"),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, wenn Windows automatisch unbekannte Peripherie-Treiber nachziehen soll.",
                    "Only disable if you want Windows to auto-fetch drivers for unknown peripherals."),
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate → ExcludeWUDriversInQualityUpdate = 1",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate") == 1,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1); log(Localizer.T("Windows Update Treiber-Updates blockiert.", "Windows Update driver updates blocked.")); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate"); log(Localizer.T("Windows Update Treiber-Updates wieder erlaubt.", "Windows Update driver updates allowed again.")); return true; }
            },
            new()
            {
                Id = "ultimate_power_scheme",
                Category = TweakCategory.CpuPowerStorage,
                Title = Localizer.T(
                    "Ultimate Performance Plan zusätzlich freischalten",
                    "Add Ultimate Performance power plan"),
                ShortDescription = hw.IsAmdX3D
                    ? Localizer.T("ACHTUNG AMD X3D: Balanced bleibt aktiv! Nicht auf Ultimate wechseln bei Dual-CCD X3D.", "AMD X3D NOTE: Balanced stays active! Do not switch to Ultimate on dual-CCD X3D.")
                    : Localizer.T("Legt den Plan 'Ultimative Leistung' zusätzlich an, ohne Balanced zu löschen.", "Adds the 'Ultimate Performance' plan alongside Balanced without deleting Balanced."),
                Recommendation = hw.IsAmdX3D ? RecommendationLevel.RecommendedOff : RecommendationLevel.Optional,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Anlegen ist harmlos; aktives Umschalten darauf kann bei Dual-CCD AMD X3D & Intel Hybrid FPS kosten.",
                    "Adding it is harmless; switching to it can cost FPS on dual-CCD AMD X3D & Intel hybrid CPUs."),
                WhyOn = Localizer.T(
                    "Schaltet den versteckten Windows-Plan zusätzlich frei, sodass du ihn in den Energieoptionen vergleichen kannst (Balanced wird niemals gelöscht!).",
                    "Adds the hidden Windows plan so you can compare it in Power Options (Balanced is never deleted!)."),
                WhyOff = Localizer.T(
                    "AMD Ryzen X3D & Intel Hybrid-CPUs erreichen ihre beste Gaming-Performance und 1%-Lows auf dem Windows Balanced Plan.",
                    "AMD Ryzen X3D & Intel hybrid CPUs get best gaming performance and 1% lows on the Windows Balanced plan."),
                TechnicalSummary = $"powercfg -duplicatescheme {UltimatePowerGuid}",
                CheckState = () =>
                {
                    var res = CommandRunner.Run("powercfg.exe", "/list", 10000);
                    return res.Success && (res.StdOut.Contains("Ultimative Leistung", StringComparison.OrdinalIgnoreCase)
                                        || res.StdOut.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase));
                },
                Apply = log =>
                {
                    var res = CommandRunner.Run("powercfg.exe", $"-duplicatescheme {UltimatePowerGuid}", 10000);
                    log(res.Success
                        ? Localizer.T("Ultimate Performance Plan zusätzlich angelegt (Balanced bleibt aktiv).", "Ultimate Performance plan added (Balanced stays active).")
                        : Localizer.T($"Hinweis: {res.StdErr} {res.StdOut}", $"Note: {res.StdErr} {res.StdOut}"));
                    return res.Success;
                },
                Revert = log =>
                {
                    // Switch back to Balanced before deleting duplicates
                    CommandRunner.Run("powercfg.exe", $"/setactive {BalancedPowerGuid}", 10000);
                    var list = CommandRunner.Run("powercfg.exe", "/list", 10000);
                    if (list.Success)
                    {
                        foreach (var line in list.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (line.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase) ||
                                line.Contains("Ultimative Leistung", StringComparison.OrdinalIgnoreCase))
                            {
                                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                                var guid = parts.FirstOrDefault(p => Guid.TryParse(p, out _));
                                if (guid != null)
                                    CommandRunner.Run("powercfg.exe", $"/delete {guid}", 10000);
                            }
                        }
                    }
                    log(Localizer.T("Ultimate Performance Duplikate entfernt & Balanced aktiviert.", "Ultimate Performance duplicates removed & Balanced activated."));
                    return true;
                }
            },

            // ==================== 4. INPUT & AUDIO (5) ====================
            new()
            {
                Id = "mouse_1to1",
                Category = TweakCategory.InputAudio,
                Title = Localizer.T(
                    "Mausbeschleunigung aus & 1:1-Skalierung (sofort live)",
                    "Mouse acceleration off & 1:1 scaling (instant)"),
                ShortDescription = Localizer.T(
                    "Deaktiviert 'Zeigerbeschleunigung verbessern' per Registry UND Win32-API.",
                    "Disables 'Enhance pointer precision' via registry AND Win32 API."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Reine Benutzereinstellung (HKCU + SPI_SETMOUSE), sofort live und 100 % reversibel.",
                    "User-only setting (HKCU + SPI_SETMOUSE), takes effect immediately and 100% reversible."),
                WhyOn = Localizer.T(
                    "Konsistentes Muscle-Memory auf dem Desktop und in Spielen ohne Raw Input. Wirkt durch SystemParametersInfo sofort ohne Neustart!",
                    "Consistent muscle memory on the desktop and in games without Raw Input. Applied immediately via SystemParametersInfo with no reboot!"),
                WhyOff = Localizer.T(
                    "Nur aktivieren, wenn du bewusst Mausbeschleunigung nutzt (z. B. Laptop-Touchpad).",
                    "Only re-enable if you deliberately use mouse acceleration (e.g. laptop touchpad)."),
                TechnicalSummary = @"HKCU\Control Panel\Mouse: Speed=0, Threshold1/2=0, Sensitivity=10 + Win32 SPI_SETMOUSE",
                CheckState = () =>
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed") == "0" &&
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSensitivity") == "10",
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "0");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "0");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "0");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSensitivity", "10");
                    Win32Native.SetMouseAccelerationLive(false);
                    log(Localizer.T("Mausbeschleunigung deaktiviert & 1:1 live übernommen.", "Mouse acceleration disabled & 1:1 applied live."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "1");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "6");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "10");
                    Win32Native.SetMouseAccelerationLive(true);
                    log(Localizer.T("Mausbeschleunigung wieder aktiviert.", "Mouse acceleration re-enabled."));
                    return true;
                }
            },
            new()
            {
                Id = "accessibility_popups",
                Category = TweakCategory.InputAudio,
                Title = Localizer.T(
                    "Eingabehilfen-Popups deaktivieren (Sticky/Filter/Toggle)",
                    "Disable Accessibility popups (Sticky/Filter/Toggle)"),
                ShortDescription = Localizer.T(
                    "Kein Alt-Tab mehr durch 5× Shift-Drücken im Spiel.",
                    "No more Alt-Tab from pressing Shift 5x in-game."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Reine HKCU-Bedienungshilfen-Einstellung ohne Systemrisiko.",
                    "HKCU-only accessibility setting with no system risk."),
                WhyOn = Localizer.T(
                    "Verhindert lästige Einrastfunktion-Popups beim schnellen Drücken von Shift/Strg in Shootern.",
                    "Prevents Sticky Keys popups when rapidly tapping Shift/Ctrl in shooters."),
                WhyOff = Localizer.T(
                    "Nur anlassen, falls du auf Windows-Bedienungshilfen angewiesen bist.",
                    "Only leave on if you rely on Windows accessibility shortcuts."),
                TechnicalSummary = @"HKCU\Control Panel\Accessibility → StickyKeys=506, Keyboard Response=122, ToggleKeys=58",
                CheckState = () =>
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags") == "506" &&
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "Flags") == "122",
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags", "506");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "Flags", "122");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\ToggleKeys", "Flags", "58");
                    log(Localizer.T("Sticky/Filter/Toggle-Keys Popups deaktiviert.", "Sticky/Filter/Toggle Keys popups disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags", "510");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "Flags", "126");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\ToggleKeys", "Flags", "62");
                    log(Localizer.T("Eingabehilfen-Standardwerte wiederhergestellt.", "Accessibility defaults restored."));
                    return true;
                }
            },
            new()
            {
                Id = "usb_msi_power",
                Category = TweakCategory.InputAudio,
                Title = Localizer.T(
                    "USB-Controller MSI-Mode & Energiesparen aus",
                    "USB controller MSI mode & power savings off"),
                ShortDescription = Localizer.T(
                    "WMIC-frei: verhindert D3-Mikroruckler bei Maus, Tastatur & USB-Audio.",
                    "No WMIC: prevents D3 micro-stutters on mouse, keyboard & USB audio."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Sichere Standard-Einstellung für Desktop-Gaming; prüft jetzt MSI-Mode UND EnhancedPowerManagementEnabled.",
                    "Safe default for desktop gaming; checks both MSI mode AND EnhancedPowerManagementEnabled."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Verhindert, dass der USB-xHCI-Controller zwischen Bewegungen in Energiesparzustände fällt (typische Ursache für Maus-Mikroaussetzer & Audio-Knacksen).",
                    "Stops the USB xHCI controller from dropping into sleep between inputs (common cause of mouse micro-drops & audio crackle)."),
                WhyOff = Localizer.T(
                    "Auf Laptops kann der USB-Stromsparmodus minimal Akku sparen.",
                    "On laptops, USB power saving can save a small amount of battery."),
                TechnicalSummary = @"Win32_USBController → MSISupported=1, EnhancedPowerManagementEnabled=0, AllowIdleIrpInD3=0",
                CheckState = () => CheckUsbMsiAndPowerState(),
                Apply = log =>
                {
                    var script = @"
                        Get-CimInstance Win32_USBController | Where-Object { $_.PNPDeviceID -like 'PCI\VEN_*' } | ForEach-Object {
                            $base = ""HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.PNPDeviceID)\Device Parameters""
                            $msi = ""$base\Interrupt Management\MessageSignaledInterruptProperties""
                            New-Item -Path $msi -Force | Out-Null
                            Set-ItemProperty -Path $msi -Name 'MSISupported' -Type DWord -Value 1
                            foreach ($n in @('AllowIdleIrpInD3','D3ColdSupported','DeviceSelectiveSuspended','EnableSelectiveSuspend','EnhancedPowerManagementEnabled','SelectiveSuspendEnabled','SelectiveSuspendOn')) {
                                Set-ItemProperty -Path $base -Name $n -Type DWord -Value 0 -ErrorAction SilentlyContinue
                            }
                        }";
                    var res = CommandRunner.RunPowerShell(script, 25000);
                    log(res.Success
                        ? Localizer.T("USB-Controller MSI-Mode & PowerSavings aus gesetzt (Neustart empfohlen).", "USB controller MSI mode enabled & power savings disabled (reboot recommended).")
                        : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
                    return res.Success;
                },
                Revert = log =>
                {
                    var script = @"
                        Get-CimInstance Win32_USBController | Where-Object { $_.PNPDeviceID -like 'PCI\VEN_*' } | ForEach-Object {
                            $base = ""HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.PNPDeviceID)\Device Parameters""
                            foreach ($n in @('AllowIdleIrpInD3','D3ColdSupported','DeviceSelectiveSuspended','EnableSelectiveSuspend','EnhancedPowerManagementEnabled','SelectiveSuspendEnabled','SelectiveSuspendOn')) {
                                Set-ItemProperty -Path $base -Name $n -Type DWord -Value 1 -ErrorAction SilentlyContinue
                            }
                        }";
                    var res = CommandRunner.RunPowerShell(script, 25000);
                    log(res.Success
                        ? Localizer.T("USB-Controller Energiesparen auf Standard gesetzt.", "USB controller power saving reset to default.")
                        : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
                    return res.Success;
                }
            },
            new()
            {
                Id = "keyboard_repeat",
                Category = TweakCategory.InputAudio,
                Title = Localizer.T(
                    "Tastatur-Wiederholrate optimieren",
                    "Optimize keyboard repeat rate"),
                ShortDescription = Localizer.T(
                    "Kürzeste Verzögerung (0) & schnellste Wiederholrate (31). MouseDataQueueSize bleibt sicher bei 100!",
                    "Shortest delay (0) & fastest repeat rate (31). MouseDataQueueSize stays safely at 100!"),
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Standard-Tastatureinstellung; lässt MouseDataQueueSize sicher auf Windows-Standard (100).",
                    "Standard keyboard setting; keeps MouseDataQueueSize safely at Windows default (100)."),
                WhyOn = Localizer.T(
                    "Maximale Ansprechgeschwindigkeit beim Gedrückthalten von Tasten. Bewusst OHNE MouseDataQueueSize=16 (würde bei 2000–8000 Hz Mäusen Inputs droppen!).",
                    "Fastest response when holding keys. Deliberately skips MouseDataQueueSize=16 (drops inputs on 2000-8000 Hz mice!)."),
                WhyOff = Localizer.T(
                    "Falls du beim Tippen versehentlich doppelte Buchstaben auslöst.",
                    "Disable if you accidentally get duplicate letters while typing."),
                TechnicalSummary = @"HKCU\Control Panel\Keyboard → KeyboardDelay=0, KeyboardSpeed=31",
                CheckState = () =>
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardDelay") == "0" &&
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardSpeed") == "31",
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardDelay", "0");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardSpeed", "31");
                    log(Localizer.T("Tastatur-Wiederholrate auf Delay=0, Speed=31 gesetzt.", "Keyboard repeat rate set to Delay=0, Speed=31."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardDelay", "1");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardSpeed", "31");
                    log(Localizer.T("Tastatur-Verzögerung auf Standard (1) gesetzt.", "Keyboard delay reset to default (1)."));
                    return true;
                }
            },
            new()
            {
                Id = "audio_ducking_off",
                Category = TweakCategory.InputAudio,
                Title = Localizer.T(
                    "Windows Kommunikations-Dämpfung abschalten",
                    "Disable Windows communications ducking"),
                ShortDescription = Localizer.T(
                    "Verhindert, dass Discord/Voice dein Spiel um 80 % leiser dreht.",
                    "Stops Discord/voice calls from lowering game volume by 80%."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Entspricht 'Nichts unternehmen' in Systemsteuerung → Sound → Kommunikation.",
                    "Matches 'Do nothing' in Control Panel → Sound → Communications."),
                WhyOn = Localizer.T(
                    "Setzt 'Nichts unternehmen' in den Sound-Kommunikationseinstellungen, sodass Schritte im Spiel bei Voice-Chat voll hörbar bleiben.",
                    "Sets 'Do nothing' in Sound Communications so in-game footsteps stay at full volume during voice chat."),
                WhyOff = Localizer.T(
                    "Nur anlassen, falls Windows beim Telefonieren andere Apps automatisch leiser machen soll.",
                    "Only leave on if you want Windows to auto-lower other apps during calls."),
                TechnicalSummary = Localizer.T(
                    @"HKCU\Software\Microsoft\Multimedia\Audio → UserDuckingPreference = 3 (Standard: 1)",
                    @"HKCU\Software\Microsoft\Multimedia\Audio → UserDuckingPreference = 3 (default: 1)"),
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"Software\Microsoft\Multimedia\Audio", "UserDuckingPreference") == 3,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"Software\Microsoft\Multimedia\Audio", "UserDuckingPreference", 3); log(Localizer.T("Audio-Ducking deaktiviert (UserDuckingPreference=3).", "Audio ducking disabled (UserDuckingPreference=3).")); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"Software\Microsoft\Multimedia\Audio", "UserDuckingPreference", 1); log(Localizer.T("Audio-Ducking auf Standard (80 % reduzieren) gesetzt.", "Audio ducking reset to default (reduce by 80%).")); return true; }
            },

            // ==================== 5. NETWORK (4) ====================
            new()
            {
                Id = "tcp_win11_clean",
                Category = TweakCategory.Network,
                Title = Localizer.T(
                    "Windows 11 TCP-Stack optimal (CUBIC + AutoTuning Normal)",
                    "Windows 11 optimal TCP stack (CUBIC + AutoTuning Normal)"),
                ShortDescription = Localizer.T(
                    "Behebt 24H2-BBR2-Localhost-Bug und 64-KB-Bandbreiten-Drossel.",
                    "Fixes the 24H2 BBR2 localhost bug and 64 KB bandwidth cap."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                WindowsDefaultState = true,
                SafetyNote = Localizer.T(
                    "Offizieller, stabiler Windows-11-TCP-Standard ohne Bandbreiten-Drossel oder BBR2-Bugs.",
                    "Official, stable Windows 11 TCP default without bandwidth caps or BBR2 bugs."),
                WhyOn = Localizer.T(
                    "Stellt sicher, dass weder kaputtes BBR2 (friert Steam/Riot/localhost in 24H2 ein) noch autotuninglevel=disabled (~25 Mbit/s Limit!) aktiv sind, aktiviert Multi-Core-RSS und deaktiviert ECN.",
                    "Ensures neither broken BBR2 (freezes Steam/Riot/localhost on 24H2) nor autotuninglevel=disabled (~25 Mbps cap!) is active, enables multi-core RSS, and disables ECN."),
                WhyOff = Localizer.T(
                    "Kein Grund auszuschalten — optimaler, stabiler Windows-11-Standard.",
                    "No reason to disable — optimal, stable Windows 11 default."),
                TechnicalSummary = "netsh int tcp: CongestionProvider=cubic, autotuninglevel=normal, rss=enabled, ecncapability=disabled",
                CheckState = () =>
                {
                    var res = CommandRunner.Run("netsh.exe", "int tcp show global", 10000);
                    if (!res.Success) return null;
                    var lines = res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    bool HasValue(string labelA, string labelB, string expected) =>
                        lines.Any(l => (l.Contains(labelA, StringComparison.OrdinalIgnoreCase) || l.Contains(labelB, StringComparison.OrdinalIgnoreCase))
                                    && l.TrimEnd().EndsWith($": {expected}", StringComparison.OrdinalIgnoreCase));
                    return HasValue("Auto-Tuning", "Abstimmungsgrad", "normal")
                        && HasValue("Receive-Side Scaling", "empfangsseitigen Skalierung", "enabled")
                        && HasValue("ECN Capability", "ECN-Funktion", "disabled");
                },
                Apply = log =>
                {
                    CommandRunner.Run("netsh.exe", "int tcp set supplemental Template=Internet CongestionProvider=cubic", 10000);
                    CommandRunner.Run("netsh.exe", "int tcp set supplemental Template=InternetCustom CongestionProvider=cubic", 10000);
                    CommandRunner.Run("netsh.exe", "int tcp set global autotuninglevel=normal", 10000);
                    CommandRunner.Run("netsh.exe", "int tcp set global rss=enabled", 10000);
                    CommandRunner.Run("netsh.exe", "int tcp set global ecncapability=disabled", 10000);
                    log(Localizer.T("Windows 11 TCP-Stack auf CUBIC + AutoTuning Normal + RSS ON + ECN OFF gesetzt.", "Windows 11 TCP stack set to CUBIC + AutoTuning Normal + RSS ON + ECN OFF."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("netsh.exe", "int tcp set supplemental Template=Internet CongestionProvider=default", 10000);
                    CommandRunner.Run("netsh.exe", "int tcp set global autotuninglevel=normal", 10000);
                    CommandRunner.Run("netsh.exe", "int tcp set global rss=enabled", 10000);
                    log(Localizer.T("TCP-Stack auf Windows-Standard zurückgesetzt.", "TCP stack reset to Windows defaults."));
                    return true;
                }
            },
            new()
            {
                Id = "delivery_opt_off",
                Category = TweakCategory.Network,
                Title = Localizer.T(
                    "Delivery Optimization P2P deaktivieren",
                    "Disable Delivery Optimization P2P"),
                ShortDescription = Localizer.T(
                    "Stoppt Windows-Update-Uploads im Hintergrund (verhindert Ping-Spikes).",
                    "Stops background Windows Update uploads (prevents ping spikes)."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Windows-Update-Policy; verhindert nur P2P-Uploads an fremde PCs.",
                    "Official Windows Update policy; only blocks P2P uploads to other PCs."),
                WhyOn = Localizer.T(
                    "Windows teilt Updates sonst per Peer-to-Peer im Internet — eine häufige Ursache für plötzliche Bufferbloat-/Ping-Spikes beim Zocken.",
                    "Otherwise Windows shares updates over P2P on the internet — a common cause of sudden bufferbloat and ping spikes while gaming."),
                WhyOff = Localizer.T(
                    "Nur anlassen, falls mehrere PCs im LAN Updates untereinander verteilen sollen.",
                    "Only leave on if multiple PCs on your LAN should share updates."),
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization → DODownloadMode = 0",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode") == 0,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0); log(Localizer.T("Delivery Optimization P2P deaktiviert.", "Delivery Optimization P2P disabled.")); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode"); log(Localizer.T("Delivery Optimization auf Standard gesetzt.", "Delivery Optimization reset to default.")); return true; }
            },
            new()
            {
                Id = "nic_power_msi",
                Category = TweakCategory.Network,
                Title = Localizer.T(
                    "NIC-Energiesparen aus & MSI-Mode (WMIC-frei)",
                    "NIC power saving off & MSI mode (no WMIC)"),
                ShortDescription = Localizer.T(
                    "Schaltet EEE/Green Ethernet aus (nur unterstützte Properties) + korrigierter MSI-Pfad.",
                    "Disables EEE/Green Ethernet (supported properties only) + fixed MSI path."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Ändert nur tatsächlich unterstützte Adapter-Energiesparoptionen; prüft MSI UND EEE/PowerSaving.",
                    "Only modifies supported adapter power-saving properties; checks both MSI AND EEE/PowerSaving."),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Verhindert Aufwach-Jitter am LAN-Port und aktiviert MSI am korrekten Enum-Pfad (die alte Ancels-Batch hatte hier den Tippfehler SYSTEM\\SYSTEM!).",
                    "Prevents wake jitter on the LAN port and enables MSI at the right Enum path (the old Ancels batch had a SYSTEM\\SYSTEM typo here!)."),
                WhyOff = Localizer.T(
                    "Minimal höherer Stromverbrauch am Ethernet-Port (~0,5 W).",
                    "Slightly higher power draw on the Ethernet port (~0.5 W)."),
                TechnicalSummary = "Set-NetAdapterAdvancedProperty (*EEE, GreenEthernet, PowerSavingMode = 0) + Win32_NetworkAdapter MSISupported=1",
                CheckState = () => CheckNicMsiAndPowerState(),
                Apply = log =>
                {
                    var script = @"
                        $props = @('*EEE','EEE','AdvancedEEE','EnableGreenEthernet','PowerSavingMode','GigaLite','AutoDisableGigabit','ULPMode')
                        Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
                            foreach ($p in $props) {
                                Set-NetAdapterAdvancedProperty -Name $_.Name -RegistryKeyword $p -RegistryValue 0 -NoRestart -ErrorAction SilentlyContinue
                            }
                        }
                        Get-CimInstance Win32_NetworkAdapter | Where-Object { $_.PNPDeviceID -like 'PCI\VEN_*' } | ForEach-Object {
                            $msi = ""HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.PNPDeviceID)\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties""
                            New-Item -Path $msi -Force | Out-Null
                            Set-ItemProperty -Path $msi -Name 'MSISupported' -Type DWord -Value 1
                        }";
                    var res = CommandRunner.RunPowerShell(script, 25000);
                    log(res.Success
                        ? Localizer.T("NIC-Energiesparen aus & MSI-Mode aktiviert (Adapter ggf. neu starten / Reboot).", "NIC power saving off & MSI mode enabled (restart adapter or reboot if needed).")
                        : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
                    return res.Success;
                },
                Revert = log =>
                {
                    var script = @"
                        $props = @('*EEE','EEE','EnableGreenEthernet','PowerSavingMode')
                        Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
                            foreach ($p in $props) {
                                Set-NetAdapterAdvancedProperty -Name $_.Name -RegistryKeyword $p -RegistryValue 1 -NoRestart -ErrorAction SilentlyContinue
                            }
                        }";
                    CommandRunner.RunPowerShell(script, 20000);
                    log(Localizer.T("NIC-Energiesparfunktionen wieder auf Standard gesetzt.", "NIC power-saving features reset to default."));
                    return true;
                }
            },
            new()
            {
                Id = "nic_intmod_rsc_off",
                Category = TweakCategory.Network,
                Title = Localizer.T(
                    "Interrupt Moderation & RSC deaktivieren",
                    "Disable Interrupt Moderation & RSC"),
                ShortDescription = Localizer.T(
                    "Minimaler Ping-Jitter (<0,5 ms), aber höhere CPU-Last bei 1–10-Gbit/s-Downloads.",
                    "Slightly lower ping jitter (<0.5 ms), higher CPU load on 1-10 Gbps downloads."),
                Recommendation = RecommendationLevel.RecommendedOff,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Bei 1–10 Gbit/s Durchsatz spürbar höhere CPU-Interrupt-Last; bei Bedarf einfach wieder zurücksetzen.",
                    "Noticeably higher CPU interrupt load at 1-10 Gbps; easy to revert if needed."),
                WhyOn = Localizer.T(
                    "Leitet Pakete sofort an die CPU weiter statt sie kurz im Adapter zu bündeln — minimal stabilere Paket-Abstände in kompetitiven Spielen.",
                    "Passes packets to the CPU immediately instead of batching them on the NIC — slightly steadier packet timing in competitive games."),
                WhyOff = Localizer.T(
                    "Standardmäßig AUS lassen (= RSC & Interrupt Moderation bleiben AN) für beste Effizienz und geringe CPU-Last bei schnellen Downloads.",
                    "Leave OFF by default (= RSC & Interrupt Moderation stay ON) for best efficiency and low CPU load during fast downloads."),
                TechnicalSummary = "netsh int tcp set global rsc=disabled + *InterruptModeration = 0",
                CheckState = () =>
                {
                    var res = CommandRunner.Run("netsh.exe", "int tcp show global", 10000);
                    if (!res.Success) return null;
                    var lines = res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    return lines.Any(l => (l.Contains("Receive Segment Coalescing", StringComparison.OrdinalIgnoreCase)
                                        || l.Contains("Empfangssegmentzusammenfügung", StringComparison.OrdinalIgnoreCase))
                                       && l.TrimEnd().EndsWith(": disabled", StringComparison.OrdinalIgnoreCase));
                },
                Apply = log =>
                {
                    CommandRunner.Run("netsh.exe", "int tcp set global rsc=disabled", 10000);
                    CommandRunner.RunPowerShell("Get-NetAdapter -Physical | Set-NetAdapterAdvancedProperty -RegistryKeyword '*InterruptModeration' -RegistryValue 0 -NoRestart -ErrorAction SilentlyContinue", 15000);
                    log(Localizer.T("Interrupt Moderation & RSC deaktiviert.", "Interrupt Moderation & RSC disabled."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("netsh.exe", "int tcp set global rsc=enabled", 10000);
                    CommandRunner.RunPowerShell("Get-NetAdapter -Physical | Set-NetAdapterAdvancedProperty -RegistryKeyword '*InterruptModeration' -RegistryValue 1 -NoRestart -ErrorAction SilentlyContinue", 15000);
                    log(Localizer.T("Interrupt Moderation & RSC wieder aktiviert.", "Interrupt Moderation & RSC re-enabled."));
                    return true;
                }
            },

            // ==================== 6. DEBLOAT (7) ====================
            new()
            {
                Id = "win11_ai_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Windows 11 AI-Bloat deaktivieren (Recall, Click to Do, Copilot)",
                    "Disable Windows 11 AI bloat (Recall, Click to Do, Copilot)"),
                ShortDescription = Localizer.T(
                    "Deaktiviert AI-Snapshots, lokale Analyse und Copilot-Integration per Policy.",
                    "Disables AI snapshots, local data analysis, and Copilot integration via policy."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Enterprise-Policies von Microsoft; keine Auswirkungen auf Spiele oder Sicherheit.",
                    "Official Microsoft enterprise policies; no effect on games or security."),
                WhyOn = Localizer.T(
                    "Verhindert Hintergrund-Indizierung, Snapshots und WebView2-Copilot-Prozesse, die RAM und CPU-Zyklen kosten.",
                    "Stops background indexing, snapshots, and WebView2 Copilot processes that burn RAM and CPU cycles."),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, wenn du Windows Copilot oder Recall aktiv nutzt.",
                    "Only turn off if you actively use Windows Copilot or Recall."),
                TechnicalSummary = @"Policies\Microsoft\Windows\WindowsAI (DisableAIDataAnalysis=1, DisableClickToDo=1) + WindowsCopilot (TurnOffWindowsCopilot=1)",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis") == 1 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableClickToDo") == 1 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot") == 1,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "AllowRecallEnablement", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableClickToDo", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                    log(Localizer.T("Windows 11 AI-Policies (Recall, Click to Do, Copilot) deaktiviert.", "Windows 11 AI policies (Recall, Click to Do, Copilot) disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "AllowRecallEnablement");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableClickToDo");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    log(Localizer.T("Windows 11 AI-Policies auf Standard zurückgesetzt.", "Windows 11 AI policies reset to default."));
                    return true;
                }
            },
            new()
            {
                Id = "widgets_bing_ads_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Widgets, Bing-Websuche & Startmenü-Werbung aus",
                    "Disable Widgets, Bing search & Start menu ads"),
                ShortDescription = Localizer.T(
                    "Spart 150–400 MB RAM (Widgets WebView2) & stoppt Bing-Anfragen in der Suche.",
                    "Saves 150-400 MB RAM (Widgets WebView2) & stops Bing requests in search."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Windows-Policies; Store, Xbox Game Bar & lokale Dateisuche bleiben voll funktionsfähig.",
                    "Official Windows policies; Store, Xbox Game Bar & local file search stay fully functional."),
                WhyOn = Localizer.T(
                    "Beendet die permanent laufenden Widgets-/WebView2-Prozesse und hält Startmenü/Explorer werbefrei. Nutzt die echte Windows-11-Policy DisableSearchBoxSuggestions=1.",
                    "Stops persistent Widgets/WebView2 processes and keeps Start/Explorer ad-free. Uses the real Windows 11 policy DisableSearchBoxSuggestions=1."),
                WhyOff = Localizer.T(
                    "Nur anlassen, falls du News-/Wetter-Widgets in der Taskleiste nutzt.",
                    "Only leave on if you use news/weather widgets on the taskbar."),
                TechnicalSummary = @"Dsh\AllowNewsAndInterests=0, Explorer\DisableSearchBoxSuggestions=1, Start_IrisRecommendations=0, CloudContent",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") == 1 &&
                    RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", 0);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableSoftLanding", 1);
                    log(Localizer.T("Widgets, Bing-Websuche & Startmenü-/Explorer-Werbung deaktiviert.", "Widgets, Bing search & Start/Explorer ads disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions");
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", 1);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications", 1);
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableSoftLanding");
                    log(Localizer.T("Widgets, Bing-Suche & Empfehlungen wieder auf Standard.", "Widgets, Bing search & recommendations reset to default."));
                    return true;
                }
            },
            new()
            {
                Id = "edge_background_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Microsoft Edge Startup-Boost, Hintergrund & Sidebar aus",
                    "Disable Microsoft Edge startup boost, background & sidebar"),
                ShortDescription = Localizer.T(
                    "Verhindert 6–10 Edge-Prozesse im RAM und schaltet Sidebar, Shopping & Web-Widget ab.",
                    "Prevents 6-10 Edge processes sitting in RAM and disables sidebar, shopping & web widget."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Edge-Policies; Edge funktioniert beim Öffnen weiterhin ganz normal.",
                    "Official Edge policies; Edge still works normally when you open it."),
                WhyOn = Localizer.T(
                    "Selbst wenn Edge geschlossen ist, hält Windows 11 sonst mehrere Edge-Prozesse im Speicher vor. Sidebar, Shopping-Assistent & Web-Widget verbrauchen zusätzlich Ressourcen.",
                    "Otherwise Windows 11 keeps multiple Edge processes loaded in RAM even when Edge is closed. Sidebar, shopping assistant & web widget add extra overhead."),
                WhyOff = Localizer.T(
                    "Nur anlassen, falls du Edge-Sidebar oder Edge-Web-Apps im Hintergrund mit Push-Notifications nutzt.",
                    "Only leave on if you use the Edge sidebar or background Edge web apps with push notifications."),
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Edge → StartupBoostEnabled=0, BackgroundModeEnabled=0, HubsSidebarEnabled=0, EdgeShoppingAssistantEnabled=0, WebWidgetAllowed=0",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "EdgeShoppingAssistantEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "WebWidgetAllowed", 0);
                    log(Localizer.T("Edge Startup-Boost, Hintergrundmodus, Sidebar, Shopping & Web-Widget deaktiviert.", "Edge startup boost, background mode, sidebar, shopping & web widget disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "EdgeShoppingAssistantEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "WebWidgetAllowed");
                    log(Localizer.T("Edge Hintergrund- & Sidebar-Policies entfernt.", "Edge background & sidebar policies removed."));
                    return true;
                }
            },
            new()
            {
                Id = "bg_apps_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Windows-11-Hintergrund-Apps global stoppen",
                    "Stop Windows 11 background apps globally"),
                ShortDescription = Localizer.T(
                    "Blockiert unnötige UWP-/Store-Hintergrundaktivität (Game Bar bleibt unberührt).",
                    "Blocks unnecessary UWP/Store background activity (Game Bar stays untouched)."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Globaler Policy-Schalter: kann Hintergrund-Benachrichtigungen von einzelnen Store-Apps (z. B. Mail/Wecker) stoppen.",
                    "Global policy toggle: may stop background notifications from some Store apps (e.g. Mail/Alarms)."),
                WhyOn = Localizer.T(
                    "Verhindert, dass ungenutzte Store-Apps permanent CPU, RAM und Netzwerk ziehen.",
                    "Prevents unused Store apps from using CPU, RAM, and network in the background."),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, falls eine bestimmte Store-App (z. B. Mail/Wecker) im Hintergrund laufen muss.",
                    "Only disable if a specific Store app (e.g. Mail/Alarms) needs to run in the background."),
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy → LetAppsRunInBackground = 2",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground") == 2,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2); log(Localizer.T("Globale Hintergrund-Apps deaktiviert.", "Global background apps disabled.")); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground"); log(Localizer.T("Hintergrund-Apps wieder auf Standard.", "Background apps reset to default.")); return true; }
            },
            new()
            {
                Id = "safe_telemetry_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Telemetrie, CEIP-Tasks & WER sicher reduzieren",
                    "Safely reduce telemetry, CEIP tasks & WER"),
                ShortDescription = Localizer.T(
                    "Safe-Scope: ohne CryptSvc, FileCrypt oder Defender anzurühren!",
                    "Safe scope: leaves CryptSvc, FileCrypt, and Defender untouched!"),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Lässt Defender/CryptSvc/FileCrypt sicher; deaktiviert aber DiagTrack (Feedback/Insider-Diagnose entfällt).",
                    "Keeps Defender/CryptSvc/FileCrypt safe; disables DiagTrack (Feedback/Insider diagnostics unavailable)."),
                WhyOn = Localizer.T(
                    "Stoppt u. a. den 'Microsoft Compatibility Appraiser', der häufig plötzliche CPU-/SSD-Spitzen verursacht, sowie DiagTrack & Error-Reporting.",
                    "Stops 'Microsoft Compatibility Appraiser' (a common cause of CPU/SSD spikes), plus DiagTrack & error reporting."),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, wenn Windows Diagnose-Feedback an Microsoft senden soll.",
                    "Only turn off if you want Windows to send diagnostic feedback to Microsoft."),
                TechnicalSummary = "AllowTelemetry=0, WER Disabled=1, DiagTrack/dmwappushservice disabled, CEIP/Appraiser Tasks disabled",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry") == 0 &&
                    IsServiceDisabled("DiagTrack"),
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1);
                    CommandRunner.Run("sc.exe", "stop DiagTrack", 10000);
                    CommandRunner.Run("sc.exe", "config DiagTrack start= disabled", 10000);
                    CommandRunner.Run("sc.exe", "stop dmwappushservice", 10000);
                    CommandRunner.Run("sc.exe", "config dmwappushservice start= disabled", 10000);
                    CommandRunner.Run("schtasks.exe", "/change /tn \"\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser\" /disable", 10000);
                    CommandRunner.Run("schtasks.exe", "/change /tn \"\\Microsoft\\Windows\\Customer Experience Improvement Program\\Consolidator\" /disable", 10000);
                    CommandRunner.Run("schtasks.exe", "/change /tn \"\\Microsoft\\Windows\\Customer Experience Improvement Program\\UsbCeip\" /disable", 10000);
                    log(Localizer.T("Safe-Telemetrie, DiagTrack & CEIP-Tasks deaktiviert.", "Safe telemetry, DiagTrack & CEIP tasks disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled");
                    CommandRunner.Run("sc.exe", "config DiagTrack start= auto", 10000);
                    CommandRunner.Run("sc.exe", "start DiagTrack", 10000);
                    CommandRunner.Run("sc.exe", "config dmwappushservice start= demand", 10000);
                    CommandRunner.Run("schtasks.exe", "/change /tn \"\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser\" /enable", 10000);
                    CommandRunner.Run("schtasks.exe", "/change /tn \"\\Microsoft\\Windows\\Customer Experience Improvement Program\\Consolidator\" /enable", 10000);
                    CommandRunner.Run("schtasks.exe", "/change /tn \"\\Microsoft\\Windows\\Customer Experience Improvement Program\\UsbCeip\" /enable", 10000);
                    log(Localizer.T("Telemetrie-Dienste & Tasks auf Standard zurückgesetzt.", "Telemetry services & tasks reset to default."));
                    return true;
                }
            },
            new()
            {
                Id = "transparency_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Windows-11-Transparenzeffekte (Mica/Acrylic) aus",
                    "Disable Windows 11 transparency effects (Mica/Acrylic)"),
                ShortDescription = Localizer.T(
                    "Reduziert DWM-GPU-Kompositionslast bei offenen Fenstern auf dem Zweitmonitor.",
                    "Reduces DWM GPU composition load from open windows on secondary monitors."),
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Reine Personalisierungs-Einstellung (Einstellungen → Personalisierung → Farben).",
                    "Pure personalization setting (Settings → Personalization → Colors)."),
                WhyOn = Localizer.T(
                    "Etwas geringere GPU-Last des Desktop Window Managers, wenn Discord/Browser neben dem Spiel laufen.",
                    "Slightly lower Desktop Window Manager GPU load when Discord/browser run next to a game."),
                WhyOff = Localizer.T(
                    "Reine Geschmacksfrage — mit Transparenz wirkt Windows 11 optisch moderner.",
                    "Personal preference — transparency gives Windows 11 a more modern look."),
                TechnicalSummary = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize → EnableTransparency = 0",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") == 0,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0); log(Localizer.T("Transparenzeffekte deaktiviert.", "Transparency effects disabled.")); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1); log(Localizer.T("Transparenzeffekte aktiviert.", "Transparency effects enabled.")); return true; }
            },
            new()
            {
                Id = "classic_context_menu",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Klassisches Rechtsklick-Menü & MenuShowDelay=0",
                    "Classic right-click menu & MenuShowDelay=0"),
                ShortDescription = Localizer.T(
                    "Zeigt direkt alle Optionen ohne 'Weitere Optionen anzeigen' (korrekt als REG_SZ).",
                    "Shows all options directly without 'Show more options' (proper REG_SZ)."),
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Reine HKCU-UI-Einstellung; mit 1 Klick rückgängig machbar.",
                    "HKCU-only UI setting; reversible in 1 click."),
                WhyOn = Localizer.T(
                    "Deutlich schnellerer Workflow im Explorer; MenuShowDelay wird korrekt als REG_SZ geschrieben (Bugfix zur alten Batch!).",
                    "Much faster Explorer workflow; MenuShowDelay is written properly as REG_SZ (fixes the old batch bug!)."),
                WhyOff = Localizer.T(
                    "Reine Komfort-/Geschmacksfrage.",
                    "Pure convenience / preference."),
                TechnicalSummary = @"HKCU\Software\Classes\CLSID\{86ca1aa0-...}\InprocServer32 = """" + Desktop\MenuShowDelay = ""0"" (REG_SZ)",
                CheckState = () =>
                    RegistryHelper.KeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32") &&
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay") == "0",
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "0");
                    log(Localizer.T("Klassisches Kontextmenü & MenuShowDelay=0 (REG_SZ) gesetzt. Explorer neu starten für sofortige Wirkung.", "Classic context menu & MenuShowDelay=0 (REG_SZ) applied. Restart Explorer to apply immediately."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteSubKeyTreeSafe(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "400");
                    log(Localizer.T("Windows-11-Standard-Kontextmenü & MenuShowDelay=400 wiederhergestellt.", "Default Windows 11 context menu & MenuShowDelay=400 restored."));
                    return true;
                }
            },
            new()
            {
                Id = "privacy_activity_input_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Activity Feed, Werbe-ID, App-Inventar & Startmenü-Websuche aus",
                    "Disable Activity Feed, Ad ID, App Inventory & Start Web Search"),
                ShortDescription = Localizer.T(
                    "Offizielle Microsoft-Policies gegen Tracking, Cloud-Suche & Spotlight-Werbung.",
                    "Official Microsoft policies to disable tracking, cloud search & Spotlight promos."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Dokumentierte Windows-Gruppenrichtlinien — 100 % umkehrbar, beeinträchtigt weder Updates noch Anti-Cheat.",
                    "Documented Windows Group Policies -- 100% reversible, does not affect updates or anti-cheat."),
                WhyOn = Localizer.T(
                    "Stoppt Activity Feed, Werbe-ID, AppCompat-Inventarisierung, Eingabe-Telemetrie, Websuche im Startmenü und Windows-Spotlight-Werbung.",
                    "Stops Activity Feed, advertising ID, AppCompat inventory, input personalization telemetry, Start menu web search, and Spotlight promos."),
                WhyOff = Localizer.T(
                    "Nur ausschalten, falls du bewusst geräteübergreifenden Aktivitätenverlauf oder Bing-Websuche im Startmenü nutzt.",
                    "Only turn off if you deliberately use cross-device activity history or Bing web search in the Start menu."),
                TechnicalSummary = "Policies: EnableActivityFeed=0, AdvertisingInfo\\DisabledByGroupPolicy=1, AppCompat\\DisableInventory=1, InputPersonalization=0, DisableWebSearch=1, Spotlight=2",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy") == 1 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch") == 1,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", 0);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "ConfigureWindowsSpotlight", 2);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsSpotlightFeatures", 1);
                    log(Localizer.T("Activity Feed, Werbe-ID, App-Inventar, Eingabe-Telemetrie, Websuche & Spotlight deaktiviert.", "Activity Feed, Ad ID, App Inventory, input telemetry, web search & Spotlight disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitTextCollection");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitInkCollection");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "ConfigureWindowsSpotlight");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsSpotlightFeatures");
                    log(Localizer.T("Datenschutz-Policies (Activity Feed, Werbe-ID, AppCompat, Websuche, Spotlight) zurückgesetzt.", "Privacy policies (Activity Feed, Ad ID, AppCompat, web search, Spotlight) reset."));
                    return true;
                }
            },
            new()
            {
                Id = "explorer_speedup",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Explorer beschleunigen (Ordner-Sniffing & Startup-Delay aus)",
                    "Speed up Explorer (disable folder sniffing & startup delay)"),
                ShortDescription = Localizer.T(
                    "Öffnet große Ordner spürbar schneller, entfernt Boot-Verzögerung und zeigt Dateiendungen.",
                    "Opens large folders noticeably faster, removes startup delay, and shows file extensions."),
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Reine HKCU-Benutzereinstellung ohne Systemrisiko — mit 1 Klick umkehrbar.",
                    "HKCU-only user preference with zero system risk -- reversible in 1 click."),
                WhyOn = Localizer.T(
                    "Deaktiviert die automatische Ordner-Typ-Erkennung (FolderType=NotSpecified) für schnelleren Explorer, setzt StartupDelayInMSec=0 und zeigt Dateiendungen (.exe, .bat).",
                    "Disables automatic folder-type sniffing (FolderType=NotSpecified) for faster Explorer browsing, sets StartupDelayInMSec=0, and shows file extensions (.exe, .bat)."),
                WhyOff = Localizer.T(
                    "Reine Komfort-Einstellung; ausschalten, wenn du automatische Bilder-/Musik-Ordneransichten bevorzugst.",
                    "Pure convenience setting; turn off if you prefer automatic picture/music folder layouts."),
                TechnicalSummary = @"HKCU\...\AllFolders\Shell\FolderType=""NotSpecified"" + Serialize\StartupDelayInMSec=0 + Advanced\HideFileExt=0",
                CheckState = () =>
                    string.Equals(RegistryHelper.ReadString(RegistryHive.CurrentUser, @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType"), "NotSpecified", StringComparison.OrdinalIgnoreCase) &&
                    RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType", "NotSpecified");
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0);
                    log(Localizer.T("Explorer-Sniffing deaktiviert, StartupDelayInMSec=0 & Dateiendungen sichtbar.", "Explorer folder sniffing disabled, StartupDelayInMSec=0 & file extensions visible."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec");
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 1);
                    log(Localizer.T("Explorer-Standardeinstellungen wiederhergestellt.", "Explorer default settings restored."));
                    return true;
                }
            },

            // ==================== 7. EXPERT / RISK (3) ====================
            new()
            {
                Id = "hvci_vbs_off",
                Category = TweakCategory.Expert,
                Title = Localizer.T(
                    "Speicher-Integrität (HVCI) & VBS deaktivieren",
                    "Disable Memory Integrity (HVCI) & VBS"),
                ShortDescription = Localizer.T(
                    "⚠ ANTI-CHEAT WARNUNG: FACEIT AC & manche Vanguard-Setups verlangen HVCI AN!",
                    "⚠ ANTI-CHEAT WARNING: FACEIT AC & some Vanguard setups require HVCI ON!"),
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.UnsafeRisk,
                SafetyNote = Localizer.T(
                    "Senkt Windows-Kernel-Exploit-Schutz und kann FACEIT AC / Riot Vanguard blockieren!",
                    "Lowers Windows kernel exploit protection and can block FACEIT AC / Riot Vanguard!"),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Messbar 3–10 % mehr FPS (besonders 1%-Lows in CPU-limitierten Spielen), weil der Hypervisor-Overhead wegfällt.",
                    "Measurably 3-10% more FPS (especially 1% lows in CPU-bound games) by removing hypervisor overhead."),
                WhyOff = Localizer.T(
                    "Standardmäßig AUS lassen (= HVCI bleibt AN)! Schützt den Kernel vor Exploits und wird von FACEIT Anti-Cheat / Unternehmensrichtlinien vorausgesetzt.",
                    "Leave OFF by default (= HVCI stays ON)! Protects the kernel from exploits and is required by FACEIT Anti-Cheat / corporate policies."),
                TechnicalSummary = @"DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity\Enabled = 0 + EnableVirtualizationBasedSecurity = 0",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0);
                    log(Localizer.T("HVCI & VBS deaktiviert (Neustart erforderlich!).", "HVCI & VBS disabled (reboot required!)."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 1);
                    log(Localizer.T("HVCI & VBS aktiviert (Neustart erforderlich!).", "HVCI & VBS enabled (reboot required!)."));
                    return true;
                }
            },
            new()
            {
                Id = "sysmain_off",
                Category = TweakCategory.Expert,
                Title = Localizer.T(
                    "SysMain (Superfetch) deaktivieren",
                    "Disable SysMain (Superfetch)"),
                ShortDescription = Localizer.T(
                    "Stoppt Hintergrund-Prefetching auf SSD/RAM.",
                    "Stops background prefetching to SSD/RAM."),
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Auf NVMe-SSDs meist unproblematisch, kann aber den Kaltstart großer Desktop-Apps etwas verlangsamen.",
                    "Usually fine on NVMe SSDs, though cold launch of large desktop apps may be slightly slower."),
                WhyOn = Localizer.T(
                    "Auf schnellen NVMe-SSDs kann das Abschalten unnötige Hintergrund-Lesezugriffe & RAM-Belegung reduzieren.",
                    "On fast NVMe SSDs, disabling it can reduce unnecessary background reads & RAM usage."),
                WhyOff = Localizer.T(
                    "Standardmäßig AN für schnelleren Kaltstart häufig genutzter Desktop-Programme.",
                    "ON by default for faster cold launch of frequently used desktop apps."),
                TechnicalSummary = "sc stop SysMain + sc config SysMain start= disabled",
                CheckState = () => IsServiceDisabled("SysMain"),
                Apply = log =>
                {
                    CommandRunner.Run("sc.exe", "stop SysMain", 10000);
                    CommandRunner.Run("sc.exe", "config SysMain start= disabled", 10000);
                    log(Localizer.T("SysMain deaktiviert.", "SysMain disabled."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("sc.exe", "config SysMain start= auto", 10000);
                    CommandRunner.Run("sc.exe", "start SysMain", 10000);
                    log(Localizer.T("SysMain wieder aktiviert.", "SysMain re-enabled."));
                    return true;
                }
            },
            new()
            {
                Id = "wsearch_off",
                Category = TweakCategory.Expert,
                Title = Localizer.T(
                    "Windows Search Indexer (WSearch) deaktivieren",
                    "Disable Windows Search Indexer (WSearch)"),
                ShortDescription = Localizer.T(
                    "Verhindert Hintergrund-Dateiindizierung, macht aber Explorer-Suche langsamer.",
                    "Stops background file indexing, but slows down Explorer search."),
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Macht Explorer-, Startmenü- und Outlook-Suche deutlich langsamer (Alltagskomfort-Einschränkung).",
                    "Makes Explorer, Start menu, and Outlook search noticeably slower (daily usability trade-off)."),
                WhyOn = Localizer.T(
                    "Eliminiert gelegentliche Disk-/CPU-Spikes durch Indizierung großer Ordner.",
                    "Eliminates occasional disk/CPU spikes from indexing large folders."),
                WhyOff = Localizer.T(
                    "Standardmäßig AN — die Startmenü-, Datei- und Outlook-Suche wird ohne Indexer spürbar langsamer.",
                    "ON by default — Start menu, file, and Outlook search get noticeably slower without the indexer."),
                TechnicalSummary = "sc stop WSearch + sc config WSearch start= disabled",
                CheckState = () => IsServiceDisabled("WSearch"),
                Apply = log =>
                {
                    CommandRunner.Run("sc.exe", "stop WSearch", 10000);
                    CommandRunner.Run("sc.exe", "config WSearch start= disabled", 10000);
                    log(Localizer.T("WSearch deaktiviert.", "WSearch disabled."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("sc.exe", "config WSearch start= delayed-auto", 10000);
                    CommandRunner.Run("sc.exe", "start WSearch", 10000);
                    log(Localizer.T("WSearch wieder aktiviert.", "WSearch re-enabled."));
                    return true;
                }
            }
        ];
    }

    private static bool? CheckPciMsiState(string wmiClass)
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher($"SELECT PNPDeviceID FROM {wmiClass}");
            int found = 0;
            int enabled = 0;
            foreach (System.Management.ManagementObject obj in searcher.Get())
            {
                var pnp = obj["PNPDeviceID"]?.ToString();
                if (string.IsNullOrEmpty(pnp) || !pnp.StartsWith(@"PCI\VEN_", StringComparison.OrdinalIgnoreCase))
                    continue;
                found++;
                var val = RegistryHelper.ReadDword(
                    RegistryHive.LocalMachine,
                    $@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties",
                    "MSISupported");
                if (val == 1) enabled++;
            }
            if (found == 0) return null;
            return enabled == found;
        }
        catch
        {
            return null;
        }
    }

    private static bool? CheckUsbMsiAndPowerState()
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher("SELECT PNPDeviceID FROM Win32_USBController");
            int found = 0;
            int optimized = 0;
            foreach (System.Management.ManagementObject obj in searcher.Get())
            {
                var pnp = obj["PNPDeviceID"]?.ToString();
                if (string.IsNullOrEmpty(pnp) || !pnp.StartsWith(@"PCI\VEN_", StringComparison.OrdinalIgnoreCase))
                    continue;
                found++;
                var msi = RegistryHelper.ReadDword(
                    RegistryHive.LocalMachine,
                    $@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties",
                    "MSISupported");
                var enhPm = RegistryHelper.ReadDword(
                    RegistryHive.LocalMachine,
                    $@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters",
                    "EnhancedPowerManagementEnabled");
                if (msi == 1 && (enhPm == null || enhPm == 0))
                    optimized++;
            }
            if (found == 0) return null;
            return optimized == found;
        }
        catch
        {
            return null;
        }
    }

    private static bool? CheckNicMsiAndPowerState()
    {
        try
        {
            var msiOk = CheckPciMsiState("Win32_NetworkAdapter");
            if (msiOk != true) return msiOk;

            // Check that no active physical NIC has *EEE or PowerSavingMode set to 1
            var res = CommandRunner.RunPowerShell(
                "$bad = Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Up' } | ForEach-Object { " +
                "Get-NetAdapterAdvancedProperty -Name $_.Name -RegistryKeyword '*EEE','EEE','PowerSavingMode' -ErrorAction SilentlyContinue | Where-Object { $_.RegistryValue -contains '1' } " +
                "}; if ($bad) { 'POWER_SAVING_ON' } else { 'OK' }",
                15000);
            if (!res.Success) return msiOk;
            return !res.StdOut.Contains("POWER_SAVING_ON", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return null;
        }
    }

    private static bool SetPciMsiState(string wmiClass, int value, Action<string> log)
    {
        var script = $@"
            Get-CimInstance {wmiClass} | Where-Object {{ $_.PNPDeviceID -like 'PCI\VEN_*' }} | ForEach-Object {{
                $p = ""HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.PNPDeviceID)\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties""
                New-Item -Path $p -Force | Out-Null
                Set-ItemProperty -Path $p -Name 'MSISupported' -Type DWord -Value {value}
            }}";
        var res = CommandRunner.RunPowerShell(script, 25000);
        log(res.Success
            ? Localizer.T($"{wmiClass} MSI-Mode auf {value} gesetzt (Neustart empfohlen).", $"{wmiClass} MSI mode set to {value} (reboot recommended).")
            : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
        return res.Success;
    }

    private static bool? CheckNvidiaDisablePstate()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var classKey = baseKey.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", false);
            if (classKey == null) return null;
            bool foundNvidia = false;
            foreach (var sub in classKey.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                using var sk = classKey.OpenSubKey(sub, false);
                var provider = sk?.GetValue("ProviderName")?.ToString() ?? "";
                if (!provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) continue;
                foundNvidia = true;
                var val = sk?.GetValue("DisableDynamicPstate");
                if (val is int i && i == 1) return true;
            }
            return foundNvidia ? false : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool SetNvidiaDisablePstate(bool disable, Action<string> log)
    {
        var action = disable
            ? "Set-ItemProperty -Path $_.PSPath -Name 'DisableDynamicPstate' -Type DWord -Value 1"
            : "Remove-ItemProperty -Path $_.PSPath -Name 'DisableDynamicPstate' -ErrorAction SilentlyContinue";
        var script = $@"
            Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{{4d36e968-e325-11ce-bfc1-08002be10318}}' -ErrorAction SilentlyContinue |
              Where-Object {{ $_.PSChildName -match '^\d{{4}}$' -and (Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue).ProviderName -like '*NVIDIA*' }} |
              ForEach-Object {{ {action} }}";
        var res = CommandRunner.RunPowerShell(script, 20000);
        log(res.Success
            ? (disable
                ? Localizer.T("NVIDIA DisableDynamicPstate=1 gesetzt (Neustart nötig).", "NVIDIA DisableDynamicPstate=1 applied (reboot required).")
                : Localizer.T("NVIDIA DisableDynamicPstate entfernt (Neustart nötig).", "NVIDIA DisableDynamicPstate removed (reboot required)."))
            : Localizer.T($"Fehler: {res.StdErr}", $"Error: {res.StdErr}"));
        return res.Success;
    }

    private static int? CheckPowerSettingAc(string subgroupGuid, string settingGuid)
    {
        try
        {
            var res = CommandRunner.Run("powercfg.exe", $"/q SCHEME_CURRENT {subgroupGuid} {settingGuid}", 10000);
            if (!res.Success) return null;
            foreach (var line in res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Contains("Current AC Power Setting Index:", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Aktueller Wechselstromindex:", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Index der aktuellen Wechselstrom", StringComparison.OrdinalIgnoreCase))
                {
                    var idx = line.LastIndexOf("0x", StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0)
                    {
                        var hex = line[(idx + 2)..].Trim();
                        if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var parsed))
                            return parsed;
                    }
                }
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsServiceDisabled(string serviceName)
    {
        try
        {
            var val = RegistryHelper.ReadDword(
                RegistryHive.LocalMachine,
                $@"SYSTEM\CurrentControlSet\Services\{serviceName}",
                "Start");
            return val == 4;
        }
        catch
        {
            return false;
        }
    }

    public static int ReadWin32PrioritySeparation()
    {
        try
        {
            return RegistryHelper.ReadDword(
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\PriorityControl",
                "Win32PrioritySeparation") ?? 2;
        }
        catch
        {
            return 2;
        }
    }

    public static bool WriteWin32PrioritySeparation(int value, Action<string> log)
    {
        int[] allowed = [2, 24, 26, 38, 42];
        if (!allowed.Contains(value))
        {
            log(Localizer.T(
                $"Ungültiger Win32PrioritySeparation-Wert blockiert: {value}.",
                $"Blocked invalid Win32PrioritySeparation value: {value}."));
            return false;
        }

        RegistryHelper.WriteDword(
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\PriorityControl",
            "Win32PrioritySeparation",
            value);
        log(Localizer.T(
            $"Win32PrioritySeparation auf 0x{value:X2} ({value}) gesetzt.",
            $"Win32PrioritySeparation set to 0x{value:X2} ({value})."));
        return true;
    }
}
