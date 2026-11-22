using Gestrel.Core.Diagnostics;

namespace Gestrel.Daemon;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var options = DaemonOptions.Parse(args);

        // FR-42: single instance; a second launch only wakes the first one.
        using var mutex = new Mutex(true, @"Local\" + options.InstanceName, out var created);
        using var activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + options.InstanceName + ".Activate");
        if (!created)
        {
            activate.Set();
            return 0;
        }

        var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), options.Dev ? "Gestrel-dev" : "Gestrel", "logs");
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
            while (activate.WaitOne()) app.Activate();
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
}
