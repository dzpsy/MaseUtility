using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class HardwarePresetService
{
    private static readonly string[] HighEndGpuTokens =
    [
        "RTX 4070 Ti", "RTX 4080", "RTX 4090",
        "RTX 5070 Ti", "RTX 5080", "RTX 5090",
        "RTX 3090",
        "RX 7900", "RX 9070 XT"
    ];

    private static readonly string[] LowEndGpuTokens =
    [
        "UHD", "Iris", "HD Graphics", "Vega", "Radeon(TM) Graphics",
        "Intel(R) Arc(TM) Graphics",
        "GT 10", "GTX 1050", "GTX 1060", "GTX 1650", "GTX 1660",
        "RTX 2050", "RTX 3050",
        "RX 550", "RX 560", "RX 570", "RX 580", "RX 6400", "RX 6500"
    ];

    public static string GetFormFactorLabel(DeviceFormFactor formFactor) => formFactor switch
    {
        DeviceFormFactor.Laptop => Localizer.T("Laptop", "Laptop"),
        _ => Localizer.T("Desktop PC", "Desktop PC")
    };

    public static string GetTierLabel(PerformanceTier tier) => tier switch
    {
        PerformanceTier.LowEnd => Localizer.T("Low-End", "Low-End"),
        PerformanceTier.HighEnd => Localizer.T("High-End", "High-End"),
        _ => Localizer.T("Mid-Tier", "Mid-Tier")
    };

    public static PerformanceTier DetectTier(HardwareInfo hw)
    {
        var gpu = hw.GpuName ?? string.Empty;

        bool isHighGpu = HighEndGpuTokens.Any(tok => gpu.Contains(tok, StringComparison.OrdinalIgnoreCase));
        if (isHighGpu && hw.RamTotalGb >= 31.5 && (hw.CpuCores >= 8 || hw.IsAmdX3D))
        {
            return PerformanceTier.HighEnd;
        }

        bool isLowGpu = LowEndGpuTokens.Any(tok => gpu.Contains(tok, StringComparison.OrdinalIgnoreCase));
        if (hw.RamTotalGb < 15.5 || isLowGpu || (hw.RamTotalGb <= 16.5 && hw.CpuCores > 0 && hw.CpuCores <= 4))
        {
            return PerformanceTier.LowEnd;
        }

        return PerformanceTier.MidTier;
    }

    public static HardwarePresetProfile BuildPreset(
        DeviceFormFactor formFactor,
        PerformanceTier tier,
        HardwareInfo hw,
        IReadOnlyList<TweakItem> catalog)
    {
        bool isLaptop = formFactor == DeviceFormFactor.Laptop;
        bool isLow = tier == PerformanceTier.LowEnd;
        bool isHigh = tier == PerformanceTier.HighEnd;

        var targets = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in catalog)
        {
            targets[t.Id] = t.Id switch
            {
                // Universal safe ON across all 6 profiles
                "windowed_vrr" => true,
                "gamemode_dvr" => true,
                "mmcss_games" => true,
                "bcdedit_clean" => true,
                "gpu_msi" => true,
                "nvidia_telemetry" => true,
                "ntfs_ssd" => true,
                "wu_no_drivers" => true,
                "mouse_1to1" => true,
                "accessibility_popups" => true,
                "audio_ducking_off" => true,
                "tcp_win11_clean" => true,
                "delivery_opt_off" => true,
                "win11_ai_off" => true,
                "widgets_bing_ads_off" => true,
                "edge_background_off" => true,
                "bg_apps_off" => true,
                "safe_telemetry_off" => true,
                "privacy_activity_input_off" => true,
                "explorer_speedup" => false,
                "win32_priority" => true,

                // Always OFF in recommended presets (safety / anti-cheat / stability)
                "disable_mpo" => false,
                "nvidia_disable_pstates" => false,
                "hvci_vbs_off" => false,
                "ultimate_power_scheme" => false,
                "nic_intmod_rsc_off" => false,
                "sysmain_off" => false,
                "wsearch_off" => false,

                // Form-factor & tier specific tuning
                "hags" => !isLow,
                "global_timer_res" => !isLaptop && !isLow,
                "powerplan_tune" => !isLaptop || isHigh,
                "nvme_idle_timeout" => !isLaptop,
                "fast_startup_off" => !isLaptop || isHigh,
                "power_throttling_off" => !isLaptop && !hw.IsIntelHybrid,
                "memory_compression_off" => isHigh && hw.RamTotalGb >= 31.5,
                "usb_msi_power" => !isLaptop || isHigh,
                "nic_power_msi" => !(isLaptop && isLow),
                "transparency_off" => !isHigh,
                "classic_context_menu" => isLow,
                "keyboard_repeat" => (!isLaptop && !isLow) || (isLaptop && isHigh),

                // SYNEZ RAM Guide tweaks
                "ram_app_preloading_off" => true,
                "ram_page_combining_off" => ((!isLaptop && !isLow) || (isLaptop && isHigh)) && hw.RamTotalGb >= 15.5,
                "ram_kernel_in_ram" => ((!isLaptop && !isLow) || (isLaptop && isHigh)) && hw.RamTotalGb >= 15.5,
                "ram_hibernation_off" => !isLaptop && !isLow,

                _ => t.Recommendation == RecommendationLevel.RecommendedOn
            };
        }

        var (tagline, why, onHl, offHl, manualAdvice) = BuildExplanations(formFactor, tier, hw);

        bool nipMaxPerf = !isLaptop || isHigh;
        bool nipQualityTex = !isLow;
        bool nipReBar = !isLow;

        var nipSummary = Localizer.T(
            $"Sync: G-SYNC + Reflex Optimal · Cap: Auto ({Math.Max(60, hw.MonitorRefreshHz - 3)} FPS) · " +
            $"Textur: {(nipQualityTex ? "Qualität" : "Hohe Leistung")} · " +
            $"Power: {(nipMaxPerf ? "Max. Leistung" : "Ausbalanciert/Normal")} · " +
            $"ReBAR: {(nipReBar ? "AN" : "AUS")}",
            $"Sync: G-SYNC + Reflex Optimal · Cap: Auto ({Math.Max(60, hw.MonitorRefreshHz - 3)} FPS) · " +
            $"Texture: {(nipQualityTex ? "Quality" : "High Performance")} · " +
            $"Power: {(nipMaxPerf ? "Max Performance" : "Balanced/Normal")} · " +
            $"ReBAR: {(nipReBar ? "ON" : "OFF")}");

        return new HardwarePresetProfile
        {
            FormFactor = formFactor,
            Tier = tier,
            DisplayName = $"{GetFormFactorLabel(formFactor)} · {GetTierLabel(tier)}",
            Tagline = tagline,
            WhyThisProfile = why,
            RecommendedOnHighlights = onHl,
            KeptOffHighlights = offHl,
            ManualReviewAdvice = manualAdvice,
            RecommendedNipSummary = nipSummary,
            NipSyncMode = NipSyncMode.GSyncReflexOptimal,
            NipFpsCapMode = NipFpsCapMode.AutoMonitorMinus3,
            NipTextureQualityBalanced = nipQualityTex,
            NipPowerMaxPerf = nipMaxPerf,
            NipDlssLodClamp = true,
            NipReBar = nipReBar,
            TweakTargets = targets
        };
    }

    public static PresetDiffSummary ComputeDiff(IReadOnlyList<TweakItem> catalog, HardwarePresetProfile profile)
    {
        var toEnable = new List<string>();
        var toDisable = new List<string>();
        int enabledInPreset = 0;

        foreach (var t in catalog)
        {
            if (!profile.TweakTargets.TryGetValue(t.Id, out var target)) continue;
            if (target) enabledInPreset++;

            bool current = t.SystemState ?? t.WindowsDefaultState;
            if (target && !current) toEnable.Add(t.Title);
            else if (!target && current) toDisable.Add(t.Title);
        }

        return new PresetDiffSummary
        {
            TotalEnabledInPreset = enabledInPreset,
            ToEnableCount = toEnable.Count,
            ToDisableCount = toDisable.Count,
            ToEnableTitles = toEnable,
            ToDisableTitles = toDisable
        };
    }

    private static (string Tagline, string Why, string OnHl, string OffHl, string ManualAdvice)
        BuildExplanations(DeviceFormFactor formFactor, PerformanceTier tier, HardwareInfo hw)
    {
        var hybridNote = hw.IsIntelHybrid
            ? Localizer.T(
                " • Power Throttling bleibt bei Intel Hybrid-CPUs bewusst AUS, damit Thread Director P-/E-Cores sauber verteilt.",
                " • Power Throttling stays OFF on Intel hybrid CPUs so Thread Director schedules P/E cores properly.")
            : "";

        return (formFactor, tier) switch
        {
            (DeviceFormFactor.Desktop, PerformanceTier.LowEnd) => (
                Localizer.T(
                    "Maximale Entlastung für ältere/schwächere Desktop-PCs & Einsteiger-GPUs.",
                    "Lower background load for older or entry-level desktop PCs and GPUs."),
                Localizer.T(
                    "Spart DWM-, VRAM- und Hintergrundressourcen ohne instabile Eingriffe.",
                    "Frees DWM, VRAM, and background resources without risky changes."),
                Localizer.T(
                    "• Transparenz AUS & klassisches Kontextmenü AN (DWM-Entlastung)\n• Powerplan-Tuning, NVMe-Idle AUS, USB-/NIC-MSI AN\n• AI/Widgets/Edge/Hintergrund-Apps konsequent AUS",
                    "• Transparency OFF & classic context menu ON (less DWM load)\n• Power plan tuning, NVMe idle OFF, USB/NIC MSI ON\n• AI/Widgets/Edge/background apps turned OFF"),
                Localizer.T(
                    "• HAGS AUS (kann bei schwachen/älteren GPUs Stutter verursachen)\n• Global Timer Resolution & Memory Compression AUS (schützt ≤16 GB RAM)",
                    "• HAGS OFF (can stutter on older or weaker GPUs)\n• Global Timer Resolution & Memory Compression left default (protects <=16 GB RAM)"),
                Localizer.T(
                    "• Prüfe 'HAGS': Falls deine GPU RTX 2060+ ist, teste HAGS testweise AN.\n• 'SysMain' & 'WSearch' nur bei sehr alter SATA-SSD/HDD manuell abschalten.\n• Bei FACEIT/Vanguard 'HVCI' niemals ausschalten.",
                    "• Check 'HAGS': if you have an RTX 2060 or newer, try turning HAGS ON.\n• Only disable 'SysMain' & 'WSearch' manually on very old SATA SSDs/HDDs.\n• Never disable 'HVCI' if you play FACEIT/Vanguard.")
            ),
            (DeviceFormFactor.Desktop, PerformanceTier.MidTier) => (
                Localizer.T(
                    "Ausgewogenes Gaming-Setup für stabile Frame-Times & niedrige Latenz.",
                    "Balanced gaming setup for steady frame times and low latency."),
                Localizer.T(
                    "Aktiviert alle modernen Win11-Gaming-Features ohne unnötigen Strom- oder Risiko-Overhead.",
                    "Enables standard Win11 gaming tweaks without extra power draw or risk."),
                Localizer.T(
                    "• HAGS, Global Timer Resolution & Win32Priority AN\n• Powerplan-Tuning, NVMe-Idle AUS, Tastatur-Repeat & Transparenz AUS\n• Alle sicheren Netzwerk-, Input- & Debloat-Tweaks AN",
                    "• HAGS, Global Timer Resolution & Win32Priority ON\n• Power plan tuning, NVMe idle OFF, keyboard repeat & transparency OFF\n• All safe network, input & debloat tweaks ON"),
                Localizer.T(
                    "• Memory Compression bleibt AN (sicher bei 16 GB RAM)\n• HVCI/VBS, KBoost, MPO-Fix & Interrupt Moderation bleiben AUS",
                    "• Memory Compression stays ON (safe on 16 GB RAM)\n• HVCI/VBS, KBoost, MPO fix & Interrupt Moderation stay OFF"),
                Localizer.T(
                    "• Mit ≥32 GB RAM kannst du 'RAM Memory Compression AUS' testen.\n• Falls dir Windows-11-Optik wichtig ist, schalte 'Transparenz AUS' wieder ab.\n• Bei kompetitivem Ethernet optional 'Interrupt Moderation AUS' testen.",
                    "• With >=32 GB RAM you can test 'RAM Memory Compression OFF'.\n• Turn off 'Transparency OFF' if you prefer the default Windows 11 look.\n• On wired Ethernet you can optionally test 'Interrupt Moderation OFF'.")
            ),
            (DeviceFormFactor.Desktop, PerformanceTier.HighEnd) => (
                Localizer.T(
                    "Maximale Konstanz & minimale Latenz für starke Gaming-PCs (≥32 GB RAM).",
                    "Consistent frame times and low latency for high-end gaming PCs (>=32 GB RAM)."),
                Localizer.T(
                    "Nutzt Headroom bei GPU & RAM für beste 1%-Lows ohne Sicherheits-Risiken.",
                    "Uses GPU and RAM headroom for strong 1% lows without risky security changes."),
                Localizer.T(
                    "• HAGS, Global Timer Resolution, NVMe-Idle AUS & USB-/NIC-MSI AN\n• Powerplan-Tuning, Win32Priority & Tastatur-Repeat AN\n• RAM Memory Compression AUS (weil ≥32 GB erkannt/empfohlen)",
                    "• HAGS, Global Timer Resolution, NVMe idle OFF & USB/NIC MSI ON\n• Power plan tuning, Win32Priority & keyboard repeat ON\n• RAM Memory Compression OFF (>=32 GB detected/recommended)"),
                Localizer.T(
                    "• Transparenz bleibt AN (auf High-End-GPU quasi 0 % Kosten)\n• HVCI/VBS, KBoost & MPO-Fix bleiben AUS (Anti-Cheat-/Stabilitätsschutz)",
                    "• Transparency stays ON (near-zero cost on high-end GPUs)\n• HVCI/VBS, KBoost & MPO fix stay OFF (anti-cheat and stability safety)") + hybridNote,
                Localizer.T(
                    "• Ohne FACEIT/Vanguard bringt 'HVCI/VBS AUS' oft 3–10 % CPU-FPS (Risiko-Tab!).\n• Bei 240/280 Hz+ Shooter: im NVIDIA-Tab 'Auto (Monitor-Hz − 3)' prüfen.\n• 'Interrupt Moderation AUS' nur bei stabilem LAN & Gaming-Fokus testen.",
                    "• Without FACEIT/Vanguard, 'HVCI/VBS OFF' can add 3-10% CPU FPS (see Risk tab).\n• For 240/280 Hz+ shooters: check 'Auto (Monitor Hz - 3)' in the NVIDIA tab.\n• Test 'Interrupt Moderation OFF' only on stable wired LAN.")
            ),
            (DeviceFormFactor.Laptop, PerformanceTier.LowEnd) => (
                Localizer.T(
                    "Kühl, leise & akkuschonend bei maximaler Hintergrund-Entlastung.",
                    "Cool, quiet, and battery-friendly with lower background load."),
                Localizer.T(
                    "Vermeidet Akku-Drain, Modern-Standby-Probleme und Überhitzung — spart trotzdem spürbar RAM/CPU.",
                    "Avoids battery drain, Modern Standby issues, and extra heat while still saving RAM/CPU."),
                Localizer.T(
                    "• Transparenz AUS & klassisches Kontextmenü AN\n• AI/Widgets/Edge/Hintergrund-Apps, Mouse 1:1 & TCP-Stack AN\n• Game Mode AN + DVR AUS",
                    "• Transparency OFF & classic context menu ON\n• AI/Widgets/Edge/background apps, 1:1 mouse & TCP stack ON\n• Game Mode ON + DVR OFF"),
                Localizer.T(
                    "• HAGS, Global Timer, NVMe-Idle, Fast-Startup, Powerplan-Tuning, USB- & WLAN-MSI AUS\n• Power Throttling & Memory Compression bleiben aktiv (Akku & RAM-Schutz)",
                    "• HAGS, Global Timer, NVMe idle, Fast Startup, power plan tuning, USB & Wi-Fi MSI OFF\n• Power Throttling & Memory Compression stay ON (battery & RAM protection)"),
                Localizer.T(
                    "• Nur dauerhaft am Netzteil? Dann 'Powerplan-Tuning' manuell testen.\n• Für reines Gaming am LAN-Kabel kannst du 'NIC-Energiesparen AUS' testen.\n• Für den Alltag den Energiespar-Button auf dem Dashboard nutzen.",
                    "• Always plugged in? Test 'Power plan tuning' manually.\n• If gaming on wired LAN, you can test 'NIC power saving OFF'.\n• Use the Power Saver button on the Dashboard for everyday use.")
            ),
            (DeviceFormFactor.Laptop, PerformanceTier.MidTier) => (
                Localizer.T(
                    "Saubere Gaming-Performance auf Laptops ohne Akku- & Hitze-Fallen.",
                    "Solid laptop gaming performance without battery or heat traps."),
                Localizer.T(
                    "Nutzt HAGS & sichere Win11-Tweaks, schont aber Modern Standby, NVMe-Temperatur & Akku.",
                    "Enables HAGS and safe Win11 tweaks while protecting Modern Standby, NVMe temps, and battery."),
                Localizer.T(
                    "• HAGS, Game Mode, MMCSS, GPU-MSI & NIC-Energiesparen AUS\n• Transparenz AUS (entlastet iGPU/dGPU beim Task-Wechsel)\n• Win11-Debloat, Audio-Ducking & TCP-Stack optimal",
                    "• HAGS, Game Mode, MMCSS, GPU MSI & NIC power saving OFF\n• Transparency OFF (less iGPU/dGPU load when alt-tabbing)\n• Win11 debloat, audio ducking & TCP stack tuned"),
                Localizer.T(
                    "• Global Timer, NVMe-Idle, Power Throttling & Powerplan-Tuning AUS\n• Fast Startup & USB-MSI bleiben Standard (Modern-Standby-Schutz)",
                    "• Global Timer, NVMe idle, Power Throttling & power plan tuning OFF\n• Fast Startup & USB MSI stay default (Modern Standby safety)"),
                Localizer.T(
                    "• Spielst du fast nur am Netzteil? Teste 'Powerplan-Tuning' & 'Fast Startup AUS'.\n• Bei dedizierter RTX 4060+ GPU kannst du 'Transparenz AUS' abschalten.\n• Bei Unterwegs-Nutzung im Dashboard auf 'Energiesparen' wechseln.",
                    "• Mostly gaming plugged in? Test 'Power plan tuning' & 'Fast Startup OFF'.\n• With a dedicated RTX 4060 or newer GPU, you can turn off 'Transparency OFF'.\n• Switch to 'Power Saver' on the Dashboard when on battery.")
            ),
            _ => (
                Localizer.T(
                    "Desktop-Replacement-Profil für starke Gaming-Laptops (am Netzteil).",
                    "Desktop-replacement profile for high-end gaming laptops (plugged in)."),
                Localizer.T(
                    "Schaltet spürbare Latenz-Tweaks frei, hält aber Timer-, NVMe- & Throttling-Schutz für Mobilhardware aktiv.",
                    "Applies useful latency tweaks while keeping timer, NVMe, and throttling safeguards for mobile hardware."),
                Localizer.T(
                    "• HAGS, Powerplan-Tuning, Fast Startup AUS & USB-/NIC-MSI AN\n• Tastatur-Repeat, Win32Priority & alle Debloat-/Netzwerk-Tweaks AN\n• Memory Compression AUS (nur ab ≥32 GB RAM)",
                    "• HAGS, power plan tuning, Fast Startup OFF & USB/NIC MSI ON\n• Keyboard repeat, Win32Priority & all debloat/network tweaks ON\n• Memory Compression OFF (only at >=32 GB RAM)"),
                Localizer.T(
                    "• Global Timer, NVMe-Idle & Power Throttling bleiben AUS (Hitze-/Akku-Schutz)\n• Transparenz bleibt AN; HVCI/VBS & KBoost bleiben AUS",
                    "• Global Timer, NVMe idle & Power Throttling stay OFF (heat/battery safety)\n• Transparency stays ON; HVCI/VBS & KBoost stay OFF"),
                Localizer.T(
                    "• Am Netzteil mit starker Kühlung optional 'Global Timer Resolution' testen.\n• Bei sehr hoher SSD-Temperatur niemals 'NVMe Idle Timeout' deaktivieren.\n• Ohne FACEIT/Vanguard optional 'HVCI/VBS AUS' im Experten-Tab prüfen.",
                    "• Plugged in with strong cooling? Optionally test 'Global Timer Resolution'.\n• Never disable 'NVMe Idle Timeout' if SSD temps run high.\n• Without FACEIT/Vanguard, optionally check 'HVCI/VBS OFF' in the Expert tab.")
            )
        };
    }
}
