# Mase Utility (`v0.9.1-alpha`)

> **Hinweis / Alpha:** Dieses Tool befindet sich aktuell in der Testphase. Erstelle vor größeren Systemänderungen einen Windows-Wiederherstellungspunkt oder ein Registry-Backup direkt im Dashboard.

**Mase Utility** ist eine eigenständige **Windows 11 (24H2 / 25H2)** Gaming- & Stabilitäts-Optimierungs-App in **C# / .NET 8 (WPF)** mit Stealth-Design (**Dark & White Mode**).

## Features

- **42 umkehrbare Windows-11-Tweaks** in 8 Kategorien — jeder Schalter mit 3-stufiger Sicherheitsbewertung (`SICHER`, `BEDINGT SICHER`, `UNSICHER / RISIKO`), Erklärung „Warum EIN / AUS?“ und direkter Zurücksetzung auf Windows-Standard.
- **6 Hardware-Profile & profilabhängiger Optimization Score:** Automatische Erkennung von **Desktop PC vs. Laptop** sowie **Low-End / Mid-Tier / High-End** inkl. Live-Diff-Vorschau und transparenter Punkte-Aufschlüsselung (`Tweaks: X/750 · Hardware: Y/250`).
- **NVIDIA GPU & Treiber:** Eingebettetes `new_global.nip` (`Mase Preset`) mit offenen Modus-Buttons (inkl. *Monitor FPS - 3 (only for G-Sync monitors)*), automatischer Persistenz, **NVIDIA Profile Inspector**, **NVCleanstall 1.19.0** und Treiber-Empfehlungen.
- **RAM-Optimierung:** Live-Kernel-Speicheraufteilung, nativer **ISLC Standby-List-Cleaner** (ohne riskantes Working-Set-Leeren), **SYNEZ 6-Punkte-RAM-Check**, Top-RAM-Verbraucher (mit Prozessschutz) und Task-Manager-kompatibler **Autostart-Manager**.
- **Windows Powerplan-Manager:** Alle installierten Pläne anzeigen, aktivieren, als `.pow` exportieren/importieren, eigene Pläne sicher löschen und einen maßgeschneiderten Gaming-Plan (Intel Hybrid / AMD X3D-bewusst) erstellen.
- **Portable Profile (`.maseprofile`):** Alle 42 Tweak-Schalter, NVIDIA-`.nip`-Optionen, Hardware-Basis, ISLC-Werte und Stealth-Darstellung exportieren, teilen und auf anderen PCs mit automatischen Sicherheitswarnungen (`< 16 GB RAM`, `Laptop`, `Experten-Risiko`) importieren.
- **Schnellstart-Cache:** Sitzungsbasierter Boot-Session-Cache für sofortiges erneutes Öffnen ohne wiederholten Vollscan (aktualisiert sich automatisch nach Neustart, Änderungen oder über *Status neu scannen*).
- **GitHub Releases Auto-Update:** Prüft `/releases/latest`, zeigt das Changelog im Modal an und verifiziert Downloads über `SHA256SUMS.txt`.

## Selbst bauen (Standalone Single-File `.exe`)

Voraussetzung: **.NET 8 SDK** (Windows x64).

```powershell
dotnet publish "Win11GamingOptimizer\Win11GamingOptimizer.csproj" `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o "publish"
```

Die fertige Datei liegt danach unter `publish\MaseUtility.exe`.

### Read-only Selbsttests

```powershell
.\publish\MaseUtility.exe --self-test
.\publish\MaseUtility.exe --ui-smoke-test
```

Beide Tests nehmen **keine** Systemänderungen vor und speichern ihre Reports unter `%LOCALAPPDATA%\Win11GamingOptimizer\`.

## GitHub Release & Auto-Update Checkliste

1. **SHA-256-Prüfsumme erzeugen:**
   ```powershell
   $h = (Get-FileHash ".\publish\MaseUtility.exe" -Algorithm SHA256).Hash.ToLower()
   "$h  MaseUtility.exe" | Set-Content ".\publish\SHA256SUMS.txt" -Encoding ascii
   ```
2. Auf GitHub unter **Releases → Create a new release** ein Tag anlegen (z. B. `v0.9.1-alpha`).
3. `publish\MaseUtility.exe` und `publish\SHA256SUMS.txt` als Assets hochladen.
4. **„Set as the latest release“** aktiviert lassen (**nicht** als *Pre-release* markieren, da der Auto-Updater `/releases/latest` abfragt).
5. In **Mase Utility → Protokoll, Backup & Updates** das Repo als `owner/repo` eintragen und speichern.

