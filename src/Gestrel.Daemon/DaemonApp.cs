using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Gestrel.Actions;
using Gestrel.Core.Config;
using Gestrel.Core.Diagnostics;
using Gestrel.Core.Engine;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Gestrel.Platform.Windows;
using Gestrel.Platform.Windows.Hooks;
using Gestrel.Platform.Windows.Tray;

namespace Gestrel.Daemon;

/// <summary>
/// Wires every subsystem of the resident process (Gestrel.exe): config store + watcher,
/// low-level mouse hook, engine thread, action worker, tray icon, learning-mode pipe and watchdog.
/// </summary>
internal sealed class DaemonApp : IDisposable
{
    private const int TimerWatchdog = 1;
    private const int TimerStatus = 2;
    private const int CmdPause = 101;
    private const int CmdSettings = 102;
    private const int CmdLearning = 103;
    private const int CmdFolder = 104;
    private const int CmdExit = 106;

    private readonly DaemonOptions _options;
    private readonly RollingFileLog _log;
    private readonly ConfigStore _store;
    private readonly WindowService _windows = new();
    private readonly SendInputInjector _injector = new();

    private GestrelConfig _config = null!;
    private TrayHost _tray = null!;
    private TrayNotifier _notifier = null!;
    private HookEnvironment _env = null!;
    private ActionDispatcher _actions = null!;
    private EngineThread _engine = null!;
    private InputStateMachine _machine = null!;
    private LowLevelHooks _hooks = null!;
    private LearningBridge _learning = null!;
    private FileSystemWatcher? _watcher;
    private Timer? _reloadDebounce;
    private bool _paused;
    private bool _learningActive;
    private bool _lastConfigFailed;
    private (int X, int Y) _lastWatchdogPoint;
    private nint _lastFgHwnd;
    private int _lastFgRulesGen = -1;
    private bool _lastFgDisabled;
    private string? _lastFgProcessName;
    private bool _idleTrimmed;
    private bool _sessionLocked;
    private long _resumeGraceUntilTick;

    public DaemonApp(DaemonOptions options, RollingFileLog log)
    {
        _options = options;
        _log = log;
        _store = new ConfigStore(options.ConfigDir ?? ConfigStore.DefaultDirectory(options.Dev));
    }

    /// <summary>NFR-03: crash path. Remove the mouse hook first.</summary>
    public void EmergencyShutdown()
    {
        try
        {
            _hooks?.EmergencyUninstall();
        }
        catch
        {
            // last line of defence; nothing else to do
        }
    }

    public void Run()
    {
        // Initialize system language before LoadOrCreate so first-run default descriptions match OS locale.
        Loc.SetLanguage("auto");
        var loaded = _store.LoadOrCreate();
        _config = loaded.Success ? loaded.Config! : DefaultConfig.Create();
        _lastConfigFailed = !loaded.Success;
        Loc.SetLanguage(_config.Settings.Language);
        var engineConfig = EngineConfig.From(_config);

        _tray = new TrayHost();
        _tray.SetColorScheme(_config.Settings.ColorScheme);
        _notifier = new TrayNotifier(_tray);
        _env = new HookEnvironment(engineConfig.Rules, _windows.IsSelfElevated) { DisableInFullscreen = engineConfig.DisableInFullscreen };
        var runner = new ActionRunner(_windows, _injector);
        _actions = new ActionDispatcher(runner, (t, m) => _notifier.Warning(t, m));

        _engine = new EngineThread(overlay =>
        {
            overlay.Apply(_config.Settings.Trail);
            return new GestureEngine(engineConfig, _windows, _injector, overlay, _notifier, _actions, new AsyncKeyState())
            { ObserveOnly = _options.NoSwallow };
        });
        _machine = new InputStateMachine(_env, _engine.Sink, engineConfig.Input);
        _engine.Start();

        var learnPipe = _options.Dev ? "Gestrel.Learn.Dev" : "Gestrel.Learn";
        _learning = new LearningBridge(learnPipe, OnLearningModeChanged);
        _learning.Start();

        _hooks = new LowLevelHooks(_machine) { ObserveOnly = _options.NoSwallow, AcceptForeignInjected = _options.TestAcceptInjected };
        _hooks.Start();

        WireTray();
        ApplySideEffects(_config);
        WatchConfig();

        if (!loaded.Success)
            _notifier.Warning(Loc.T("Notify.ConfigError.Title"), Loc.T("Notify.ConfigError.Body", string.Join("\n", loaded.Errors.Take(3))));

        Log.Info($"Gestrel started (dev={_options.Dev}, observeOnly={_options.NoSwallow}, elevated={_windows.IsSelfElevated})");
        TrayHost.RunMessageLoop();
        Log.Info("Gestrel exiting");
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _reloadDebounce?.Dispose();
        _learning?.Dispose();
        _hooks?.Dispose(); // unhook before anything else (NFR-03)
        _engine?.Dispose();
        _actions?.Dispose();
        _tray?.Dispose();
    }

