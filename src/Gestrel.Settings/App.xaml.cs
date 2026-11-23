using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

public partial class App : Application
{
    public static string ConfigDir { get; private set; } = ConfigStore.DefaultDirectory();

    /// <summary>FR-14: normalised stroke handed over by the daemon (never written to disk).</summary>
    public static double[]? LearnStroke { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(e);
        var args = e.Args;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--config-dir" && i + 1 < args.Length) ConfigDir = args[++i];
            else if (args[i] == "--dev") ConfigDir = ConfigStore.DefaultDirectory(dev: true);
            else if (args[i] == "--learn" && i + 1 < args.Length) LearnStroke = DecodeStroke(args[++i]);
        }

        var store = new ConfigStore(ConfigDir);
        var loaded = store.LoadOrCreate();
        Loc.SetLanguage(loaded.Config?.Settings.Language);
        var window = new MainWindow(store, loaded);
        MainWindow = window;
        window.Show();
    }

    private static double[]? DecodeStroke(string base64)
    {
        try
        {
            var bytes = Convert.FromBase64String(base64);
            var flat = new double[bytes.Length / 4];
            for (var i = 0; i < flat.Length; i++) flat[i] = BitConverter.ToSingle(bytes, i * 4);
            return flat.Length >= 4 ? flat : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
