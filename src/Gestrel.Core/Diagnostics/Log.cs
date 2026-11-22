using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Gestrel.Core.Diagnostics;

public enum LogLevel
{
    Debug,
    Info,
    Warn,
    Error,
}

public interface ILogSink
{
    void Write(LogLevel level, string message, Exception? ex);
}

/// <summary>
/// Minimal logging facade. Never log key names, typed text, window titles or stroke coordinates
/// (NFR-06, NFR-08). Process names and gesture names are fine.
/// </summary>
public static class Log
{
    private static volatile ILogSink? s_sink;

    public static LogLevel MinLevel { get; set; } = LogLevel.Info;

    public static void SetSink(ILogSink? sink) => s_sink = sink;

    public static void Debug(string m) => Write(LogLevel.Debug, m, null);

    public static void Info(string m) => Write(LogLevel.Info, m, null);

    public static void Warn(string m, Exception? ex = null) => Write(LogLevel.Warn, m, ex);

    public static void Error(string m, Exception? ex = null) => Write(LogLevel.Error, m, ex);

    private static void Write(LogLevel level, string m, Exception? ex)
    {
        if (level < MinLevel) return;
        s_sink?.Write(level, m, ex);
    }
}

/// <summary>Daily rolling log files written by a background thread; keeps the last 7 files, 5 MB each.</summary>
public sealed class RollingFileLog : ILogSink, IDisposable
{
    private const long MaxBytes = 5 * 1024 * 1024;
    private const int KeepFiles = 7;
    private readonly BlockingCollection<string> _queue = new(10_000);
    private readonly Thread _thread;

    public RollingFileLog(string directory)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
        _thread = new Thread(Run) { IsBackground = true, Name = "Gestrel log writer" };
        _thread.Start();
    }

    public string Directory { get; }

    public void Write(LogLevel level, string message, Exception? ex)
    {
        var line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [{Environment.CurrentManagedThreadId}] {message}");
        if (ex is not null) line += Environment.NewLine + ex;
        _queue.TryAdd(line);
    }

    public void Flush()
    {
        var deadline = Environment.TickCount64 + 2000;
        while (_queue.Count > 0 && Environment.TickCount64 < deadline) Thread.Sleep(10);
    }

    public void Dispose()
    {
        Flush();
        _queue.CompleteAdding();
        _thread.Join(1000);
    }

    private void Run()
    {
        foreach (var line in _queue.GetConsumingEnumerable())
        {
            try
            {
                var path = Path.Combine(Directory, $"gestrel-{DateTime.Now:yyyyMMdd}.log");
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    path = Path.Combine(Directory, $"gestrel-{DateTime.Now:yyyyMMdd-HHmmss}.log");
                File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
                Prune();
            }
            catch (IOException)
            {
                // Logging must never take the process down.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private void Prune()
    {
        var files = System.IO.Directory.GetFiles(Directory, "gestrel-*.log").OrderByDescending(f => f, StringComparer.Ordinal).Skip(KeepFiles);
        foreach (var f in files)
        {
            try
            {
                File.Delete(f);
            }
            catch (IOException)
            {
            }
        }
    }
}
