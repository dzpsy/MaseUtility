using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;

namespace Win11GamingOptimizer.Services;

public class LoggerService
{
    private readonly object _fileLock = new();
    public string LogsDirectory { get; }
    public string LogFilePath { get; }
    public ObservableCollection<string> Entries { get; } = [];

    public LoggerService()
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Win11GamingOptimizer");
        LogsDirectory = Path.Combine(baseDir, "Logs");
        Directory.CreateDirectory(LogsDirectory);
        LogFilePath = Path.Combine(LogsDirectory, $"Win11GamingOptimizer_{DateTime.Now:yyyyMMdd_HHmmss}.log");
    }

    public void Log(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (_fileLock)
        {
            try
            {
                File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // Logging must never crash the optimizer
            }
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.HasShutdownStarted)
        {
            if (dispatcher.CheckAccess())
            {
                Entries.Add(line);
            }
            else
            {
                dispatcher.BeginInvoke(() => Entries.Add(line));
            }
        }
    }

    public string GetFullLogText() => string.Join(Environment.NewLine, Entries);
}

