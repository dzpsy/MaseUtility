using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;
using Win11GamingOptimizer.Services;

namespace Win11GamingOptimizer;

public partial class MainWindow
{
    private sealed class QuickSearchResultItem
    {
        public string Title { get; init; } = string.Empty;
        public string Subtitle { get; init; } = string.Empty;
        public string KindBadge { get; init; } = string.Empty;
        public string SearchBlob { get; init; } = string.Empty;
        public string PageTag { get; init; } = string.Empty;
        public string SubKey { get; init; } = string.Empty;
        public string? TweakId { get; init; }
    }

    private List<QuickSearchResultItem> _quickSearchIndex = [];

    internal void RebuildQuickSearchIndex()
    {
        var items = new List<QuickSearchResultItem>();

        void AddEntry(string badge, string title, string subtitle, string keywords, string pageTag, string subKey, string? tweakId = null)
        {
            items.Add(new QuickSearchResultItem
            {
                KindBadge = badge,
                Title = title,
                Subtitle = subtitle,
                SearchBlob = $"{title} {subtitle} {keywords} {badge}".ToLowerInvariant(),
                PageTag = pageTag,
                SubKey = subKey,
                TweakId = tweakId
            });
        }

        // Core pages & tools
        string toolBadge = Localizer.T("TAB / TOOL", "TAB / TOOL");
        AddEntry(toolBadge, Localizer.T("Schnellstart (Einfach-Modus)", "Quick Start (Simple Mode)"),
            Localizer.T("1-Klick sichere Optimierung, Alltagskarten & Backup", "One-click safe optimization, everyday cards & backup"),
            "simple home quickstart beginner einfach sicher", "SimpleHome", "");
        AddEntry(toolBadge, "Dashboard",
            Localizer.T("Hardware-Profil, Optimization Score & Live-Monitor", "Hardware profile, Optimization Score & live monitor"),
            "dashboard overview score preset cpu gpu ram", "Dashboard", "");
        AddEntry(toolBadge, Localizer.S("S.Sub.LogsGuide"),
            Localizer.T("Komplette 9-Kapitel-Anleitung & Speicherorte", "Complete 9-chapter guide & save locations"),
            "guide tutorial anleitung hilfe help backup pfad", "Guide", "");
        AddEntry(toolBadge, Localizer.T("System-Benchmark (10 Sek.)", "System Benchmark (10 sec)"),
            Localizer.T("Timer-Jitter, DPC/Interrupts & CPU-Konstanz", "Timer jitter, DPC/interrupts & CPU consistency"),
            "benchmark test jitter dpc interrupt latency vor nach", "Benchmark", "System");
        AddEntry(toolBadge, Localizer.T("In-Game FPS Benchmark (PresentMon)", "In-Game FPS Benchmark (PresentMon)"),
            Localizer.T("Frametimes, 1%-Lows, F10 Hotkey & PNG Share-Card", "Frametimes, 1% lows, F10 hotkey & PNG share card"),
            "fps presentmon f10 frametime ingame share card png", "Benchmark", "Ingame");
        AddEntry(toolBadge, Localizer.T("Bottleneck-Diagnose", "Bottleneck Diagnosis"),
            Localizer.T("Automatische Auswertung nach System- & FPS-Test", "Automatic diagnosis from system & FPS tests"),
            "bottleneck diagnose problem stutter cpu gpu", "Benchmark", "Diagnosis");
        AddEntry(toolBadge, Localizer.T("Auto-Game-Mode & Digital Vibrance", "Auto Game Mode & Digital Vibrance"),
            Localizer.T("Automatischer Energieplan-Wechsel, Steam/Epic/Riot-Scan & NVAPI-Vibrance", "Auto power switching, Steam/Epic/Riot scan & NVAPI vibrance"),
            "auto game mode vibrance nvapi steam epic riot nvidia app pause", "GamingCore", "AutoGame");
        AddEntry(toolBadge, Localizer.T("Defender Spiele-Ordner", "Defender Game Folders"),
            Localizer.T("Ausnahmen für Spiele-Verzeichnisse verwalten", "Manage exclusions for game folders"),
            "defender exclusion antivirus games ordner", "GamingCore", "Defender");
        AddEntry(toolBadge, Localizer.T("NVIDIA Mase Preset (.nip) & Profile Inspector", "NVIDIA Mase Preset (.nip) & Profile Inspector"),
            Localizer.T("G-SYNC, FPS-Cap, ReBAR, Shader-Cache & NVIDIA App Pause", "G-SYNC, FPS cap, ReBAR, shader cache & NVIDIA App pause"),
            "nvidia nip gsync vsync reflex rebar dlss profile inspector 3.0.2.1", "NvidiaGpu", "Preset");
        AddEntry(toolBadge, Localizer.T("AMD Radeon & Ryzen X3D Guide", "AMD Radeon & Ryzen X3D Guide"),
            Localizer.T("Adrenalin-Einstellungen, Dual-CCD & Shader-Cache", "Adrenalin settings, dual-CCD & shader cache"),
            "amd radeon adrenalin ryzen x3d shader cache", "NvidiaGpu", "AmdRadeon");
        AddEntry(toolBadge, "NVCleanstall 1.19.0",
            Localizer.T("Saubere Treiber-Installation & 5-Schritte-Checkliste", "Clean driver install & 5-step checklist"),
            "nvcleanstall treiber driver clean install telemetry 1.19", "NvidiaGpu", "Nvc");
        AddEntry(toolBadge, Localizer.T("Treiber-Empfehlungen", "Driver Recommendations"),
            Localizer.T("Getestete NVIDIA-Treiberversionen (621.47 / 617.42)", "Tested NVIDIA driver versions (621.47 / 617.42)"),
            "driver treiber version 621.47 617.42 recommended", "NvidiaGpu", "Drivers");
        AddEntry(toolBadge, Localizer.T("Powerplan-Manager", "Power Plan Manager"),
            Localizer.T("Energiepläne verwalten, .pow Import/Export & Gaming-Plan", "Manage power plans, .pow import/export & gaming plan"),
            "powerplan energieplan pow balanced ultimate gaming eco", "CpuPowerStorage", "Plans");
        AddEntry(toolBadge, Localizer.T("Live RAM-Status & Auto-ISLC", "Live RAM Status & Auto-ISLC"),
            Localizer.T("Standby-List Cleaner, Wagnardsoft Auto & 0,5 ms Timer", "Standby list cleaner, Wagnardsoft auto & 0.5 ms timer"),
            "ram islc standby timer resolution 0.5ms wagnardsoft cleaner", "RamOptimizer", "LiveIslc");
        AddEntry(toolBadge, Localizer.T("Top-RAM-Verbraucher", "Top RAM Processes"),
            Localizer.T("Große Hintergrundprozesse sicher erkennen & schließen", "Inspect and safely close heavy background apps"),
            "ram process prozess background usage", "RamOptimizer", "Processes");
        AddEntry(toolBadge, Localizer.T("Autostart-Manager", "Startup Manager"),
            Localizer.T("Windows-Autostartprogramme aktivieren/deaktivieren", "Enable/disable Windows startup programs"),
            "startup autostart boot apps", "RamOptimizer", "Startup");
        AddEntry(toolBadge, Localizer.T("Windows 11 Bloatware-Apps", "Windows 11 Bloatware Apps"),
            Localizer.T("Vorinstallierte UWP-Apps scannen & entfernen", "Scan and remove preinstalled UWP apps"),
            "debloat bloatware apps uwp copilot bing clipchamp", "Debloat", "Apps");
        AddEntry(toolBadge, Localizer.T("Tools & Wartung", "Tools & Maintenance"),
            Localizer.T("Profile Inspector, OOSU10 & Windows-Diagnosetools", "Profile Inspector, OOSU10 & Windows diagnostic tools"),
            "tools oosu10 shutup10 maintenance wartung", "Debloat", "Tools");
        AddEntry(toolBadge, Localizer.T("Zeitreise (Snapshots)", "Time Travel (Snapshots)"),
            Localizer.T("Automatische & manuelle Sicherungen wiederherstellen", "Restore automatic & manual backups"),
            "snapshot zeitreise backup undo restore wiederherstellen", "Logs", "Snapshots");
        AddEntry(toolBadge, Localizer.T("Einstellungen, Tray & Auto-Update", "Settings, Tray & Auto-Update"),
            Localizer.T("Sprache, Design, System-Tray, Schnellstart-Cache & Updates", "Language, theme, System Tray, fast-start cache & updates"),
            "settings einstellungen tray autostart update changelog cache language theme", "Logs", "Settings");
        AddEntry(toolBadge, Localizer.T("Beta-Diagnose, Backup & Live-Log", "Beta Diagnosis, Backup & Live Log"),
            Localizer.T("Anonymisierten Diagnosebericht exportieren & Logs kopieren", "Export anonymized diagnosis report & copy logs"),
            "log backup diagnosis diagnose bug report github issue crash", "Logs", "BackupLog");

        // All 44 tweaks
        string tweakBadge = Localizer.T("TWEAK", "TWEAK");
        foreach (var t in _tweaks)
        {
            var (pageTag, subKey) = MapTweakCategoryToTarget(t.Category);
            AddEntry(
                tweakBadge,
                t.Title,
                t.ShortDescription,
                $"{t.Id} {t.WhyOn} {t.TechnicalSummary} {t.SafetyBadgeText}",
                pageTag,
                subKey,
                t.Id);
        }

        // All 9 guide chapters
        string guideBadge = Localizer.T("GUIDE", "GUIDE");
        foreach (var g in TutorialGuideService.GetCompleteGuide())
        {
            AddEntry(
                guideBadge,
                $"{g.StepNumber} · {g.Title}",
                g.Summary,
                $"{g.Steps} {g.ActionLabel}",
                "Guide",
                "");
        }

        _quickSearchIndex = items;
    }

