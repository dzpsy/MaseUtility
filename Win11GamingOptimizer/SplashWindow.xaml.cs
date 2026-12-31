using System.Windows;
using Win11GamingOptimizer.Models;
using Win11GamingOptimizer.Services;

namespace Win11GamingOptimizer;

public sealed class PreloadedAppData
{
    public HardwareInfo Hardware { get; init; } = new();
    public List<TweakItem> Tweaks { get; init; } = [];
    public List<BloatAppItem> BloatApps { get; init; } = [];
    public RamDetailedSnapshot RamDetail { get; init; } = new(0, 0, 0, 0, 0, 0, 0, 0, false);
    public SynezRamScoreSnapshot SynezScore { get; init; } = new();
    public List<RamProcessGroupItem> TopRamProcesses { get; init; } = [];
    public List<StartupAppItem> StartupApps { get; init; } = [];
    public List<PowerPlanItem> PowerPlans { get; init; } = [];
    public UpdateCheckResult? UpdateResult { get; init; }
    public List<string> BootLogs { get; init; } = [];
    public bool LoadedFromCache { get; init; }
    public DateTime? CachedAtLocal { get; init; }
}

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
    }

    private void SetProgress(double percent, string status, string detail)
    {
        double p = Math.Clamp(percent, 2, 100);
        SplashFillCol.Width = new GridLength(p, GridUnitType.Star);
        SplashEmptyCol.Width = new GridLength(Math.Max(0.01, 100 - p), GridUnitType.Star);
        TxtSplashStatus.Text = status;
        TxtSplashDetail.Text = detail;
    }

    public async Task<PreloadedAppData> RunPreloadAsync(bool skipNetwork)
    {
        var logs = new List<string>();
        void Log(string msg) => logs.Add(msg);

        // Step 1: Looking for updates…
        SetProgress(15, Localizer.T("Suche nach Updates…", "Looking for updates…"), Localizer.T("Prüfe Version & Release-Informationen", "Checking version and release info"));
        UpdateCheckResult? updateRes = null;
        bool fastCacheEnabled = !skipNetwork && ThemeManagerService.LoadFastStartCacheEnabled();

        if (!skipNetwork)
        {
            var repo = ThemeManagerService.LoadUpdateRepo();
            if (UpdateService.IsValidRepoSlug(repo))
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                    updateRes = await UpdateService.CheckForUpdateAsync(repo, cts.Token);
                    Log(Localizer.T($"Auto-Update Check: {updateRes.StatusMessage}", $"Update check: {updateRes.StatusMessage}"));
                }
                catch (Exception ex)
                {
                    Log(Localizer.T($"Auto-Update Check übersprungen: {ex.Message}", $"Update check skipped: {ex.Message}"));
                }
            }
            else
            {
                if (!fastCacheEnabled)
                {
                    await Task.Delay(180);
                }
                Log(Localizer.T(
                    $"Version v{UpdateService.CurrentVersion} aktiv (kein GitHub-Repo für Auto-Update hinterlegt).",
                    $"Running v{UpdateService.CurrentVersion} (no GitHub repo set for auto-updates)."));
            }
        }

        // Fast Boot-Session Cache HIT: skip heavy WMI / PowerShell / 42 CheckState() calls
        if (fastCacheEnabled && StartupScanCacheService.TryLoadValidCache(out var cached) && cached != null)
        {
            SetProgress(
                55,
                Localizer.T("Schnellstart aktiv — lade Sitzungs-Cache…", "Fast start active — loading session cache…"),
                Localizer.T(
                    $"Gescannt um {cached.CachedAtUtc.ToLocalTime():HH:mm} Uhr (gleiche Windows-Sitzung)",
                    $"Scanned at {cached.CachedAtUtc.ToLocalTime():HH:mm} (same Windows session)"));
            var cachedTweaks = TweakCatalogService.BuildCatalog(cached.Hardware);
            foreach (var t in cachedTweaks)
            {
                if (cached.TweakStates.TryGetValue(t.Id, out var st))
                {
                    t.SystemState = st;
                    if (st.HasValue) t.IsEnabled = st.Value;
                }
            }

            var fastRamTask = Task.Run(RamOptimizerService.GetDetailedSnapshot);
            var fastProcsTask = Task.Run(() => RamOptimizerService.GetTopRamProcesses(12));
            await Task.WhenAll(fastRamTask, fastProcsTask);

            Log(Localizer.T(
                $"Schnellstart-Cache geladen ({cached.CachedAtUtc.ToLocalTime():HH:mm} Uhr, {cachedTweaks.Count} Tweaks, {cached.PowerPlans.Count} Energiepläne — kein Vollscan nötig).",
                $"Loaded session cache ({cached.CachedAtUtc.ToLocalTime():HH:mm}, {cachedTweaks.Count} tweaks, {cached.PowerPlans.Count} power plans — full scan skipped)."));
            SetProgress(
                100,
                Localizer.T("Fertig — starte Mase Utility…", "Ready — starting Mase Utility…"),
                Localizer.T("Sitzungs-Cache aktiv (für Vollscan 'Status neu scannen')", "Session cache active (click 'Rescan status' for a full scan)"));

            return new PreloadedAppData
            {
                Hardware = cached.Hardware,
                Tweaks = cachedTweaks,
                BloatApps = DebloatAndMaintenanceService.GetDefaultBloatCatalog(),
                RamDetail = fastRamTask.Result,
                SynezScore = cached.SynezScore,
                TopRamProcesses = fastProcsTask.Result,
                StartupApps = cached.StartupApps,
                PowerPlans = cached.PowerPlans,
                UpdateResult = updateRes,
                BootLogs = logs,
                LoadedFromCache = true,
                CachedAtLocal = cached.CachedAtUtc.ToLocalTime()
            };
        }

        // Step 2: Hardware Scan
        SetProgress(
            38,
            Localizer.T("Scanne Hardware…", "Scanning hardware…"),
            Localizer.T("CPU, GPU, RAM, Monitor, SSD, BitLocker", "CPU, GPU, RAM, monitor, SSD, BitLocker"));
        var hw = await Task.Run(() => HardwareScannerService.Scan(Log));

        // Step 3: Load all 42 tweaks + check live states
        SetProgress(
            68,
            Localizer.T("Lade alle Tweaks…", "Loading all tweaks…"),
            Localizer.T("Prüfe 42 Windows-11-, NVIDIA-, RAM- & Netzwerk-Schalter", "Checking 42 Windows 11, NVIDIA, RAM, and network tweaks"));
        var tweaks = await Task.Run(() =>
        {
            var list = TweakCatalogService.BuildCatalog(hw);
            foreach (var t in list)
            {
                t.RefreshStatusAndSyncToggle(syncToggle: true);
            }
            return list;
        });

        // Step 4: Load Power Plans, RAM breakdown, SYNEZ score, Processes, Startup, Bloat
        SetProgress(
            90,
            Localizer.T("Lade Powerpläne & RAM-Analyse…", "Loading power plans & RAM analysis…"),
            Localizer.T("Energiepläne, Kernel-RAM-Status, SYNEZ-Check & Autostart", "Power plans, kernel RAM status, SYNEZ check, and startup"));
        var bloat = DebloatAndMaintenanceService.GetDefaultBloatCatalog();
        var plansTask = Task.Run(PowerPlanManagerService.GetInstalledPlans);
        var ramDetailTask = Task.Run(RamOptimizerService.GetDetailedSnapshot);
        var synezTask = Task.Run(() => RamOptimizerService.GetSynezRamScore(hw));
        var procsTask = Task.Run(() => RamOptimizerService.GetTopRamProcesses(12));
        var startupTask = Task.Run(RamOptimizerService.GetStartupItems);
        await Task.WhenAll(plansTask, ramDetailTask, synezTask, procsTask, startupTask);

        if (fastCacheEnabled)
        {
            StartupScanCacheService.SaveCache(hw, tweaks, synezTask.Result, plansTask.Result, startupTask.Result);
            Log(Localizer.T(
                "Sitzungs-Cache gespeichert — nächster Start in dieser Windows-Sitzung lädt sofort.",
                "Session cache saved — next launch in this Windows session will load immediately."));
        }

        SetProgress(
            100,
            Localizer.T("Fertig — starte Mase Utility…", "Ready — starting Mase Utility…"),
            Localizer.T(
                $"{tweaks.Count} Tweaks · {plansTask.Result.Count} Energiepläne geladen",
                $"{tweaks.Count} tweaks · {plansTask.Result.Count} power plans loaded"));
        if (!skipNetwork)
        {
            await Task.Delay(120);
        }

        return new PreloadedAppData
        {
            Hardware = hw,
            Tweaks = tweaks,
            BloatApps = bloat,
            RamDetail = ramDetailTask.Result,
            SynezScore = synezTask.Result,
            TopRamProcesses = procsTask.Result,
            StartupApps = startupTask.Result,
            PowerPlans = plansTask.Result,
            UpdateResult = updateRes,
            BootLogs = logs,
            LoadedFromCache = false
        };
    }
}

