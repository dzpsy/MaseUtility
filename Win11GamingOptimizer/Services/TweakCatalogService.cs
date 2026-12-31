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
                ShortDescription = "Upgradet DX10/11-Fensterspiele auf modernes Flip-Model und aktiviert VRR für ältere Spiele.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Offizielle Windows-11-Grafikeinstellung (System → Anzeige → Grafik), vollständig reversibel.",
                WhyOn = "Wandelt ältere DX10/11-Spiele im rahmenlosen Fenster ins moderne Flip-Model um (ca. 1 Frame weniger Latenz gegenüber DWM-Composition) und aktiviert G-Sync/FreeSync-Optimierung (VRROptimizeEnable=1). Die alte Ancels-Batch hatte VRR fälschlich auf 0 gesetzt!",
                WhyOff = "Nur deaktivieren, falls ein sehr altes DX10-Spiel im Fenstermodus Darstellungsfehler zeigt.",
                TechnicalSummary = @"HKCU\SOFTWARE\Microsoft\DirectX\UserGpuPreferences → SwapEffectUpgradeEnable=1;VRROptimizeEnable=1;",
                CheckState = () =>
                {
                    var d = RegistryHelper.GetDirectXGlobalSettings();
                    return d.TryGetValue("SwapEffectUpgradeEnable", out var s) && s == "1"
                        && d.TryGetValue("VRROptimizeEnable", out var v) && v == "1";
                },
                Apply = log => { RegistryHelper.SetDirectXGlobalSettings(true, true); log("Windowed Game Opt + VRR aktiviert."); return true; },
                Revert = log => { RegistryHelper.SetDirectXGlobalSettings(false, false); log("Windowed Game Opt + VRR deaktiviert."); return true; }
            },
            new()
            {
                Id = "hags",
                Category = TweakCategory.GamingCore,
                Title = "Hardware-Accelerated GPU Scheduling (HAGS)",
                ShortDescription = "Lagert GPU-Scheduling von der CPU direkt auf den Grafikprozessor aus.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Offizielle Windows-11-Grafikeinstellung; Standard auf modernen WDDM-3.x-Systemen.",
                RequiresReboot = true,
                WhyOn = "Entlastet die CPU beim Scheduling und ist Voraussetzung für NVIDIA DLSS 3/4 Frame Generation sowie moderne WDDM-3.x-Features.",
                WhyOff = "Nur ausschalten bei älteren GPUs (z. B. GTX-1000-Serie) oder falls OBS beim Streaming unter 99 % GPU-Last ruckelt.",
                TechnicalSummary = @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers → HwSchMode = 2 (AUS: 1)",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") == 2,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2); log("HAGS aktiviert (Neustart nötig)."); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1); log("HAGS deaktiviert (Neustart nötig)."); return true; }
            },
            new()
            {
                Id = "gamemode_dvr",
                Category = TweakCategory.GamingCore,
                Title = "Game Mode AN + Game DVR Aufnahme AUS",
                ShortDescription = "Stoppt Hintergrund-Recording, behält aber die Xbox Game Bar für AMD X3D bei.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Nutzt ausschließlich offizielle GameBar/GameDVR-Benutzereinstellungen.",
                WhyOn = "Game Mode blockiert Windows-Update-Treiberinstallationen während des Spielens. Game DVR AUS verhindert dauerhaftes Hintergrund-Encoding. Die Game Bar bleibt bewusst erhalten, damit AMD Ryzen X3D Spiele korrekt erkennt.",
                WhyOff = "Nur deaktivieren, wenn du aktiv Clips mit der eingebauten Xbox Game Bar aufnimmst.",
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
                    log("Game Mode aktiviert & Game DVR Hintergrundaufnahme deaktiviert.");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 1);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1);
                    log("Game DVR Hintergrundaufnahme wieder aktiviert.");
                    return true;
                }
            },
            new()
            {
                Id = "mmcss_games",
                Category = TweakCategory.GamingCore,
                Title = "MMCSS Gaming-Priorität & SystemResponsiveness",
                ShortDescription = "Priorisiert Spiele im Windows-Multimedia-Scheduler und hebt Netzwerk-Drosselung auf.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Dokumentierter Windows-MMCSS-Parameter ohne Stabilitäts- oder Anti-Cheat-Risiko.",
                WhyOn = "Senkt die reservierte Hintergrund-CPU von 20 % auf 10 %, deaktiviert MMCSS-NetworkThrottling und gibt Spielen hohe GPU-/I/O-Priorität — stabil und ohne Nebenwirkungen.",
                WhyOff = "Nur auf reinen Workstations/Audio-Servern nötig, wenn Hintergrundprozesse maximale Bandbreite brauchen.",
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
                    log("MMCSS Gaming-Priorität & NetworkThrottlingIndex gesetzt.");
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
                    log("MMCSS auf Windows-Standard zurückgesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "bcdedit_clean",
                Category = TweakCategory.GamingCore,
                Title = "bcdedit Timer-Overrides bereinigen (Invariant TSC)",
                ShortDescription = "Entfernt veraltete HPET-/Tick-Overrides aus dem Bootloader.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                WindowsDefaultState = true,
                SafetyNote = "Stellt den sauberen Windows-11-Standard (Invariant TSC) wieder her; entfernt nur Fremd-Overrides.",
                RequiresReboot = true,
                WhyOn = "Moderne CPUs nutzen den schnellen Hardware-TSC (Invariant TSC). Alte Tweaker erzwingen oft useplatformclock / useplatformtick / disabledynamictick, was auf Windows 11 DPC-Latenz und FPS verschlechtern kann.",
                WhyOff = "Nur relevant, wenn du explizit für ein Diagnose-Setup einen synthetischen Timer erzwingen willst.",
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
                    log("bcdedit Timer-Overrides bereinigt (Windows 11 Standard / Invariant TSC).");
                    return true;
                },
                Revert = log =>
                {
                    log("bcdedit ist bereits im sauberen Windows-Standard (kein Rollback nötig).");
                    return true;
                }
            },
            new()
            {
                Id = "global_timer_res",
                Category = TweakCategory.GamingCore,
                Title = "Windows 11 Global Timer Resolution",
                ShortDescription = "Stellt globale timeBeginPeriod-Auflösung (0,5 / 1 ms) wieder her.",
                Recommendation = hw.IsLaptop ? RecommendationLevel.RecommendedOff : RecommendationLevel.Optional,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Stabil auf Desktop-PCs; auf Laptops erhöhter Akkuverbrauch durch weniger tiefe Idle-States.",
                RequiresReboot = true,
                WhyOn = "Seit Windows 11 drosselt Microsoft Timer-Anfragen pro Prozess (und fällt bei verdeckten Fenstern auf 15,6 ms zurück). Mit =1 gilt die feine Auflösung systemweit → ruhigeres Frame-Pacing.",
                WhyOff = "Auf Laptops ausschalten: CPUs wachen öfter aus tiefen Idle-States auf (etwas höherer Akkuverbrauch).",
                TechnicalSummary = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel → GlobalTimerResolutionRequests = 1",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests") == 1,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests", 1); log("GlobalTimerResolutionRequests aktiviert (Neustart nötig)."); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests"); log("GlobalTimerResolutionRequests entfernt (Neustart nötig)."); return true; }
            },
            new()
            {
                Id = "win32_priority",
                Category = TweakCategory.GamingCore,
                Title = "Win32PrioritySeparation (Gaming 0x26)",
                ShortDescription = "Kurze, variable CPU-Zeitscheiben mit 3:1 Vordergrund-Boost.",
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Sicher, aber Wirkung ist je nach Spiel/Multitasking systemabhängig (Standard: 2).",
                WhyOn = "Wert 38 (0x26) priorisiert das aktive Spiel mit schnellen Zeitscheiben und verbessert oft 1%-Lows sowie Maus-Direktheit.",
                WhyOff = "Windows-Standard (2) ist für Multitasking/Rendering ausgewogener; bei Bedarf direkt vergleichbar.",
                TechnicalSummary = @"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl → Win32PrioritySeparation = 38 (Standard: 2)",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation") == 38,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38); log("Win32PrioritySeparation auf 38 (0x26) gesetzt."); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 2); log("Win32PrioritySeparation auf Standard (2) gesetzt."); return true; }
            },
            new()
            {
                Id = "disable_mpo",
                Category = TweakCategory.GamingCore,
                Title = "Multiplane Overlay (MPO) deaktivieren (Stutter-Fix)",
                ShortDescription = "Nur einschalten bei Multi-Monitor-/Alt-Tab-Flackern unter 24H2/25H2.",
                Recommendation = RecommendationLevel.RecommendedOff,
                Safety = SafetyLevel.UnsafeRisk,
                SafetyNote = "Umgeht Hardware-Overlay-Pfad von DWM; kann Latenz erhöhen oder VRR-/HDR-Verhalten stören.",
                RequiresReboot = true,
                WhyOn = "Kann auf Windows 11 24H2/25H2 bei Multi-Monitor + VRR + Discord/Chrome mit Hardwarebeschleunigung schwarzes Flackern oder Stutter beheben.",
                WhyOff = "Standardmäßig AUS lassen (= MPO bleibt AN)! Aktives MPO senkt die Render-Latenz und spart GPU-Overhead im Fenstermodus.",
                TechnicalSummary = @"HKLM\SOFTWARE\Microsoft\Windows\Dwm → OverlayTestMode = 5 (Standard: Wert fehlt)",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode") == 5,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5); log("MPO deaktiviert (OverlayTestMode=5, Neustart nötig)."); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode"); log("MPO wieder aktiviert (Standard, Neustart nötig)."); return true; }
            },

            // ==================== 2. NVIDIA GPU (3) ====================
            new()
            {
                Id = "gpu_msi",
                Category = TweakCategory.NvidiaGpu,
                Title = "GPU MSI-Mode (Message Signaled Interrupts)",
                ShortDescription = "Aktiviert latenzarme MSI-Interrupts für alle PCIe-GPUs (WMIC-frei).",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                WindowsDefaultState = true,
                SafetyNote = "Windows-11-Standard für moderne PCIe-GPUs. Revert lässt MSISupported sicher auf 1 (kein Legacy-INTx-Downgrade!).",
                RequiresReboot = true,
                WhyOn = "Ersetzt geteilte Legacy-IRQs durch moderne PCIe-MSI-Interrupts → geringere DPC-Latenz. Nutzt PowerShell/CIM statt entferntem wmic.exe.",
                WhyOff = "Standardmäßig auf modernen GPUs ohnehin aktiv; kein Grund auszuschalten.",
                TechnicalSummary = @"Win32_VideoController → HKLM\SYSTEM\CurrentControlSet\Enum\<PNPDeviceID>\...\MSISupported = 1",
                CheckState = () => CheckPciMsiState("Win32_VideoController"),
                Apply = log => SetPciMsiState("Win32_VideoController", 1, log),
                Revert = log =>
                {
                    log("GPU MSI-Mode bleibt aus Sicherheitsgründen auf 1 (Windows-11-Standard für PCIe-GPUs; Legacy-INTx würde Instabilität riskieren).");
                    return true;
                }
            },
            new()
            {
                Id = "nvidia_telemetry",
                Category = TweakCategory.NvidiaGpu,
                Title = "NVIDIA Telemetrie-Tasks deaktivieren",
                ShortDescription = "Stoppt NvTmRep/NvTmMon Crash- & Telemetrie-Aufgaben sicher.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Deaktiviert nur Crash-/Telemetrie-Uploads; NVIDIA-Treiber, TDR & ShadowPlay bleiben unangetastet.",
                WhyOn = "Verhindert Hintergrund-Telemetrie-Uploads, ohne Treiberstabilität (TDR), WriteCombining oder die NVIDIA App zu beschädigen.",
                WhyOff = "Nur anlassen, wenn du automatische Crash-Berichte an NVIDIA senden möchtest.",
                TechnicalSummary = "Disable-ScheduledTask NvTmRep*, NvTmMon* + NvControlPanel2 OptInOrOutPreference=0",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\NVIDIA Corporation\NvControlPanel2\Client", "OptInOrOutPreference") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\NVIDIA Corporation\NvControlPanel2\Client", "OptInOrOutPreference", 0);
                    CommandRunner.RunPowerShell("Get-ScheduledTask -TaskName 'NvTmRep*','NvTmMon*' -ErrorAction SilentlyContinue | Disable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null", 20000);
                    log("NVIDIA Telemetrie-Tasks & Opt-In deaktiviert.");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\NVIDIA Corporation\NvControlPanel2\Client", "OptInOrOutPreference", 1);
                    CommandRunner.RunPowerShell("Get-ScheduledTask -TaskName 'NvTmRep*','NvTmMon*' -ErrorAction SilentlyContinue | Enable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null", 20000);
                    log("NVIDIA Telemetrie-Tasks wieder aktiviert.");
                    return true;
                }
            },
            new()
            {
                Id = "nvidia_disable_pstates",
                Category = TweakCategory.NvidiaGpu,
                Title = "NVIDIA Dynamic P-States deaktivieren (KBoost)",
                ShortDescription = "Zwingt die GPU permanent in den höchsten Taktzustand (dynamische Suche statt \\0000).",
                Recommendation = RecommendationLevel.RecommendedOff,
                Safety = SafetyLevel.UnsafeRisk,
                SafetyNote = "Dauerhafte Maximal-Taktrate: 30–60 W höherer Idle-Verbrauch, höhere Temperaturen & Lüfterlärm.",
                RequiresReboot = true,
                WhyOn = "Kann in sehr CPU-limitierten Low-GPU-Load-Spielen (z. B. CS2 1080p Low) minimale Taktsprünge verhindern.",
                WhyOff = "Deutlich höherer Idle-Stromverbrauch (30–60 W), wärmere GPU & lauterer Lüfter. Besser über 'Maximale Leistung bevorzugen' in deiner .nip regeln!",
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
                Title = "Aktiven Energieplan tunen (Balanced bleibt erhalten!)",
                ShortDescription = "Schaltet PCIe ASPM, USB Selective Suspend & HDD-Sleep im aktiven Plan aus.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Löscht keine Energiepläne und erhält AMD-X3D- & Intel-Hybrid-Scheduling vollständig.",
                WhyOn = "Löscht KEINE Windows-Standardpläne! Erhält Balanced (zwingend für AMD Ryzen X3D Core Parking & Intel Thread Director), verhindert aber PCIe-, USB- und Laufwerks-Aufwachlatenzen.",
                WhyOff = "Auf Laptops im Akkubetrieb sollten PCIe ASPM und USB Selective Suspend aktiv bleiben.",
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
                    log("Aktiver Energieplan getunt (ASPM=0, USB-Suspend=0, Disk-Sleep=0).");
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubPciExpress} {GuidAspm} 1", 10000);
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubUsb} {GuidUsbSuspend} 1", 10000);
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidDiskIdle} 1200", 10000);
                    CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
                    log("Energieplan-Subsettings auf Windows-Standard zurückgesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "nvme_idle_timeout",
                Category = TweakCategory.CpuPowerStorage,
                Title = "NVMe Idle Timeout auf Netzbetrieb deaktivieren",
                ShortDescription = "Verhindert aggressives APST-Schlafengehen der SSD beim Textur-/Map-Streaming.",
                Recommendation = hw.IsLaptop ? RecommendationLevel.Optional : RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Auf Desktop-PCs sicher; auf Laptops oder kompakten Mini-PCs leicht höhere SSD-Leerlauftemperatur.",
                WhyOn = "Manche NVMe-SSDs wechseln nach wenigen Millisekunden in tiefe Stromsparmodi; beim Nachladen von Spiel-Assets entsteht sonst ein kurzer Frame-Time-Spike.",
                WhyOff = "Auf Laptops senkt das Standard-Timeout (100 ms) leicht die SSD-Temperatur und schont den Akku.",
                TechnicalSummary = @"powercfg /setacvalueindex SCHEME_CURRENT SUB_DISK d639518a-e56d-4345-8af2-b9f32fb26109 0",
                CheckState = () => CheckPowerSettingAc(SubDisk, GuidNvmeIdle) == 0,
                Apply = log =>
                {
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidNvmeIdle} 0", 10000);
                    CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
                    log("NVMe Primary Idle Timeout (AC) auf 0 ms gesetzt.");
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT {SubDisk} {GuidNvmeIdle} 100", 10000);
                    CommandRunner.Run("powercfg.exe", "/setactive SCHEME_CURRENT", 10000);
                    log("NVMe Primary Idle Timeout (AC) auf 100 ms zurückgesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "fast_startup_off",
                Category = TweakCategory.CpuPowerStorage,
                Title = "Windows Schnellstart (Fast Startup) deaktivieren",
                ShortDescription = "Erzwingt sauberen Kaltstart statt Hybrid-Ruhezustand.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Erhöht sogar die Langzeit-Stabilität, da Kernel & Treiber bei jedem Boot frisch initialisiert werden.",
                WhyOn = "Fast Startup konserviert Kernel- und Treiberzustände auf der SSD. Das führt oft zu mitgeschleppten RAM-Leaks, Stuttern oder BSODs. Auf NVMe-SSDs kostet ein echter Kaltstart <2 Sekunden.",
                WhyOff = "Nur anlassen, falls jede Boot-Sekunde auf einem älteren Laptop zählt.",
                TechnicalSummary = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power → HiberbootEnabled = 0 (Standard: 1)",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled") == 0,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0); log("Fast Startup deaktiviert."); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1); log("Fast Startup aktiviert."); return true; }
            },
            new()
            {
                Id = "power_throttling_off",
                Category = TweakCategory.CpuPowerStorage,
                Title = "Windows Power Throttling deaktivieren",
                ShortDescription = "Verhindert aggressives Drosseln von Begleitprozessen (Discord, Audio, Anti-Cheat).",
                Recommendation = hw.IsLaptop ? RecommendationLevel.RecommendedOff : RecommendationLevel.Optional,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Auf Intel-Hybrid-CPUs (P-/E-Cores) & Laptops besser auf Standard (AUS) lassen.",
                RequiresReboot = true,
                WhyOn = "Hält Discord, Voice-Tools, Streaming-Software und Anti-Cheat-Helfer ohne künstliches CPU-Limit.",
                WhyOff = "Auf Laptops spart Power Throttling Akku; auf Intel Hybrid-CPUs kann es Hintergrundlast effizient auf E-Cores lenken.",
                TechnicalSummary = @"HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling → PowerThrottlingOff = 1",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff") == 1,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1); log("Power Throttling deaktiviert."); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 0); log("Power Throttling auf Standard aktiviert."); return true; }
            },
            new()
            {
                Id = "ntfs_ssd",
                Category = TweakCategory.CpuPowerStorage,
                Title = "NTFS & SSD-TRIM Optimierung",
                ShortDescription = "Deaktiviert LastAccess-Zeitstempel und stellt TRIM sicher (ohne schädliches mftzone 4).",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Offizielle fsutil-Standardoption; reduziert unnötige Schreiblast auf NVMe-SSDs.",
                WhyOn = "Spart unnötige SSD-Schreibvorgänge bei jedem Dateilesen und garantiert aktives SSD-TRIM.",
                WhyOff = "Nur deaktivieren, falls spezielle Backup-Software NTFS LastAccess-Timestamps benötigt.",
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
                    log("NTFS LastAccess deaktiviert & TRIM/Pagefile-Crypto geprüft.");
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("fsutil.exe", "behavior set disablelastaccess 2", 10000);
                    log("NTFS LastAccess auf Windows-Standard (2 = Systemverwaltet) zurückgesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "memory_compression_off",
                Category = TweakCategory.Ram,
                Title = "RAM Memory Compression deaktivieren",
                ShortDescription = hw.RamTotalGb >= 32
                    ? $"Bei dir sinnvoll ({hw.RamTotalGb:0.#} GB RAM erkannt)."
                    : $"Bei dir NICHT empfohlen ({hw.RamTotalGb:0.#} GB RAM < 32 GB).",
                Recommendation = hw.RamTotalGb >= 32 ? RecommendationLevel.Optional : RecommendationLevel.RecommendedOff,
                Safety = hw.RamTotalGb >= 32 ? SafetyLevel.Conditional : SafetyLevel.UnsafeRisk,
                SafetyNote = hw.RamTotalGb >= 32
                    ? "Mit ≥32 GB RAM vertretbar, bei sehr RAM-hungrigem Multitasking ggf. wieder einschalten."
                    : "Bei <32 GB RAM drohen Auslagerungs-Ruckler (Pagefile-Stutter) und OOM-Fehler!",
                WhyOn = "Ab 32 GB+ RAM spart das Abschalten minimale CPU-Last bei der Speicherverwaltung, da genug freier physischer Speicher vorhanden ist.",
                WhyOff = "Bei 16 GB RAM verhindert Memory Compression teure SSD-Pagefile-Zugriffe (Mikroruckler).",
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
                    log(res.Success ? "Memory Compression deaktiviert." : $"Hinweis/Fehler: {res.StdErr}");
                    return res.Success || !RamOptimizerService.GetMmAgentState().SysMainRunning;
                },
                Revert = log =>
                {
                    var res = CommandRunner.RunPowerShell("Enable-MMAgent -MemoryCompression -ErrorAction Stop", 20000);
                    log(res.Success ? "Memory Compression aktiviert." : $"Fehler: {res.StdErr}");
                    return res.Success;
                }
            },
            new()
            {
                Id = "ram_page_combining_off",
                Category = TweakCategory.Ram,
                Title = "RAM Page Combining deaktivieren (SYNEZ)",
                ShortDescription = "Stoppt periodische Hintergrund-RAM-Scans nach doppelten Speicherseiten.",
                Recommendation = hw.RamTotalGb >= 15.5 ? RecommendationLevel.Optional : RecommendationLevel.RecommendedOff,
                Safety = hw.RamTotalGb >= 15.5 ? SafetyLevel.Conditional : SafetyLevel.UnsafeRisk,
                SafetyNote = hw.RamTotalGb >= 15.5
                    ? "Ab 16 GB RAM unbedenklich und jederzeit umkehrbar (Neustart erforderlich)."
                    : "Bei unter 16 GB RAM hilft Page Combining, knappen Speicher einzusparen.",
                WhyOn = "Verhindert, dass Windows während des Spielens deinen gesamten RAM nach Duplikaten scannt (spart Hintergrund-CPU-Zyklen).",
                WhyOff = "Auf PCs mit wenig RAM (≤8–12 GB) kann Page Combining einige hundert MB sparen.",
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
                    log("RAM Page Combining deaktiviert (DisablePageCombining=1).");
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
                    log("RAM Page Combining auf Windows-Standard zurückgesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "ram_app_preloading_off",
                Category = TweakCategory.Ram,
                Title = "App-Prelaunch & Launch-Prefetching aus (SYNEZ)",
                ShortDescription = "Stoppt das Vorab-Laden von Apps in den RAM — lässt SysMain dabei unangetastet.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Sicherer als blindes SysMain-Abschalten: Memory Compression bleibt unabhängig steuerbar.",
                WhyOn = "Auf NVMe/SATA-SSDs öffnen Apps auch ohne Preloading sofort, während kein unnötiger RAM vorab belegt wird.",
                WhyOff = "Nur auf sehr langsamen mechanischen HDDs kann Vorab-Prefetching spürbar helfen.",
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
                        log("SysMain läuft nicht — App-Preloading ist bereits inaktiv.");
                        return true;
                    }
                    var res = CommandRunner.RunPowerShell(
                        "Disable-MMAgent -ApplicationPreLaunch -ErrorAction Stop; Disable-MMAgent -ApplicationLaunchPrefetching -ErrorAction Stop",
                        20000);
                    log(res.Success ? "App-Prelaunch & Launch-Prefetching deaktiviert." : $"Fehler: {res.StdErr}");
                    return res.Success;
                },
                Revert = log =>
                {
                    if (!RamOptimizerService.GetMmAgentState().SysMainRunning)
                    {
                        log("SysMain läuft nicht — Preloading-Standard erst nach Aktivierung von SysMain wirksam.");
                        return true;
                    }
                    var res = CommandRunner.RunPowerShell(
                        "Enable-MMAgent -ApplicationPreLaunch -ErrorAction Stop; Enable-MMAgent -ApplicationLaunchPrefetching -ErrorAction Stop",
                        20000);
                    log(res.Success ? "App-Prelaunch & Launch-Prefetching aktiviert." : $"Fehler: {res.StdErr}");
                    return res.Success;
                }
            },
            new()
            {
                Id = "ram_kernel_in_ram",
                Category = TweakCategory.Ram,
                Title = "Kernel im RAM halten & NTFS-File-Lookups (SYNEZ)",
                ShortDescription = "Hält Windows-Kern & Treiber dauerhaft im RAM und vergrößert den NTFS-Metadaten-Cache.",
                Recommendation = hw.RamTotalGb >= 15.5 ? RecommendationLevel.Optional : RecommendationLevel.RecommendedOff,
                Safety = hw.RamTotalGb >= 15.5 ? SafetyLevel.Conditional : SafetyLevel.UnsafeRisk,
                SafetyNote = hw.RamTotalGb >= 15.5
                    ? "Empfohlen ab 16 GB RAM (benötigt etwas mehr RAM, reduziert aber Kern-/Treiber-Auslagerung)."
                    : "Bei unter 16 GB RAM überspringen — belegt fest mehr Arbeitsspeicher!",
                WhyOn = "Windows-Kern & Treiber werden nicht auf die SSD ausgelagert, und NTFS-Dateizugriffe beim Streaming in Spielen bleiben reaktionsschnell.",
                WhyOff = "Standard auf Geräten mit wenig RAM (≤8–12 GB), damit jeder freie Megabyte für Programme bleibt.",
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
                    log("Kernel in RAM aktiviert (DisablePagingExecutive=1) & NTFS memoryusage=2 gesetzt.");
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
                    log("DisablePagingExecutive=0 & NTFS memoryusage=1 (Standard) wiederhergestellt.");
                    return true;
                }
            },
            new()
            {
                Id = "ram_hibernation_off",
                Category = TweakCategory.Ram,
                Title = "Ruhezustand & hiberfil.sys komplett deaktivieren (SYNEZ)",
                ShortDescription = hw.IsLaptop
                    ? "Auf Laptops NICHT empfohlen — entfernt den Ruhezustand (Sleep bleibt)."
                    : "Erzwingt echte Neustarts beim Herunterfahren und gibt oft 6–16 GB SSD-Speicher frei.",
                Recommendation = hw.IsLaptop ? RecommendationLevel.RecommendedOff : RecommendationLevel.Optional,
                Safety = hw.IsLaptop ? SafetyLevel.UnsafeRisk : SafetyLevel.Conditional,
                SafetyNote = hw.IsLaptop
                    ? "Laptops verlieren den Ruhezustand (Hibernate), wenn der Akku leerläuft!"
                    : "Auf Desktop-PCs sicher; Schlafmodus (Sleep) funktioniert weiterhin normal.",
                WhyOn = "Löscht hiberfil.sys, verhindert übernommene RAM-/Treiber-Reste nach dem Herunterfahren und spart Gigabyte an SSD-Platz.",
                WhyOff = "Auf Laptops oder wenn du den Ruhezustand (Hibernate) aktiv nutzt, unbedingt eingeschaltet lassen.",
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
                    log(res.Success ? "Ruhezustand & hiberfil.sys deaktiviert (powercfg /h off)." : $"Fehler: {res.StdErr}");
                    return res.Success;
                },
                Revert = log =>
                {
                    var res = CommandRunner.Run("powercfg.exe", "/h on", 10000);
                    log(res.Success ? "Ruhezustand wieder aktiviert (powercfg /h on)." : $"Fehler: {res.StdErr}");
                    return res.Success;
                }
            },
            new()
            {
                Id = "wu_no_drivers",
                Category = TweakCategory.CpuPowerStorage,
                Title = "Windows Update Treiber-Überschreibung blockieren",
                ShortDescription = "Sicherheitsupdates bleiben aktiv, aber WU überschreibt keinen GPU-/Audio-Treiber.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Offizielle Windows-Group-Policy; Sicherheitsupdates werden weiterhin normal installiert.",
                WhyOn = "Windows 11 installiert über Windows Update manchmal ältere WHQL-Treiber über deinen aktuellen NVIDIA-Treiber und zerschießt Profil-Settings. Sicherheitsupdates bleiben 100 % unberührt!",
                WhyOff = "Nur deaktivieren, wenn Windows automatisch unbekannte Peripherie-Treiber nachziehen soll.",
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate → ExcludeWUDriversInQualityUpdate = 1",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate") == 1,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1); log("Windows Update Treiber-Updates blockiert."); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate"); log("Windows Update Treiber-Updates wieder erlaubt."); return true; }
            },
            new()
            {
                Id = "ultimate_power_scheme",
                Category = TweakCategory.CpuPowerStorage,
                Title = "Ultimate Performance Plan zusätzlich freischalten",
                ShortDescription = hw.IsAmdX3D
                    ? "ACHTUNG AMD X3D: Balanced bleibt aktiv! Nicht auf Ultimate wechseln bei Dual-CCD X3D."
                    : "Legt den Plan 'Ultimative Leistung' zusätzlich an, ohne Balanced zu löschen.",
                Recommendation = hw.IsAmdX3D ? RecommendationLevel.RecommendedOff : RecommendationLevel.Optional,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Anlegen ist harmlos; aktives Umschalten darauf kann bei Dual-CCD AMD X3D & Intel Hybrid FPS kosten.",
                WhyOn = "Schaltet den versteckten Windows-Plan zusätzlich frei, sodass du ihn in den Energieoptionen vergleichen kannst (Balanced wird niemals gelöscht!).",
                WhyOff = "AMD Ryzen X3D & Intel Hybrid-CPUs erreichen ihre beste Gaming-Performance und 1%-Lows auf dem Windows Balanced Plan.",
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
                    log(res.Success ? "Ultimate Performance Plan zusätzlich angelegt (Balanced bleibt aktiv)." : $"Hinweis: {res.StdErr} {res.StdOut}");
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
                    log("Ultimate Performance Duplikate entfernt & Balanced aktiviert.");
                    return true;
                }
            },

            // ==================== 4. INPUT & AUDIO (5) ====================
            new()
            {
                Id = "mouse_1to1",
                Category = TweakCategory.InputAudio,
                Title = "Mausbeschleunigung aus & 1:1-Skalierung (sofort live)",
                ShortDescription = "Deaktiviert 'Zeigerbeschleunigung verbessern' per Registry UND Win32-API.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Reine Benutzereinstellung (HKCU + SPI_SETMOUSE), sofort live und 100 % reversibel.",
                WhyOn = "Konsistentes Muscle-Memory auf dem Desktop und in Spielen ohne Raw Input. Wirkt durch SystemParametersInfo sofort ohne Neustart!",
                WhyOff = "Nur aktivieren, wenn du bewusst Mausbeschleunigung nutzt (z. B. Laptop-Touchpad).",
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
                    log("Mausbeschleunigung deaktiviert & 1:1 live übernommen.");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "1");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "6");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "10");
                    Win32Native.SetMouseAccelerationLive(true);
                    log("Mausbeschleunigung wieder aktiviert.");
                    return true;
                }
            },
            new()
            {
                Id = "accessibility_popups",
                Category = TweakCategory.InputAudio,
                Title = "Eingabehilfen-Popups deaktivieren (Sticky/Filter/Toggle)",
                ShortDescription = "Kein Alt-Tab mehr durch 5× Shift-Drücken im Spiel.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Reine HKCU-Bedienungshilfen-Einstellung ohne Systemrisiko.",
                WhyOn = "Verhindert lästige Einrastfunktion-Popups beim schnellen Drücken von Shift/Strg in Shootern.",
                WhyOff = "Nur anlassen, falls du auf Windows-Bedienungshilfen angewiesen bist.",
                TechnicalSummary = @"HKCU\Control Panel\Accessibility → StickyKeys=506, Keyboard Response=122, ToggleKeys=58",
                CheckState = () =>
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags") == "506" &&
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "Flags") == "122",
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags", "506");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "Flags", "122");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\ToggleKeys", "Flags", "58");
                    log("Sticky/Filter/Toggle-Keys Popups deaktiviert.");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags", "510");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "Flags", "126");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Accessibility\ToggleKeys", "Flags", "62");
                    log("Eingabehilfen-Standardwerte wiederhergestellt.");
                    return true;
                }
            },
            new()
            {
                Id = "usb_msi_power",
                Category = TweakCategory.InputAudio,
                Title = "USB-Controller MSI-Mode & Energiesparen aus",
                ShortDescription = "WMIC-frei: verhindert D3-Mikroruckler bei Maus, Tastatur & USB-Audio.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Sichere Standard-Einstellung für Desktop-Gaming; prüft jetzt MSI-Mode UND EnhancedPowerManagementEnabled.",
                RequiresReboot = true,
                WhyOn = "Verhindert, dass der USB-xHCI-Controller zwischen Bewegungen in Energiesparzustände fällt (typische Ursache für Maus-Mikroaussetzer & Audio-Knacksen).",
                WhyOff = "Auf Laptops kann der USB-Stromsparmodus minimal Akku sparen.",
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
                    log(res.Success ? "USB-Controller MSI-Mode & PowerSavings aus gesetzt (Neustart empfohlen)." : $"Fehler: {res.StdErr}");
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
                    log(res.Success ? "USB-Controller Energiesparen auf Standard gesetzt." : $"Fehler: {res.StdErr}");
                    return res.Success;
                }
            },
            new()
            {
                Id = "keyboard_repeat",
                Category = TweakCategory.InputAudio,
                Title = "Tastatur-Wiederholrate optimieren",
                ShortDescription = "Kürzeste Verzögerung (0) & schnellste Wiederholrate (31). MouseDataQueueSize bleibt sicher bei 100!",
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Standard-Tastatureinstellung; lässt MouseDataQueueSize sicher auf Windows-Standard (100).",
                WhyOn = "Maximale Ansprechgeschwindigkeit beim Gedrückthalten von Tasten. Bewusst OHNE MouseDataQueueSize=16 (würde bei 2000–8000 Hz Mäusen Inputs droppen!).",
                WhyOff = "Falls du beim Tippen versehentlich doppelte Buchstaben auslöst.",
                TechnicalSummary = @"HKCU\Control Panel\Keyboard → KeyboardDelay=0, KeyboardSpeed=31",
                CheckState = () =>
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardDelay") == "0" &&
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardSpeed") == "31",
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardDelay", "0");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardSpeed", "31");
                    log("Tastatur-Wiederholrate auf Delay=0, Speed=31 gesetzt.");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardDelay", "1");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardSpeed", "31");
                    log("Tastatur-Verzögerung auf Standard (1) gesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "audio_ducking_off",
                Category = TweakCategory.InputAudio,
                Title = "Windows Kommunikations-Dämpfung abschalten",
                ShortDescription = "Verhindert, dass Discord/Voice dein Spiel um 80 % leiser dreht.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Entspricht 'Nichts unternehmen' in Systemsteuerung → Sound → Kommunikation.",
                WhyOn = "Setzt 'Nichts unternehmen' in den Sound-Kommunikationseinstellungen, sodass Schritte im Spiel bei Voice-Chat voll hörbar bleiben.",
                WhyOff = "Nur anlassen, falls Windows beim Telefonieren andere Apps automatisch leiser machen soll.",
                TechnicalSummary = @"HKCU\Software\Microsoft\Multimedia\Audio → UserDuckingPreference = 3 (Standard: 1)",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"Software\Microsoft\Multimedia\Audio", "UserDuckingPreference") == 3,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"Software\Microsoft\Multimedia\Audio", "UserDuckingPreference", 3); log("Audio-Ducking deaktiviert (UserDuckingPreference=3)."); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"Software\Microsoft\Multimedia\Audio", "UserDuckingPreference", 1); log("Audio-Ducking auf Standard (80 % reduzieren) gesetzt."); return true; }
            },

            // ==================== 5. NETWORK (4) ====================
            new()
            {
                Id = "tcp_win11_clean",
                Category = TweakCategory.Network,
                Title = "Windows 11 TCP-Stack optimal (CUBIC + AutoTuning Normal)",
                ShortDescription = "Behebt 24H2-BBR2-Localhost-Bug und 64-KB-Bandbreiten-Drossel.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                WindowsDefaultState = true,
                SafetyNote = "Offizieller, stabiler Windows-11-TCP-Standard ohne Bandbreiten-Drossel oder BBR2-Bugs.",
                WhyOn = "Stellt sicher, dass weder kaputtes BBR2 (friert Steam/Riot/localhost in 24H2 ein) noch autotuninglevel=disabled (~25 Mbit/s Limit!) aktiv sind, aktiviert Multi-Core-RSS und deaktiviert ECN.",
                WhyOff = "Kein Grund auszuschalten — optimaler, stabiler Windows-11-Standard.",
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
                    log("Windows 11 TCP-Stack auf CUBIC + AutoTuning Normal + RSS ON + ECN OFF gesetzt.");
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("netsh.exe", "int tcp set supplemental Template=Internet CongestionProvider=default", 10000);
                    CommandRunner.Run("netsh.exe", "int tcp set global autotuninglevel=normal", 10000);
                    CommandRunner.Run("netsh.exe", "int tcp set global rss=enabled", 10000);
                    log("TCP-Stack auf Windows-Standard zurückgesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "delivery_opt_off",
                Category = TweakCategory.Network,
                Title = "Delivery Optimization P2P deaktivieren",
                ShortDescription = "Stoppt Windows-Update-Uploads im Hintergrund (verhindert Ping-Spikes).",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Offizielle Windows-Update-Policy; verhindert nur P2P-Uploads an fremde PCs.",
                WhyOn = "Windows teilt Updates sonst per Peer-to-Peer im Internet — eine häufige Ursache für plötzliche Bufferbloat-/Ping-Spikes beim Zocken.",
                WhyOff = "Nur anlassen, falls mehrere PCs im LAN Updates untereinander verteilen sollen.",
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization → DODownloadMode = 0",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode") == 0,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0); log("Delivery Optimization P2P deaktiviert."); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode"); log("Delivery Optimization auf Standard gesetzt."); return true; }
            },
            new()
            {
                Id = "nic_power_msi",
                Category = TweakCategory.Network,
                Title = "NIC-Energiesparen aus & MSI-Mode (WMIC-frei)",
                ShortDescription = "Schaltet EEE/Green Ethernet aus (nur unterstützte Properties) + korrigierter MSI-Pfad.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Ändert nur tatsächlich unterstützte Adapter-Energiesparoptionen; prüft MSI UND EEE/PowerSaving.",
                RequiresReboot = true,
                WhyOn = "Verhindert Aufwach-Jitter am LAN-Port und aktiviert MSI am korrekten Enum-Pfad (die alte Ancels-Batch hatte hier den Tippfehler SYSTEM\\SYSTEM!).",
                WhyOff = "Minimal höherer Stromverbrauch am Ethernet-Port (~0,5 W).",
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
                    log(res.Success ? "NIC-Energiesparen aus & MSI-Mode aktiviert (Adapter ggf. neu starten / Reboot)." : $"Fehler: {res.StdErr}");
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
                    log("NIC-Energiesparfunktionen wieder auf Standard gesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "nic_intmod_rsc_off",
                Category = TweakCategory.Network,
                Title = "Interrupt Moderation & RSC deaktivieren",
                ShortDescription = "Minimaler Ping-Jitter (<0,5 ms), aber höhere CPU-Last bei 1–10-Gbit/s-Downloads.",
                Recommendation = RecommendationLevel.RecommendedOff,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Bei 1–10 Gbit/s Durchsatz spürbar höhere CPU-Interrupt-Last; bei Bedarf einfach wieder zurücksetzen.",
                WhyOn = "Leitet Pakete sofort an die CPU weiter statt sie kurz im Adapter zu bündeln — minimal stabilere Paket-Abstände in kompetitiven Spielen.",
                WhyOff = "Standardmäßig AUS lassen (= RSC & Interrupt Moderation bleiben AN) für beste Effizienz und geringe CPU-Last bei schnellen Downloads.",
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
                    log("Interrupt Moderation & RSC deaktiviert.");
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("netsh.exe", "int tcp set global rsc=enabled", 10000);
                    CommandRunner.RunPowerShell("Get-NetAdapter -Physical | Set-NetAdapterAdvancedProperty -RegistryKeyword '*InterruptModeration' -RegistryValue 1 -NoRestart -ErrorAction SilentlyContinue", 15000);
                    log("Interrupt Moderation & RSC wieder aktiviert.");
                    return true;
                }
            },

            // ==================== 6. DEBLOAT (7) ====================
            new()
            {
                Id = "win11_ai_off",
                Category = TweakCategory.Debloat,
                Title = "Windows 11 AI-Bloat deaktivieren (Recall, Click to Do, Copilot)",
                ShortDescription = "Deaktiviert AI-Snapshots, lokale Analyse und Copilot-Integration per Policy.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Offizielle Enterprise-Policies von Microsoft; keine Auswirkungen auf Spiele oder Sicherheit.",
                WhyOn = "Verhindert Hintergrund-Indizierung, Snapshots und WebView2-Copilot-Prozesse, die RAM und CPU-Zyklen kosten.",
                WhyOff = "Nur deaktivieren, wenn du Windows Copilot oder Recall aktiv nutzt.",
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
                    log("Windows 11 AI-Policies (Recall, Click to Do, Copilot) deaktiviert.");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "AllowRecallEnablement");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableClickToDo");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    log("Windows 11 AI-Policies auf Standard zurückgesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "widgets_bing_ads_off",
                Category = TweakCategory.Debloat,
                Title = "Widgets, Bing-Websuche & Startmenü-Werbung aus",
                ShortDescription = "Spart 150–400 MB RAM (Widgets WebView2) & stoppt Bing-Anfragen in der Suche.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Offizielle Windows-Policies; Store, Xbox Game Bar & lokale Dateisuche bleiben voll funktionsfähig.",
                WhyOn = "Beendet die permanent laufenden Widgets-/WebView2-Prozesse und hält Startmenü/Explorer werbefrei. Nutzt die echte Windows-11-Policy DisableSearchBoxSuggestions=1.",
                WhyOff = "Nur anlassen, falls du News-/Wetter-Widgets in der Taskleiste nutzt.",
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
                    log("Widgets, Bing-Websuche & Startmenü-/Explorer-Werbung deaktiviert.");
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
                    log("Widgets, Bing-Suche & Empfehlungen wieder auf Standard.");
                    return true;
                }
            },
            new()
            {
                Id = "edge_background_off",
                Category = TweakCategory.Debloat,
                Title = "Microsoft Edge Startup-Boost & Hintergrundmodus aus",
                ShortDescription = "Verhindert 6–10 Edge-Prozesse im RAM nach jedem Systemstart.",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Offizielle Edge-Policies; Edge funktioniert beim Öffnen weiterhin ganz normal.",
                WhyOn = "Selbst wenn Edge geschlossen ist, hält Windows 11 sonst mehrere Edge-Prozesse im Speicher vor.",
                WhyOff = "Nur anlassen, falls du Edge-Web-Apps im Hintergrund mit Push-Notifications nutzt.",
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Edge → StartupBoostEnabled=0, BackgroundModeEnabled=0",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);
                    log("Edge Startup-Boost & Hintergrundmodus deaktiviert.");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled");
                    log("Edge Hintergrund-Policies entfernt.");
                    return true;
                }
            },
            new()
            {
                Id = "bg_apps_off",
                Category = TweakCategory.Debloat,
                Title = "Windows-11-Hintergrund-Apps global stoppen",
                ShortDescription = "Blockiert unnötige UWP-/Store-Hintergrundaktivität (Game Bar bleibt unberührt).",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Globaler Policy-Schalter: kann Hintergrund-Benachrichtigungen von einzelnen Store-Apps (z. B. Mail/Wecker) stoppen.",
                WhyOn = "Verhindert, dass ungenutzte Store-Apps permanent CPU, RAM und Netzwerk ziehen.",
                WhyOff = "Nur deaktivieren, falls eine bestimmte Store-App (z. B. Mail/Wecker) im Hintergrund laufen muss.",
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy → LetAppsRunInBackground = 2",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground") == 2,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2); log("Globale Hintergrund-Apps deaktiviert."); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground"); log("Hintergrund-Apps wieder auf Standard."); return true; }
            },
            new()
            {
                Id = "safe_telemetry_off",
                Category = TweakCategory.Debloat,
                Title = "Telemetrie, CEIP-Tasks & WER sicher reduzieren",
                ShortDescription = "Safe-Scope: ohne CryptSvc, FileCrypt oder Defender anzurühren!",
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Lässt Defender/CryptSvc/FileCrypt sicher; deaktiviert aber DiagTrack (Feedback/Insider-Diagnose entfällt).",
                WhyOn = "Stoppt u. a. den 'Microsoft Compatibility Appraiser', der häufig plötzliche CPU-/SSD-Spitzen verursacht, sowie DiagTrack & Error-Reporting.",
                WhyOff = "Nur deaktivieren, wenn Windows Diagnose-Feedback an Microsoft senden soll.",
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
                    log("Safe-Telemetrie, DiagTrack & CEIP-Tasks deaktiviert.");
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
                    log("Telemetrie-Dienste & Tasks auf Standard zurückgesetzt.");
                    return true;
                }
            },
            new()
            {
                Id = "transparency_off",
                Category = TweakCategory.Debloat,
                Title = "Windows-11-Transparenzeffekte (Mica/Acrylic) aus",
                ShortDescription = "Reduziert DWM-GPU-Kompositionslast bei offenen Fenstern auf dem Zweitmonitor.",
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Reine Personalisierungs-Einstellung (Einstellungen → Personalisierung → Farben).",
                WhyOn = "Etwas geringere GPU-Last des Desktop Window Managers, wenn Discord/Browser neben dem Spiel laufen.",
                WhyOff = "Reine Geschmacksfrage — mit Transparenz wirkt Windows 11 optisch moderner.",
                TechnicalSummary = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize → EnableTransparency = 0",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") == 0,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0); log("Transparenzeffekte deaktiviert."); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1); log("Transparenzeffekte aktiviert."); return true; }
            },
            new()
            {
                Id = "classic_context_menu",
                Category = TweakCategory.Debloat,
                Title = "Klassisches Rechtsklick-Menü & MenuShowDelay=0",
                ShortDescription = "Zeigt direkt alle Optionen ohne 'Weitere Optionen anzeigen' (korrekt als REG_SZ).",
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = "Reine HKCU-UI-Einstellung; mit 1 Klick rückgängig machbar.",
                WhyOn = "Deutlich schnellerer Workflow im Explorer; MenuShowDelay wird korrekt als REG_SZ geschrieben (Bugfix zur alten Batch!).",
                WhyOff = "Reine Komfort-/Geschmacksfrage.",
                TechnicalSummary = @"HKCU\Software\Classes\CLSID\{86ca1aa0-...}\InprocServer32 = """" + Desktop\MenuShowDelay = ""0"" (REG_SZ)",
                CheckState = () =>
                    RegistryHelper.KeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32") &&
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay") == "0",
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "0");
                    log("Klassisches Kontextmenü & MenuShowDelay=0 (REG_SZ) gesetzt. Explorer neu starten für sofortige Wirkung.");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteSubKeyTreeSafe(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "400");
                    log("Windows-11-Standard-Kontextmenü & MenuShowDelay=400 wiederhergestellt.");
                    return true;
                }
            },

            // ==================== 7. EXPERT / RISK (3) ====================
            new()
            {
                Id = "hvci_vbs_off",
                Category = TweakCategory.Expert,
                Title = "Speicher-Integrität (HVCI) & VBS deaktivieren",
                ShortDescription = "⚠ ANTI-CHEAT WARNUNG: FACEIT AC & manche Vanguard-Setups verlangen HVCI AN!",
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.UnsafeRisk,
                SafetyNote = "Senkt Windows-Kernel-Exploit-Schutz und kann FACEIT AC / Riot Vanguard blockieren!",
                RequiresReboot = true,
                WhyOn = "Messbar 3–10 % mehr FPS (besonders 1%-Lows in CPU-limitierten Spielen), weil der Hypervisor-Overhead wegfällt.",
                WhyOff = "Standardmäßig AUS lassen (= HVCI bleibt AN)! Schützt den Kernel vor Exploits und wird von FACEIT Anti-Cheat / Unternehmensrichtlinien vorausgesetzt.",
                TechnicalSummary = @"DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity\Enabled = 0 + EnableVirtualizationBasedSecurity = 0",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0);
                    log("HVCI & VBS deaktiviert (Neustart erforderlich!).");
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 1);
                    log("HVCI & VBS aktiviert (Neustart erforderlich!).");
                    return true;
                }
            },
            new()
            {
                Id = "sysmain_off",
                Category = TweakCategory.Expert,
                Title = "SysMain (Superfetch) deaktivieren",
                ShortDescription = "Stoppt Hintergrund-Prefetching auf SSD/RAM.",
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Auf NVMe-SSDs meist unproblematisch, kann aber den Kaltstart großer Desktop-Apps etwas verlangsamen.",
                WhyOn = "Auf schnellen NVMe-SSDs kann das Abschalten unnötige Hintergrund-Lesezugriffe & RAM-Belegung reduzieren.",
                WhyOff = "Standardmäßig AN für schnelleren Kaltstart häufig genutzter Desktop-Programme.",
                TechnicalSummary = "sc stop SysMain + sc config SysMain start= disabled",
                CheckState = () => IsServiceDisabled("SysMain"),
                Apply = log =>
                {
                    CommandRunner.Run("sc.exe", "stop SysMain", 10000);
                    CommandRunner.Run("sc.exe", "config SysMain start= disabled", 10000);
                    log("SysMain deaktiviert.");
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("sc.exe", "config SysMain start= auto", 10000);
                    CommandRunner.Run("sc.exe", "start SysMain", 10000);
                    log("SysMain wieder aktiviert.");
                    return true;
                }
            },
            new()
            {
                Id = "wsearch_off",
                Category = TweakCategory.Expert,
                Title = "Windows Search Indexer (WSearch) deaktivieren",
                ShortDescription = "Verhindert Hintergrund-Dateiindizierung, macht aber Explorer-Suche langsamer.",
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.Conditional,
                SafetyNote = "Macht Explorer-, Startmenü- und Outlook-Suche deutlich langsamer (Alltagskomfort-Einschränkung).",
                WhyOn = "Eliminiert gelegentliche Disk-/CPU-Spikes durch Indizierung großer Ordner.",
                WhyOff = "Standardmäßig AN — die Startmenü-, Datei- und Outlook-Suche wird ohne Indexer spürbar langsamer.",
                TechnicalSummary = "sc stop WSearch + sc config WSearch start= disabled",
                CheckState = () => IsServiceDisabled("WSearch"),
                Apply = log =>
                {
                    CommandRunner.Run("sc.exe", "stop WSearch", 10000);
                    CommandRunner.Run("sc.exe", "config WSearch start= disabled", 10000);
                    log("WSearch deaktiviert.");
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("sc.exe", "config WSearch start= delayed-auto", 10000);
                    CommandRunner.Run("sc.exe", "start WSearch", 10000);
                    log("WSearch wieder aktiviert.");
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
        log(res.Success ? $"{wmiClass} MSI-Mode auf {value} gesetzt (Neustart empfohlen)." : $"Fehler: {res.StdErr}");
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
            ? (disable ? "NVIDIA DisableDynamicPstate=1 gesetzt (Neustart nötig)." : "NVIDIA DisableDynamicPstate entfernt (Neustart nötig).")
            : $"Fehler: {res.StdErr}");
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
}