    private static (string PageTag, string SubKey) MapTweakCategoryToTarget(TweakCategory cat) => cat switch
    {
        TweakCategory.GamingCore => ("GamingCore", "Tweaks"),
        TweakCategory.NvidiaGpu => ("NvidiaGpu", "Tweaks"),
        TweakCategory.CpuPowerStorage => ("CpuPowerStorage", "Tweaks"),
        TweakCategory.Ram => ("RamOptimizer", "SynezTweaks"),
        TweakCategory.InputAudio => ("InputNetwork", "Input"),
        TweakCategory.Network => ("InputNetwork", "Network"),
        TweakCategory.Debloat => ("Debloat", "Tweaks"),
        TweakCategory.Expert => ("Expert", ""),
        _ => ("Dashboard", "")
    };

    internal void OpenQuickSearch()
    {
        if (QuickSearchOverlay == null || TxtQuickSearch == null) return;
        if (_quickSearchIndex.Count == 0) RebuildQuickSearchIndex();
        QuickSearchOverlay.Visibility = Visibility.Visible;
        TxtQuickSearch.Text = string.Empty;
        UpdateQuickSearchResults(string.Empty);
        if (!SuppressEntranceAnimations) MotionHelper.AnimatePageEntrance(QuickSearchCard);
        _ = Dispatcher.BeginInvoke(() =>
        {
            TxtQuickSearch.Focus();
            Keyboard.Focus(TxtQuickSearch);
        });
    }