    /// <summary>Called when a second instance is started (FR-42): open settings.</summary>
    public void Activate() => _tray.Invoke(() => LaunchSettings());

    /// <summary>Gracefully stops the daemon so an elevated/replacement instance can take over.</summary>
    public void RequestShutdown() => _tray?.Invoke(TrayHost.Quit);

    private void OnLearningModeChanged(bool active)
    {
        _learningActive = active;
        _env.LearningMode = active;
        _engine.Engine.LearningHandler = active ? _learning.Send : null;
        _tray.Invoke(UpdateTrayState);
    }

    private void WireTray()
    {
        _tray.Show(TrayState.Running, Loc.T("Tray.Running"));
        _tray.StartTimer(TimerWatchdog, 1000);
        _tray.StartTimer(TimerStatus, 500);
        _tray.LeftClick += TogglePause;
        _tray.BalloonClicked += () =>
        {
            if (_notifier.LastUnrecognized is { } stroke) LaunchSettings("--learn", Convert.ToBase64String(ToBytes(stroke)));
        };
        _tray.MenuProvider = () =>
        [
            new TrayMenuItem(CmdPause, Loc.T(_paused ? "Tray.Resume" : "Tray.Pause")),
            new TrayMenuItem(CmdSettings, Loc.T("Tray.Settings")),
            new TrayMenuItem(CmdLearning, Loc.T("Tray.LearningMode")),
            new TrayMenuItem(0, "", Separator: true),
            new TrayMenuItem(CmdFolder, Loc.T("Tray.OpenConfigFolder")),
            new TrayMenuItem(0, "", Separator: true),
            new TrayMenuItem(CmdExit, Loc.T("Tray.Exit")),
        ];
        _tray.MenuCommand += OnMenu;
        _tray.Timer += OnTimer;
        _tray.SessionLocked += () => _sessionLocked = true;
        _tray.SystemResumed += reason =>
        {
            _sessionLocked = false;
            var pos = SystemInput.CursorPosition();
            _lastWatchdogPoint = (pos.X, pos.Y);
            _hooks.ResetWatchdogBaseline(pos.X, pos.Y);
            _resumeGraceUntilTick = Environment.TickCount64 + 5000;
            _hooks.Reinstall(reason);
        };
        _tray.EndSession += () =>
        {
            _hooks.EmergencyUninstall();
            _log.Flush();
        };
    }

    private void OnMenu(int cmd)
    {
        switch (cmd)
        {
            case CmdPause: TogglePause(); break;
            case CmdSettings: LaunchSettings(); break;
            case CmdLearning: LaunchSettings("--learning-mode"); break;
            case CmdFolder: Process.Start(new ProcessStartInfo(_store.Directory) { UseShellExecute = true })?.Dispose(); break;
            case CmdExit:
                NotifySettingsExit();
                TrayHost.Quit();
                break;
        }
    }

    private void NotifySettingsExit()
    {
        try
        {
            var pipeName = _options.Dev ? "Gestrel.Settings.Activate.Dev" : "Gestrel.Settings.Activate";
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(150);
            var data = Encoding.UTF8.GetBytes("exit\n");
            client.Write(data, 0, data.Length);
            client.Flush();
        }
        catch
        {
            // Settings window is not open or already exiting.
        }
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _env.Paused = _paused;
        if (_paused) _machine.RequestReset();
        UpdateTrayState();
        Log.Info(_paused ? "paused" : "resumed");
    }

