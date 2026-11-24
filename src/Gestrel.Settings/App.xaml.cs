using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private CancellationTokenSource? _pipeCts;

    public static string ConfigDir { get; private set; } = ConfigStore.DefaultDirectory();

    public static bool IsDev { get; private set; }

    public static bool OpenLearningMode { get; private set; }

    /// <summary>FR-14: normalised stroke handed over by the daemon (never written to disk).</summary>
    public static double[]? LearnStroke { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(e);

        string? rawLearn = null;
        var args = e.Args;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--config-dir" && i + 1 < args.Length)
            {
                ConfigDir = args[++i];
            }
            else if (args[i] == "--dev")
            {
                IsDev = true;
                ConfigDir = ConfigStore.DefaultDirectory(dev: true);
            }
            else if (args[i] == "--learning-mode")
            {
                OpenLearningMode = true;
            }
            else if (args[i] == "--learn" && i + 1 < args.Length)
            {
                rawLearn = args[++i];
                LearnStroke = DecodeStroke(rawLearn);
                OpenLearningMode = true;
            }
        }

        if (!IsDev && ConfigDir.EndsWith("-dev", StringComparison.OrdinalIgnoreCase))
            IsDev = true;

        var mutexName = IsDev ? @"Local\Gestrel.Settings.Dev" : @"Local\Gestrel.Settings";
        var pipeName = IsDev ? "Gestrel.Settings.Activate.Dev" : "Gestrel.Settings.Activate";

        _instanceMutex = new Mutex(true, mutexName, out var created);
        if (!created)
        {
            var command = rawLearn is not null
                ? "learn:" + rawLearn
                : OpenLearningMode ? "learning-mode" : "show";
            NotifyExistingInstance(pipeName, command);
            Shutdown(0);
            return;
        }

        var store = new ConfigStore(ConfigDir);
        var loaded = store.LoadOrCreate();
        Loc.SetLanguage(loaded.Config?.Settings.Language);

        var window = new MainWindow(store, loaded);
        MainWindow = window;
        StartActivationServer(pipeName, window);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _pipeCts?.Cancel();
        _pipeCts?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    internal static double[]? DecodeStroke(string base64)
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

    private static void NotifyExistingInstance(string pipeName, string command)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(1500);
            var data = Encoding.UTF8.GetBytes(command + "\n");
            client.Write(data, 0, data.Length);
            client.Flush();
        }
        catch
        {
            // Existing instance is busy or shutting down.
        }
    }

    private void StartActivationServer(string pipeName, MainWindow window)
    {
        _pipeCts = new CancellationTokenSource();
        var token = _pipeCts.Token;
        var thread = new Thread(() =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        pipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    server.WaitForConnectionAsync(token).GetAwaiter().GetResult();
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var line = reader.ReadLineAsync(token).AsTask().GetAwaiter().GetResult();
                    if (!string.IsNullOrWhiteSpace(line))
                        Dispatcher.BeginInvoke(() => window.HandleActivation(line));
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    if (!token.IsCancellationRequested) Thread.Sleep(200);
                }
            }
        })
        { IsBackground = true, Name = "Gestrel settings activation" };
        thread.Start();
    }
}
