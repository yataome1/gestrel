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
    public const string PortableFlagName = "portable.flag";

    public ConfigStore(string directory)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
    }

    public string Directory { get; }

    public string ConfigPath => Path.Combine(Directory, FileName);

    /// <summary>
    /// Hybrid default config location:
    /// 1) Portable mode: if portable.flag or config.json exists next to the executable (and is writable),
    ///    store config.json in the program folder so the whole folder moves cleanly.
    /// 2) Standard install mode: %AppData%\Gestrel (or %AppData%\Gestrel-dev for --dev).
    /// </summary>
    public static string DefaultDirectory(bool dev = false) =>
        ResolveDefaultDirectory(
            AppContext.BaseDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            dev);

    public static string ResolveDefaultDirectory(string baseDir, string appDataDir, bool dev = false)
    {
        if (!dev && !string.IsNullOrWhiteSpace(baseDir))
        {
            var normalizedBase = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDir));
            if ((File.Exists(Path.Combine(normalizedBase, PortableFlagName))
                 || File.Exists(Path.Combine(normalizedBase, FileName)))
                && IsDirectoryWritable(normalizedBase))
            {
                return normalizedBase;
            }
        }

        return Path.Combine(appDataDir, dev ? "Gestrel-dev" : "Gestrel");
    }

    public static bool IsPortableMode(string configDirectory, string? baseDir = null)
    {
        var b = baseDir ?? AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(configDirectory) || string.IsNullOrWhiteSpace(b))
            return false;
        var normConfig = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configDirectory));
        var normBase = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b));
        return string.Equals(normConfig, normBase, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            if (!System.IO.Directory.Exists(dir)) return false;
            var probe = Path.Combine(dir, ".gestrel-write-test-" + Guid.NewGuid().ToString("N"));
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch
        {
            return false;
        }
    }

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
