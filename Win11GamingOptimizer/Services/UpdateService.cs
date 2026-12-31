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
    string StatusMessage);

public static partial class UpdateService
{
    public const string CurrentVersion = "0.9.1-alpha";
    public const string DefaultUpdateRepo = "dzpsy/MaseUtility";

    public const string CurrentChangelog =
        "Mase Utility v0.9.1-alpha (Testphase)\n" +
        "──────────────────────────────────────────────\n" +
        "• Neu in v0.9.1-alpha: GitHub-Repo dzpsy/MaseUtility ist fest als Standard-\n" +
        "  Auto-Update-Quelle hinterlegt (auch für bestehende Installationen)\n" +
        "• 42 sichere & umkehrbare Windows-11-Gaming-Tweaks (3-stufiges Safety-Badge)\n" +
        "• 6 Hardware-Profile & profilabhängiger Optimization Score (Tweaks/750 + Hardware/250)\n" +
        "• RAM-Optimierung Tab: Live-Kernel-Breakdown, nativer ISLC-Standby-Cleaner,\n" +
        "  SYNEZ 6-Punkte-Check, Top-Verbraucher & Autostart-Manager\n" +
        "• Windows Powerplan-Manager: Alle Pläne verwalten, .pow Import/Export,\n" +
        "  eigener Gaming-Plan (Hybrid/X3D-bewusst)\n" +
        "• Eingebettetes new_global.nip (Mase Preset), NVCleanstall 1.19.0 & Treiber-Empfehlungen\n" +
        "• Portable Profile (.maseprofile) exportieren & importieren inkl. Sicherheitswarnungen\n" +
        "• Schnellstart-Cache (kein wiederholter Vollscan bis zum nächsten Windows-Neustart)\n" +
        "• Stealth Dark & White Mode mit benutzerdefiniertem M-Logo & glatten Hover-Übergängen\n" +
        "• GitHub-Releases Auto-Update (Standard-Repo: dzpsy/MaseUtility) mit SHA-256-Prüfung\n" +
        "• Bloatware- & Defender-Listen: 'Alle auswählen' / 'Alle abwählen'\n" +
        "• Alpha-Hinweis beim Start ('Nicht mehr anzeigen')";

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

