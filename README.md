# Mase Utility

Mase Utility is a Windows 11 (24H2 / 25H2) desktop app for gaming and stability tuning, built with C# and .NET 8 (WPF). It runs in German and English and supports both a normal installer and a portable single-file build.

> First stable beta (`v1.0.0-beta.1`): back up your registry or create a restore point before applying changes.

## What it does

- **Simple Mode vs. Pro Mode:** first-time users start in a calm Quick Start view (3 menu items instead of 10) with one-click safe-only optimization, automatic backup preview, Undo/Restore, and 3 everyday quick cards (Power Mode, NVIDIA App Pause / AMD Guide, Auto Game Mode). Switch to Pro Mode anytime in the top-left sidebar for all 10 tabs and 44 tweaks.
- **44 reversible tweaks** grouped into Gaming & Display (including a `Win32PrioritySeparation` profile selector), NVIDIA GPU, CPU/Power/Storage, RAM, Input & Audio, Network, Debloat, and Expert. Each switch shows a safety label (`Safe`, `Conditional`, `Risk`), explains why to turn it on or off, opens a change preview listing the exact registry/command targets before applying, runs a **Verify-after-Apply** re-check immediately after writing, and reverts back to Windows defaults.
- **Benchmark & Diagnosis:** native ~10-second before/after system test (1 ms gaming timer jitter, CPU consistency pinned to core 0, kernel DPC/interrupts via `NtQuerySystemInformation`, RAM, top background processes), anti-cheat-safe Intel PresentMon v2.6.1 in-game FPS/frametime capture with manual ON/OFF control and global `F10` hotkey, dual frametime graph, `1200x675` PNG share-card export, and automatic bottleneck diagnosis.
- **Auto Game Mode (per game):** anti-cheat-safe process watcher with local read-only **Steam / Epic / Riot game detection** that switches between your idle/eco and gaming power plans automatically (with optional standby RAM purge on launch, 5 s exit debounce, automatic NVIDIA App pause/restart, and per-game **Auto Digital Vibrance** via `nvapi64.dll` with 0 MB overlay).
- **NVIDIA App Gaming Pause:** stops `NvContainerLocalSystem` (startup set to Manual) and overlay processes from the NVIDIA tab, System Tray, or Auto Game Mode to free background RAM, while leaving `NVDisplay.ContainerLocalSystem` (driver, G-SYNC, Digital Vibrance) running.
- **System Tray, Autostart, Guide & Onboarding:** native Win32 tray icon (`Shell_NotifyIconW`) with quick actions, admin-safe Task Scheduler autostart (`--minimized`), close-to-tray confirmation prompt, a single-step-start 3-page onboarding wizard (with beta badge, start order, exact save locations, and 1-click backup buttons), and a top-level **Guide / Tutorial** tab right below Dashboard / Quick Start covering all 9 chapters.
- **One-Click Time Travel (Snapshots):** stores automatic (pre-change) and manual snapshots of all tweaks, active power plan, `Win32PrioritySeparation`, and NVIDIA `.nip` settings with a full preview before restoring.
- **Hardware profiles and score:** detects Desktop vs. Laptop and Low-End / Mid-Tier / High-End hardware. The optimization score (0-1000) measures the tweaks recommended for the selected profile (750 points) plus four basic checks (250 points: Windows 11, RAM speed, refresh rate > 60 Hz, SSD free space >= 15%).
- **GPU & driver tools (NVIDIA + AMD):** embedded `new_global.nip` preset with open mode buttons (including `Monitor FPS - 3 (only for G-Sync monitors)`), NVIDIA Profile Inspector `v3.0.2.1`, NVCleanstall 1.19.0 with a 5-step checkbox guide, driver notes, plus an AMD Radeon Adrenalin & Ryzen / dual-CCD X3D checklist with shader cache cleanup.
- **RAM tools:** live kernel memory breakdown, native standby list cleaner (`MemoryPurgeStandbyList` — does not empty working sets) with auto-detected Wagnardsoft thresholds (`16/32/64+ GB`), its own background 10s timer that keeps running while minimized to System Tray, and `0.5 ms` timer resolution, 6-point RAM check, top RAM processes with protected-process guards, and a Task-Manager-compatible startup manager.
- **Power plan manager:** lists installed plans, switches plans, imports/exports `.pow` files, deletes custom plans, and creates a custom gaming plan tuned for Intel Hybrid or AMD X3D CPUs.
- **Portable profiles (`.maseprofile`):** export all tweak states, NVIDIA options, RAM cleaner thresholds, and appearance mode as plain JSON and import them on another PC with safety warnings for low RAM, laptops, and expert tweaks.
- **Boot-session scan cache:** caches the initial hardware/tweak scan for the current Windows session so reopening the app skips full rescans until you reboot, change settings, or click **Rescan**.
- **Quick Search (`Ctrl+K`) & Beta Diagnosis:** instant search overlay across all tweaks, tabs, tools, and guide chapters, plus a one-click anonymized diagnosis report export (username, profile path, and PC name redacted) and GitHub issue shortcut.
- **Themes and language:** Stealth Dark and Stealth White modes, plus German and English UI (switchable in the installer and inside the app).

