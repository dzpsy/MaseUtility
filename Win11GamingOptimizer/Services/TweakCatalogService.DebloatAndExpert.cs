using System.IO;
using System.ServiceProcess;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static partial class TweakCatalogService
{
    private static List<TweakItem> BuildDebloatAndExpertTweaks(HardwareInfo hw)
    {
        return
        [
            // ==================== 6. DEBLOAT (7) ====================
            new()
            {
                Id = "win11_ai_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Windows 11 AI-Bloat deaktivieren (Recall, Click to Do, Copilot)",
                    "Disable Windows 11 AI bloat (Recall, Click to Do, Copilot)"),
                ShortDescription = Localizer.T(
                    "Deaktiviert AI-Snapshots, lokale Analyse und Copilot-Integration per Policy.",
                    "Disables AI snapshots, local data analysis, and Copilot integration via policy."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Enterprise-Policies von Microsoft; keine Auswirkungen auf Spiele oder Sicherheit.",
                    "Official Microsoft enterprise policies; no effect on games or security."),
                WhyOn = Localizer.T(
                    "Verhindert Hintergrund-Indizierung, Snapshots und WebView2-Copilot-Prozesse, die RAM und CPU-Zyklen kosten.",
                    "Stops background indexing, snapshots, and WebView2 Copilot processes that burn RAM and CPU cycles."),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, wenn du Windows Copilot oder Recall aktiv nutzt.",
                    "Only turn off if you actively use Windows Copilot or Recall."),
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
                    log(Localizer.T("Windows 11 AI-Policies (Recall, Click to Do, Copilot) deaktiviert.", "Windows 11 AI policies (Recall, Click to Do, Copilot) disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "AllowRecallEnablement");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableClickToDo");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    log(Localizer.T("Windows 11 AI-Policies auf Standard zurückgesetzt.", "Windows 11 AI policies reset to default."));
                    return true;
                }
            },
            new()
            {
                Id = "widgets_bing_ads_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Widgets, Bing-Websuche & Startmenü-Werbung aus",
                    "Disable Widgets, Bing search & Start menu ads"),
                ShortDescription = Localizer.T(
                    "Spart 150–400 MB RAM (Widgets WebView2) & stoppt Bing-Anfragen in der Suche.",
                    "Saves 150-400 MB RAM (Widgets WebView2) & stops Bing requests in search."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Windows-Policies; Store, Xbox Game Bar & lokale Dateisuche bleiben voll funktionsfähig.",
                    "Official Windows policies; Store, Xbox Game Bar & local file search stay fully functional."),
                WhyOn = Localizer.T(
                    "Beendet die permanent laufenden Widgets-/WebView2-Prozesse und hält Startmenü/Explorer werbefrei. Nutzt die echte Windows-11-Policy DisableSearchBoxSuggestions=1.",
                    "Stops persistent Widgets/WebView2 processes and keeps Start/Explorer ad-free. Uses the real Windows 11 policy DisableSearchBoxSuggestions=1."),
                WhyOff = Localizer.T(
                    "Nur anlassen, falls du News-/Wetter-Widgets in der Taskleiste nutzt.",
                    "Only leave on if you use news/weather widgets on the taskbar."),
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
                    log(Localizer.T("Widgets, Bing-Websuche & Startmenü-/Explorer-Werbung deaktiviert.", "Widgets, Bing search & Start/Explorer ads disabled."));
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
                    log(Localizer.T("Widgets, Bing-Suche & Empfehlungen wieder auf Standard.", "Widgets, Bing search & recommendations reset to default."));
                    return true;
                }
            },
            new()
            {
                Id = "edge_background_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Microsoft Edge Startup-Boost, Hintergrund & Sidebar aus",
                    "Disable Microsoft Edge startup boost, background & sidebar"),
                ShortDescription = Localizer.T(
                    "Verhindert 6–10 Edge-Prozesse im RAM und schaltet Sidebar, Shopping & Web-Widget ab.",
                    "Prevents 6-10 Edge processes sitting in RAM and disables sidebar, shopping & web widget."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Offizielle Edge-Policies; Edge funktioniert beim Öffnen weiterhin ganz normal.",
                    "Official Edge policies; Edge still works normally when you open it."),
                WhyOn = Localizer.T(
                    "Selbst wenn Edge geschlossen ist, hält Windows 11 sonst mehrere Edge-Prozesse im Speicher vor. Sidebar, Shopping-Assistent & Web-Widget verbrauchen zusätzlich Ressourcen.",
                    "Otherwise Windows 11 keeps multiple Edge processes loaded in RAM even when Edge is closed. Sidebar, shopping assistant & web widget add extra overhead."),
                WhyOff = Localizer.T(
                    "Nur anlassen, falls du Edge-Sidebar oder Edge-Web-Apps im Hintergrund mit Push-Notifications nutzt.",
                    "Only leave on if you use the Edge sidebar or background Edge web apps with push notifications."),
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Edge → StartupBoostEnabled=0, BackgroundModeEnabled=0, HubsSidebarEnabled=0, EdgeShoppingAssistantEnabled=0, WebWidgetAllowed=0",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "EdgeShoppingAssistantEnabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "WebWidgetAllowed", 0);
                    log(Localizer.T("Edge Startup-Boost, Hintergrundmodus, Sidebar, Shopping & Web-Widget deaktiviert.", "Edge startup boost, background mode, sidebar, shopping & web widget disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "EdgeShoppingAssistantEnabled");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "WebWidgetAllowed");
                    log(Localizer.T("Edge Hintergrund- & Sidebar-Policies entfernt.", "Edge background & sidebar policies removed."));
                    return true;
                }
            },
            new()
            {
                Id = "bg_apps_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Windows-11-Hintergrund-Apps global stoppen",
                    "Stop Windows 11 background apps globally"),
                ShortDescription = Localizer.T(
                    "Blockiert unnötige UWP-/Store-Hintergrundaktivität (Game Bar bleibt unberührt).",
                    "Blocks unnecessary UWP/Store background activity (Game Bar stays untouched)."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Globaler Policy-Schalter: kann Hintergrund-Benachrichtigungen von einzelnen Store-Apps (z. B. Mail/Wecker) stoppen.",
                    "Global policy toggle: may stop background notifications from some Store apps (e.g. Mail/Alarms)."),
                WhyOn = Localizer.T(
                    "Verhindert, dass ungenutzte Store-Apps permanent CPU, RAM und Netzwerk ziehen.",
                    "Prevents unused Store apps from using CPU, RAM, and network in the background."),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, falls eine bestimmte Store-App (z. B. Mail/Wecker) im Hintergrund laufen muss.",
                    "Only disable if a specific Store app (e.g. Mail/Alarms) needs to run in the background."),
                TechnicalSummary = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy → LetAppsRunInBackground = 2",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground") == 2,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2); log(Localizer.T("Globale Hintergrund-Apps deaktiviert.", "Global background apps disabled.")); return true; },
                Revert = log => { RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground"); log(Localizer.T("Hintergrund-Apps wieder auf Standard.", "Background apps reset to default.")); return true; }
            },
            new()
            {
                Id = "safe_telemetry_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Telemetrie, CEIP-Tasks & WER sicher reduzieren",
                    "Safely reduce telemetry, CEIP tasks & WER"),
                ShortDescription = Localizer.T(
                    "Safe-Scope: ohne CryptSvc, FileCrypt oder Defender anzurühren!",
                    "Safe scope: leaves CryptSvc, FileCrypt, and Defender untouched!"),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Lässt Defender/CryptSvc/FileCrypt sicher; deaktiviert aber DiagTrack (Feedback/Insider-Diagnose entfällt).",
                    "Keeps Defender/CryptSvc/FileCrypt safe; disables DiagTrack (Feedback/Insider diagnostics unavailable)."),
                WhyOn = Localizer.T(
                    "Stoppt u. a. den 'Microsoft Compatibility Appraiser', der häufig plötzliche CPU-/SSD-Spitzen verursacht, sowie DiagTrack & Error-Reporting.",
                    "Stops 'Microsoft Compatibility Appraiser' (a common cause of CPU/SSD spikes), plus DiagTrack & error reporting."),
                WhyOff = Localizer.T(
                    "Nur deaktivieren, wenn Windows Diagnose-Feedback an Microsoft senden soll.",
                    "Only turn off if you want Windows to send diagnostic feedback to Microsoft."),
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
                    log(Localizer.T("Safe-Telemetrie, DiagTrack & CEIP-Tasks deaktiviert.", "Safe telemetry, DiagTrack & CEIP tasks disabled."));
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
                    log(Localizer.T("Telemetrie-Dienste & Tasks auf Standard zurückgesetzt.", "Telemetry services & tasks reset to default."));
                    return true;
                }
            },
            new()
            {
                Id = "transparency_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Windows-11-Transparenzeffekte (Mica/Acrylic) aus",
                    "Disable Windows 11 transparency effects (Mica/Acrylic)"),
                ShortDescription = Localizer.T(
                    "Reduziert DWM-GPU-Kompositionslast bei offenen Fenstern auf dem Zweitmonitor.",
                    "Reduces DWM GPU composition load from open windows on secondary monitors."),
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Reine Personalisierungs-Einstellung (Einstellungen → Personalisierung → Farben).",
                    "Pure personalization setting (Settings → Personalization → Colors)."),
                WhyOn = Localizer.T(
                    "Etwas geringere GPU-Last des Desktop Window Managers, wenn Discord/Browser neben dem Spiel laufen.",
                    "Slightly lower Desktop Window Manager GPU load when Discord/browser run next to a game."),
                WhyOff = Localizer.T(
                    "Reine Geschmacksfrage — mit Transparenz wirkt Windows 11 optisch moderner.",
                    "Personal preference — transparency gives Windows 11 a more modern look."),
                TechnicalSummary = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize → EnableTransparency = 0",
                CheckState = () => RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") == 0,
                Apply = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0); log(Localizer.T("Transparenzeffekte deaktiviert.", "Transparency effects disabled.")); return true; },
                Revert = log => { RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1); log(Localizer.T("Transparenzeffekte aktiviert.", "Transparency effects enabled.")); return true; }
            },
            new()
            {
                Id = "classic_context_menu",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Klassisches Rechtsklick-Menü & MenuShowDelay=0",
                    "Classic right-click menu & MenuShowDelay=0"),
                ShortDescription = Localizer.T(
                    "Zeigt direkt alle Optionen ohne 'Weitere Optionen anzeigen' (korrekt als REG_SZ).",
                    "Shows all options directly without 'Show more options' (proper REG_SZ)."),
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Reine HKCU-UI-Einstellung; mit 1 Klick rückgängig machbar.",
                    "HKCU-only UI setting; reversible in 1 click."),
                WhyOn = Localizer.T(
                    "Deutlich schnellerer Workflow im Explorer; MenuShowDelay wird korrekt als REG_SZ geschrieben (Bugfix zur alten Batch!).",
                    "Much faster Explorer workflow; MenuShowDelay is written properly as REG_SZ (fixes the old batch bug!)."),
                WhyOff = Localizer.T(
                    "Reine Komfort-/Geschmacksfrage.",
                    "Pure convenience / preference."),
                TechnicalSummary = @"HKCU\Software\Classes\CLSID\{86ca1aa0-...}\InprocServer32 = """" + Desktop\MenuShowDelay = ""0"" (REG_SZ)",
                CheckState = () =>
                    RegistryHelper.KeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32") &&
                    RegistryHelper.ReadString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay") == "0",
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "0");
                    log(Localizer.T("Klassisches Kontextmenü & MenuShowDelay=0 (REG_SZ) gesetzt. Explorer neu starten für sofortige Wirkung.", "Classic context menu & MenuShowDelay=0 (REG_SZ) applied. Restart Explorer to apply immediately."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteSubKeyTreeSafe(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}");
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "400");
                    log(Localizer.T("Windows-11-Standard-Kontextmenü & MenuShowDelay=400 wiederhergestellt.", "Default Windows 11 context menu & MenuShowDelay=400 restored."));
                    return true;
                }
            },
            new()
            {
                Id = "privacy_activity_input_off",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Activity Feed, Werbe-ID, App-Inventar & Startmenü-Websuche aus",
                    "Disable Activity Feed, Ad ID, App Inventory & Start Web Search"),
                ShortDescription = Localizer.T(
                    "Offizielle Microsoft-Policies gegen Tracking, Cloud-Suche & Spotlight-Werbung.",
                    "Official Microsoft policies to disable tracking, cloud search & Spotlight promos."),
                Recommendation = RecommendationLevel.RecommendedOn,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Dokumentierte Windows-Gruppenrichtlinien — 100 % umkehrbar, beeinträchtigt weder Updates noch Anti-Cheat.",
                    "Documented Windows Group Policies -- 100% reversible, does not affect updates or anti-cheat."),
                WhyOn = Localizer.T(
                    "Stoppt Activity Feed, Werbe-ID, AppCompat-Inventarisierung, Eingabe-Telemetrie, Websuche im Startmenü und Windows-Spotlight-Werbung.",
                    "Stops Activity Feed, advertising ID, AppCompat inventory, input personalization telemetry, Start menu web search, and Spotlight promos."),
                WhyOff = Localizer.T(
                    "Nur ausschalten, falls du bewusst geräteübergreifenden Aktivitätenverlauf oder Bing-Websuche im Startmenü nutzt.",
                    "Only turn off if you deliberately use cross-device activity history or Bing web search in the Start menu."),
                TechnicalSummary = "Policies: EnableActivityFeed=0, AdvertisingInfo\\DisabledByGroupPolicy=1, AppCompat\\DisableInventory=1, InputPersonalization=0, DisableWebSearch=1, Spotlight=2",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy") == 1 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch") == 1,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", 0);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "ConfigureWindowsSpotlight", 2);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsSpotlightFeatures", 1);
                    log(Localizer.T("Activity Feed, Werbe-ID, App-Inventar, Eingabe-Telemetrie, Websuche & Spotlight deaktiviert.", "Activity Feed, Ad ID, App Inventory, input telemetry, web search & Spotlight disabled."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitTextCollection");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitInkCollection");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch");
                    RegistryHelper.DeleteValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "ConfigureWindowsSpotlight");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsSpotlightFeatures");
                    log(Localizer.T("Datenschutz-Policies (Activity Feed, Werbe-ID, AppCompat, Websuche, Spotlight) zurückgesetzt.", "Privacy policies (Activity Feed, Ad ID, AppCompat, web search, Spotlight) reset."));
                    return true;
                }
            },
            new()
            {
                Id = "explorer_speedup",
                Category = TweakCategory.Debloat,
                Title = Localizer.T(
                    "Explorer beschleunigen (Ordner-Sniffing & Startup-Delay aus)",
                    "Speed up Explorer (disable folder sniffing & startup delay)"),
                ShortDescription = Localizer.T(
                    "Öffnet große Ordner spürbar schneller, entfernt Boot-Verzögerung und zeigt Dateiendungen.",
                    "Opens large folders noticeably faster, removes startup delay, and shows file extensions."),
                Recommendation = RecommendationLevel.Optional,
                Safety = SafetyLevel.Safe,
                SafetyNote = Localizer.T(
                    "Reine HKCU-Benutzereinstellung ohne Systemrisiko — mit 1 Klick umkehrbar.",
                    "HKCU-only user preference with zero system risk -- reversible in 1 click."),
                WhyOn = Localizer.T(
                    "Deaktiviert die automatische Ordner-Typ-Erkennung (FolderType=NotSpecified) für schnelleren Explorer, setzt StartupDelayInMSec=0 und zeigt Dateiendungen (.exe, .bat).",
                    "Disables automatic folder-type sniffing (FolderType=NotSpecified) for faster Explorer browsing, sets StartupDelayInMSec=0, and shows file extensions (.exe, .bat)."),
                WhyOff = Localizer.T(
                    "Reine Komfort-Einstellung; ausschalten, wenn du automatische Bilder-/Musik-Ordneransichten bevorzugst.",
                    "Pure convenience setting; turn off if you prefer automatic picture/music folder layouts."),
                TechnicalSummary = @"HKCU\...\AllFolders\Shell\FolderType=""NotSpecified"" + Serialize\StartupDelayInMSec=0 + Advanced\HideFileExt=0",
                CheckState = () =>
                    string.Equals(RegistryHelper.ReadString(RegistryHive.CurrentUser, @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType"), "NotSpecified", StringComparison.OrdinalIgnoreCase) &&
                    RegistryHelper.ReadDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteString(RegistryHive.CurrentUser, @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType", "NotSpecified");
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0);
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0);
                    log(Localizer.T("Explorer-Sniffing deaktiviert, StartupDelayInMSec=0 & Dateiendungen sichtbar.", "Explorer folder sniffing disabled, StartupDelayInMSec=0 & file extensions visible."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType");
                    RegistryHelper.DeleteValue(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec");
                    RegistryHelper.WriteDword(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 1);
                    log(Localizer.T("Explorer-Standardeinstellungen wiederhergestellt.", "Explorer default settings restored."));
                    return true;
                }
            },

            // ==================== 7. EXPERT / RISK (3) ====================
            new()
            {
                Id = "hvci_vbs_off",
                Category = TweakCategory.Expert,
                Title = Localizer.T(
                    "Speicher-Integrität (HVCI) & VBS deaktivieren",
                    "Disable Memory Integrity (HVCI) & VBS"),
                ShortDescription = Localizer.T(
                    "⚠ ANTI-CHEAT WARNUNG: FACEIT AC & manche Vanguard-Setups verlangen HVCI AN!",
                    "⚠ ANTI-CHEAT WARNING: FACEIT AC & some Vanguard setups require HVCI ON!"),
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.UnsafeRisk,
                SafetyNote = Localizer.T(
                    "Senkt Windows-Kernel-Exploit-Schutz und kann FACEIT AC / Riot Vanguard blockieren!",
                    "Lowers Windows kernel exploit protection and can block FACEIT AC / Riot Vanguard!"),
                RequiresReboot = true,
                WhyOn = Localizer.T(
                    "Messbar 3–10 % mehr FPS (besonders 1%-Lows in CPU-limitierten Spielen), weil der Hypervisor-Overhead wegfällt.",
                    "Measurably 3-10% more FPS (especially 1% lows in CPU-bound games) by removing hypervisor overhead."),
                WhyOff = Localizer.T(
                    "Standardmäßig AUS lassen (= HVCI bleibt AN)! Schützt den Kernel vor Exploits und wird von FACEIT Anti-Cheat / Unternehmensrichtlinien vorausgesetzt.",
                    "Leave OFF by default (= HVCI stays ON)! Protects the kernel from exploits and is required by FACEIT Anti-Cheat / corporate policies."),
                TechnicalSummary = @"DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity\Enabled = 0 + EnableVirtualizationBasedSecurity = 0",
                CheckState = () =>
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") == 0 &&
                    RegistryHelper.ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity") == 0,
                Apply = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0);
                    log(Localizer.T("HVCI & VBS deaktiviert (Neustart erforderlich!).", "HVCI & VBS disabled (reboot required!)."));
                    return true;
                },
                Revert = log =>
                {
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1);
                    RegistryHelper.WriteDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 1);
                    log(Localizer.T("HVCI & VBS aktiviert (Neustart erforderlich!).", "HVCI & VBS enabled (reboot required!)."));
                    return true;
                }
            },
            new()
            {
                Id = "sysmain_off",
                Category = TweakCategory.Expert,
                Title = Localizer.T(
                    "SysMain (Superfetch) deaktivieren",
                    "Disable SysMain (Superfetch)"),
                ShortDescription = Localizer.T(
                    "Stoppt Hintergrund-Prefetching auf SSD/RAM.",
                    "Stops background prefetching to SSD/RAM."),
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Auf NVMe-SSDs meist unproblematisch, kann aber den Kaltstart großer Desktop-Apps etwas verlangsamen.",
                    "Usually fine on NVMe SSDs, though cold launch of large desktop apps may be slightly slower."),
                WhyOn = Localizer.T(
                    "Auf schnellen NVMe-SSDs kann das Abschalten unnötige Hintergrund-Lesezugriffe & RAM-Belegung reduzieren.",
                    "On fast NVMe SSDs, disabling it can reduce unnecessary background reads & RAM usage."),
                WhyOff = Localizer.T(
                    "Standardmäßig AN für schnelleren Kaltstart häufig genutzter Desktop-Programme.",
                    "ON by default for faster cold launch of frequently used desktop apps."),
                TechnicalSummary = "sc stop SysMain + sc config SysMain start= disabled",
                CheckState = () => IsServiceDisabled("SysMain"),
                Apply = log =>
                {
                    CommandRunner.Run("sc.exe", "stop SysMain", 10000);
                    CommandRunner.Run("sc.exe", "config SysMain start= disabled", 10000);
                    log(Localizer.T("SysMain deaktiviert.", "SysMain disabled."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("sc.exe", "config SysMain start= auto", 10000);
                    CommandRunner.Run("sc.exe", "start SysMain", 10000);
                    log(Localizer.T("SysMain wieder aktiviert.", "SysMain re-enabled."));
                    return true;
                }
            },
            new()
            {
                Id = "wsearch_off",
                Category = TweakCategory.Expert,
                Title = Localizer.T(
                    "Windows Search Indexer (WSearch) deaktivieren",
                    "Disable Windows Search Indexer (WSearch)"),
                ShortDescription = Localizer.T(
                    "Verhindert Hintergrund-Dateiindizierung, macht aber Explorer-Suche langsamer.",
                    "Stops background file indexing, but slows down Explorer search."),
                Recommendation = RecommendationLevel.ExpertWarning,
                Safety = SafetyLevel.Conditional,
                SafetyNote = Localizer.T(
                    "Macht Explorer-, Startmenü- und Outlook-Suche deutlich langsamer (Alltagskomfort-Einschränkung).",
                    "Makes Explorer, Start menu, and Outlook search noticeably slower (daily usability trade-off)."),
                WhyOn = Localizer.T(
                    "Eliminiert gelegentliche Disk-/CPU-Spikes durch Indizierung großer Ordner.",
                    "Eliminates occasional disk/CPU spikes from indexing large folders."),
                WhyOff = Localizer.T(
                    "Standardmäßig AN — die Startmenü-, Datei- und Outlook-Suche wird ohne Indexer spürbar langsamer.",
                    "ON by default — Start menu, file, and Outlook search get noticeably slower without the indexer."),
                TechnicalSummary = "sc stop WSearch + sc config WSearch start= disabled",
                CheckState = () => IsServiceDisabled("WSearch"),
                Apply = log =>
                {
                    CommandRunner.Run("sc.exe", "stop WSearch", 10000);
                    CommandRunner.Run("sc.exe", "config WSearch start= disabled", 10000);
                    log(Localizer.T("WSearch deaktiviert.", "WSearch disabled."));
                    return true;
                },
                Revert = log =>
                {
                    CommandRunner.Run("sc.exe", "config WSearch start= delayed-auto", 10000);
                    CommandRunner.Run("sc.exe", "start WSearch", 10000);
                    log(Localizer.T("WSearch wieder aktiviert.", "WSearch re-enabled."));
                    return true;
                }
            }
        ];
    }
}
