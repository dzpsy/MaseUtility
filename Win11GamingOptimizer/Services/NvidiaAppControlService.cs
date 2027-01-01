using System.Diagnostics;
using System.IO;

namespace Win11GamingOptimizer.Services;

public sealed class NvidiaAppStatus
{
    public bool ServiceInstalled { get; set; }
    public bool ServiceRunning { get; set; }
    public string ServiceStartMode { get; set; } = "Unknown";
    public bool DisplayDriverRunning { get; set; }
    public int ActiveProcessCount { get; set; }
    public double ActiveRamMb { get; set; }
    public string? AppExecutablePath { get; set; }

    public bool IsInstalled => ServiceInstalled || !string.IsNullOrEmpty(AppExecutablePath);
    public bool IsFullyStopped => !ServiceRunning && ActiveProcessCount == 0;
}

/// <summary>
/// Safely pauses/stops the NVIDIA App &amp; Overlay (NvContainerLocalSystem + CEF processes)
/// for gaming and restarts them on demand, while never touching the display driver service
/// (NVDisplay.ContainerLocalSystem), G-SYNC, or Digital Vibrance.
/// </summary>
public static class NvidiaAppControlService
{
    public const string LocalSystemServiceName = "NvContainerLocalSystem";
    public const string DisplayDriverServiceName = "NVDisplay.ContainerLocalSystem";

