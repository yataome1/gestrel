using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Gestrel.Core.Config;

namespace Gestrel.Core.Diagnostics;

/// <summary>
/// NFR-08: zip of logs, a sanitised config and runtime statistics. Contains no stroke samples,
/// no window titles, no typed text and no command/run arguments (the logs never record them either).
/// </summary>
public static class DiagnosticsPackage
{
    public static string DefaultLogDirectory(bool dev = false) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), dev ? "Gestrel-dev" : "Gestrel", "logs");

    public static string Create(string logDir, GestrelConfig config, string stats, string? outputDirectory = null)
    {
        var dir = outputDirectory;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            dir = Path.GetTempPath();
        var path = Path.Combine(dir, $"gestrel-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);

        var sanitized = Sanitize(config);
        Write(zip, "config.sanitized.json", ConfigSerializer.Serialize(sanitized));

        var info = new StringBuilder();
        info.AppendLine($"Gestrel {typeof(DiagnosticsPackage).Assembly.GetName().Version}");
        info.AppendLine($"OS: {RuntimeInformation.OSDescription} ({Environment.OSVersion.Version})");
        info.AppendLine($"Arch: {RuntimeInformation.OSArchitecture} / process {RuntimeInformation.ProcessArchitecture}");
        info.AppendLine($"Runtime: {RuntimeInformation.FrameworkDescription}");
        info.AppendLine($"Working set: {Environment.WorkingSet / (1024 * 1024)} MB");
        info.AppendLine(stats);
        Write(zip, "system.txt", info.ToString());

        if (Directory.Exists(logDir))
        {
            foreach (var log in Directory.GetFiles(logDir, "gestrel-*.log"))
            {
                using var src = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var entry = zip.CreateEntry("logs/" + Path.GetFileName(log));
                using var dst = entry.Open();
                src.CopyTo(dst);
            }
        }

        return path;
    }

    public static GestrelConfig Sanitize(GestrelConfig config)
    {
        var sanitized = ConfigSerializer.Clone(config);
        foreach (var g in sanitized.Gestures)
        {
            var count = g.Samples.Count;
            g.Samples = Enumerable.Range(0, count).Select(_ => new double[4]).ToList(); // shape removed, count kept
        }

        foreach (var a in sanitized.Apps)
        {
            if (a.Match.Title is not null) a.Match.Title = "<redacted>";
            if (a.Match.TitleRegex is not null) a.Match.TitleRegex = "<redacted>";
            foreach (var b in a.Gestures)
                RedactActions(b.Actions);
        }

        foreach (var d in sanitized.DisabledApps)
        {
            if (d.Target == MatchTarget.WindowTitle) d.Pattern = "<redacted>";
        }

        foreach (var b in sanitized.Global.Gestures)
            RedactActions(b.Actions);

        return sanitized;
    }

    private static void RedactActions(IEnumerable<ActionSpec> actions)
    {
        foreach (var a in actions)
        {
            switch (a)
            {
                case TextAction t:
                    t.Text = "<redacted>";
                    break;
                case CommandAction c when c.Arguments is not null:
                    c.Arguments = "<redacted>";
                    break;
                case RunAction r when r.Arguments is not null:
                    r.Arguments = "<redacted>";
                    break;
            }
        }
    }

    private static void Write(ZipArchive zip, string name, string text)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        w.Write(text);
    }
}
