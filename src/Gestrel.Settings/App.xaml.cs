using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;
using Microsoft.Win32;

namespace Gestrel.Settings;

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private CancellationTokenSource? _pipeCts;
    private string _currentTheme = "system";
    private bool _subscribedPreferenceChanged;

    public static string ConfigDir { get; private set; } = ConfigStore.DefaultDirectory();

    public static bool IsDev { get; private set; }

    public static bool OpenLearningMode { get; private set; }

    /// <summary>FR-14: normalised stroke handed over by the daemon (never written to disk).</summary>
    public static double[]? LearnStroke { get; private set; }

    /// <summary>FR-44: applies the requested theme ("system", "light", or "dark") live.</summary>
    public static void ApplyTheme(string? theme)
    {
        if (Current is App app)
            app.SetTheme(theme);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(e);

        // Never let a UI-thread exception tear the settings process down silently (WER freezes ~3s, then exits).
        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                var dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gestrel", "logs");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "settings-crash.log"),
                    $"[{DateTime.Now:O}] {args.Exception}\n\n");
            }
            catch { /* logging must never throw */ }

            MessageBox.Show(args.Exception.Message, "Gestrel", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };

        // Suppress WPF keyboard-cue focus rectangles (which otherwise appear on arbitrary focused
        // controls whenever the user holds Alt or presses Tab) without overriding Fluent control styles.
        EventManager.RegisterClassHandler(
            typeof(FrameworkElement),
            Keyboard.PreviewGotKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler((sender, args) =>
            {
                if (ReferenceEquals(sender, args.NewFocus) && sender is FrameworkElement fe && fe.FocusVisualStyle is not null)
                    fe.FocusVisualStyle = null;
            }),
            handledEventsToo: true);

        // Prevent closed ComboBoxes from cycling SelectedIndex when scrolling the page with the
        // mouse wheel (e.g. Theme selector on General tab); bubble the wheel to parent ScrollViewer.
        EventManager.RegisterClassHandler(
            typeof(System.Windows.Controls.ComboBox),
            UIElement.PreviewMouseWheelEvent,
            new MouseWheelEventHandler((sender, args) =>
            {
                if (sender is System.Windows.Controls.ComboBox cb && !cb.IsDropDownOpen && !args.Handled)
                {
                    args.Handled = true;
                    if (VisualTreeHelper.GetParent(cb) is UIElement parent)
                    {
                        var bubbled = new MouseWheelEventArgs(args.MouseDevice, args.Timestamp, args.Delta)
                        {
                            RoutedEvent = UIElement.MouseWheelEvent,
                            Source = sender,
                        };
                        parent.RaiseEvent(bubbled);
                    }
                }
            }));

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
        SetTheme(loaded.Config?.Settings.Theme);

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _subscribedPreferenceChanged = true;

        var window = new MainWindow(store, loaded);
        MainWindow = window;
        StartActivationServer(pipeName, window);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_subscribedPreferenceChanged)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _subscribedPreferenceChanged = false;
        }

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

    private static bool IsSystemDarkMode()
    {
        try
        {
            var value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",
                1);
            return value is int light && light == 0;
        }
        catch
        {
            return false;
        }
    }

    private static SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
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

    private void SetTheme(string? theme)
    {
        var normalized = theme is "light" or "dark" ? theme : "system";
        _currentTheme = normalized;
        ThemeMode = normalized switch
        {
            "light" => ThemeMode.Light,
            "dark" => ThemeMode.Dark,
            _ => ThemeMode.System,
        };

        var isDark = normalized switch
        {
            "dark" => true,
            "light" => false,
            _ => IsSystemDarkMode(),
        };
        UpdateSemanticBrushes(isDark);
    }

    private void UpdateSemanticBrushes(bool isDark)
    {
        if (isDark)
        {
            Resources["GestrelBorderBrush"] = Frozen(0x18, 0xFF, 0xFF, 0xFF);
            Resources["GestrelCardBgBrush"] = Frozen(0xFF, 0x2B, 0x2B, 0x2B);
            Resources["GestrelSubtleBgBrush"] = Frozen(0x12, 0xFF, 0xFF, 0xFF);
            Resources["GestrelSubtleHoverBrush"] = Frozen(0x1C, 0xFF, 0xFF, 0xFF);
            Resources["GestrelAccentSoftBrush"] = Frozen(0x24, 0x60, 0xCD, 0xFF);
            Resources["GestrelPrimaryBgBrush"] = Frozen(0xFF, 0x60, 0xCD, 0xFF);
            Resources["GestrelPrimaryHoverBrush"] = Frozen(0xFF, 0x73, 0xD3, 0xFF);
            Resources["GestrelPrimaryPressedBrush"] = Frozen(0xFF, 0x4C, 0xC2, 0xFF);
            Resources["GestrelPrimaryFgBrush"] = Frozen(0xFF, 0x00, 0x1B, 0x29);
            Resources["GestrelDangerBrush"] = Frozen(0xFF, 0xFF, 0x99, 0xA4);
            Resources["GestrelWarningBrush"] = Frozen(0xFF, 0xFC, 0xE1, 0x00);
            Resources["GestrelWarningBgBrush"] = Frozen(0x1A, 0xFC, 0xE1, 0x00);
            Resources["GestrelSuccessBrush"] = Frozen(0xFF, 0x6C, 0xCB, 0x5F);
        }
        else
        {
            Resources["GestrelBorderBrush"] = Frozen(0x17, 0x00, 0x00, 0x00);
            Resources["GestrelCardBgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
            Resources["GestrelSubtleBgBrush"] = Frozen(0x0A, 0x00, 0x00, 0x00);
            Resources["GestrelSubtleHoverBrush"] = Frozen(0x12, 0x00, 0x00, 0x00);
            Resources["GestrelAccentSoftBrush"] = Frozen(0x1A, 0x00, 0x67, 0xC0);
            Resources["GestrelPrimaryBgBrush"] = Frozen(0xFF, 0x00, 0x67, 0xC0);
            Resources["GestrelPrimaryHoverBrush"] = Frozen(0xFF, 0x19, 0x75, 0xC5);
            Resources["GestrelPrimaryPressedBrush"] = Frozen(0xFF, 0x00, 0x5A, 0x9E);
            Resources["GestrelPrimaryFgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
            Resources["GestrelDangerBrush"] = Frozen(0xFF, 0xC4, 0x2B, 0x1C);
            Resources["GestrelWarningBrush"] = Frozen(0xFF, 0x8A, 0x51, 0x00);
            Resources["GestrelWarningBgBrush"] = Frozen(0x17, 0x9D, 0x5D, 0x00);
            Resources["GestrelSuccessBrush"] = Frozen(0xFF, 0x0F, 0x7B, 0x0F);
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_currentTheme == "system")
            _ = Dispatcher.BeginInvoke(() => UpdateSemanticBrushes(IsSystemDarkMode()));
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