    private static readonly HashSet<string> SafeStopProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "NVIDIA App",
        "NVIDIA Overlay",
        "nvsphelper64",
        "NVIDIA Web Helper",
        "NVIDIA Share",
        "nvcontainer"
    };

    public static bool IsSafeNvidiaAppProcessToStop(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return false;

        var clean = processName.Trim();
        if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            clean = clean[..^4];

        if (clean.Length == 0)
            return false;

        if (clean.Contains("nvdisplay", StringComparison.OrdinalIgnoreCase))
            return false;

        return SafeStopProcesses.Contains(clean);
    }

    public static string? FindNvidiaAppExecutable()
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        string[] candidates =
        [
            Path.Combine(pf, "NVIDIA Corporation", "NVIDIA app", "CEF", "NVIDIA App.exe"),
            Path.Combine(pf, "NVIDIA Corporation", "NVIDIA App", "CEF", "NVIDIA App.exe"),
            Path.Combine(pf86, "NVIDIA Corporation", "NVIDIA app", "CEF", "NVIDIA App.exe")
        ];

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return path;
        }

        return null;
    }

    public static NvidiaAppStatus GetStatus()
    {
        var status = new NvidiaAppStatus
        {
            AppExecutablePath = FindNvidiaAppExecutable()
        };

        try
        {
            var q = CommandRunner.Run("sc.exe", $"query {LocalSystemServiceName}", 6000);
            var stdout = q.StdOut ?? string.Empty;
            status.ServiceInstalled = q.Success || stdout.Contains("STATE", StringComparison.OrdinalIgnoreCase);
            status.ServiceRunning = stdout.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);

            if (status.ServiceInstalled)
            {
                var qc = CommandRunner.Run("sc.exe", $"qc {LocalSystemServiceName}", 6000);
                var qcOut = qc.StdOut ?? string.Empty;
                if (qcOut.Contains("AUTO_START", StringComparison.OrdinalIgnoreCase))
                    status.ServiceStartMode = "Automatic";
                else if (qcOut.Contains("DEMAND_START", StringComparison.OrdinalIgnoreCase))
                    status.ServiceStartMode = "Manual";
                else if (qcOut.Contains("DISABLED", StringComparison.OrdinalIgnoreCase))
                    status.ServiceStartMode = "Disabled";
                else
                    status.ServiceStartMode = "Unknown";
            }
            else
            {
                status.ServiceStartMode = "NotInstalled";
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvidiaAppControlService] Query {LocalSystemServiceName} failed: {ex.Message}");
        }

        try
        {
            var drv = CommandRunner.Run("sc.exe", $"query {DisplayDriverServiceName}", 6000);
            status.DisplayDriverRunning = (drv.StdOut ?? string.Empty).Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvidiaAppControlService] Query {DisplayDriverServiceName} failed: {ex.Message}");
        }

        Process[] procs;
        try
        {
            procs = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvidiaAppControlService] GetProcesses failed: {ex.Message}");
            return status;
        }

        foreach (var p in procs)
        {
            try
            {
                if (IsSafeNvidiaAppProcessToStop(p.ProcessName))
                {
                    status.ActiveProcessCount++;
                    try
                    {
                        status.ActiveRamMb += p.WorkingSet64 / (1024.0 * 1024.0);
                    }
                    catch
                    {
                        // Process exited or denied while reading WorkingSet64
                    }
                }
            }
            catch
            {
                // Process exited or denied
            }
            finally
            {
                try { p.Dispose(); } catch { }
            }
        }

        return status;
    }

    public static (bool Success, string Message, double FreedRamMb) StopForGaming(
        bool setManualStartup = true,
        Action<string>? log = null)
    {
        var before = GetStatus();
        if (!before.IsInstalled)
        {
            var msg = Localizer.T(
                "NVIDIA App / NvContainerLocalSystem ist nicht installiert.",
                "NVIDIA App / NvContainerLocalSystem is not installed.");
            log?.Invoke(msg);
            return (false, msg, 0);
        }

        if (setManualStartup && before.ServiceInstalled)
        {
            // Space after start= is required by Windows sc.exe
            var cfg = CommandRunner.Run("sc.exe", $"config {LocalSystemServiceName} start= demand", 8000);
            if (!cfg.Success)
            {
                log?.Invoke(Localizer.T(
                    $"NVIDIA App: Starttyp konnte nicht auf Manuell gesetzt werden: {cfg.StdErr} {cfg.StdOut}".Trim(),
                    $"NVIDIA App: Could not set startup type to Manual: {cfg.StdErr} {cfg.StdOut}".Trim()));
            }
        }

        if (before.ServiceInstalled && before.ServiceRunning)
        {
            CommandRunner.Run("sc.exe", $"stop {LocalSystemServiceName}", 10000);
            for (int i = 0; i < 12; i++)
            {
                var q = CommandRunner.Run("sc.exe", $"query {LocalSystemServiceName}", 4000);
                if ((q.StdOut ?? string.Empty).Contains("STOPPED", StringComparison.OrdinalIgnoreCase))
                    break;
                Thread.Sleep(350);
            }
        }

        Process[] procs;
        try
        {
            procs = Process.GetProcesses();
        }
        catch
        {
            procs = [];
        }

        foreach (var p in procs)
        {
            try
            {
                if (!IsSafeNvidiaAppProcessToStop(p.ProcessName))
                    continue;

                p.Kill();
                try { p.WaitForExit(400); } catch { }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NvidiaAppControlService] Stop process failed: {ex.Message}");
            }
            finally
            {
                try { p.Dispose(); } catch { }
            }
        }

        Thread.Sleep(250);
        var after = GetStatus();
        double freed = Math.Max(0, before.ActiveRamMb - after.ActiveRamMb);

        string message;
        if (after.IsFullyStopped)
        {
            message = Localizer.T(
                $"NVIDIA App gestoppt ({freed:0} MB frei). Treiber, G-SYNC & Digital Vibrance (NVDisplay.ContainerLocalSystem) bleiben aktiv.",
                $"NVIDIA App stopped ({freed:0} MB freed). Driver, G-SYNC & Digital Vibrance (NVDisplay.ContainerLocalSystem) remain active.");
        }
        else
        {
            message = Localizer.T(
                $"Teilweise gestoppt: noch {after.ActiveProcessCount} Prozess(e) aktiv ({after.ActiveRamMb:0} MB). NVDisplay.ContainerLocalSystem bleibt unangetastet.",
                $"Partially stopped: {after.ActiveProcessCount} process(es) still active ({after.ActiveRamMb:0} MB). NVDisplay.ContainerLocalSystem untouched.");
        }

        log?.Invoke(message);
        return (after.IsFullyStopped, message, freed);
    }

    public static (bool Success, string Message) StartNvidiaApp(
        bool launchUi = true,
        bool restoreAutoStart = false,
        Action<string>? log = null)
    {
        var status = GetStatus();
        if (!status.IsInstalled)
        {
            var msg = Localizer.T(
                "NVIDIA App ist auf diesem PC nicht installiert.",
                "NVIDIA App is not installed on this PC.");
            log?.Invoke(msg);
            return (false, msg);
        }

        if (restoreAutoStart && status.ServiceInstalled)
        {
            // Space after start= is required by Windows sc.exe
            CommandRunner.Run("sc.exe", $"config {LocalSystemServiceName} start= auto", 8000);
        }

        if (status.ServiceInstalled && !status.ServiceRunning)
        {
            CommandRunner.Run("sc.exe", $"start {LocalSystemServiceName}", 10000);
            for (int i = 0; i < 10; i++)
            {
                var q = CommandRunner.Run("sc.exe", $"query {LocalSystemServiceName}", 4000);
                if ((q.StdOut ?? string.Empty).Contains("RUNNING", StringComparison.OrdinalIgnoreCase))
                    break;
                Thread.Sleep(300);
            }
        }

        if (launchUi)
        {
            var exe = FindNvidiaAppExecutable();
            if (!string.IsNullOrEmpty(exe))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exe,
                        WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    var err = Localizer.T(
                        $"Dienst gestartet, aber NVIDIA App konnte nicht geöffnet werden: {ex.Message}",
                        $"Service started, but NVIDIA App could not be launched: {ex.Message}");
                    log?.Invoke(err);
                    return (false, err);
                }
            }
        }

        var okMsg = launchUi
            ? Localizer.T(
                "NVIDIA-Dienst gestartet und NVIDIA App geöffnet.",
                "NVIDIA service started and NVIDIA App launched.")
            : Localizer.T(
                "NVIDIA-Hintergrunddienst (NvContainerLocalSystem) wieder gestartet.",
                "NVIDIA background service (NvContainerLocalSystem) restarted.");
        log?.Invoke(okMsg);
        return (true, okMsg);
    }
}

