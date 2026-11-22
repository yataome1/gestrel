using System.Text;

namespace Gestrel.Core.Config;

/// <summary>
/// Owns config.json on disk (FR-40, FR-41): atomic writes, the last 10 backups, and creation of
/// the default configuration on first start. Used by both the daemon and the settings program.
/// </summary>
public sealed class ConfigStore
{
    public const string FileName = "config.json";
    public const int BackupsToKeep = 10;

    public ConfigStore(string directory)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
    }

    public string Directory { get; }

    public string ConfigPath => Path.Combine(Directory, FileName);

    public string BackupDirectory => Path.Combine(Directory, "backups");

    /// <summary>Default location: %AppData%\Gestrel, or %AppData%\Gestrel-dev for --dev.</summary>
    public static string DefaultDirectory(bool dev = false) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), dev ? "Gestrel-dev" : "Gestrel");

    /// <summary>Loads the config, creating the default one when the file does not exist.</summary>
    public ConfigLoadResult LoadOrCreate()
    {
        if (!File.Exists(ConfigPath))
        {
            var def = DefaultConfig.Create();
            Save(def);
            var r = new ConfigLoadResult { Config = def };
            return r;
        }

        return Load();
    }

    public ConfigLoadResult Load()
    {
        string text;
        try
        {
            text = ReadShared(ConfigPath);
        }
        catch (IOException ex)
        {
            var r = new ConfigLoadResult();
            r.Issues.Add(new ConfigIssue("Cannot read config: " + ex.Message));
            return r;
        }

        return ConfigSerializer.Parse(text);
    }

    /// <summary>
    /// Atomically replaces config.json: write temp file, flush to disk, back up the current file,
    /// then rename over it. A crash at any point leaves either the old or the new file intact.
    /// </summary>
    public void Save(GestrelConfig config)
    {
        var json = ConfigSerializer.Serialize(config);
        var tmp = ConfigPath + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = new UTF8Encoding(false).GetBytes(json);
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(flushToDisk: true);
        }

        if (File.Exists(ConfigPath)) BackupCurrent();
        File.Move(tmp, ConfigPath, overwrite: true);
    }

    public IReadOnlyList<string> ListBackups() =>
        System.IO.Directory.Exists(BackupDirectory)
            ? System.IO.Directory.GetFiles(BackupDirectory, "config-*.json").OrderByDescending(f => f, StringComparer.Ordinal).ToList()
            : [];

    private void BackupCurrent()
    {
        System.IO.Directory.CreateDirectory(BackupDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
        var target = Path.Combine(BackupDirectory, $"config-{stamp}.json");
        var n = 1;
        while (File.Exists(target)) target = Path.Combine(BackupDirectory, $"config-{stamp}-{n++}.json");
        File.Copy(ConfigPath, target);
        foreach (var old in ListBackups().Skip(BackupsToKeep))
        {
            try
            {
                File.Delete(old);
            }
            catch (IOException)
            {
                // best effort
            }
        }
    }

    /// <summary>Reads while another process may be writing (editors often hold the file briefly).</summary>
    public static string ReadShared(string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return sr.ReadToEnd();
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(40);
            }
        }
    }
}
