using System.ComponentModel;
using System.Diagnostics;
using Gestrel.Core.Config;
using Gestrel.Core.Diagnostics;
using Gestrel.Platform.Windows;

namespace Gestrel.Daemon;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var options = DaemonOptions.Parse(args);
        var isElevated = new WindowService().IsSelfElevated;

        // Decoupled "Run as administrator" (FR-26): when enabled and launched manually without
        // elevation, re-launch elevated once via UAC. Fall back gracefully if UAC is cancelled.
        if (!options.NoElevate && !isElevated && ShouldAutoElevate(options))
        {
            if (TryRelaunchElevated(args))
                return 0;
        }

        using var activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + options.InstanceName + ".Activate");
        using var shutdown = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + options.InstanceName + ".Shutdown");

        // FR-42: single instance; --replace asks the existing daemon to exit cleanly first.
        Mutex? mutex = null;
        var created = false;
        if (options.Replace)
        {
            shutdown.Set();
            var deadline = Environment.TickCount64 + 4000;
            while (Environment.TickCount64 < deadline)
            {
                mutex = new Mutex(true, @"Local\" + options.InstanceName, out created);
                if (created) break;
                mutex.Dispose();
                mutex = null;
                Thread.Sleep(60);
            }
        }

        if (mutex is null)
            mutex = new Mutex(true, @"Local\" + options.InstanceName, out created);

        using var instanceMutex = mutex;
        if (!created)
        {
            activate.Set();
            return 0;
        }

        using var elevatedMarker = isElevated
            ? new Mutex(true, @"Local\" + options.InstanceName + ".Elevated")
            : null;

        var logDir = DiagnosticsPackage.DefaultLogDirectory(options.Dev);
        using var log = new RollingFileLog(logDir);
        Log.SetSink(log);
        Log.MinLevel = options.Verbose || options.NoSwallow ? LogLevel.Debug : LogLevel.Info;

        var app = new DaemonApp(options, log);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            // NFR-03: release the input hooks before anything else.
            app.EmergencyShutdown();
            Log.Error("unhandled exception; exiting", e.ExceptionObject as Exception);
            log.Flush();
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("unobserved task exception", e.Exception);
            e.SetObserved();
        };

        var watcher = new Thread(() =>
        {
            WaitHandle[] handles = [activate, shutdown];
            while (true)
            {
                var idx = WaitHandle.WaitAny(handles);
                if (idx == 0)
                {
                    app.Activate();
                }
                else
                {
                    app.RequestShutdown();
                    break;
                }
            }
        })
        { IsBackground = true, Name = "Gestrel activation" };

        try
        {
            watcher.Start();
            app.Run();
            return 0;
        }
        catch (Exception ex)
        {
            app.EmergencyShutdown();
            Log.Error("fatal", ex);
            return 1;
        }
        finally
        {
            app.Dispose();
            log.Flush();
        }
    }

    private static bool ShouldAutoElevate(DaemonOptions options)
    {
        try
        {
            var store = new ConfigStore(options.ConfigDir ?? ConfigStore.DefaultDirectory(options.Dev));
            var loaded = store.LoadOrCreate();
            return loaded.Config?.Settings.StartElevated == true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryRelaunchElevated(string[] args)
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return false;
        try
        {
            var argParts = new List<string>(args.Length + 1);
            foreach (var a in args)
                argParts.Add(a.Contains(' ') || a.Contains('"') ? $"\"{a.Replace("\"", "\\\"")}\"" : a);
            argParts.Add("--no-elevate");
            var psi = new ProcessStartInfo(exe, string.Join(" ", argParts))
            {
                UseShellExecute = true,
                Verb = "runas",
            };
            Process.Start(psi)?.Dispose();
            return true;
        }
        catch (Win32Exception)
        {
            return false; // User cancelled UAC or elevation unavailable; run non-elevated.
        }
        catch
        {
            return false;
        }
    }
}
