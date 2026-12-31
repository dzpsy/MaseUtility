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
        SetProgress(15, "Looking for updates…", "Prüfe Version & Release-Informationen");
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
                    Log($"Auto-Update Check: {updateRes.StatusMessage}");
                }
                catch (Exception ex)
                {
                    Log($"Auto-Update Check übersprungen: {ex.Message}");
                }
            }
            else
            {
                if (!fastCacheEnabled)
                {
                    await Task.Delay(180);
                }
                Log($"Version v{UpdateService.CurrentVersion} aktiv (kein GitHub-Repo für Auto-Update hinterlegt).");
            }
        }

        // Fast Boot-Session Cache HIT: skip heavy WMI / PowerShell / 42 CheckState() calls
        if (fastCacheEnabled && StartupScanCacheService.TryLoadValidCache(out var cached) && cached != null)
        {
            SetProgress(55, "Schnellstart aktiv — lade Sitzungs-Cache…", $"Gescannt um {cached.CachedAtUtc.ToLocalTime():HH:mm} Uhr (gleiche Windows-Sitzung)");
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

            Log($"Schnellstart-Cache geladen ({cached.CachedAtUtc.ToLocalTime():HH:mm} Uhr, {cachedTweaks.Count} Tweaks, {cached.PowerPlans.Count} Energiepläne — kein Vollscan nötig).");
            SetProgress(100, "Fertig — starte Mase Utility…", "Sitzungs-Cache aktiv (für Vollscan 'Status neu scannen')");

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
        SetProgress(38, "Scanne Hardware…", "CPU, GPU, RAM, Monitor, SSD, BitLocker");
        var hw = await Task.Run(() => HardwareScannerService.Scan(Log));

        // Step 3: Load all 42 tweaks + check live states
        SetProgress(68, "Lade alle Tweaks…", "Prüfe 42 Windows-11-, NVIDIA-, RAM- & Netzwerk-Schalter");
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
        SetProgress(90, "Lade Powerpläne & RAM-Analyse…", "Energiepläne, Kernel-RAM-Status, SYNEZ-Check & Autostart");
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
            Log("Sitzungs-Cache gespeichert — nächster Start in dieser Windows-Sitzung lädt sofort.");
        }

        SetProgress(100, "Fertig — starte Mase Utility…", $"{tweaks.Count} Tweaks · {plansTask.Result.Count} Energiepläne geladen");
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