    internal void CloseQuickSearch()
    {
        if (QuickSearchOverlay == null) return;
        QuickSearchOverlay.Visibility = Visibility.Collapsed;
    }

    internal int UpdateQuickSearchResults(string query)
    {
        if (ListQuickSearchResults == null || TxtQuickSearchEmpty == null) return 0;
        if (_quickSearchIndex.Count == 0) RebuildQuickSearchIndex();

        var tokens = (query ?? string.Empty)
            .Trim()
            .ToLowerInvariant()
            .Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

        List<QuickSearchResultItem> matches;
        if (tokens.Length == 0)
        {
            matches = _quickSearchIndex.Take(12).ToList();
        }
        else
        {
            matches = _quickSearchIndex
                .Where(item => tokens.All(tok => item.SearchBlob.Contains(tok, StringComparison.Ordinal)))
                .OrderByDescending(item => item.Title.Contains(tokens[0], StringComparison.OrdinalIgnoreCase))
                .Take(14)
                .ToList();
        }

        ListQuickSearchResults.ItemsSource = matches;
        TxtQuickSearchEmpty.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (matches.Count > 0)
        {
            ListQuickSearchResults.SelectedIndex = 0;
        }
        return matches.Count;
    }

    private void OpenQuickSearch_Click(object sender, RoutedEventArgs e) => OpenQuickSearch();

    private void CloseQuickSearch_Click(object sender, RoutedEventArgs e) => CloseQuickSearch();

