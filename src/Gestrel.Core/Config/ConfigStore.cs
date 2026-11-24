using System.Text;

namespace Gestrel.Core.Config;

/// <summary>
/// Owns config.json on disk (FR-40, FR-41): atomic writes and creation of the default
/// configuration on first start. Ensures built-in system gestures are always present (FR-15).
/// Used by both the daemon and the settings program.
/// </summary>
public sealed class ConfigStore
{
    public const string FileName = "config.json";

    public ConfigStore(string directory)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
    }

    public string Directory { get; }

    public string ConfigPath => Path.Combine(Directory, FileName);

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
            return new ConfigLoadResult { Config = def };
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

        var result = ConfigSerializer.Parse(text);
        if (result.Config is not null)
            DefaultConfig.EnsureBuiltInGestures(result.Config);
        return result;
    }

    /// <summary>
    /// Atomically replaces config.json: write temp file, flush to disk, then rename over it.
    /// A crash at any point leaves either the old or the new file intact.
    /// </summary>
    public void Save(GestrelConfig config)
    {
        DefaultConfig.EnsureBuiltInGestures(config);
        var json = ConfigSerializer.Serialize(config);
        var tmp = ConfigPath + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = new UTF8Encoding(false).GetBytes(json);
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(flushToDisk: true);
        }

        File.Move(tmp, ConfigPath, overwrite: true);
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
