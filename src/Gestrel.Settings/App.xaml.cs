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
    private string _currentColorScheme = "blue";
    private bool _subscribedPreferenceChanged;

    public static event Action? ThemeVisualChanged;

    public static string ConfigDir { get; private set; } = ConfigStore.DefaultDirectory();

    public static bool IsDev { get; private set; }

    public static bool OpenLearningMode { get; private set; }

    public static string CurrentColorScheme => (Current as App)?._currentColorScheme ?? "blue";

    /// <summary>FR-14: normalised stroke handed over by the daemon (never written to disk).</summary>
    public static double[]? LearnStroke { get; private set; }

    /// <summary>FR-44: applies the requested appearance ("system", "light", "dark") and optional color scheme ("blue", "teal", "terra") live.</summary>
    public static void ApplyTheme(string? theme, string? colorScheme = null)
    {
        if (Current is App app)
            app.SetTheme(theme, colorScheme ?? app._currentColorScheme);
    }

    public static void ApplyColorScheme(string? colorScheme)
    {
        if (Current is App app)
            app.SetTheme(app._currentTheme, colorScheme);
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
        Loc.SetLanguage("auto");
        var loaded = store.LoadOrCreate();
        Loc.SetLanguage(loaded.Config?.Settings.Language);
        SetTheme(loaded.Config?.Settings.Theme, loaded.Config?.Settings.ColorScheme);

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _subscribedPreferenceChanged = true;

        var window = new MainWindow(store, loaded);
        window.Icon = KestrelIcon.CreateWindowIcon(_currentColorScheme);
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

    private void SetTheme(string? theme, string? colorScheme)
    {
        var normalizedTheme = theme is "light" or "dark" ? theme : "system";
        var normalizedScheme = KestrelIcon.Normalize(colorScheme);
        _currentTheme = normalizedTheme;
        _currentColorScheme = normalizedScheme;

        var targetMode = normalizedTheme switch
        {
            "light" => ThemeMode.Light,
            "dark" => ThemeMode.Dark,
            _ => ThemeMode.System,
        };

        var savedScrolls = ThemeMode != targetMode ? SnapshotScrollOffsets() : null;
        if (ThemeMode != targetMode)
            ThemeMode = targetMode;

        var isDark = normalizedTheme switch
        {
            "dark" => true,
            "light" => false,
            _ => IsSystemDarkMode(),
        };
        UpdateSemanticBrushes(isDark, normalizedScheme);
        SyncOpenWindows(normalizedScheme);
        ThemeVisualChanged?.Invoke();

        if (savedScrolls is { Count: > 0 })
        {
            _ = Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Loaded,
                () =>
                {
                    foreach (var (sv, offset) in savedScrolls)
                        sv.ScrollToVerticalOffset(offset);
                });
        }
    }

    private List<(System.Windows.Controls.ScrollViewer Viewer, double Offset)> SnapshotScrollOffsets()
    {
        var list = new List<(System.Windows.Controls.ScrollViewer, double)>();
        foreach (Window win in Windows)
            CollectScrollViewers(win, list);
        return list;
    }

    private static void CollectScrollViewers(DependencyObject root, List<(System.Windows.Controls.ScrollViewer, double)> result)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.ScrollViewer sv && sv.VerticalOffset > 0.5)
                result.Add((sv, sv.VerticalOffset));
            CollectScrollViewers(child, result);
        }
    }

    private void UpdateSemanticBrushes(bool isDark, string colorScheme)
    {
        if (isDark)
        {
            Resources["GestrelTextBrush"] = Frozen(0xFF, 0xF3, 0xF3, 0xF3);
            Resources["GestrelBorderBrush"] = Frozen(0x18, 0xFF, 0xFF, 0xFF);
            Resources["GestrelCardBgBrush"] = Frozen(0xFF, 0x2B, 0x2B, 0x2B);
            Resources["GestrelSubtleBgBrush"] = Frozen(0x12, 0xFF, 0xFF, 0xFF);
            Resources["GestrelSubtleHoverBrush"] = Frozen(0x1C, 0xFF, 0xFF, 0xFF);
            Resources["GestrelToggleOffBorderBrush"] = Frozen(0x8C, 0xFF, 0xFF, 0xFF);
            Resources["GestrelToggleOffKnobBrush"] = Frozen(0xCC, 0xFF, 0xFF, 0xFF);
            Resources["GestrelDangerBrush"] = Frozen(0xFF, 0xFF, 0x99, 0xA4);
            Resources["GestrelWarningBrush"] = Frozen(0xFF, 0xFC, 0xE1, 0x00);
            Resources["GestrelWarningBgBrush"] = Frozen(0x1A, 0xFC, 0xE1, 0x00);
            Resources["GestrelSuccessBrush"] = Frozen(0xFF, 0x6C, 0xCB, 0x5F);

            // Option 1 (WCAG AA >= 4.5:1): crisp white text on saturated mid-tone PrimaryButton fills,
            // while keeping vivid luminous accents for strokes, badges, and selected card borders.
            switch (colorScheme)
            {
                case "teal":
                    Resources["GestrelAccentBrush"] = Frozen(0xFF, 0x5C, 0xCA, 0xD6);
                    Resources["GestrelAccentSoftBrush"] = Frozen(0x24, 0x5C, 0xCA, 0xD6);
                    Resources["GestrelPrimaryBgBrush"] = Frozen(0xFF, 0x0D, 0x7E, 0x8F);
                    Resources["GestrelPrimaryHoverBrush"] = Frozen(0xFF, 0x17, 0x90, 0xA2);
                    Resources["GestrelPrimaryPressedBrush"] = Frozen(0xFF, 0x09, 0x68, 0x76);
                    Resources["GestrelPrimaryFgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
                    break;
                case "terra":
                    Resources["GestrelAccentBrush"] = Frozen(0xFF, 0xF0, 0x99, 0x7B);
                    Resources["GestrelAccentSoftBrush"] = Frozen(0x26, 0xF0, 0x99, 0x7B);
                    Resources["GestrelPrimaryBgBrush"] = Frozen(0xFF, 0xC4, 0x4D, 0x26);
                    Resources["GestrelPrimaryHoverBrush"] = Frozen(0xFF, 0xD3, 0x5D, 0x36);
                    Resources["GestrelPrimaryPressedBrush"] = Frozen(0xFF, 0xA7, 0x3F, 0x1D);
                    Resources["GestrelPrimaryFgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
                    break;
                default:
                    Resources["GestrelAccentBrush"] = Frozen(0xFF, 0x60, 0xCD, 0xFF);
                    Resources["GestrelAccentSoftBrush"] = Frozen(0x24, 0x60, 0xCD, 0xFF);
                    Resources["GestrelPrimaryBgBrush"] = Frozen(0xFF, 0x00, 0x78, 0xD4);
                    Resources["GestrelPrimaryHoverBrush"] = Frozen(0xFF, 0x1A, 0x86, 0xDC);
                    Resources["GestrelPrimaryPressedBrush"] = Frozen(0xFF, 0x00, 0x63, 0xB1);
                    Resources["GestrelPrimaryFgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
                    break;
            }
        }
        else
        {
            Resources["GestrelTextBrush"] = Frozen(0xFF, 0x1A, 0x1A, 0x1A);
            Resources["GestrelBorderBrush"] = Frozen(0x17, 0x00, 0x00, 0x00);
            Resources["GestrelCardBgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
            Resources["GestrelSubtleBgBrush"] = Frozen(0x0A, 0x00, 0x00, 0x00);
            Resources["GestrelSubtleHoverBrush"] = Frozen(0x12, 0x00, 0x00, 0x00);
            Resources["GestrelToggleOffBorderBrush"] = Frozen(0x8C, 0x00, 0x00, 0x00);
            Resources["GestrelToggleOffKnobBrush"] = Frozen(0x99, 0x00, 0x00, 0x00);
            Resources["GestrelDangerBrush"] = Frozen(0xFF, 0xC4, 0x2B, 0x1C);
            Resources["GestrelWarningBrush"] = Frozen(0xFF, 0x8A, 0x51, 0x00);
            Resources["GestrelWarningBgBrush"] = Frozen(0x17, 0x9D, 0x5D, 0x00);
            Resources["GestrelSuccessBrush"] = Frozen(0xFF, 0x0F, 0x7B, 0x0F);

            switch (colorScheme)
            {
                case "teal":
                    Resources["GestrelAccentBrush"] = Frozen(0xFF, 0x0B, 0x7A, 0x8A);
                    Resources["GestrelAccentSoftBrush"] = Frozen(0x1A, 0x0B, 0x7A, 0x8A);
                    Resources["GestrelPrimaryBgBrush"] = Frozen(0xFF, 0x0B, 0x7A, 0x8A);
                    Resources["GestrelPrimaryHoverBrush"] = Frozen(0xFF, 0x14, 0x8A, 0x9B);
                    Resources["GestrelPrimaryPressedBrush"] = Frozen(0xFF, 0x08, 0x5E, 0x6B);
                    Resources["GestrelPrimaryFgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
                    break;
                case "terra":
                    Resources["GestrelAccentBrush"] = Frozen(0xFF, 0xC0, 0x4B, 0x25);
                    Resources["GestrelAccentSoftBrush"] = Frozen(0x1A, 0xC0, 0x4B, 0x25);
                    Resources["GestrelPrimaryBgBrush"] = Frozen(0xFF, 0xC0, 0x4B, 0x25);
                    Resources["GestrelPrimaryHoverBrush"] = Frozen(0xFF, 0xCE, 0x58, 0x32);
                    Resources["GestrelPrimaryPressedBrush"] = Frozen(0xFF, 0x99, 0x3C, 0x1D);
                    Resources["GestrelPrimaryFgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
                    break;
                default:
                    Resources["GestrelAccentBrush"] = Frozen(0xFF, 0x00, 0x67, 0xC0);
                    Resources["GestrelAccentSoftBrush"] = Frozen(0x1A, 0x00, 0x67, 0xC0);
                    Resources["GestrelPrimaryBgBrush"] = Frozen(0xFF, 0x00, 0x67, 0xC0);
                    Resources["GestrelPrimaryHoverBrush"] = Frozen(0xFF, 0x19, 0x75, 0xC5);
                    Resources["GestrelPrimaryPressedBrush"] = Frozen(0xFF, 0x00, 0x5A, 0x9E);
                    Resources["GestrelPrimaryFgBrush"] = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
                    break;
            }
        }
    }

    private void SyncOpenWindows(string colorScheme)
    {
        var icon = KestrelIcon.CreateWindowIcon(colorScheme);
        foreach (Window win in Windows)
        {
            win.Icon = icon;
            InvalidateGestureThumbs(win);
        }
    }

    private static void InvalidateGestureThumbs(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Controls.GestureThumb thumb)
                thumb.InvalidateVisual();
            else
                InvalidateGestureThumbs(child);
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_currentTheme == "system")
        {
            _ = Dispatcher.BeginInvoke(() =>
            {
                UpdateSemanticBrushes(IsSystemDarkMode(), _currentColorScheme);
                SyncOpenWindows(_currentColorScheme);
                ThemeVisualChanged?.Invoke();
            });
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