## Install

Download the latest build from [Releases](https://github.com/dzpsy/MaseUtility/releases/latest):

- **Installer (recommended):** `MaseUtility-Setup-<version>.exe`  
  Installs to `Program Files\Mase Utility`, lets you pick German or English during setup, adds a Start menu entry (optional desktop shortcut), and registers a normal uninstaller in Windows Settings. In-app updates download the new setup file, verify its SHA-256 against `SHA256SUMS.txt`, and run it silently. User settings under `%LOCALAPPDATA%\Win11GamingOptimizer` are kept when uninstalling.
- **Portable:** `MaseUtility.exe`  
  Single self-contained executable (no .NET runtime needed). In-app updates replace the file in place after checking `SHA256SUMS.txt`.

### SmartScreen / "potentially dangerous file" warning

Builds are not code-signed yet, so browsers and Windows SmartScreen may show a warning ("potentially dangerous file" / "Windows protected your PC" / "Unknown publisher") until a release builds download reputation.

- Every release includes `SHA256SUMS.txt` so you can verify the exact file hash locally (`Get-FileHash <file> -Algorithm SHA256`).
- All pushes to `main` are built and audited transparently via GitHub Actions (`.github/workflows/ci.yml`), which also prepares the project for open-source code signing (e.g. SignPath Foundation).
- Once verified, click **More info -> Run anyway** in SmartScreen.

## Safety notes

- The app asks for administrator rights because Windows power, registry, and driver settings require them.
- Expert tweaks (such as disabling HVCI/VBS or GPU dynamic P-states) are off by default and show a confirmation prompt because they can break anti-cheat software (FACEIT, Riot Vanguard) or hurt power draw.
- A registry backup is created before tweaks are applied.
- Read-only diagnostics (`--self-test` and `--ui-smoke-test`) never modify system settings or make network requests.

## Build from source

Requirements: Windows 10/11 x64, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), and [Inno Setup 6](https://jrsoftware.org/isinfo.php) (only needed to build the installer).

Build both the portable EXE, the setup EXE, and `SHA256SUMS.txt`:

```powershell
.\build\build-release.ps1 -Version "1.0.0-beta.1"
```

Portable EXE only:

```powershell
dotnet publish "Win11GamingOptimizer\Win11GamingOptimizer.csproj" `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o "publish"
```

Run the read-only checks:

```powershell
.\publish\MaseUtility.exe --self-test
.\publish\MaseUtility.exe --ui-smoke-test
```

Reports are written to `%LOCALAPPDATA%\Win11GamingOptimizer\`.

## Publishing a release

Upload the assets in this order so older `v0.9.x` portable updaters keep working:

1. `MaseUtility.exe`
2. `MaseUtility-Setup-<version>.exe`
3. `SHA256SUMS.txt`

Keep **Set as the latest release** enabled (do not mark as pre-release), since the updater queries `/releases/latest`.

## License & Credits

Copyright (c) 2026-2027 **dzpsy**. Released under the [MIT License](LICENSE).

Third-party tools remain under their respective licenses:
- **NVIDIA Profile Inspector v3.0.2.1** — Orbmu2k (MIT License)
- **NVCleanstall 1.19.0** — TechPowerUp
- **Intel PresentMon v2.6.1** — Intel Corporation (MIT License)
- **Wagnardsoft ISLC recommended thresholds** — referenced from Wagnardsoft forums
