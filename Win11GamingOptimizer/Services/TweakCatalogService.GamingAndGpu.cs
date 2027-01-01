using System.IO;
using System.ServiceProcess;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static partial class TweakCatalogService
{
    private static List<TweakItem> BuildGamingAndGpuTweaks(HardwareInfo hw)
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
            }
        ];
    }
}
