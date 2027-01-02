using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Win11GamingOptimizer.Services;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string LatestVersion,
    string ReleaseTitle,
    string Changelog,
    string? DownloadUrl,
    string? ExpectedSha256,
    string? HtmlUrl,
    string StatusMessage,
    bool IsInstallerPackage = false,
    string? AssetName = null);

public static partial class UpdateService
{
    public const string CurrentVersion = "1.0.0-beta.1";
    public const string DefaultUpdateRepo = "dzpsy/MaseUtility";

    private static readonly HttpClient SharedHttp = CreateSharedHttpClient();

    private static HttpClient CreateSharedHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(3)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MaseUtility/{CurrentVersion}");
        return client;
    }

    public static string CurrentChangelog => Localizer.T(
        "Mase Utility v1.0.0-beta.1 (Erste stabile Beta)\n" +
        "──────────────────────────────────────────────\n" +
        "• Neu in v1.0.0-beta.1:\n" +
        "  - Auto-Update Exit-Fix: Updates schließen sauber auch bei aktivem System-Tray oder Schließen-Dialog\n" +
        "  - Hintergrund-ISLC: Auto-Standby-Cleaner läuft jetzt über eigenen 10s-Timer auch im System-Tray weiter\n" +
        "  - Verify-after-Apply: prüft jeden Tweak sofort nach dem Schreiben und warnt bei nicht bestätigten Werten\n" +
        "  - Guide-Tab direkt unter Dashboard / Schnellstart + verbesserte 5-Schritte-NVCleanstall-1.19.0-Anleitung\n" +
        "  - Start-Reihenfolge, genaue Speicherorte & 1-Klick-Backup-Buttons im Schnellstart & Onboarding-Wizard\n" +
        "  - Kein Doppel-Modal mehr beim Erststart (Beta-Badge direkt im 3-Schritte-Wizard)\n" +
        "  - Performance- & Stabilitäts-Härtung: gecachtes & thread-sicheres ThemeManagerService, kein UI-Block durch\n" +
        "    powercfg, Reentrancy-Guard für Live-Telemetrie, atomare Exporte & gecachte Share-Card-Brushes\n" +
        "  - GitHub Actions CI + wöchentlicher Upstream-Watchdog für Profile Inspector & PresentMon\n" +
        "  - Globale Schnellsuche (Ctrl+K) über alle Tweaks, Tools & Guide-Kapitel\n" +
        "  - 1-Klick Beta-Diagnosebericht (anonymisiert) & GitHub-Issue-Link unter Backup & Log\n" +
        "  - Auto-Game-Mode: lokale Erkennung installierter Steam-, Epic- & Riot-Spiele\n" +
        "• Vorher in v0.12.0-beta:\n" +
        "  - Neuer Einfach- vs. Profi-Modus mit 1-Klick-Umschalter oben links in der Sidebar (Standard: Einfach)\n" +
        "  - Ruhige Schnellstart-Seite (nur 3 Menüpunkte statt 10): 1-Klick 'Meinen PC sicher optimieren'\n" +
        "    (ausschließlich 100 % sichere Tweaks mit Vorschau & Auto-Snapshot), 'Alles wieder zurücksetzen'\n" +
        "    sowie 3 Alltagskarten (Leistungsmodus, NVIDIA App Pause / AMD Guide, Spiele-Automatik)\n" +
        "  - Auswahl 'Einfach & Sicher (Empfohlen)' vs. 'Profi-Modus' direkt in Schritt 1 des Onboarding-Wizards\n" +
        "• Vorher in v0.11.1-beta:\n" +
        "  - Auto-ISLC (Wagnardsoft): erkennt 16 / 32 / 64+ GB RAM automatisch (1024/2048, 2048/4096, 4096/8192 MB),\n" +
        "    inkl. nativer 0,5-ms-Timer-Resolution (NtSetTimerResolution) & 1-Klick-Reset 'Auto (Wagnardsoft)'\n" +
        "  - NVIDIA Profile Inspector auf v3.0.2.1 aktualisiert (inkl. neuer Reference.xml & sicherem -mergeImport)\n" +
        "  - Komplette 9-Kapitel-Anleitung direkt in der App (Einstellungen & Log -> Anleitung / Guide)\n" +
        "  - MIT-Lizenz (LICENSE), Copyright (2026-2027 dzpsy) & Drittanbieter-Credits\n" +
        "  - Schließen-/Minimieren-Abfrage für das System-Tray (mit 'Einstellungen', 'Nicht mehr anzeigen' & 'Beenden')\n" +
        "• Vorher in v0.11.0-beta:\n" +
        "  - Nativer Win32 System-Tray & admin-sicherer Windows-Autostart (--minimized via Task Scheduler)\n" +
        "  - Anti-cheat-sicherer Ingame-Benchmark-Hotkey (RegisterHotKey, Standard: F10)\n" +
        "  - Benchmark-Share-Card als PNG-Export (1200×675, 16:9, Stealth-Design)\n" +
        "  - Optionaler 3-Schritte-Onboarding-Wizard beim ersten Start (jederzeit in den Einstellungen)\n" +
        "  - NVIDIA App Gaming-Pause (1-Klick, Tray & Auto-Game-Mode): stoppt NvContainerLocalSystem &\n" +
        "    Overlay-Prozesse; NVDisplay.ContainerLocalSystem (Treiber, G-SYNC, Digital Vibrance) bleibt aktiv\n" +
        "  - Auto-Digital-Vibrance pro Spiel via NVIDIA NVAPI (nvapi64.dll, 0 MB Overlay, automatischer Reset)\n" +
        "• Vorher in v0.10.2-alpha:\n" +
        "  - AMD Radeon Adrenalin & Ryzen / Dual-CCD X3D Support (inkl. Shader-Cache-Bereinigung)\n" +
        "  - Auto-Game-Mode: automatischer Wechsel zwischen Eco- und Gaming-Energieplan pro Spiel (anti-cheat-sicher)\n" +
        "  - 1-Klick-Zeitreise (Snapshots): automatische & manuelle Sicherungen mit Änderungs-Vorschau\n" +
        "  - Benchmark-Überarbeitung: manuelle EIN/AUS-Aufnahme ohne Timer, echte Kernel-DPC-/Interrupt-Messung,\n" +
        "    1-ms-Gaming-Timer-Test, verbesserter PresentMon-Filter & sichtbare Prozess-Auswahl (ComboBox-Fix)\n" +
        "  - Sicherheits- & Code-Härtung: SHA-256 + MZ-Prüfung für alle Updates, Streaming-Download, atomare JSON-Saves,\n" +
        "    CommandRunner-Flush-Fix, Encoder-sichere Defender-Befehle & Powerplan-Cache\n" +
        "  - Portable EXE um ~60 % verkleinert (~168 MB → ~68 MB) und Codebase sauber modularisiert\n" +
        "• Vorher in v0.10.1-alpha:\n" +
        "  - Neuer Tab 'Benchmark & Diagnose': nativer System-Test (Timer-Jitter, CPU-Konstanz,\n" +
        "    DPC/Interrupts, RAM), Intel PresentMon v2.6.1 Ingame-FPS-Aufnahme mit Frametime-Graph\n" +
        "    und automatische Bottleneck-Diagnose\n" +
        "  - 10 Tabs & 22 einklappbare Unterpunkte für deutlich bessere Übersicht\n" +
        "  - Neue, kompakte Hardware-Profil-Karte mit 3 KPI-Diff-Kacheln & Details-Drawer\n" +
        "  - Stealth Änderungs-Vorschau zeigt vor dem Anwenden exakt betroffene Registry-/System-Ziele\n" +
        "  - Alle System-Meldungen im einheitlichen Stealth-Design (keine Win32-MessageBox mehr)\n" +
        "  - Power-Modus-Fix: Energiesparen- vs. Gaming-Button zeigt jetzt exakt den aktiven Plan\n" +
        "  - Katalog auf 44 Tweaks erweitert: Win32PrioritySeparation-Profilwahl (0x26/0x2A/0x18/0x02),\n" +
        "    erweiterte Datenschutz-Policies, Edge-Sidebar/Shopping aus & Explorer-Speedup\n" +
        "  - BitLocker-WMI-Timeout (2,5 s) verhindert Hänger beim Start-Scan\n" +
        "• 44 umkehrbare Windows-11-Gaming-Tweaks (3-stufiges Safety-Badge)\n" +
        "• 6 Hardware-Profile & profilabhängiger Optimization Score (Tweaks/750 + Hardware/250)\n" +
        "• RAM-Optimierung Tab: Live-Kernel-Breakdown, nativer ISLC-Standby-Cleaner,\n" +
        "  SYNEZ 6-Punkte-Check, Top-Verbraucher & Autostart-Manager\n" +
        "• Windows Powerplan-Manager: Alle Pläne verwalten, .pow Import/Export & Gaming-Plan\n" +
        "• Eingebettetes new_global.nip (Mase Preset), NVCleanstall 1.19.0 & Treiber-Empfehlungen\n" +
        "• Portable Profile (.maseprofile) exportieren & importieren inkl. Sicherheitswarnungen\n" +
        "• Schnellstart-Cache (kein wiederholter Vollscan bis zum nächsten Windows-Neustart)\n" +
        "• Stealth Dark & White Mode mit benutzerdefiniertem M-Logo\n" +
        "• GitHub-Releases Auto-Update (Standard-Repo: dzpsy/MaseUtility) mit SHA-256-Prüfung",
        "Mase Utility v1.0.0-beta.1 (First Stable Beta)\n" +
        "──────────────────────────────────────────────\n" +
        "New in v1.0.0-beta.1:\n" +
        "- Auto-update exit fix: updates now close cleanly even with System Tray or Close Prompt active\n" +
        "- Background ISLC: auto standby cleaner now runs on its own 10s timer while minimized to System Tray\n" +
        "- Verify-after-Apply: re-checks each tweak right after writing and flags unverified changes\n" +
        "- Guide moved to top-level sidebar tab below Dashboard / Quick Start + 5-step NVCleanstall 1.19.0 checklist\n" +
        "- Getting started order, exact save locations, and one-click backup buttons in Quick Start & Wizard\n" +
        "- Single first-run modal: beta badge integrated into the 3-step onboarding wizard (no double popup)\n" +
        "- Stability hardening: cached thread-safe ThemeManagerService, zero sync powercfg calls on UI thread,\n" +
        "  telemetry reentrancy guard, atomic JSON exports, cached share-card brushes, localized crash dialogs\n" +
        "- GitHub Actions CI build/audit workflow and weekly upstream release watch\n" +
        "- Global Quick Search (Ctrl+K) across all tweaks, tools, tabs, and guide chapters\n" +
        "- One-click anonymized Beta Diagnosis export and GitHub issue button in Backup & Logs\n" +
        "- Auto Game Mode: read-only local scan for installed Steam, Epic, and Riot games\n\n" +
        "Previously in v0.12.0-beta:\n" +
        "- New Simple Mode vs. Pro Mode toggle in the top-left sidebar (defaults to Simple Mode for new users)\n" +
        "- Guided Quick Start page (3 menu items instead of 10): one-click safe-only optimization with preview\n" +
        "  and automatic backup, Undo/Restore button, and 3 everyday cards (Power Mode, NVIDIA App Pause / AMD Guide,\n" +
        "  Auto Game Mode with quick-add game buttons)\n" +
        "- Simple vs. Pro mode selector directly in Step 1 of the First-Run Onboarding Wizard\n\n" +
        "Previously in v0.11.1-beta:\n" +
        "- Auto-ISLC (Wagnardsoft): auto-detects 16 / 32 / 64+ GB RAM (1024/2048, 2048/4096, 4096/8192 MB),\n" +
        "  native 0.5 ms timer resolution (NtSetTimerResolution), and one-click 'Auto (Wagnardsoft)' reset\n" +
        "- Upgraded embedded NVIDIA Profile Inspector from v2.4.0.19 to v3.0.2.1 (updated Reference.xml & -mergeImport)\n" +
        "- Complete 9-chapter built-in Guide (Settings & Logs -> Guide / Tutorial) with one-click tab jumps\n" +
        "- Added MIT LICENSE, copyright metadata (2026-2027 dzpsy), and third-party tool attributions\n" +
        "- Close-to-Tray confirmation prompt with Open Settings, Keep minimized (Tray), Exit, and Don't show again\n\n" +
        "Previously in v0.11.0-beta:\n" +
        "- Native Win32 System Tray and admin-safe Windows autostart (--minimized via Task Scheduler)\n" +
        "- Anti-cheat-safe global in-game benchmark hotkey (RegisterHotKey, default: F10)\n" +
        "- 1200x675 Benchmark PNG Share-Card export (16:9, Stealth design)\n" +
        "- Optional 3-step First-Run Onboarding Wizard (reopenable anytime from Settings)\n" +
        "- NVIDIA App Gaming Pause (1-click, Tray & Auto Game Mode): stops NvContainerLocalSystem &\n" +
        "  overlay processes while NVDisplay.ContainerLocalSystem (driver, G-SYNC, Digital Vibrance) stays active\n" +
        "- Auto Digital Vibrance per game via NVIDIA NVAPI (nvapi64.dll, 0 MB overlay, automatic restore)\n\n" +
        "Previously in v0.10.2-alpha:\n" +
        "- AMD Radeon Adrenalin & Ryzen / dual-CCD X3D support (incl. shader cache cleanup)\n" +
        "- Auto Game Mode: automatic eco <-> gaming power plan switching per game (anti-cheat safe)\n" +
        "- One-click Time Travel (Snapshots): automatic and manual backups with change preview\n" +
        "- Benchmark overhaul: manual ON/OFF PresentMon capture without fixed timers, kernel DPC/interrupt\n" +
        "  measurement via NtQuerySystemInformation, 1 ms gaming timer test, improved process filter,\n" +
        "  and visible editable ComboBox target selection\n" +
        "- Security & code hardening: enforced SHA-256 + MZ check for all updates, streaming download,\n" +
        "  atomic JSON writes, CommandRunner flush fix, Base64 Defender commands, and power-plan caching\n" +
        "- Portable EXE ~60% smaller (~168 MB -> ~68 MB) and modularized MainWindow / TweakCatalog\n\n" +
        "Previously in v0.10.1-alpha:\n" +
        "- New Benchmark & Diagnosis tab: native system test (timer jitter, CPU consistency,\n" +
        "  DPC/interrupts, RAM), Intel PresentMon v2.6.1 in-game FPS/frametime capture with\n" +
        "  dual frametime graph, and automatic bottleneck diagnosis\n" +
        "- Reorganized navigation into 10 tabs with 22 collapsible sub-sections\n" +
        "- Redesigned Hardware Profile card with 3 KPI diff tiles and a collapsible details drawer\n" +
        "- Change preview modal listing every exact registry/command target before applying\n" +
        "- Unified in-app dialogs replacing native Windows message boxes\n" +
        "- Fixed active button highlighting between Power Saver and Gaming modes\n" +
        "- Expanded catalog to 44 tweaks: Win32PrioritySeparation profile selector (0x26/0x2A/0x18/0x02),\n" +
        "  privacy GPO tweaks, Edge sidebar/shopping disable, and optional Explorer speedup\n" +
        "- Added a 2.5s timeout guard to the BitLocker WMI check so scans never stall\n\n" +
        "Core features:\n" +
        "- 44 reversible Windows 11 tweaks with safety labels\n" +
        "- 6 hardware profiles and profile-based optimization score (Tweaks/750 + Hardware/250)\n" +
        "- RAM tools: memory breakdown, standby list cleaner, 6-point check, top processes, startup manager\n" +
        "- Power plan manager: list, activate, delete custom plans, .pow import/export, custom gaming plan\n" +
        "- Embedded new_global.nip (Mase Preset), NVCleanstall 1.19.0, and driver notes\n" +
        "- Portable .maseprofile export/import with hardware safety checks\n" +
        "- Boot-session scan cache (skips full rescans until the next reboot)");

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex RepoSlugRegex();

    [GeneratedRegex(@"^v?(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?$")]
    private static partial Regex SemVerRegex();

    public static bool IsValidRepoSlug(string? repoSlug)
        => !string.IsNullOrWhiteSpace(repoSlug) && RepoSlugRegex().IsMatch(repoSlug.Trim());

    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)) return false;
        var host = uri.Host.ToLowerInvariant();
        return host == "github.com" ||
               host.EndsWith(".github.com", StringComparison.Ordinal) ||
               host == "githubusercontent.com" ||
               host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
    }

    public static bool IsInstalledBuild()
    {
        try
        {
            var installPath = Localizer.ReadInstallPath();
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(installPath) || string.IsNullOrWhiteSpace(exePath))
                return false;

            var exeDir = Path.GetDirectoryName(exePath);
            if (string.IsNullOrWhiteSpace(exeDir)) return false;

            var normInstall = Path.GetFullPath(installPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var normExeDir = Path.GetFullPath(exeDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(normInstall, normExeDir, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static (string? AssetName, string? AssetUrl, bool IsSetupAsset) SelectReleaseAsset(
        IReadOnlyList<(string Name, string Url)> assets,
        bool isInstalledBuild)
    {
        if (isInstalledBuild)
        {
            var setup = assets.FirstOrDefault(a =>
                a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                a.Name.Contains("Setup", StringComparison.OrdinalIgnoreCase));
            return string.IsNullOrEmpty(setup.Name) ? (null, null, false) : (setup.Name, setup.Url, true);
        }

        var exactPortable = assets.FirstOrDefault(a =>
            a.Name.Equals("MaseUtility.exe", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(exactPortable.Name))
            return (exactPortable.Name, exactPortable.Url, false);

        var fallbackPortable = assets.FirstOrDefault(a =>
            a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            !a.Name.Contains("Setup", StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrEmpty(fallbackPortable.Name)
            ? (null, null, false)
            : (fallbackPortable.Name, fallbackPortable.Url, false);
    }

    public static string? ExtractSha256ForAsset(string shaSumsContent, string assetName)
    {
        if (string.IsNullOrWhiteSpace(shaSumsContent) || string.IsNullOrWhiteSpace(assetName))
            return null;

        foreach (var line in shaSumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;

            var hash = parts[0].Trim();
            var file = parts[^1].Trim().TrimStart('*');
            if (hash.Length == 64 && hash.All(Uri.IsHexDigit) &&
                string.Equals(Path.GetFileName(file), assetName, StringComparison.OrdinalIgnoreCase))
            {
                return hash.ToLowerInvariant();
            }
        }

        return null;
    }

    public static bool IsNewerVersion(string current, string candidate)
    {
        var cur = ParseSemVer(current);
        var cand = ParseSemVer(candidate);
        if (cur == null || cand == null) return false;

        int numCmp = cur.Value.Core.CompareTo(cand.Value.Core);
        if (numCmp != 0) return numCmp < 0;

        bool curPre = !string.IsNullOrEmpty(cur.Value.Pre);
        bool candPre = !string.IsNullOrEmpty(cand.Value.Pre);
        if (curPre && !candPre) return true;
        if (!curPre && candPre) return false;
        return string.Compare(cur.Value.Pre, cand.Value.Pre, StringComparison.OrdinalIgnoreCase) < 0;
    }

    private static (Version Core, string Pre)? ParseSemVer(string raw)
    {
        var m = SemVerRegex().Match((raw ?? string.Empty).Trim());
        if (!m.Success) return null;
        var v = new Version(
            int.Parse(m.Groups[1].Value),
            int.Parse(m.Groups[2].Value),
            int.Parse(m.Groups[3].Value));
        return (v, m.Groups[4].Success ? m.Groups[4].Value : string.Empty);
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(string repoSlug, CancellationToken ct = default)
    {
        var slug = repoSlug.Trim();
        if (!IsValidRepoSlug(slug))
        {
            return new UpdateCheckResult(
                false, CurrentVersion,
                Localizer.T("Kein GitHub-Repository hinterlegt", "No GitHub repository set"),
                CurrentChangelog, null, null, null,
                Localizer.T(
                    "Bitte gib ein gültiges GitHub-Repository im Format 'owner/repo' an.",
                    "Enter a valid GitHub repository in 'owner/repo' format."));
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

            var apiUrl = $"https://api.github.com/repos/{slug}/releases/latest";
            using var req = new HttpRequestMessage(HttpMethod.Get, apiUrl);
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await SharedHttp.SendAsync(req, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    false, CurrentVersion,
                    Localizer.T("Update-Prüfung fehlgeschlagen", "Update check failed"),
                    CurrentChangelog, null, null, null,
                    Localizer.T(
                        $"GitHub antwortete mit HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}).",
                        $"GitHub returned HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase})."));
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutCts.Token);
            var root = doc.RootElement;

            var tagName = root.TryGetProperty("tag_name", out var tProp) ? tProp.GetString() ?? "" : "";
            var releaseTitle = root.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? tagName : tagName;
            var body = root.TryGetProperty("body", out var bProp) ? bProp.GetString() ?? "" : "";
            var htmlUrl = root.TryGetProperty("html_url", out var hProp) ? hProp.GetString() : null;

            var exeAssets = new List<(string Name, string Url)>();
            string? shaUrl = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                    var dl = asset.TryGetProperty("browser_download_url", out var ad) ? ad.GetString() : null;
                    if (string.IsNullOrWhiteSpace(dl)) continue;

                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        exeAssets.Add((name, dl));
                    }
                    else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) ||
                             name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                    {
                        shaUrl ??= dl;
                    }
                }
            }

            bool installed = IsInstalledBuild();
            var (selectedName, selectedUrl, isSetupAsset) = SelectReleaseAsset(exeAssets, installed);

            string? expectedSha = null;
            if (shaUrl != null && IsTrustedDownloadUrl(shaUrl) && selectedName != null)
            {
                try
                {
                    var shaText = await SharedHttp.GetStringAsync(shaUrl, timeoutCts.Token);
                    expectedSha = ExtractSha256ForAsset(shaText, selectedName);
                }
                catch
                {
                    // Non-fatal here; DownloadAndLaunchSelfReplaceAsync enforces SHA-256 for all updates.
                }
            }

            bool isNewer = IsNewerVersion(CurrentVersion, tagName);
            var changelogText = string.IsNullOrWhiteSpace(body)
                ? Localizer.T("Keine Änderungsnotizen in diesem GitHub-Release hinterlegt.", "No release notes provided for this release.")
                : body.Trim();

            var status = isNewer
                ? Localizer.T(
                    $"Neue Version verfügbar: {tagName} (aktuell: v{CurrentVersion})",
                    $"Update available: {tagName} (current: v{CurrentVersion})")
                : Localizer.T(
                    $"Du nutzt bereits die neueste Version (v{CurrentVersion}).",
                    $"You are already on the latest version (v{CurrentVersion}).");

            return new UpdateCheckResult(
                isNewer, tagName, releaseTitle, changelogText,
                selectedUrl, expectedSha, htmlUrl, status,
                isSetupAsset, selectedName);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                false, CurrentVersion,
                Localizer.T("Update-Prüfung fehlgeschlagen", "Update check failed"),
                CurrentChangelog, null, null, null,
                Localizer.T($"Verbindung fehlgeschlagen: {ex.Message}", $"Connection failed: {ex.Message}"));
        }
    }

    public static async Task<(bool Success, string Message)> DownloadAndLaunchSelfReplaceAsync(
        UpdateCheckResult update,
        Action<string>? log = null)
    {
        if (!IsTrustedDownloadUrl(update.DownloadUrl))
        {
            return (false, Localizer.T(
                "Update-Download blockiert: Keine vertrauenswürdige GitHub-HTTPS-URL.",
                "Update download blocked: not a trusted GitHub HTTPS URL."));
        }

        if (string.IsNullOrWhiteSpace(update.ExpectedSha256))
        {
            return (false, Localizer.T(
                "SHA-256-Prüfsumme fehlt in SHA256SUMS.txt — Update wurde aus Sicherheitsgründen abgebrochen.",
                "Missing SHA-256 checksum in SHA256SUMS.txt — update cancelled."));
        }

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
        {
            return (false, Localizer.T(
                "Aktueller EXE-Pfad konnte nicht ermittelt werden.",
                "Could not determine current executable path."));
        }

        var safeVer = Regex.Replace(update.LatestVersion, @"[^A-Za-z0-9._-]", "_");
        var updatesRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11GamingOptimizer",
            "Updates",
            Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(updatesRoot);

        var fileName = update.IsInstallerPackage
            ? $"MaseUtility-Setup-{safeVer}.exe"
            : $"MaseUtility_update_{safeVer}.exe";
        var partExe = Path.Combine(updatesRoot, fileName + ".part");
        var tempExe = Path.Combine(updatesRoot, fileName);

        try
        {
            log?.Invoke(Localizer.T($"Lade Update herunter: {update.DownloadUrl}", $"Downloading update: {update.DownloadUrl}"));
            using var resp = await SharedHttp.GetAsync(update.DownloadUrl!, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            long totalBytes = 0;
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var netStream = await resp.Content.ReadAsStreamAsync())
            await using (var fileStream = new FileStream(partExe, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[65536];
                int read;
                while ((read = await netStream.ReadAsync(buffer)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read));
                    hasher.AppendData(buffer, 0, read);
                    totalBytes += read;
                }
            }

            if (totalBytes < 200_000)
            {
                try { File.Delete(partExe); } catch { }
                return (false, Localizer.T(
                    $"Heruntergeladene Update-Datei ist zu klein ({totalBytes} Bytes) — abgebrochen.",
                    $"Downloaded update file is unexpectedly small ({totalBytes} bytes) — cancelled."));
            }

            // Verify PE "MZ" header
            var magic = new byte[2];
            await using (var fs = File.OpenRead(partExe))
            {
                _ = await fs.ReadAsync(magic.AsMemory(0, 2));
            }
            if (magic[0] != (byte)'M' || magic[1] != (byte)'Z')
            {
                try { File.Delete(partExe); } catch { }
                return (false, Localizer.T(
                    "Update-Datei ist keine gültige Windows-EXE (MZ-Header fehlt).",
                    "Update file is not a valid Windows executable (missing MZ header)."));
            }

            var actualHash = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
            if (!actualHash.Equals(update.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(partExe); } catch { }
                log?.Invoke(Localizer.T(
                    $"SICHERHEITSSTOPP: SHA-256 stimmt nicht überein! Erwartet {update.ExpectedSha256}, erhalten {actualHash}",
                    $"SECURITY STOP: SHA-256 mismatch! Expected {update.ExpectedSha256}, got {actualHash}"));
                return (false, Localizer.T(
                    "SHA-256-Prüfsumme stimmt nicht überein — Update wurde aus Sicherheitsgründen abgebrochen.",
                    "SHA-256 checksum mismatch — update cancelled."));
            }

            File.Move(partExe, tempExe, overwrite: true);
            log?.Invoke($"SHA-256 OK: {actualHash}");

            var scriptPath = Path.Combine(updatesRoot, "apply_update.ps1");
            int pid = Environment.ProcessId;
            string psScript;

            if (update.IsInstallerPackage)
            {
                var innoLang = Localizer.IsEnglish ? "english" : "german";
                var args = $"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RELAUNCH=1 /LANG={innoLang}";
                psScript =
                    "$ErrorActionPreference = 'Stop'\n" +
                    $"$targetPid = {pid}\n" +
                    "while (Get-Process -Id $targetPid -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 250 }\n" +
                    $"$p = Start-Process -FilePath '{tempExe.Replace("'", "''")}' -ArgumentList '{args}' -Verb RunAs -Wait -PassThru\n" +
                    $"Remove-Item -Path '{updatesRoot.Replace("'", "''")}' -Recurse -Force -ErrorAction SilentlyContinue\n";
            }
            else
            {
                psScript =
                    "$ErrorActionPreference = 'Stop'\n" +
                    $"$targetPid = {pid}\n" +
                    "while (Get-Process -Id $targetPid -ErrorAction SilentlyContinue) { Start-Sleep -Milliseconds 250 }\n" +
                    $"Copy-Item -Path '{tempExe.Replace("'", "''")}' -Destination '{currentExe.Replace("'", "''")}' -Force\n" +
                    $"Start-Process -FilePath '{currentExe.Replace("'", "''")}'\n" +
                    $"Remove-Item -Path '{updatesRoot.Replace("'", "''")}' -Recurse -Force -ErrorAction SilentlyContinue\n";
            }

            await File.WriteAllTextAsync(scriptPath, psScript);

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });

            log?.Invoke(Localizer.T(
                "Updater gestartet — App wird für die Installation beendet.",
                "Updater started — closing app to install the update."));
            return (true, Localizer.T(
                "Update heruntergeladen und geprüft. Die App installiert es und startet gleich neu.",
                "Update downloaded and verified. The app will install it and restart shortly."));
        }
        catch (Exception ex)
        {
            try { if (Directory.Exists(updatesRoot)) Directory.Delete(updatesRoot, recursive: true); } catch { }
            log?.Invoke(Localizer.T($"Update-Fehler: {ex.Message}", $"Update error: {ex.Message}"));
            return (false, Localizer.T($"Update fehlgeschlagen: {ex.Message}", $"Update failed: {ex.Message}"));
        }
    }
}
