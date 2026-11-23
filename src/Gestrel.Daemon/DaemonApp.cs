using System.Diagnostics;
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

/// <summary>Composition root of the resident process (Gestrel.exe). Runs on the main (tray) thread.</summary>
internal sealed class DaemonApp : IDisposable
{
    private const int TimerWatchdog = 1;
    private const int TimerStatus = 2;
    private const int CmdPause = 100, CmdSettings = 101, CmdFolder = 102, CmdDiagnostics = 103, CmdExit = 104;

    private readonly DaemonOptions _options;
    private readonly ConfigStore _store;
    private readonly RollingFileLog _log;
    private readonly WindowService _windows = new();
    private readonly SendInputInjector _injector = new();
    private TrayHost _tray = null!;
    private TrayNotifier _notifier = null!;
    private HookEnvironment _env = null!;
    private InputStateMachine _machine = null!;
    private EngineThread _engine = null!;
    private LowLevelHooks _hooks = null!;
    private ActionDispatcher _actions = null!;
    private FileSystemWatcher? _watcher;
    private Timer? _reloadDebounce;
    private GestrelConfig _config = null!;
    private bool _paused;
    private (int X, int Y) _lastWatchdogPoint;

    public DaemonApp(DaemonOptions options, RollingFileLog log)
    {
        _options = options;
        _log = log;
        _store = new ConfigStore(options.ConfigDir ?? ConfigStore.DefaultDirectory(options.Dev));
    }

    /// <summary>NFR-03 fail-safe: unhook first, then release any modifier whose release we swallowed.</summary>
    public void EmergencyShutdown()
    {
        try
        {
            _hooks?.EmergencyUninstall();
            if (_machine is not null) SendInputInjector.ForceRelease(InputStateMachine.VirtualKeysFromReleaseMask(_machine.OutstandingReleases));
        }
        catch
        {
            // last line of defence; nothing else to do
        }
    }

    public void Run()
    {
        var loaded = _store.LoadOrCreate();
        _config = loaded.Success ? loaded.Config! : DefaultConfig.Create();
        Loc.SetLanguage(_config.Settings.Language);
        var engineConfig = EngineConfig.From(_config);

        _tray = new TrayHost();
        _notifier = new TrayNotifier(_tray);
        _env = new HookEnvironment(engineConfig.Rules, _windows.IsSelfElevated) { DisableInFullscreen = engineConfig.DisableInFullscreen };
        var runner = new ActionRunner(_windows, _injector);
        _actions = new ActionDispatcher(runner, (t, m) => _notifier.Warning(t, m));

        _engine = new EngineThread(overlay =>
        {
            overlay.Apply(_config.Settings.Trail);
            return new GestureEngine(engineConfig, _windows, _injector, overlay, _notifier, _actions, new AsyncKeyState(),
                releaseAcknowledged: vk => _machine.AcknowledgeRelease(vk))
            { ObserveOnly = _options.NoSwallow };
        });
        _machine = new InputStateMachine(_env, _engine.Sink, engineConfig.Input);
        _engine.Start();

        _hooks = new LowLevelHooks(_machine) { ObserveOnly = _options.NoSwallow, AcceptForeignInjected = _options.TestAcceptInjected };
        _hooks.Start(keyboard: engineConfig.Rules.HasAnyHotkeys);

        WireTray();
        ApplySideEffects(_config);
        WatchConfig();

        if (!loaded.Success)
            _notifier.Warning(Loc.T("Notify.ConfigError.Title"), Loc.T("Notify.ConfigError.Body", string.Join("\n", loaded.Errors.Take(3))));

        Log.Info($"Gestrel started (dev={_options.Dev}, observeOnly={_options.NoSwallow}, elevated={_windows.IsSelfElevated}, keyboardHook={_hooks.KeyboardInstalled})");
        TrayHost.RunMessageLoop();
        Log.Info("Gestrel exiting");
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _reloadDebounce?.Dispose();
        _hooks?.Dispose(); // unhook before anything else (NFR-03)
        if (_machine is not null) SendInputInjector.ForceRelease(InputStateMachine.VirtualKeysFromReleaseMask(_machine.OutstandingReleases));
        _engine?.Dispose();
        _actions?.Dispose();
        _tray?.Dispose();
    }

