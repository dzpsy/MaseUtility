using System.IO;
using System.ServiceProcess;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static partial class TweakCatalogService
{
    private static List<TweakItem> BuildCpuRamAndIoTweaks(HardwareInfo hw)
    {
        return
        [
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
            }
        ];
    }
}
