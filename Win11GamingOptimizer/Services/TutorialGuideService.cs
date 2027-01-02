namespace Win11GamingOptimizer.Services;

public sealed class TutorialStepItem
{
    public string StepNumber { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Steps { get; set; } = string.Empty;
    public string TargetNavTag { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = string.Empty;
}

public static class TutorialGuideService
{
    public static List<TutorialStepItem> GetCompleteGuide()
    {
        string openLbl = Localizer.T("Öffnen →", "Open ->");

        return
        [
            new TutorialStepItem
            {
                StepNumber = "01",
                Title = Localizer.T(
                    "Dashboard, Hardware-Profil & Optimization Score",
                    "Dashboard, Hardware Profile & Optimization Score"),
                Summary = Localizer.T(
                    "Der zentrale Startpunkt: erkennt deinen PC automatisch (Desktop/Laptop × Low/Mid/High) und berechnet den Score passend zu deinem Profil.",
                    "The main starting point: automatically detects your PC (Desktop/Laptop x Low/Mid/High) and scores tweaks against that profile."),
                Steps = Localizer.T(
                    "• Prüfe oben rechts dein erkanntes Profil (z. B. Desktop PC · Mid-Tier) und wähle bei Bedarf ein anderes.\n" +
                    "• Klicke auf 'Empfohlenes Preset laden' — es wird noch nichts sofort geändert, sondern erst in die Vorschau gelegt.\n" +
                    "• Nutze unten rechts 'Änderungen anwenden': Vorher erscheint immer eine exakte Liste aller Registry-/System-Ziele.\n" +
                    "• Der Score (0–1000) besteht aus 750 Punkten für Profil-Tweaks und 250 Punkten für 4 Basis-Checks (Win 11, RAM-Takt, Hz > 60, SSD ≥ 15 % frei).",
                    "• Check your detected profile (e.g. Desktop PC - Mid-Tier) and adjust it if needed.\n" +
                    "• Click 'Load Profile Preset' -- nothing changes immediately; toggles are queued first.\n" +
                    "• Click 'Apply Changes' at the bottom right to inspect every exact registry/command target before applying.\n" +
                    "• The score (0-1000) combines 750 pts from profile tweaks and 250 pts from 4 basic checks (Win 11, RAM speed, Hz > 60, SSD >= 15% free)."),
                TargetNavTag = "Dashboard",
                ActionLabel = openLbl
            },
            new TutorialStepItem
            {
                StepNumber = "02",
                Title = Localizer.T(
                    "Benchmark, F10-Ingame-Hotkey, Diagnose & PNG Share-Card",
                    "Benchmark, F10 In-Game Hotkey, Diagnosis & PNG Share-Card"),
                Summary = Localizer.T(
                    "Miss Vorher-/Nachher-Werte objektiv statt nach Bauchgefühl — komplett anti-cheat-sicher mit nativem System-Test und Intel PresentMon v2.6.1.",
                    "Measure before/after results objectively -- anti-cheat safe with a native system test and Intel PresentMon v2.6.1."),
                Steps = Localizer.T(
                    "• Starte zuerst im Reiter 'System-Test' eine Baseline (Timer-Jitter, CPU-Konstanz, Kernel-DPC/Interrupts, RAM).\n" +
                    "• Für Spiele: Im Reiter 'Ingame-FPS' den Prozess wählen (oder Auto) und per Button oder globalem Hotkey (Standard: F10) die Aufnahme EIN-/AUSschalten.\n" +
                    "• Nutze 'PNG Share-Card exportieren', um ein 1200×675-Ergebnisbild mit Vorher-/Nachher-Deltas zu speichern.\n" +
                    "• Der Reiter 'Diagnose' wertet alle Messungen automatisch aus und springt per Klick direkt zur passenden Lösung.",
                    "• Start with a baseline run in 'System Test' (timer jitter, CPU consistency, kernel DPC/interrupts, RAM).\n" +
                    "• For games: pick your process (or Auto) in 'In-Game FPS' and toggle capture ON/OFF using the button or global hotkey (default: F10).\n" +
                    "• Use 'Export PNG Share-Card' to save a 1200x675 summary card with before/after deltas.\n" +
                    "• 'Diagnosis' analyzes all readings automatically and links directly to the recommended fix."),
                TargetNavTag = "Benchmark:System",
                ActionLabel = openLbl
            },
            new TutorialStepItem
            {
                StepNumber = "03",
                Title = Localizer.T(
                    "Auto-Game-Mode & Auto-Digital-Vibrance (NVAPI)",
                    "Auto Game Mode & Auto Digital Vibrance (NVAPI)"),
                Summary = Localizer.T(
                    "Erkennt laufende Spiele anti-cheat-sicher über den Prozessnamen und schaltet automatisch Energieplan, Standby-RAM, NVIDIA App & Digital Vibrance um.",
                    "Detects running games safely by process name and automatically switches power plan, standby RAM, NVIDIA App, and Digital Vibrance."),
                Steps = Localizer.T(
                    "• Wähle Gaming- und Idle-/Eco-Energieplan und füge deine Spiele per Dropdown, Datei-Browser oder Schnell-Buttons hinzu.\n" +
                    "• Aktiviere optional 'Standby-RAM beim Spielstart leeren' und 'NVIDIA App & Overlay beim Spielstart komplett stoppen'.\n" +
                    "• Für Digital Vibrance (NVIDIA-GPUs): Desktop- und Gaming-Prozentwert per Slider wählen — per Klick in der Spieleliste stellst du auch eigene Werte pro Spiel ein.\n" +
                    "• Beim Beenden des Spiels (5 s Verzögerung) oder beim Schließen der App werden Energieplan und Desktop-Vibrance automatisch zurückgesetzt.",
                    "• Pick your gaming and idle/eco power plans, then add games via dropdown, file browser, or quick buttons.\n" +
                    "• Optionally enable standby RAM purge on launch and automatic NVIDIA App & Overlay pause.\n" +
                    "• For Digital Vibrance (NVIDIA GPUs): set desktop and gaming sliders -- click the badge on any watched game to cycle a per-game override.\n" +
                    "• When the game exits (5 s debounce) or the app closes, your idle plan and desktop vibrance restore automatically."),
                TargetNavTag = "GamingCore:AutoGame",
                ActionLabel = openLbl
            },
            new TutorialStepItem
            {
                StepNumber = "04",
                Title = Localizer.T(
                    "NVIDIA .nip (Mase Preset), Profile Inspector v3.0.2.1 & Gaming-Pause",
                    "NVIDIA .nip (Mase Preset), Profile Inspector v3.0.2.1 & Gaming Pause"),
                Summary = Localizer.T(
                    "Verwalte das eingebettete Mase Preset (new_global.nip), nutze den aktualisierten NVIDIA Profile Inspector v3.0.2.1 und pausiere die NVIDIA App für maximalen freien RAM.",
                    "Manage the embedded Mase Preset (new_global.nip), launch NVIDIA Profile Inspector v3.0.2.1, and pause the NVIDIA App to free background RAM."),
                Steps = Localizer.T(
                    "• Wähle Sync-Modus und FPS-Limit (Monitor FPS - 3 nur für G-SYNC-Monitore!). Jede Auswahl speichert automatisch; 'Anwenden' schreibt sie in den Treiber.\n" +
                    "• Die 'NVIDIA App Gaming-Pause' stoppt NvContainerLocalSystem & Overlay (~700 MB RAM) — NVDisplay.ContainerLocalSystem (Treiber, G-SYNC, Digital Vibrance) bleibt immer aktiv.\n" +
                    "• Über 'Profile Inspector öffnen' startest du die eingebettete SHA-256-geprüfte Version v3.0.2.1 mit aktuellen DLSS- & Driver-Definitionen.\n" +
                    "• Für saubere Treiber-Neuinstallationen findest du im Unterpunkt 'NVCleanstall' den kompletten 5-Schritte-Guide mit allen empfohlenen Haken.",
                    "• Choose Sync mode and FPS cap (Monitor FPS - 3 is only for G-Sync monitors). Choices auto-save; click 'Apply' to import into the driver.\n" +
                    "• 'NVIDIA App Gaming Pause' stops NvContainerLocalSystem & overlay (~700 MB RAM) while NVDisplay.ContainerLocalSystem (driver, G-SYNC, Digital Vibrance) stays active.\n" +
                    "• 'Open Profile Inspector' launches the embedded SHA-256-verified v3.0.2.1 release with updated DLSS and driver metadata.\n" +
                    "• Open the 'NVCleanstall' sub-tab for clean driver installs with the complete 5-step recommended checkbox guide."),
                TargetNavTag = "NvidiaGpu:Preset",
                ActionLabel = openLbl
            },
            new TutorialStepItem
            {
                StepNumber = "05",
                Title = Localizer.T(
                    "AMD Radeon Adrenalin & Ryzen / Dual-CCD X3D",
                    "AMD Radeon Adrenalin & Ryzen / Dual-CCD X3D"),
                Summary = Localizer.T(
                    "Sichere Empfehlungen für AMD-Grafikkarten und Ryzen-CPUs (inkl. Dual-CCD-X3D-Parking) ohne riskante Registry-Hacks.",
                    "Safe guidance for AMD GPUs and Ryzen CPUs (including dual-CCD X3D core parking) without risky registry hacks."),
                Steps = Localizer.T(
                    "• Prüfe die empfohlenen Adrenalin-Schalter (Anti-Lag, FreeSync-Cap Monitor-Hz − 3, Radeon Chill/Enhanced Sync).\n" +
                    "• Nutze 'AMD Shader-Cache leeren' nach Treiber-Updates bei Stuttern.\n" +
                    "• Auf Ryzen-X3D-CPUs (7900X3D/7950X3D/9900X3D/9950X3D) findest du die Checkliste für Chipsatztreiber, Game Mode und Xbox Game Bar.",
                    "• Review the recommended Adrenalin toggles (Anti-Lag, FreeSync cap Monitor Hz - 3, Chill/Enhanced Sync).\n" +
                    "• Use 'Clear AMD Shader Cache' after driver updates if games stutter.\n" +
                    "• On dual-CCD Ryzen X3D CPUs, follow the checklist for chipset drivers, Game Mode, and Xbox Game Bar."),
                TargetNavTag = "NvidiaGpu:AmdRadeon",
                ActionLabel = openLbl
            },
            new TutorialStepItem
            {
                StepNumber = "06",
                Title = Localizer.T(
                    "Powerplan-Manager & CPU / SSD",
                    "Power Plan Manager & CPU / SSD"),
                Summary = Localizer.T(
                    "Alle installierten Windows-Energiepläne an einem Ort: umschalten, eigene Pläne erstellen, .pow importieren/exportieren und CPU/NVMe-Optionen feinabstimmen.",
                    "All Windows power plans in one place: switch, create custom gaming plans, import/export .pow files, and tune CPU/NVMe options."),
                Steps = Localizer.T(
                    "• Erstelle per 1 Klick 'Mase Utility Gaming (Hybrid)' — automatisch auf Intel-Hybrid oder AMD-X3D abgestimmt.\n" +
                    "• Nutze auf dem Dashboard den Schnellschalter 'Energiesparen' ↔ 'Gaming' für den Alltag.\n" +
                    "• Eingebaute Windows-Standardpläne (z. B. Ausbalanciert) sind vor versehentlichem Löschen geschützt.",
                    "• Create 'Mase Utility Gaming (Hybrid)' in one click -- tuned for Intel Hybrid or AMD X3D CPUs.\n" +
                    "• Use the Dashboard quick switch between Power Saver and Gaming for everyday use.\n" +
                    "• Built-in Windows plans (like Balanced) are protected against accidental deletion."),
                TargetNavTag = "CpuPowerStorage:Plans",
                ActionLabel = openLbl
            },
            new TutorialStepItem
            {
                StepNumber = "07",
                Title = Localizer.T(
                    "RAM-Optimierung & Auto-ISLC (Wagnardsoft)",
                    "RAM Optimizer & Auto-ISLC (Wagnardsoft)"),
                Summary = Localizer.T(
                    "Live-Kernel-Speicheraufschlüsselung, nativer Standby-Cleaner (ohne schädliches EmptyWorkingSet), automatische Wagnardsoft-Werte und 0,5-ms-Timer-Resolution.",
                    "Live kernel memory breakdown, native standby cleaner (no harmful EmptyWorkingSet), auto Wagnardsoft defaults, and 0.5 ms timer resolution."),
                Steps = Localizer.T(
                    "• Die Schwellenwerte werden automatisch nach deinem RAM vorgefüllt: 16 GB → 1024 / 2048 MB, 32 GB → 2048 / 4096 MB, 64 GB+ → 4096 / 8192 MB (Timer 0,5 ms).\n" +
                    "• Klicke auf 'Auto (Wagnardsoft)', um eigene Werte jederzeit auf die erkannte Empfehlung zurückzusetzen.\n" +
                    "• Im Unterpunkt 'SYNEZ RAM-Check' siehst du 6 schnelle Prüfungen; 'Autostart' ist der größte dauerhafte RAM-Hebel.",
                    "• Thresholds are auto-filled for your RAM: 16 GB -> 1024 / 2048 MB, 32 GB -> 2048 / 4096 MB, 64 GB+ -> 4096 / 8192 MB (0.5 ms timer).\n" +
                    "• Click 'Auto (Wagnardsoft)' anytime to reset custom values back to your detected tier.\n" +
                    "• Check 'SYNEZ RAM Check' for 6 quick audits; trimming 'Startup' apps gives the biggest permanent RAM savings."),
                TargetNavTag = "RamOptimizer:LiveIslc",
                ActionLabel = openLbl
            },
            new TutorialStepItem
            {
                StepNumber = "08",
                Title = Localizer.T(
                    "Eingabe, Netzwerk, Debloat & Experten-Warnungen",
                    "Input, Network, Debloat & Expert Warnings"),
                Summary = Localizer.T(
                    "Alle 44 Tweaks tragen ein klares Sicherheits-Badge (SICHER / BEDINGT / RISIKO) und eine ausklappbare Erklärung ('Warum EIN / AUS?').",
                    "All 44 tweaks carry a clear safety label (SAFE / CONDITIONAL / RISK) plus an expandable explanation ('Why ON / OFF?')."),
                Steps = Localizer.T(
                    "• Aktiviere 'Nur 100 % sicher' auf dem Dashboard, wenn du maximale Stabilität ohne Kompromisse willst.\n" +
                    "• Im Reiter 'Debloat -> Apps' kannst du gezielt Windows-11-Apps entfernen (nichts wird ungefragt gelöscht).\n" +
                    "• Experten-Tweaks (z. B. HVCI/VBS aus oder GPU KBoost) sind standardmäßig AUS und zeigen vorab eine Anti-Cheat-/Risiko-Warnung.",
                    "• Use '100% Safe Only' on the Dashboard for maximum stability without trade-offs.\n" +
                    "• Remove unwanted Windows 11 apps selectively under 'Debloat -> Apps' (nothing is removed silently).\n" +
                    "• Expert tweaks (like HVCI/VBS off or GPU KBoost) stay OFF by default and warn about anti-cheat and power risks."),
                TargetNavTag = "Debloat:Tweaks",
                ActionLabel = openLbl
            },
            new TutorialStepItem
            {
                StepNumber = "09",
                Title = Localizer.T(
                    "Sicherheit, Zeitreise (Snapshots), Profile & System-Tray",
                    "Safety, Time Travel (Snapshots), Profiles & System Tray"),
                Summary = Localizer.T(
                    "Jede Änderung ist über automatische Vorher-Snapshots, Registry-Backups und portable .maseprofile-Dateien absicherbar.",
                    "Every change can be rolled back through automatic pre-change snapshots, registry backups, and portable .maseprofile exports."),
                Steps = Localizer.T(
                    "• Alle Daten, Snapshots & Benchmarks liegen in %LOCALAPPDATA%\\Win11GamingOptimizer\\; .reg-Backups in ...\\Backups\\; Logs in ...\\logs\\.\n" +
                    "• Vor größeren Änderungen wird automatisch ein Snapshot in 'Zeitreise (Snapshots)' angelegt — Wiederherstellen zeigt vorab eine exakte Diff-Vorschau. Für Windows-Systempunkte starte rstrui.exe.\n" +
                    "• Über 'Einstellungen -> System-Tray & Autostart' läuft Mase Utility unauffällig neben der Uhr (ideal für Auto-Game-Mode & F10-Hotkey).",
                    "• All data, snapshots, and benchmarks live in %LOCALAPPDATA%\\Win11GamingOptimizer\\; .reg backups in ...\\Backups\\; logs in ...\\logs\\.\n" +
                    "• Automatic snapshots are saved under 'Time Travel (Snapshots)' before changes -- restoring shows a full diff preview first. Use rstrui.exe for Windows restore points.\n" +
                    "• Enable 'System Tray & Startup' in Settings so Mase Utility runs quietly by the clock (ideal for Auto Game Mode and the F10 hotkey)."),
                TargetNavTag = "Logs:Snapshots",
                ActionLabel = openLbl
            }
        ];
    }
}