    public static bool IsNewerVersion(string current, string candidate)
    {
        var cur = ParseSemVer(current);
        var cand = ParseSemVer(candidate);
        if (cur == null || cand == null) return false;

        int numCmp = cur.Value.Core.CompareTo(cand.Value.Core);
        if (numCmp != 0) return numCmp < 0;

        // Same numeric version: stable (empty prerelease) > prerelease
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
            return new UpdateCheckResult(false, CurrentVersion, "Kein GitHub-Repository hinterlegt",
                CurrentChangelog, null, null, null,
                "Bitte gib ein gültiges GitHub-Repository im Format 'owner/repo' an.");
        }

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"MaseUtility/{CurrentVersion}");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            var apiUrl = $"https://api.github.com/repos/{slug}/releases/latest";
            using var resp = await client.GetAsync(apiUrl, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, CurrentVersion, "Update-Prüfung fehlgeschlagen",
                    CurrentChangelog, null, null, null,
                    $"GitHub antwortete mit HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}).");
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            var tagName = root.TryGetProperty("tag_name", out var tProp) ? tProp.GetString() ?? "" : "";
            var releaseTitle = root.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? tagName : tagName;
            var body = root.TryGetProperty("body", out var bProp) ? bProp.GetString() ?? "" : "";
            var htmlUrl = root.TryGetProperty("html_url", out var hProp) ? hProp.GetString() : null;

            string? exeUrl = null;
            string? exeName = null;
            string? shaUrl = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                    var dl = asset.TryGetProperty("browser_download_url", out var ad) ? ad.GetString() : null;
                    if (string.IsNullOrWhiteSpace(dl)) continue;

                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && exeUrl == null)
                    {
                        exeUrl = dl;
                        exeName = name;
                    }
                    else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) ||
                             name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                    {
                        shaUrl = dl;
                    }
                }
            }

            string? expectedSha = null;
            if (shaUrl != null && IsTrustedDownloadUrl(shaUrl) && exeName != null)
            {
                try
                {
                    var shaText = await client.GetStringAsync(shaUrl, ct);
                    foreach (var line in shaText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (line.Contains(exeName, StringComparison.OrdinalIgnoreCase) || !line.Contains(' '))
                        {
                            var token = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                            if (token != null && token.Length == 64 && token.All(Uri.IsHexDigit))
                            {
                                expectedSha = token.ToLowerInvariant();
                                break;
                            }
                        }
                    }
                }
                catch
                {
                    // Non-fatal if checksum file unavailable
                }
            }

            bool isNewer = IsNewerVersion(CurrentVersion, tagName);
            var changelogText = string.IsNullOrWhiteSpace(body)
                ? "Keine Änderungsnotizen in diesem GitHub-Release hinterlegt."
                : body.Trim();

            var status = isNewer
                ? $"Neue Version verfügbar: {tagName} (aktuell: v{CurrentVersion})"
                : $"Du nutzt bereits die neueste Version (v{CurrentVersion}).";

            return new UpdateCheckResult(isNewer, tagName, releaseTitle, changelogText, exeUrl, expectedSha, htmlUrl, status);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, CurrentVersion, "Update-Prüfung fehlgeschlagen",
                CurrentChangelog, null, null, null,
                $"Verbindung fehlgeschlagen: {ex.Message}");
        }
    }

    public static async Task<(bool Success, string Message)> DownloadAndLaunchSelfReplaceAsync(
        UpdateCheckResult update,
        Action<string>? log = null)
    {
        if (!IsTrustedDownloadUrl(update.DownloadUrl))
            return (false, "Update-Download blockiert: Keine vertrauenswürdige GitHub-HTTPS-URL.");

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
            return (false, "Aktueller EXE-Pfad konnte nicht ermittelt werden.");

        var safeVer = Regex.Replace(update.LatestVersion, @"[^A-Za-z0-9._-]", "_");
        var tempExe = Path.Combine(Path.GetTempPath(), $"MaseUtility_update_{safeVer}.exe");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"MaseUtility/{CurrentVersion}");

            log?.Invoke($"Lade Update herunter: {update.DownloadUrl}");
            var bytes = await client.GetByteArrayAsync(update.DownloadUrl!);
            await File.WriteAllBytesAsync(tempExe, bytes);

            if (!string.IsNullOrEmpty(update.ExpectedSha256))
            {
                var actualHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                if (!actualHash.Equals(update.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(tempExe);
                    log?.Invoke($"SICHERHEITSSTOPP: SHA-256 stimmt nicht überein! Erwartet {update.ExpectedSha256}, erhalten {actualHash}");
                    return (false, "SHA-256-Prüfsumme stimmt nicht überein — Update wurde aus Sicherheitsgründen abgebrochen.");
                }
                log?.Invoke($"SHA-256 verifiziert: {actualHash}");
            }

            var scriptPath = Path.Combine(Path.GetTempPath(), "win11opt_apply_update.ps1");
            int pid = Environment.ProcessId;
            var psScript =
                $"$ErrorActionPreference = 'Stop'\n" +
                $"$targetPid = {pid}\n" +
                $"while (Get-Process -Id $targetPid -ErrorAction SilentlyContinue) {{ Start-Sleep -Milliseconds 250 }}\n" +
                $"Copy-Item -Path '{tempExe.Replace("'", "''")}' -Destination '{currentExe.Replace("'", "''")}' -Force\n" +
                $"Start-Process -FilePath '{currentExe.Replace("'", "''")}'\n" +
                $"Remove-Item -Path '{tempExe.Replace("'", "''")}' -Force -ErrorAction SilentlyContinue\n";
            await File.WriteAllTextAsync(scriptPath, psScript);

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });

            log?.Invoke("Updater-Skript gestartet — App wird für die Installation beendet.");
            return (true, "Update heruntergeladen und geprüft. Die App startet gleich neu.");
        }
        catch (Exception ex)
        {
            try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
            log?.Invoke($"Update-Fehler: {ex.Message}");
            return (false, $"Update fehlgeschlagen: {ex.Message}");
        }
    }
}