    private void OnTimer(int id)
    {
        if (id == TimerWatchdog)
        {
            Watchdog();
            return;
        }

        if (id != TimerStatus) return;

        var now = Environment.TickCount64;
        var lastInput = SystemInput.LastInputTick();
        var idleMs = lastInput > 0 ? Math.Max(0, now - lastInput) : 0;
        if (idleMs < 30_000)
        {
            _idleTrimmed = false;
        }
        else if (idleMs >= 300_000 && !_idleTrimmed && !_engine.Engine.IsDrawing)
        {
            _idleTrimmed = true;
            GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
            SystemInput.TrimWorkingSet();
        }

        // During extended idle with unchanged foreground window and rules, skip redundant polling.
        var fgHwnd = _windows.GetForegroundWindowHandle();
        var rulesGen = _engine.Engine.Config.Rules.Generation;
        if (idleMs >= 30_000 && fgHwnd == _lastFgHwnd && rulesGen == _lastFgRulesGen && !_learningActive && !_paused)
            return;

        if (_config.Settings.DisableInFullscreen) _env.FullscreenActive = FullscreenDetector.IsActive();
        UpdateTrayState(fgHwnd, idleMs);
    }

    /// <summary>
    /// NFR-02. Windows silently removes a low-level hook whose callback times out. If the system saw
    /// mouse input that our hook did not, silently reinstall (logged; no intrusive toast after lock/unlock).
    /// Also drop gestures stuck without events.
    /// </summary>
    private void Watchdog()
    {
        if (_sessionLocked) return;
        var now = Environment.TickCount64;
        if (now < _resumeGraceUntilTick) return;

        var lastInput = SystemInput.LastInputTick();
        if (lastInput == 0) return;
        var lastHook = _hooks.LastEventTick;
        var cursor = SystemInput.CursorPosition();
        var moved = cursor.X != _hooks.LastPoint.X || cursor.Y != _hooks.LastPoint.Y;
        var cursorChanged = (cursor.X, cursor.Y) != _lastWatchdogPoint;
        _lastWatchdogPoint = (cursor.X, cursor.Y);
        if (lastInput - lastHook > 1500 && moved && cursorChanged)
        {
            _hooks.ResetWatchdogBaseline(cursor.X, cursor.Y);
            _hooks.Reinstall("no hook events while the mouse moved");
        }

        if (_machine.State is InputStateMachine.MouseState.Pressed or InputStateMachine.MouseState.Drawing && now - lastHook > 5000)
            _machine.RequestReset();
    }

    private void UpdateTrayState() => UpdateTrayState(_windows.GetForegroundWindowHandle(), idleMs: 0);

    private void UpdateTrayState(nint fgHwnd, long idleMs)
    {
        if (_learningActive)
        {
            _tray.SetState(TrayState.Running, Loc.T("Tray.Learning"));
            return;
        }

        if (_paused)
        {
            _tray.SetState(TrayState.Paused, Loc.T("Tray.Paused"));
            return;
        }

        var rules = _engine.Engine.Config.Rules;
        var needDescribe = fgHwnd != _lastFgHwnd
            || rules.Generation != _lastFgRulesGen
            || (rules.HasTitleDisableRules && idleMs < 5_000);

        if (needDescribe)
        {
            _lastFgHwnd = fgHwnd;
            _lastFgRulesGen = rules.Generation;
            var fg = fgHwnd == 0 ? null : WindowService.Describe(fgHwnd);
            _lastFgDisabled = fg is not null && rules.IsDisabled(fg.Identity);
            _lastFgProcessName = fg?.Identity.ProcessName;
        }

        if (_lastFgDisabled || (_env.FullscreenActive && _config.Settings.DisableInFullscreen))
            _tray.SetState(TrayState.DisabledHere, Loc.T("Tray.DisabledHere", _lastFgProcessName ?? "?"));
        else
            _tray.SetState(TrayState.Running, Loc.T("Tray.Running"));
    }

