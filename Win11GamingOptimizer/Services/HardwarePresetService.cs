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
        DeviceFormFactor.Laptop => "Laptop",
        _ => "Desktop PC"
    };

    public static string GetTierLabel(PerformanceTier tier) => tier switch
    {
        PerformanceTier.LowEnd => "Low-End",
        PerformanceTier.HighEnd => "High-End",
        _ => "Mid-Tier"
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

        var nipSummary =
            $"Sync: G-SYNC + Reflex Optimal · Cap: Auto ({Math.Max(60, hw.MonitorRefreshHz - 3)} FPS) · " +
            $"Textur: {(nipQualityTex ? "Qualität" : "Hohe Leistung")} · " +
            $"Power: {(nipMaxPerf ? "Max. Leistung" : "Ausbalanciert/Normal")} · " +
            $"ReBAR: {(nipReBar ? "AN" : "AUS")}";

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
            ? " • Power Throttling bleibt bei Intel Hybrid-CPUs bewusst AUS, damit Thread Director P-/E-Cores sauber verteilt."
            : "";

        return (formFactor, tier) switch
        {
            (DeviceFormFactor.Desktop, PerformanceTier.LowEnd) => (
                "Maximale Entlastung für ältere/schwächere Desktop-PCs & Einsteiger-GPUs.",
                "Spart DWM-, VRAM- und Hintergrundressourcen ohne instabile Eingriffe.",
                "• Transparenz AUS & klassisches Kontextmenü AN (DWM-Entlastung)\n• Powerplan-Tuning, NVMe-Idle AUS, USB-/NIC-MSI AN\n• AI/Widgets/Edge/Hintergrund-Apps konsequent AUS",
                "• HAGS AUS (kann bei schwachen/älteren GPUs Stutter verursachen)\n• Global Timer Resolution & Memory Compression AUS (schützt ≤16 GB RAM)",
                "• Prüfe 'HAGS': Falls deine GPU RTX 2060+ ist, teste HAGS testweise AN.\n• 'SysMain' & 'WSearch' nur bei sehr alter SATA-SSD/HDD manuell abschalten.\n• Bei FACEIT/Vanguard 'HVCI' niemals ausschalten."
            ),
            (DeviceFormFactor.Desktop, PerformanceTier.MidTier) => (
                "Ausgewogenes Gaming-Setup für stabile Frame-Times & niedrige Latenz.",
                "Aktiviert alle modernen Win11-Gaming-Features ohne unnötigen Strom- oder Risiko-Overhead.",
                "• HAGS, Global Timer Resolution & Win32Priority AN\n• Powerplan-Tuning, NVMe-Idle AUS, Tastatur-Repeat & Transparenz AUS\n• Alle sicheren Netzwerk-, Input- & Debloat-Tweaks AN",
                "• Memory Compression bleibt AN (sicher bei 16 GB RAM)\n• HVCI/VBS, KBoost, MPO-Fix & Interrupt Moderation bleiben AUS",
                "• Mit ≥32 GB RAM kannst du 'RAM Memory Compression AUS' testen.\n• Falls dir Windows-11-Optik wichtig ist, schalte 'Transparenz AUS' wieder ab.\n• Bei kompetitivem Ethernet optional 'Interrupt Moderation AUS' testen."
            ),
            (DeviceFormFactor.Desktop, PerformanceTier.HighEnd) => (
                "Maximale Konstanz & minimale Latenz für starke Gaming-PCs (≥32 GB RAM).",
                "Nutzt Headroom bei GPU & RAM für beste 1%-Lows ohne Sicherheits-Risiken.",
                "• HAGS, Global Timer Resolution, NVMe-Idle AUS & USB-/NIC-MSI AN\n• Powerplan-Tuning, Win32Priority & Tastatur-Repeat AN\n• RAM Memory Compression AUS (weil ≥32 GB erkannt/empfohlen)",
                "• Transparenz bleibt AN (auf High-End-GPU quasi 0 % Kosten)\n• HVCI/VBS, KBoost & MPO-Fix bleiben AUS (Anti-Cheat-/Stabilitätsschutz)" + hybridNote,
                "• Ohne FACEIT/Vanguard bringt 'HVCI/VBS AUS' oft 3–10 % CPU-FPS (Risiko-Tab!).\n• Bei 240/280 Hz+ Shooter: im NVIDIA-Tab 'Auto (Monitor-Hz − 3)' prüfen.\n• 'Interrupt Moderation AUS' nur bei stabilem LAN & Gaming-Fokus testen."
            ),
            (DeviceFormFactor.Laptop, PerformanceTier.LowEnd) => (
                "Kühl, leise & akkuschonend bei maximaler Hintergrund-Entlastung.",
                "Vermeidet Akku-Drain, Modern-Standby-Probleme und Überhitzung — spart trotzdem spürbar RAM/CPU.",
                "• Transparenz AUS & klassisches Kontextmenü AN\n• AI/Widgets/Edge/Hintergrund-Apps, Mouse 1:1 & TCP-Stack AN\n• Game Mode AN + DVR AUS",
                "• HAGS, Global Timer, NVMe-Idle, Fast-Startup, Powerplan-Tuning, USB- & WLAN-MSI AUS\n• Power Throttling & Memory Compression bleiben aktiv (Akku & RAM-Schutz)",
                "• Nur dauerhaft am Netzteil? Dann 'Powerplan-Tuning' manuell testen.\n• Für reines Gaming am LAN-Kabel kannst du 'NIC-Energiesparen AUS' testen.\n• Für den Alltag den Energiespar-Button auf dem Dashboard nutzen."
            ),
            (DeviceFormFactor.Laptop, PerformanceTier.MidTier) => (
                "Saubere Gaming-Performance auf Laptops ohne Akku- & Hitze-Fallen.",
                "Nutzt HAGS & sichere Win11-Tweaks, schont aber Modern Standby, NVMe-Temperatur & Akku.",
                "• HAGS, Game Mode, MMCSS, GPU-MSI & NIC-Energiesparen AUS\n• Transparenz AUS (entlastet iGPU/dGPU beim Task-Wechsel)\n• Win11-Debloat, Audio-Ducking & TCP-Stack optimal",
                "• Global Timer, NVMe-Idle, Power Throttling & Powerplan-Tuning AUS\n• Fast Startup & USB-MSI bleiben Standard (Modern-Standby-Schutz)",
                "• Spielst du fast nur am Netzteil? Teste 'Powerplan-Tuning' & 'Fast Startup AUS'.\n• Bei dedizierter RTX 4060+ GPU kannst du 'Transparenz AUS' abschalten.\n• Bei Unterwegs-Nutzung im Dashboard auf 'Energiesparen' wechseln."
            ),
            _ => (
                "Desktop-Replacement-Profil für starke Gaming-Laptops (am Netzteil).",
                "Schaltet spürbare Latenz-Tweaks frei, hält aber Timer-, NVMe- & Throttling-Schutz für Mobilhardware aktiv.",
                "• HAGS, Powerplan-Tuning, Fast Startup AUS & USB-/NIC-MSI AN\n• Tastatur-Repeat, Win32Priority & alle Debloat-/Netzwerk-Tweaks AN\n• Memory Compression AUS (nur ab ≥32 GB RAM)",
                "• Global Timer, NVMe-Idle & Power Throttling bleiben AUS (Hitze-/Akku-Schutz)\n• Transparenz bleibt AN; HVCI/VBS & KBoost bleiben AUS",
                "• Am Netzteil mit starker Kühlung optional 'Global Timer Resolution' testen.\n• Bei sehr hoher SSD-Temperatur niemals 'NVMe Idle Timeout' deaktivieren.\n• Ohne FACEIT/Vanguard optional 'HVCI/VBS AUS' im Experten-Tab prüfen."
            )
        };
    }
}
