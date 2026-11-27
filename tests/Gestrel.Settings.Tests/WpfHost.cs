using System.IO;
using System.Windows;
using System.Windows.Threading;
using Gestrel.Settings;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Gestrel.Settings.Tests;

/// <summary>
/// One shared STA thread + <see cref="App"/> instance for all smoke tests (WPF allows a single Application per AppDomain).
/// Exceptions raised on the dispatcher (including deferred callbacks) are collected and rethrown to the test.
/// </summary>
internal static class WpfHost
{
    private static readonly object Gate = new();
    private static Dispatcher? _dispatcher;
    private static readonly List<Exception> Unhandled = new();

    private static Dispatcher Ensure()
    {
        lock (Gate)
        {
            if (_dispatcher is not null) return _dispatcher;
            var ready = new ManualResetEventSlim();
            Exception? startupError = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var app = new App();
                    app.InitializeComponent();
                    Dispatcher.CurrentDispatcher.UnhandledException += (_, e) =>
                    {
                        lock (Unhandled) Unhandled.Add(e.Exception);
                        e.Handled = true;
                    };
                    _dispatcher = Dispatcher.CurrentDispatcher;
                }
                catch (Exception ex)
                {
                    startupError = ex;
                }
                finally
                {
                    ready.Set();
                }

                if (_dispatcher is not null) Dispatcher.Run();
            })
            {
                IsBackground = true,
                Name = "Gestrel.Settings.Tests.STA",
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();
            if (startupError is not null)
                throw new InvalidOperationException("App.InitializeComponent failed (App.xaml is broken): " + startupError, startupError);
            return _dispatcher!;
        }
    }

    public static void Run(Action action)
    {
        var d = Ensure();
        d.Invoke(action);
        d.Invoke(() => { }, DispatcherPriority.ApplicationIdle); // flush deferred work (Loaded, bindings, ...)
        lock (Unhandled)
        {
            if (Unhandled.Count == 0) return;
            var errs = Unhandled.ToArray();
            Unhandled.Clear();
            throw new AggregateException("Unhandled WPF dispatcher exception(s)", errs);
        }
    }

    /// <summary>Forces template application + a full layout pass without showing the window (no modal prompts on CI).</summary>
    public static void Layout(FrameworkElement element, double width = 1100, double height = 800)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }
}