    private void QuickSearchBackdrop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.Source, QuickSearchOverlay))
        {
            CloseQuickSearch();
        }
    }

    private void TxtQuickSearch_TextChanged(object sender, TextChangedEventArgs e) =>
        UpdateQuickSearchResults(TxtQuickSearch.Text);

    private void TxtQuickSearch_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            if (ListQuickSearchResults.Items.Count > 0)
            {
                int next = Math.Min(ListQuickSearchResults.Items.Count - 1, ListQuickSearchResults.SelectedIndex + 1);
                ListQuickSearchResults.SelectedIndex = next;
                ListQuickSearchResults.ScrollIntoView(ListQuickSearchResults.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            if (ListQuickSearchResults.Items.Count > 0)
            {
                int prev = Math.Max(0, ListQuickSearchResults.SelectedIndex - 1);
                ListQuickSearchResults.SelectedIndex = prev;
                ListQuickSearchResults.ScrollIntoView(ListQuickSearchResults.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (ListQuickSearchResults.SelectedItem is QuickSearchResultItem selected)
            {
                ExecuteQuickSearchResult(selected);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Escape)
        {
            CloseQuickSearch();
            e.Handled = true;
        }
    }

    private void QuickSearchItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is QuickSearchResultItem item)
        {
            ExecuteQuickSearchResult(item);
        }
    }

    private void ListQuickSearchResults_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ListQuickSearchResults.SelectedItem is QuickSearchResultItem item)
        {
            ExecuteQuickSearchResult(item);
        }
    }

    private void ExecuteQuickSearchResult(QuickSearchResultItem item)
    {
        CloseQuickSearch();

        if (_uiMode == UiExperienceMode.Simple &&
            item.PageTag is not ("SimpleHome" or "Guide" or "Benchmark" or "Logs" or "GamingCore"))
        {
            ApplyUiExperienceMode(UiExperienceMode.Pro, persist: !SuppressThemePersistence);
        }

        if (!string.IsNullOrEmpty(item.SubKey))
            NavigateToSection(item.PageTag, item.SubKey);
        else
            NavigateToPage(item.PageTag);

        if (!string.IsNullOrEmpty(item.TweakId))
        {
            var tweak = _tweaks.FirstOrDefault(t => string.Equals(t.Id, item.TweakId, StringComparison.Ordinal));
            if (tweak != null)
            {
                tweak.IsDetailsExpanded = true;
            }
        }
    }

    // ==================== BETA DIAGNOSIS & ISSUE REPORT ====================
    private async void ExportBetaDiagnosis_Click(object sender, RoutedEventArgs e)
    {
        var defaultName = $"mase-diagnosis-v{UpdateService.CurrentVersion}-{DateTime.Now:yyyyMMdd}.txt";
        var dlg = new SaveFileDialog
        {
            Title = Localizer.T("Beta-Diagnosebericht speichern", "Save beta diagnosis report"),
            Filter = Localizer.T("Textdatei (*.txt)|*.txt|Alle Dateien (*.*)|*.*", "Text file (*.txt)|*.txt|All files (*.*)|*.*"),
            FileName = defaultName
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            var theme = ThemeManagerService.LoadSavedTheme();
            var logText = _logger.GetFullLogText();
            var uiMode = _uiMode;
            var hwSnap = _hw;
            var tweakSnap = _tweaks.ToList();
            var benchSnap = _benchmarkStore;

            await Task.Run(() =>
            {
                var report = BetaDiagnosisService.BuildDiagnosisReport(hwSnap, tweakSnap, benchSnap, logText, theme, uiMode);
                BetaDiagnosisService.ExportReportToFile(dlg.FileName, report);
            });

            _logger.Log(Localizer.T(
                $"Anonymisierter Beta-Diagnosebericht gespeichert: {dlg.FileName}",
                $"Anonymized beta diagnosis report saved: {dlg.FileName}"));
            FooterStatusText.Text = Localizer.T("Beta-Diagnosebericht exportiert.", "Beta diagnosis report exported.");

            await ShowStealthDialogAsync(
                Localizer.T("Beta-Diagnose exportiert", "Beta diagnosis exported"),
                Localizer.T(
                    "Der Bericht wurde anonymisiert gespeichert (Benutzername, Benutzerordner und PC-Name wurden entfernt). Du kannst ihn jetzt sicher einem GitHub-Issue anhängen.",
                    "The report was saved with personal details redacted (username, user profile path, and PC name). You can safely attach it to a GitHub issue."),
                StealthDialogTone.Success,
                badgeText: Localizer.T("✓ ANONYMISIERT", "✓ REDACTED"),
                detailsText: dlg.FileName);
        }
        catch (Exception ex)
        {
            await ShowStealthDialogAsync(
                Localizer.T("Export fehlgeschlagen", "Export failed"),
                ex.Message,
                StealthDialogTone.Warning);
        }
    }

    private void ReportGitHubIssue_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = BetaDiagnosisService.GitHubNewIssueUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            FooterStatusText.Text = ex.Message;
        }
    }
}