    private void WatchConfig()
    {
        // Watch all files in the config directory and filter by name so atomic File.Move
        // replacements (config.json.tmp -> config.json) are always caught on Windows.
        _watcher = new FileSystemWatcher(_store.Directory, "*")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
            EnableRaisingEvents = true,
        };
        _reloadDebounce = new Timer(_ => _tray.Invoke(Reload));
        void ScheduleIfConfig(string? name)
        {
            if (string.Equals(name, ConfigStore.FileName, StringComparison.OrdinalIgnoreCase))
                _reloadDebounce.Change(300, Timeout.Infinite);
        }

        _watcher.Changed += (_, e) => ScheduleIfConfig(e.Name);
        _watcher.Created += (_, e) => ScheduleIfConfig(e.Name);
        _watcher.Renamed += (_, e) => ScheduleIfConfig(e.Name);
    }

    /// <summary>FR-40: hot reload; on error keep the previous valid config and report the line.</summary>
    private void Reload()
    {
        var r = _store.Load();
        if (!r.Success)
        {
            _lastConfigFailed = true;
            Log.Warn("config rejected: " + string.Join("; ", r.Errors));
            _notifier.Warning(Loc.T("Notify.ConfigError.Title"), Loc.T("Notify.ConfigError.Body", string.Join("\n", r.Errors.Take(3))));
            return;
        }

        var cfg = r.Config!;
        EngineConfig ec;
        try
        {
            ec = EngineConfig.From(cfg);
        }
        catch (Exception ex)
        {
            _lastConfigFailed = true;
            Log.Error("config could not be compiled", ex);
            _notifier.Warning(Loc.T("Notify.ConfigError.Title"), Loc.T("Notify.ConfigError.Body", ex.Message));
            return;
        }

        _config = cfg;
        Loc.SetLanguage(cfg.Settings.Language);
        _env.Rules = ec.Rules;
        _env.DisableInFullscreen = ec.DisableInFullscreen;
        _machine.Settings = ec.Input;
        _engine.Engine.Config = ec;
        _engine.Overlay.Apply(cfg.Settings.Trail);
        _tray.SetColorScheme(cfg.Settings.ColorScheme);
        ApplySideEffects(cfg);
        UpdateTrayState();
        if (_lastConfigFailed)
        {
            _lastConfigFailed = false;
            _notifier.Info(Loc.T("App.Name"), Loc.T("Notify.ConfigReloaded"));
        }

        Log.Info($"config reloaded (gestures={cfg.Gestures.Count}, apps={cfg.Apps.Count}, disabled={cfg.DisabledApps.Count}, warnings={r.Warnings.Count()})");
    }

    private void ApplySideEffects(GestrelConfig cfg)
    {
        if (_options.Dev) return;
        try
        {
            // The elevated logon task (FR-26) is managed by the settings program; avoid double start.
            Autostart.Apply("Gestrel", Environment.ProcessPath!, cfg.Settings.StartWithWindows && !cfg.Settings.StartElevated);
        }
        catch (Exception ex)
        {
            Log.Warn("autostart update failed", ex);
        }
    }

    private void LaunchSettings(params string[] extra)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Gestrel.Settings.exe");
        if (!File.Exists(exe))
        {
            Log.Warn("settings program not found: " + exe);
            Process.Start(new ProcessStartInfo(_store.ConfigPath) { UseShellExecute = true })?.Dispose();
            return;
        }

        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        psi.ArgumentList.Add("--config-dir");
        psi.ArgumentList.Add(_store.Directory);
        if (_options.Dev) psi.ArgumentList.Add("--dev");
        foreach (var a in extra) psi.ArgumentList.Add(a);
        try
        {
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("cannot start settings", ex);
            _notifier.Warning(Loc.T("App.Name"), ex.Message);
        }
    }

    private static byte[] ToBytes(double[] flat)
    {
        var bytes = new byte[flat.Length * 4];
        for (var i = 0; i < flat.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 4), (float)flat[i]);
        return bytes;
    }
}
