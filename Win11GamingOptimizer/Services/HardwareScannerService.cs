using System.IO;
using System.Management;
using System.ServiceProcess;
using Microsoft.Win32;
using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class HardwareScannerService
{
    public static HardwareInfo Scan(Action<string>? log = null)
    {
        var info = new HardwareInfo();

        // OS Info
        try
        {
            info.OsCaption = RegistryHelper.ReadString(
                RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion",
                "ProductName") ?? "Windows";
            var displayVersion = RegistryHelper.ReadString(
                RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion",
                "DisplayVersion") ?? "";
            var buildStr = RegistryHelper.ReadString(
                RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion",
                "CurrentBuildNumber") ?? "0";
            int.TryParse(buildStr, out var build);
            info.OsBuild = build;
            info.IsWindows11 = build >= 22000;
            if (info.IsWindows11)
            {
                info.OsCaption = info.OsCaption.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
            }
            if (!string.IsNullOrWhiteSpace(displayVersion))
            {
                info.OsCaption = $"{info.OsCaption} {displayVersion}";
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"OS-Scan Warnung: {ex.Message}");
        }

        // CPU Info
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, NumberOfCores FROM Win32_Processor");
            foreach (ManagementObject obj in searcher.Get())
            {
                info.CpuName = obj["Name"]?.ToString()?.Trim() ?? "Unbekannt";
                info.CpuCores = Convert.ToInt32(obj["NumberOfCores"] ?? 0);
                break;
            }
            info.IsAmdX3D = info.CpuName.Contains("X3D", StringComparison.OrdinalIgnoreCase);
            info.IsIntelHybrid =
                info.CpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase) &&
                (info.CpuName.Contains("Core(TM) Ultra", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i3-12", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i5-12", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i7-12", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i9-12", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i3-13", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i5-13", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i7-13", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i9-13", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i5-14", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i7-14", StringComparison.OrdinalIgnoreCase) ||
                 info.CpuName.Contains("i9-14", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            log?.Invoke($"CPU-Scan Warnung: {ex.Message}");
        }

        // AMD 3D V-Cache Service
        try
        {
            using var sc = new ServiceController("amd3dvcache");
            info.Amd3dVCacheServiceRunning = sc.Status == ServiceControllerStatus.Running;
        }
        catch
        {
            info.Amd3dVCacheServiceRunning = false;
        }

        // GPU Info
        try
        {
            var gpus = new List<string>();
            string firstDriverVer = "";
            string firstDriverDate = "";
            using var searcher = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, DriverVersion, DriverDate FROM Win32_VideoController");
            foreach (ManagementObject obj in searcher.Get())
            {
                var name = obj["Name"]?.ToString()?.Trim() ?? "";
                var pnp = obj["PNPDeviceID"]?.ToString() ?? "";
                var rawVer = obj["DriverVersion"]?.ToString()?.Trim() ?? "";
                var rawDate = obj["DriverDate"]?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(name))
                {
                    gpus.Add(name);
                    if (string.IsNullOrEmpty(firstDriverVer))
                    {
                        firstDriverVer = rawVer;
                        firstDriverDate = rawDate;
                    }
                }
                if (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                    pnp.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase))
                {
                    info.IsNvidia = true;
                    info.GpuName = name;
                    info.GpuDriverVersion = FormatNvidiaDriverVersion(rawVer);
                    info.GpuDriverDate = FormatWmiDate(rawDate);
                }
            }
            if (string.IsNullOrWhiteSpace(info.GpuName) || info.GpuName == "Unbekannt")
            {
                info.GpuName = gpus.FirstOrDefault() ?? "Unbekannt";
                info.GpuDriverVersion = string.IsNullOrWhiteSpace(firstDriverVer) ? "Unbekannt" : firstDriverVer;
                info.GpuDriverDate = FormatWmiDate(firstDriverDate);
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"GPU-Scan Warnung: {ex.Message}");
        }

        // Mainboard & BIOS Info
        try
        {
            using var bb = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
            foreach (ManagementObject obj in bb.Get())
            {
                var mfg = obj["Manufacturer"]?.ToString()?.Trim() ?? "";
                var prod = obj["Product"]?.ToString()?.Trim() ?? "";
                info.MotherboardInfo = $"{mfg} {prod}".Trim();
                break;
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"Mainboard-Scan Warnung: {ex.Message}");
        }

        try
        {
            using var bios = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS");
            foreach (ManagementObject obj in bios.Get())
            {
                info.BiosVersion = obj["SMBIOSBIOSVersion"]?.ToString()?.Trim() ?? "Unbekannt";
                break;
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"BIOS-Scan Warnung: {ex.Message}");
        }

        // RAM Info
        try
        {
            long totalBytes = 0;
            int minConfiguredSpeed = int.MaxValue;
            int smbiosType = 0;
            using var searcher = new ManagementObjectSearcher("SELECT Capacity, ConfiguredClockSpeed, Speed, SMBIOSMemoryType FROM Win32_PhysicalMemory");
            foreach (ManagementObject obj in searcher.Get())
            {
                if (obj["Capacity"] != null)
                {
                    totalBytes += Convert.ToInt64(obj["Capacity"]);
                }
                var cfgSpeed = obj["ConfiguredClockSpeed"] != null ? Convert.ToInt32(obj["ConfiguredClockSpeed"]) : 0;
                var speed = obj["Speed"] != null ? Convert.ToInt32(obj["Speed"]) : 0;
                var eff = cfgSpeed > 0 ? cfgSpeed : speed;
                if (eff > 0 && eff < minConfiguredSpeed)
                {
                    minConfiguredSpeed = eff;
                }
                if (obj["SMBIOSMemoryType"] != null && smbiosType == 0)
                {
                    smbiosType = Convert.ToInt32(obj["SMBIOSMemoryType"]);
                }
            }

            info.RamTotalGb = Math.Round(totalBytes / (1024d * 1024d * 1024d), 1);
            info.RamSpeedMt = minConfiguredSpeed == int.MaxValue ? 0 : minConfiguredSpeed;
            info.RamTypeHint = smbiosType switch
            {
                34 => "DDR5",
                26 => "DDR4",
                _ => info.RamSpeedMt >= 4000 ? "DDR5" : (info.RamSpeedMt > 0 ? "DDR4" : "RAM")
            };

            if (info.RamSpeedMt > 0)
            {
                if (info.RamTypeHint == "DDR5" && info.RamSpeedMt < 5000)
                    info.IsRamSpeedLowWarning = true;
                else if (info.RamTypeHint == "DDR4" && info.RamSpeedMt < 2666)
                    info.IsRamSpeedLowWarning = true;
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"RAM-Scan Warnung: {ex.Message}");
        }

        // Monitor Hz
        var (w, h, hz) = Win32Native.GetPrimaryDisplayMode();
        info.MonitorWidth = w;
        info.MonitorHeight = h;
        info.MonitorRefreshHz = hz;
        info.Is60HzWarning = hz > 0 && hz <= 60;

        // System Drive Free Space
        try
        {
            var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            var drive = new DriveInfo(sysRoot);
            if (drive.IsReady && drive.TotalSize > 0)
            {
                info.SystemDriveTotalGb = Math.Round(drive.TotalSize / (1024d * 1024d * 1024d), 1);
                info.SystemDriveFreeGb = Math.Round(drive.AvailableFreeSpace / (1024d * 1024d * 1024d), 1);
                info.SystemDriveFreePercent = Math.Round((drive.AvailableFreeSpace * 100d) / drive.TotalSize, 1);
                info.IsSsdFullWarning = info.SystemDriveFreePercent < 15.0;
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"SSD-Scan Warnung: {ex.Message}");
        }

        // Battery / Laptop detection
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_Battery");
            info.IsLaptop = searcher.Get().Count > 0;
        }
        catch
        {
            info.IsLaptop = false;
        }

        // Active Power Plan
        try
        {
            var res = CommandRunner.Run("powercfg.exe", "/getactivescheme", 10000);
            if (res.Success && !string.IsNullOrWhiteSpace(res.StdOut))
            {
                var start = res.StdOut.IndexOf('(');
                var end = res.StdOut.LastIndexOf(')');
                if (start >= 0 && end > start)
                {
                    info.ActivePowerPlanName = res.StdOut[(start + 1)..end].Trim();
                }
                else
                {
                    info.ActivePowerPlanName = res.StdOut.Trim();
                }
            }
        }
        catch { }

        // HAGS & HVCI
        info.HagsEnabled = RegistryHelper.ReadDword(
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers",
            "HwSchMode") == 2;
        info.HvciEnabled = RegistryHelper.ReadDword(
            RegistryHive.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity",
            "Enabled") == 1;

        // ReBAR hint via registry (EnableResizableBar / large BAR hint)
        info.ReBarDetectedHint = DetectReBarHint();

        // Read-only BitLocker / Device Encryption check on system drive
        DetectBitLockerStatus(info, log);

        // GPU-generation-aware DLSS preset advice (Krounder 2026 recommendations)
        info.DlssPresetAdvice = BuildDlssPresetAdvice(info);

        // Classify FormFactor (Desktop vs Laptop) & Performance Tier (Low-End / Mid-Tier / High-End)
        info.DetectedFormFactor = info.IsLaptop ? DeviceFormFactor.Laptop : DeviceFormFactor.Desktop;
        info.DetectedTier = HardwarePresetService.DetectTier(info);

        // Game folders & Defender exclusions
        info.DetectedGameFolders = ScanGameFolders();

        // Build Health Warnings
        BuildHealthChecks(info);

        return info;
    }

    private static string FormatNvidiaDriverVersion(string rawVersion)
    {
        if (string.IsNullOrWhiteSpace(rawVersion)) return "Unbekannt";
        var parts = rawVersion.Split('.');
        if (parts.Length == 4 && parts[2].Length >= 1 && parts[3].Length == 4 &&
            parts[2].All(char.IsDigit) && parts[3].All(char.IsDigit))
        {
            return $"{parts[2][^1]}{parts[3][..2]}.{parts[3][2..]}";
        }
        return rawVersion;
    }

    private static string FormatWmiDate(string rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate) || rawDate.Length < 8) return "";
        var y = rawDate[..4];
        var m = rawDate[4..6];
        var d = rawDate[6..8];
        if (y.All(char.IsDigit) && m.All(char.IsDigit) && d.All(char.IsDigit))
        {
            return $"{d}.{m}.{y}";
        }
        return rawDate;
    }

    private static void DetectBitLockerStatus(HardwareInfo info, Action<string>? log)
    {
        try
        {
            var sysDrive = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:").TrimEnd('\\');
            var scope = new ManagementScope(@"\\.\root\CIMV2\Security\MicrosoftVolumeEncryption");
            scope.Connect();
            using var searcher = new ManagementObjectSearcher(
                scope,
                new ObjectQuery($"SELECT ProtectionStatus, ConversionStatus FROM Win32_EncryptableVolume WHERE DriveLetter = '{sysDrive}'"));

            foreach (ManagementObject obj in searcher.Get())
            {
                var prot = Convert.ToInt32(obj["ProtectionStatus"] ?? 0);
                var conv = Convert.ToInt32(obj["ConversionStatus"] ?? 0);
                bool encrypted = prot == 1 || conv == 1;
                info.BitLockerEnabled = encrypted;
                info.BitLockerStatusText = encrypted ? "Aktiviert (Verschlüsselt)" : "Deaktiviert";
                return;
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"BitLocker WMI-Check Hinweis: {ex.Message}");
        }

        try
        {
            var sysDrive = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:").TrimEnd('\\');
            var res = CommandRunner.Run("manage-bde.exe", $"-status {sysDrive}", 10000);
            if (res.Success && !string.IsNullOrWhiteSpace(res.StdOut))
            {
                bool encrypted = res.StdOut.Contains("Protection On", StringComparison.OrdinalIgnoreCase)
                              || res.StdOut.Contains("Schutz aktiviert", StringComparison.OrdinalIgnoreCase)
                              || res.StdOut.Contains("Fully Encrypted", StringComparison.OrdinalIgnoreCase)
                              || res.StdOut.Contains("Vollständig verschlüsselt", StringComparison.OrdinalIgnoreCase);
                info.BitLockerEnabled = encrypted;
                info.BitLockerStatusText = encrypted ? "Aktiviert (Verschlüsselt)" : "Deaktiviert";
                return;
            }
        }
        catch { }

        info.BitLockerEnabled = null;
        info.BitLockerStatusText = "Unbekannt / Home";
    }

    private static string BuildDlssPresetAdvice(HardwareInfo info)
    {
        if (!info.IsNvidia)
            return "Keine NVIDIA-GPU erkannt — DLSS-Overrides gelten nur für RTX-Karten.";

        if (info.GpuName.Contains("RTX 20", StringComparison.OrdinalIgnoreCase) ||
            info.GpuName.Contains("RTX 30", StringComparison.OrdinalIgnoreCase))
        {
            return "RTX 20/30 erkannt: DLSS Preset K empfohlen (neuere Transformer-Modelle kosten dort teils zu viele FPS).";
        }

        if (info.GpuName.Contains("RTX 40", StringComparison.OrdinalIgnoreCase) ||
            info.GpuName.Contains("RTX 50", StringComparison.OrdinalIgnoreCase))
        {
            return "RTX 40/50 erkannt: Neueste DLSS-Super-Resolution- & Frame-Gen-Modelle empfohlen.";
        }

        return "NVIDIA-GPU erkannt: In-Game DLSS/Reflex bevorzugen; Preset nach Generation wählen.";
    }

    private static bool DetectReBarHint()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var classKey = baseKey.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", false);
            if (classKey == null) return false;

            foreach (var sub in classKey.GetSubKeyNames())
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                using var sk = classKey.OpenSubKey(sub, false);
                var provider = sk?.GetValue("ProviderName")?.ToString() ?? "";
                if (!provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) continue;
                var val = sk?.GetValue("RmResizableBar");
                if (val is int i && i == 1) return true;
                var memSize = sk?.GetValue("HardwareInformation.qwMemorySize");
                if (memSize is long qw && qw > 0)
                {
                    // Not definitive, just keep scanning
                }
            }

            // Fallback: check PCIe memory ranges for GPU > 256MB? Use WMI VideoController AdapterRAM vs large BAR via Win32_DeviceMemoryAddress
            using var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_PnPAllocatedResource");
            // Keep fast & read-only without expensive WMI join
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static List<DefenderExclusionItem> ScanGameFolders()
    {
        var candidates = new List<(string Label, string RelativePath)>
        {
            ("Steam", @"Program Files (x86)\Steam\steamapps\common"),
            ("Steam Library", @"SteamLibrary\steamapps\common"),
            ("Steam", @"Steam\steamapps\common"),
            ("Steam Library", @"Games\SteamLibrary\steamapps\common"),
            ("Epic Games", @"Program Files\Epic Games"),
            ("Epic Games", @"Epic Games"),
            ("Riot Games", @"Riot Games"),
            ("Battle.net", @"Program Files (x86)\Battle.net"),
            ("EA Games", @"Program Files\EA Games"),
            ("EA Games", @"EA Games"),
            ("Ubisoft Games", @"Program Files (x86)\Ubisoft\Ubisoft Game Launcher\games"),
            ("Xbox Games", @"XboxGames"),
            ("Games", @"Games")
        };

        var currentExclusions = GetCurrentDefenderExclusions();
        var found = new List<DefenderExclusionItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            foreach (var (label, rel) in candidates)
            {
                var full = Path.Combine(drive.RootDirectory.FullName, rel);
                if (Directory.Exists(full) && seen.Add(full))
                {
                    var isExcl = currentExclusions.Contains(full);
                    found.Add(new DefenderExclusionItem
                    {
                        Label = $"{label} ({drive.Name.TrimEnd('\\')})",
                        Path = full,
                        IsExcluded = isExcl,
                        IsSelected = true
                    });
                }
            }
        }

        return found;
    }

    public static HashSet<string> GetCurrentDefenderExclusions()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var res = CommandRunner.RunPowerShell(
            "(Get-MpPreference -ErrorAction SilentlyContinue).ExclusionPath | ForEach-Object { $_ }",
            15000);
        if (res.Success && !string.IsNullOrWhiteSpace(res.StdOut))
        {
            foreach (var line in res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                set.Add(line.TrimEnd('\\'));
                set.Add(line);
            }
        }
        return set;
    }

    private static void BuildHealthChecks(HardwareInfo info)
    {
        var checks = info.HealthWarnings;

        checks.Add(new HealthCheckItem
        {
            Title = "Betriebssystem",
            Value = $"{info.OsCaption} (Build {info.OsBuild})",
            Detail = info.IsWindows11
                ? "Kompatibel mit allen Windows-11-Gaming-Optimierungen."
                : "Kein Windows 11 erkannt — einige 24H2/25H2-Tweaks sind speziell für Windows 11 gedacht.",
            Severity = info.IsWindows11 ? HealthSeverity.Ok : HealthSeverity.Warning
        });

        checks.Add(new HealthCheckItem
        {
            Title = "RAM-Takt (XMP / EXPO)",
            Value = info.RamSpeedMt > 0 ? $"{info.RamTotalGb:0.#} GB {info.RamTypeHint} @ {info.RamSpeedMt} MT/s" : $"{info.RamTotalGb:0.#} GB RAM",
            Detail = info.IsRamSpeedLowWarning
                ? $"Achtung: {info.RamTypeHint} läuft nur mit {info.RamSpeedMt} MT/s! Im BIOS XMP/EXPO aktivieren kann 15–25 % mehr FPS bringen."
                : info.RamTotalGb >= 32
                    ? "RAM-Takt OK. Mit ≥32 GB ist Memory-Compression optional abschaltbar."
                    : "RAM-Takt OK. Bei <32 GB RAM sollte Memory-Compression aktiv bleiben.",
            Severity = info.IsRamSpeedLowWarning ? HealthSeverity.Warning : HealthSeverity.Ok
        });

        checks.Add(new HealthCheckItem
        {
            Title = "Monitor-Bildwiederholrate",
            Value = $"{info.MonitorWidth}×{info.MonitorHeight} @ {info.MonitorRefreshHz} Hz",
            Detail = info.Is60HzWarning
                ? "Monitor läuft auf ≤60 Hz! Falls dein Monitor 144/240/280 Hz kann, unter Anzeige → Erweiterte Anzeige hochstellen."
                : $"Optimal erkannt. Auto-FPS-Limit für G-Sync+Reflex wäre {Math.Max(60, info.MonitorRefreshHz - 3)} FPS.",
            Severity = info.Is60HzWarning ? HealthSeverity.Warning : HealthSeverity.Ok
        });

        checks.Add(new HealthCheckItem
        {
            Title = "Systemlaufwerk (SSD-Puffer)",
            Value = $"{info.SystemDriveFreeGb:0.#} GB frei ({info.SystemDriveFreePercent:0.#}%)",
            Detail = info.IsSsdFullWarning
                ? "Unter 15 % frei! Volle NVMe-SSDs verlieren SLC-Cache-Leistung und erzeugen Nachladeruckler."
                : "Genügend freier Speicher für stabilen NVMe-SLC-Cache.",
            Severity = info.IsSsdFullWarning ? HealthSeverity.Warning : HealthSeverity.Ok
        });

        var cpuDetail = info.IsAmdX3D
            ? $"AMD X3D erkannt{(info.Amd3dVCacheServiceRunning ? " (3D V-Cache Dienst aktiv)" : " (3D V-Cache Dienst prüfen!)")}. Unbedingt Balanced-Powerplan behalten!"
            : info.IsIntelHybrid
                ? "Intel Hybrid-CPU erkannt (P-/E-Cores). Balanced-Powerplan empfohlen für Thread Director."
                : info.IsLaptop
                    ? "Mobilgerät erkannt — Energiespar-Tweaks wie GlobalTimerResolution & PowerThrottling optional halten."
                    : "Desktop-CPU erkannt.";
        checks.Add(new HealthCheckItem
        {
            Title = "CPU & Energieplan",
            Value = info.ActivePowerPlanName,
            Detail = cpuDetail,
            Severity = (info.IsAmdX3D && !info.ActivePowerPlanName.Contains("Balanced", StringComparison.OrdinalIgnoreCase) && !info.ActivePowerPlanName.Contains("Ausbalanciert", StringComparison.OrdinalIgnoreCase))
                ? HealthSeverity.Warning
                : HealthSeverity.Info
        });

        checks.Add(new HealthCheckItem
        {
            Title = "HAGS & HVCI (Speicher-Integrität)",
            Value = $"HAGS: {(info.HagsEnabled ? "AN" : "AUS")} | HVCI: {(info.HvciEnabled ? "AN" : "AUS")}",
            Detail = info.HvciEnabled
                ? "HVCI ist aktiv (gut für Anti-Cheats wie FACEIT/Vanguard, kostet ggf. 3–10 % CPU-FPS)."
                : "HVCI ist aus (maximale Gaming-FPS; manche Anti-Cheats verlangen jedoch HVCI AN).",
            Severity = info.HagsEnabled ? HealthSeverity.Ok : HealthSeverity.Info
        });

        checks.Add(new HealthCheckItem
        {
            Title = "NVIDIA GPU & Resizable BAR",
            Value = info.IsNvidia ? $"{info.GpuName} (Treiber {info.GpuDriverVersion})" : info.GpuName,
            Detail = info.IsNvidia
                ? "Eingebettetes new_global.nip + NVCleanstall 1.19.0 sind bereit. ReBAR möglichst pro Spiel statt blind global testen."
                : "Keine NVIDIA-GPU erkannt — NVIDIA-.nip-Import ist deaktiviert.",
            Severity = info.IsNvidia ? HealthSeverity.Ok : HealthSeverity.Info
        });

        checks.Add(new HealthCheckItem
        {
            Title = "BitLocker / Geräteverschlüsselung (C:)",
            Value = info.BitLockerStatusText,
            Detail = info.BitLockerEnabled == true
                ? "Nur Hinweis (wird nicht automatisch geändert): Verschlüsselung schützt deine Daten, kann aber leichten SSD-I/O-Overhead verursachen."
                : info.BitLockerEnabled == false
                    ? "Kein Verschlüsselungs-Overhead auf dem Systemlaufwerk."
                    : "Status konnte auf dieser Edition nicht eindeutig ermittelt werden.",
            Severity = info.BitLockerEnabled == false ? HealthSeverity.Ok : HealthSeverity.Info
        });

        if (info.IsNvidia)
        {
            checks.Add(new HealthCheckItem
            {
                Title = "DLSS & Bild-Check (NVIDIA)",
                Value = "Dynamic Range → Voll (0–255)",
                Detail = $"{info.DlssPresetAdvice} Außerdem im Control Panel Ausgabedynamikbereich auf 'Voll' stellen & Auto-Spieloptimierung AUS lassen.",
                Severity = HealthSeverity.Info
            });
        }
    }
}

