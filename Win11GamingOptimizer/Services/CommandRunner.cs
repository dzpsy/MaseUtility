using System.Diagnostics;
using System.Text;

namespace Win11GamingOptimizer.Services;

public record CommandResult(int ExitCode, string StdOut, string StdErr)
{
    public bool Success => ExitCode == 0;
}

public static class CommandRunner
{
    public static CommandResult Run(string fileName, string arguments, int timeoutMs = 60000)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var outputLock = new object();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                lock (outputLock) { stdout.AppendLine(e.Data); }
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                lock (outputLock) { stderr.AppendLine(e.Data); }
            }
        };

        try
        {
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(true); } catch { }
                string timedOutStdOut, timedOutStdErr;
                lock (outputLock)
                {
                    timedOutStdOut = stdout.ToString().Trim();
                    timedOutStdErr = stderr.ToString().Trim();
                }
                return new CommandResult(-1, timedOutStdOut, string.IsNullOrEmpty(timedOutStdErr) ? $"Timeout nach {timeoutMs} ms" : $"{timedOutStdErr} (Timeout nach {timeoutMs} ms)");
            }

            // Parameterless WaitForExit guarantees async stdout/stderr events have finished flushing
            process.WaitForExit();
            string finalStdOut, finalStdErr;
            lock (outputLock)
            {
                finalStdOut = stdout.ToString().Trim();
                finalStdErr = stderr.ToString().Trim();
            }
            return new CommandResult(process.ExitCode, finalStdOut, finalStdErr);
        }
        catch (Exception ex)
        {
            return new CommandResult(-1, string.Empty, ex.Message);
        }
    }

    public static CommandResult RunPowerShell(string script, int timeoutMs = 90000)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return Run("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}", timeoutMs);
    }

    public static CommandResult RunPowerShellPlain(string command, int timeoutMs = 60000)
    {
        var escaped = command.Replace("\"", "\\\"");
        return Run("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{escaped}\"", timeoutMs);
    }
}

