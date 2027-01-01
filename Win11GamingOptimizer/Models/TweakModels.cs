using System.ComponentModel;
using System.Runtime.CompilerServices;
using Win11GamingOptimizer.Services;

namespace Win11GamingOptimizer.Models;

public enum TweakCategory
{
    GamingCore,
    NvidiaGpu,
    CpuPowerStorage,
    Ram,
    InputAudio,
    Network,
    Debloat,
    Expert
}

public enum RecommendationLevel
{
    RecommendedOn,
    Optional,
    RecommendedOff,
    ExpertWarning
}

public enum SafetyLevel
{
    Safe,
    Conditional,
    UnsafeRisk
}

public enum HealthSeverity
{
    Ok,
    Warning,
    Info
}

public enum NipSyncMode
{
    OriginalNip,
    GSyncReflexOptimal,
    CompetitiveUncapped
}

public enum NipFpsCapMode
{
    AutoMonitorMinus3,
    Original277,
    Uncapped,
    Custom
}

public enum DnsPreset
{
    Cloudflare,
    Google,
    Quad9,
    DhcpDefault
}

public enum DeviceFormFactor
{
    Desktop,
    Laptop
}

public enum PerformanceTier
{
    LowEnd,
    MidTier,
    HighEnd
}

public class HardwarePresetProfile
{
    public required DeviceFormFactor FormFactor { get; init; }
    public required PerformanceTier Tier { get; init; }
    public required string DisplayName { get; init; }
    public required string Tagline { get; init; }
    public required string WhyThisProfile { get; init; }
    public required string RecommendedOnHighlights { get; init; }
    public required string KeptOffHighlights { get; init; }
    public required string ManualReviewAdvice { get; init; }
    public required string RecommendedNipSummary { get; init; }
    public required NipSyncMode NipSyncMode { get; init; }
    public required NipFpsCapMode NipFpsCapMode { get; init; }
    public required bool NipTextureQualityBalanced { get; init; }
    public required bool NipPowerMaxPerf { get; init; }
    public required bool NipDlssLodClamp { get; init; }
    public required bool NipReBar { get; init; }
    public required Dictionary<string, bool> TweakTargets { get; init; }
}

public class PresetDiffSummary
{
    public int TotalEnabledInPreset { get; init; }
    public int ToEnableCount { get; init; }
    public int ToDisableCount { get; init; }
    public List<string> ToEnableTitles { get; init; } = [];
    public List<string> ToDisableTitles { get; init; } = [];
}

public class TweakItem : INotifyPropertyChanged
{
    private bool _isEnabled;
    private bool? _systemState;
    private bool _isDetailsExpanded;

    public required string Id { get; init; }
    public required TweakCategory Category { get; init; }
    public required string Title { get; init; }
    public required string ShortDescription { get; init; }
    public required RecommendationLevel Recommendation { get; init; }
    public required SafetyLevel Safety { get; init; }
    public string SafetyNote { get; init; } = string.Empty;
    public bool WindowsDefaultState { get; init; }
    public required string WhyOn { get; init; }
    public required string WhyOff { get; init; }
    public required string TechnicalSummary { get; init; }
    public bool RequiresReboot { get; init; }
    public required Func<bool?> CheckState { get; init; }
    public required Func<Action<string>, bool> Apply { get; init; }
    public required Func<Action<string>, bool> Revert { get; init; }

