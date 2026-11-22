using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Gestrel.Core.Config;

namespace Gestrel.Daemon;

/// <summary>
/// NFR-08: zip of logs, a sanitised config and runtime statistics. Contains no stroke samples and
/// no window titles (the logs never record them either).
/// </summary>
internal static class DiagnosticsPackage
{
    public static string Create(string logDir, GestrelConfig config, string stats)
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = Path.GetTempPath();
        var path = Path.Combine(dir, $"gestrel-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);

        var sanitized = ConfigSerializer.Clone(config);
        foreach (var g in sanitized.Gestures)
        {
            var count = g.Samples.Count;
            g.Samples = Enumerable.Range(0, count).Select(_ => new double[4]).ToList(); // shape removed, count kept
        }

        foreach (var a in sanitized.Apps)
        {
            if (a.Match.TitleRegex is not null) a.Match.TitleRegex = "<redacted>";
            foreach (var b in a.Gestures.Concat(a.Hotkeys.Select(h => new GestureBinding { Actions = h.Actions })))
            {
                foreach (var t in b.Actions.OfType<TextAction>()) t.Text = "<redacted>";
            }
        }

        foreach (var t in sanitized.Global.Gestures.SelectMany(b => b.Actions).Concat(sanitized.Global.Hotkeys.SelectMany(h => h.Actions)).OfType<TextAction>())
            t.Text = "<redacted>";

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

    private static void Write(ZipArchive zip, string name, string text)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        w.Write(text);
    }
}