    /// <summary>Called when a second instance is started (FR-42): open settings.</summary>
    public void Activate() => _tray.Invoke(() => LaunchSettings());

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
        _tray.HotkeyPressed += id =>
        {
            if (id == TrayHost.PauseHotkeyId) TogglePause();
        };
        _tray.MenuProvider = () =>
        [
            new TrayMenuItem(CmdPause, Loc.T(_paused ? "Tray.Resume" : "Tray.Pause")),
            new TrayMenuItem(CmdSettings, Loc.T("Tray.Settings")),
            new TrayMenuItem(0, "", Separator: true),
            new TrayMenuItem(CmdFolder, Loc.T("Tray.OpenConfigFolder")),
            new TrayMenuItem(CmdDiagnostics, Loc.T("Tray.ExportDiagnostics")),
            new TrayMenuItem(0, "", Separator: true),
            new TrayMenuItem(CmdExit, Loc.T("Tray.Exit")),
        ];
        _tray.MenuCommand += OnMenu;
        _tray.Timer += OnTimer;
        _tray.SystemResumed += reason => _hooks.Reinstall(reason);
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
            case CmdFolder: Process.Start(new ProcessStartInfo(_store.Directory) { UseShellExecute = true })?.Dispose(); break;
            case CmdDiagnostics:
                try
                {
                    var path = DiagnosticsPackage.Create(_log.Directory, _config, Stats());
                    _notifier.Info(Loc.T("App.Name"), Loc.T("Diag.Exported", path));
                }
                catch (Exception ex)
                {
                    Log.Error("diagnostics export failed", ex);
                    _notifier.Warning(Loc.T("App.Name"), ex.Message);
                }

                break;
            case CmdExit: TrayHost.Quit(); break;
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
        if (id == TimerWatchdog) Watchdog();
        else if (id == TimerStatus)
        {
            if (_config.Settings.DisableInFullscreen) _env.FullscreenActive = FullscreenDetector.IsActive();
            UpdateTrayState();
        }
    }

    /// <summary>
    /// NFR-02. Windows silently removes a low-level hook whose callback times out. If the system saw
    /// mouse input that our hook did not, reinstall. Also drop gestures stuck without events.
    /// </summary>
    private void Watchdog()
    {
        var lastInput = SystemInput.LastInputTick();
        if (lastInput == 0) return;
        var now = Environment.TickCount64;
        var lastHook = _hooks.LastEventTick;
        var cursor = SystemInput.CursorPosition();
        var moved = cursor.X != _hooks.LastPoint.X || cursor.Y != _hooks.LastPoint.Y;
        var cursorChanged = (cursor.X, cursor.Y) != _lastWatchdogPoint;
        _lastWatchdogPoint = (cursor.X, cursor.Y);
        if (lastInput - lastHook > 1500 && moved && cursorChanged)
        {
            _hooks.Reinstall("no hook events while the mouse moved");
            _notifier.Info(Loc.T("App.Name"), Loc.T("Notify.HookRestored"));
        }

        if (_machine.State is InputStateMachine.MouseState.Pressed or InputStateMachine.MouseState.Drawing && now - lastHook > 5000)
            _machine.RequestReset();
    }

    private void UpdateTrayState()
    {
        if (_paused)
        {
            _tray.SetState(TrayState.Paused, Loc.T("Tray.Paused"));
            return;
        }

        var fg = _windows.GetForegroundWindow();
        var app = fg is null ? null : _engine.Engine.Config.Rules.MatchApp(fg.Identity);
        if (app?.Disabled == true || (_env.FullscreenActive && _config.Settings.DisableInFullscreen))
            _tray.SetState(TrayState.DisabledHere, Loc.T("Tray.DisabledHere", app?.Name ?? fg?.Identity.ProcessName ?? "?"));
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
        _hooks.SetKeyboard(ec.Rules.HasAnyHotkeys);
        ApplySideEffects(cfg);
        UpdateTrayState();
        _notifier.Info(Loc.T("App.Name"), Loc.T("Notify.ConfigReloaded"));
        Log.Info($"config reloaded (gestures={cfg.Gestures.Count}, apps={cfg.Apps.Count}, warnings={r.Warnings.Count()})");
    }

    private void ApplySideEffects(GestrelConfig cfg)
    {
        KeyCombo.TryParse(cfg.Settings.PauseHotkey, out var pause, out _);
        _tray.RegisterPauseHotkey(pause);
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

    private string Stats() =>
        $"Hook latency: {_hooks.Latency.Describe()}\nHook reinstalls: {_hooks.ReinstallCount}\nKeyboard hook: {_hooks.KeyboardInstalled}\n" +
        $"Queue drops: {_engine.Sink.Queue.Dropped}\nPaused: {_paused}\nElevated: {_windows.IsSelfElevated}\nConfig dir: {_store.Directory}";

    private static byte[] ToBytes(double[] flat)
    {
        var bytes = new byte[flat.Length * 4];
        for (var i = 0; i < flat.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 4), (float)flat[i]);
        return bytes;
    }
}