    public string CategoryIconGlyph => Category switch
    {
        TweakCategory.GamingCore => "\uE7FC",
        TweakCategory.NvidiaGpu => "\uE7F4",
        TweakCategory.CpuPowerStorage => "\uE950",
        TweakCategory.Ram => "\uEEA0",
        TweakCategory.InputAudio => "\uE962",
        TweakCategory.Network => "\uE968",
        TweakCategory.Debloat => "\uE74D",
        TweakCategory.Expert => "\uE7BA",
        _ => "\uE713"
    };

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled != value)
            {
                _isEnabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsDirty));
                OnPropertyChanged(nameof(PendingLabel));
            }
        }
    }

    public bool? SystemState
    {
        get => _systemState;
        set
        {
            if (_systemState != value)
            {
                _systemState = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsDirty));
                OnPropertyChanged(nameof(StatusBadgeText));
                OnPropertyChanged(nameof(StatusColorHex));
                OnPropertyChanged(nameof(StatusBgHex));
                OnPropertyChanged(nameof(PendingLabel));
            }
        }
    }

    public bool IsDetailsExpanded
    {
        get => _isDetailsExpanded;
        set
        {
            if (_isDetailsExpanded != value)
            {
                _isDetailsExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ExpandButtonText));
            }
        }
    }

    public bool IsDirty => SystemState.HasValue ? IsEnabled != SystemState.Value : IsEnabled;

    public string PendingLabel => IsDirty
        ? (IsEnabled ? Localizer.T("Wird aktiviert", "Will enable") : Localizer.T("Wird zurückgesetzt", "Will revert"))
        : string.Empty;

    public string ExpandButtonText => IsDetailsExpanded
        ? Localizer.T("Details ausblenden", "Hide details")
        : Localizer.T("Warum EIN / AUS?", "Why ON / OFF?");

    public string RecommendationBadge => Recommendation switch
    {
        RecommendationLevel.RecommendedOn => Localizer.T("EMPFOHLEN EIN", "RECOMMENDED ON"),
        RecommendationLevel.Optional => Localizer.T("OPTIONAL", "OPTIONAL"),
        RecommendationLevel.RecommendedOff => Localizer.T("STANDARD AUS", "DEFAULT OFF"),
        RecommendationLevel.ExpertWarning => Localizer.T("ANTI-CHEAT RISIKO", "ANTI-CHEAT RISK"),
        _ => "INFO"
    };

    public string SafetyBadgeText => Safety switch
    {
        SafetyLevel.Safe => Localizer.T("🛡 SICHER", "🛡 SAFE"),
        SafetyLevel.Conditional => Localizer.T("⚠ BEDINGT SICHER", "⚠ CONDITIONAL"),
        SafetyLevel.UnsafeRisk => Localizer.T("⛔ UNSICHER / RISIKO", "⛔ UNSAFE / RISK"),
        _ => "INFO"
    };

    public string SafetyColorHex => Safety switch
    {
        SafetyLevel.Safe => "#4ADE80",
        SafetyLevel.Conditional => "#FACC15",
        SafetyLevel.UnsafeRisk => "#F87171",
        _ => "#94A3B8"
    };

    public string SafetyBgHex => Safety switch
    {
        SafetyLevel.Safe => "#052E16",
        SafetyLevel.Conditional => "#422006",
        SafetyLevel.UnsafeRisk => "#450A0A",
        _ => "#1E293B"
    };

    public string BadgeColorHex => Recommendation switch
    {
        RecommendationLevel.RecommendedOn => "#00D4AA",
        RecommendationLevel.Optional => "#60A5FA",
        RecommendationLevel.RecommendedOff => "#94A3B8",
        RecommendationLevel.ExpertWarning => "#EF4444",
        _ => "#94A3B8"
    };

    public string BadgeBgHex => Recommendation switch
    {
        RecommendationLevel.RecommendedOn => "#143530",
        RecommendationLevel.Optional => "#172554",
        RecommendationLevel.RecommendedOff => "#1E293B",
        RecommendationLevel.ExpertWarning => "#3F171A",
        _ => "#1E293B"
    };

    public string StatusBadgeText => SystemState switch
    {
        true => Localizer.T("Aktiv", "Active"),
        false => Localizer.T("Standard / Aus", "Default / Off"),
        null => Localizer.T("Unbekannt", "Unknown")
    };

    public string StatusDotText => SystemState switch
    {
        true => Localizer.T("● Aktiv", "● Active"),
        false => Localizer.T("○ Standard", "○ Default"),
        null => Localizer.T("◌ Unbekannt", "◌ Unknown")
    };

    public string MetaLineText
    {
        get
        {
            var rec = Recommendation switch
            {
                RecommendationLevel.RecommendedOn => Localizer.T("Empfohlen", "Recommended"),
                RecommendationLevel.Optional => Localizer.T("Optional", "Optional"),
                RecommendationLevel.RecommendedOff => Localizer.T("Standard aus", "Default off"),
                RecommendationLevel.ExpertWarning => Localizer.T("Anti-Cheat / Risiko", "Anti-cheat / Risk"),
                _ => string.Empty
            };
            return RequiresReboot ? $"{rec} · {Localizer.T("Neustart nötig", "Reboot required")}" : rec;
        }
    }

    public string StatusColorHex => SystemState switch
    {
        true => "#34D399",
        false => "#94A3B8",
        null => "#F59E0B"
    };

    public string StatusBgHex => SystemState switch
    {
        true => "#0F2F28",
        false => "#1E293B",
        null => "#3B2606"
    };

    public void RefreshStatusAndSyncToggle(bool syncToggle)
    {
        bool? state;
        try
        {
            state = CheckState();
        }
        catch
        {
            state = null;
        }

        SystemState = state;
        if (syncToggle && state.HasValue)
        {
            IsEnabled = state.Value;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public class HealthCheckItem
{
    public required string Title { get; init; }
    public required string Value { get; init; }
    public required string Detail { get; init; }
    public required HealthSeverity Severity { get; init; }

    public string ColorHex => Severity switch
    {
        HealthSeverity.Ok => "#34D399",
        HealthSeverity.Warning => "#F59E0B",
        HealthSeverity.Info => "#60A5FA",
        _ => "#94A3B8"
    };

    public string BgHex => Severity switch
    {
        HealthSeverity.Ok => "#0F2F28",
        HealthSeverity.Warning => "#3B2606",
        HealthSeverity.Info => "#172554",
        _ => "#1E293B"
    };

    public string SeverityLabel => Severity switch
    {
        HealthSeverity.Ok => "OK",
        HealthSeverity.Warning => Localizer.T("PRÜFEN", "CHECK"),
        HealthSeverity.Info => "INFO",
        _ => "INFO"
    };
}

public class DefenderExclusionItem : INotifyPropertyChanged
{
    private bool _isExcluded;
    private bool _isSelected;

    public required string Label { get; init; }
    public required string Path { get; init; }

    public bool IsExcluded
    {
        get => _isExcluded;
        set
        {
            if (_isExcluded != value)
            {
                _isExcluded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColorHex));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public string StatusText => IsExcluded
        ? Localizer.T("Ausgeschlossen", "Excluded")
        : Localizer.T("Nicht ausgeschlossen", "Not excluded");
    public string StatusColorHex => IsExcluded ? "#34D399" : "#94A3B8";

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public class BloatAppItem : INotifyPropertyChanged
{
    private bool _isInstalled;
    private bool _isSelected;

    public required string Name { get; init; }
    public required string PackagePattern { get; init; }
    public required string Description { get; init; }

    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (_isInstalled != value)
            {
                _isInstalled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColorHex));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public string StatusText => IsInstalled
        ? Localizer.T("Installiert", "Installed")
        : Localizer.T("Nicht vorhanden", "Not installed");
    public string StatusColorHex => IsInstalled ? "#F59E0B" : "#34D399";

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public class NvidiaProfileOptions : INotifyPropertyChanged
{
    private NipSyncMode _syncMode = NipSyncMode.GSyncReflexOptimal;
    private NipFpsCapMode _fpsCapMode = NipFpsCapMode.AutoMonitorMinus3;
    private int _customFpsCap = 237;
    private bool _globalReBarEnabled = true;
    private bool _dlssLodClamp = true;
    private bool _textureQualityBalanced;
    private bool _powerMaxPerf = true;

    public NipSyncMode SyncMode
    {
        get => _syncMode;
        set { if (_syncMode != value) { _syncMode = value; OnPropertyChanged(); } }
    }

    public NipFpsCapMode FpsCapMode
    {
        get => _fpsCapMode;
        set { if (_fpsCapMode != value) { _fpsCapMode = value; OnPropertyChanged(); } }
    }

    public int CustomFpsCap
    {
        get => _customFpsCap;
        set { if (_customFpsCap != value) { _customFpsCap = Math.Clamp(value, 30, 1000); OnPropertyChanged(); } }
    }

    public bool GlobalReBarEnabled
    {
        get => _globalReBarEnabled;
        set { if (_globalReBarEnabled != value) { _globalReBarEnabled = value; OnPropertyChanged(); } }
    }

    public bool DlssLodClamp
    {
        get => _dlssLodClamp;
        set { if (_dlssLodClamp != value) { _dlssLodClamp = value; OnPropertyChanged(); } }
    }

    public bool TextureQualityBalanced
    {
        get => _textureQualityBalanced;
        set { if (_textureQualityBalanced != value) { _textureQualityBalanced = value; OnPropertyChanged(); } }
    }

    public bool PowerMaxPerf
    {
        get => _powerMaxPerf;
        set { if (_powerMaxPerf != value) { _powerMaxPerf = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public class HardwareInfo
{
    public string OsCaption { get; set; } = "Unbekannt";
    public int OsBuild { get; set; }
    public bool IsWindows11 { get; set; }
    public string CpuName { get; set; } = "Unbekannt";
    public int CpuCores { get; set; }
    public bool IsAmdCpu { get; set; }
    public bool IsAmdX3D { get; set; }
    public bool IsDualCcdX3D { get; set; }
    public bool IsIntelHybrid { get; set; }
    public bool Amd3dVCacheServiceRunning { get; set; }
    public bool GameModeEnabled { get; set; } = true;
    public string GpuName { get; set; } = "Unbekannt";
    public bool IsNvidia { get; set; }
    public bool IsAmdGpu { get; set; }
    public string GpuDriverVersion { get; set; } = "Unbekannt";
    public string GpuDriverDate { get; set; } = "";
    public string MotherboardInfo { get; set; } = "Unbekannt";
    public string BiosVersion { get; set; } = "Unbekannt";
    public double RamTotalGb { get; set; }
    public int RamSpeedMt { get; set; }
    public string RamTypeHint { get; set; } = "Unbekannt";
    public bool IsRamSpeedLowWarning { get; set; }
    public int MonitorWidth { get; set; }
    public int MonitorHeight { get; set; }
    public int MonitorRefreshHz { get; set; }
    public bool Is60HzWarning { get; set; }
    public double SystemDriveFreePercent { get; set; }
    public double SystemDriveFreeGb { get; set; }
    public double SystemDriveTotalGb { get; set; }
    public bool IsSsdFullWarning { get; set; }
    public bool IsLaptop { get; set; }
    public DeviceFormFactor DetectedFormFactor { get; set; } = DeviceFormFactor.Desktop;
    public PerformanceTier DetectedTier { get; set; } = PerformanceTier.MidTier;
    public string ActivePowerPlanName { get; set; } = "Unbekannt";
    public bool HagsEnabled { get; set; }
    public bool HvciEnabled { get; set; }
    public bool ReBarDetectedHint { get; set; }
    public bool? BitLockerEnabled { get; set; }
    public string BitLockerStatusText { get; set; } = "Unbekannt";
    public string DlssPresetAdvice { get; set; } = "";
    public List<DefenderExclusionItem> DetectedGameFolders { get; set; } = [];
    public List<HealthCheckItem> HealthWarnings { get; set; } = [];
}

public class DriverRecommendationItem
{
    public required string Category { get; init; }
    public required string Title { get; init; }
    public required string CurrentInfo { get; init; }
    public required string RecommendedVersion { get; init; }
    public required string StatusBadge { get; init; }
    public required string StatusColorHex { get; init; }
    public required string StatusBgHex { get; init; }
    public required string WhyRecommended { get; init; }
    public required string InstallNotes { get; init; }
    public string? DownloadUrl { get; init; }
    public bool HasDownloadUrl => !string.IsNullOrWhiteSpace(DownloadUrl);
    public string SafetyBadge { get; init; } = Localizer.T("🛡 SICHER", "🛡 SAFE");
}

public class ToolItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string SafetyBadge { get; init; }
    public required string SafetyColorHex { get; init; }
    public required string SafetyBgHex { get; init; }
    public required string Description { get; init; }
    public required string WhyUseful { get; init; }
    public required string ButtonText { get; init; }
}

public class GuideStepItem
{
    public required string StepBadge { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string ColorHex { get; init; }
    public required string BgHex { get; init; }
}

public record RamDetailedSnapshot(
    double TotalMb,
    double InUseMb,
    double StandbyMb,
    double ModifiedMb,
    double FreeMb,
    double CommitUsedMb,
    double CommitLimitMb,
    double UsagePercent,
    bool KernelBreakdownAvailable);

public class RamProcessGroupItem
{
    public required string ProcessName { get; init; }
    public required string DisplayName { get; init; }
    public required int InstanceCount { get; init; }
    public required double TotalMemoryMb { get; init; }
    public required List<int> ProcessIds { get; init; }
    public required bool IsProtected { get; init; }
    public string MemoryText => TotalMemoryMb >= 1024
        ? $"{TotalMemoryMb / 1024.0:0.00} GB"
        : $"{TotalMemoryMb:0} MB";
    public string SubtitleText => InstanceCount > 1
        ? Localizer.T($"{InstanceCount} Instanzen · {ProcessName}", $"{InstanceCount} instances · {ProcessName}")
        : ProcessName;
    public bool CanClose => !IsProtected;
}

public class StartupAppItem : INotifyPropertyChanged
{
    private bool _isEnabled;

    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string LocationLabel { get; init; }
    public required Microsoft.Win32.RegistryHive Hive { get; init; }
    public required string ApprovedSubKey { get; init; }
    public bool IsSystemHint { get; init; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled != value)
            {
                _isEnabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusColorHex));
            }
        }
    }

    public string StatusText => IsEnabled
        ? Localizer.T("Aktiv", "Active")
        : Localizer.T("Deaktiviert", "Disabled");
    public string StatusColorHex => IsEnabled ? "#4ADE80" : "#94A3B8";

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public class SynezRamCheckItem
{
    public required string Title { get; init; }
    public required string StatusText { get; init; }
    public required string Detail { get; init; }
    public required bool Passed { get; init; }
    public string BadgeText => Passed ? "OK" : Localizer.T("OFFEN", "OPEN");
    public string ColorHex => Passed ? "#4ADE80" : "#FBBF24";
    public string BgHex => Passed ? "#0D261B" : "#2B1F0A";
}

public class SynezRamScoreSnapshot
{
    public int PassedCount { get; init; }
    public int TotalCount { get; init; } = 6;
    public int UptimeDays { get; init; }
    public double HiberfilGb { get; init; }
    public string RamWarningNote { get; init; } = string.Empty;
    public bool HasRamWarning => !string.IsNullOrWhiteSpace(RamWarningNote);
    public List<SynezRamCheckItem> Checks { get; init; } = [];
    public string ScoreBadgeText => $"Score: {PassedCount} / {TotalCount}";
    public string MetaText => Localizer.T(
        $"Uptime: {UptimeDays} Tage · hiberfil.sys: {HiberfilGb:0.0} GB",
        $"Uptime: {UptimeDays} days · hiberfil.sys: {HiberfilGb:0.0} GB");
}

public class PowerPlanItem
{
    public required string Guid { get; init; }
    public required string Name { get; init; }
    public required bool IsActive { get; init; }
    public required bool IsBuiltInProtected { get; init; }
    public string StatusBadgeText => IsActive
        ? Localizer.T("● AKTIV", "● ACTIVE")
        : Localizer.T("Bereit", "Ready");
    public string StatusColorHex => IsActive ? "#4ADE80" : "#94A3B8";
    public string StatusBgHex => IsActive ? "#0D261B" : "#1E293B";
    public bool CanActivate => !IsActive;
    public bool CanDelete => !IsActive && !IsBuiltInProtected;
    public bool ShowProtectedBadge => !IsActive && IsBuiltInProtected;
}

public enum StealthDialogTone
{
    Success,
    Info,
    Warning,
    Danger
}

public enum StealthDialogResult
{
    Primary,
    Secondary,
    Cancel
}

public sealed class ChangePreviewItem
{
    public required string Title { get; init; }
    public required string ActionLabel { get; init; }
    public required string ActionColorHex { get; init; }
    public required string ActionBgHex { get; init; }
    public required string SafetyBadgeText { get; init; }
    public required string SafetyColorHex { get; init; }
    public required string SafetyBgHex { get; init; }
    public required string TargetTypeBadge { get; init; }
    public required string DirectTarget { get; init; }
    public bool RequiresReboot { get; init; }
    public string RebootLabel => RequiresReboot
        ? Localizer.T("↻ Neustart", "↻ Reboot")
        : string.Empty;
}
