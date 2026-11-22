using Gestrel.Core.Config;
using Gestrel.Core.Diagnostics;
using Gestrel.Core.Geometry;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Gestrel.Core.Platform;
using Gestrel.Core.Recognition;
using Gestrel.Core.Rules;

namespace Gestrel.Core.Engine;

/// <summary>Outcome of evaluating a stroke; the hint and the final action use the same function (FR-16).</summary>
public sealed record StrokeEvaluation(RecognitionResult Recognition, GestureResolution? Resolution)
{
    public string HintText =>
        !Recognition.Accepted ? Loc.T("Hint.Unrecognized")
        : Resolution is null ? Loc.T("Hint.Unbound", Recognition.Name)
        : $"{Recognition.Name} → {ActionDescriber.Describe(Resolution.Actions)}";
}

/// <summary>
/// Runs on the engine thread. Consumes <see cref="EngineEvent"/>s from the hook thread: builds the
/// stroke, drives the overlay and live hint, recognises the gesture, resolves it against the
/// rules for the window under the gesture's start point (FR-20) and dispatches the actions.
/// </summary>
public sealed class GestureEngine
{
    private const int HintIntervalMs = 40;

    private readonly IWindowService _windows;
    private readonly IInputInjector _injector;
    private readonly IOverlay _overlay;
    private readonly INotifier _notifier;
    private readonly IActionDispatcher _dispatcher;
    private readonly IKeyState _keys;
    private readonly IClock _clock;
    private readonly Action<int>? _releaseAcknowledged;
    private readonly List<Point2> _stroke = new(1024);
    private readonly Dictionary<string, long> _elevatedNoticeTimes = new(StringComparer.OrdinalIgnoreCase);

    private volatile EngineConfig _config;
    private WindowInfo? _target;
    private CompiledApp? _targetApp;
    private bool _drawing;
    private bool _cancelled;
    private long _lastHintAt;
    private int _lastHintCount;
    private Point2 _start;

    public GestureEngine(
        EngineConfig config,
        IWindowService windows,
        IInputInjector injector,
        IOverlay overlay,
        INotifier notifier,
        IActionDispatcher dispatcher,
        IKeyState keys,
        IClock? clock = null,
        Action<int>? releaseAcknowledged = null)
    {
        _config = config;
        _windows = windows;
        _injector = injector;
        _overlay = overlay;
        _notifier = notifier;
        _dispatcher = dispatcher;
        _keys = keys;
        _clock = clock ?? SystemClock.Instance;
        _releaseAcknowledged = releaseAcknowledged;
    }

    public EngineConfig Config
    {
        get => _config;
        set => _config = value;
    }

    /// <summary>When true (--no-swallow), decisions are logged but nothing is injected or executed.</summary>
    public bool ObserveOnly { get; set; }

    public bool IsDrawing => _drawing;

    /// <summary>The most recent completed stroke, for tests and the learning flow.</summary>
    public IReadOnlyList<Point2>? LastStroke { get; private set; }

    public StrokeEvaluation? LastEvaluation { get; private set; }

    public void Handle(in EngineEvent e)
    {
        try
        {
            HandleCore(e);
        }
        catch (Exception ex)
        {
            Log.Error("Engine failed handling " + e.Kind, ex);
            if (_drawing) _overlay.End();
            _drawing = false;
        }
    }

    public StrokeEvaluation Evaluate(IReadOnlyList<Point2> stroke, CompiledApp? app)
    {
        var cfg = _config;
        var r = cfg.Recognizer.Recognize(stroke);
        var res = r.Accepted && r.Name is not null ? cfg.Rules.ResolveGesture(app, r.Name) : null;
        return new StrokeEvaluation(r, res);
    }

    private void HandleCore(in EngineEvent e)
    {
        var cfg = _config;
        switch (e.Kind)
        {
            case EngineEventKind.Pressed:
                _target = _windows.GetTopLevelWindowAt(e.X, e.Y);
                _targetApp = _target is null ? null : cfg.Rules.MatchApp(_target.Identity);
                _stroke.Clear();
                _stroke.Add(new Point2(e.X, e.Y));
                _start = new Point2(e.X, e.Y);
                _cancelled = false;
                _drawing = false;
                break;

            case EngineEventKind.GestureStarted:
                _drawing = true;
                _lastHintAt = 0;
                _lastHintCount = 0;
                if (cfg.TrailEnabled) _overlay.Begin(e.X, e.Y);
                Log.Debug($"gesture start target={_target?.Identity.ProcessName}");
                break;

            case EngineEventKind.Point:
                if (!_drawing || _cancelled) break;
                _stroke.Add(new Point2(e.X, e.Y));
                if (cfg.TrailEnabled) _overlay.AddPoint(e.X, e.Y);
                if (_keys.IsDown(VirtualKeys.Escape))
                {
                    // FR-04 without a keyboard hook: poll Esc.
                    Cancel();
                    break;
                }

                if (cfg.HintsEnabled) MaybeHint(e.X, e.Y);
                break;

            case EngineEventKind.GestureEnded:
                if (!_drawing) break;
                _drawing = false;
                _overlay.End();
                if (_cancelled) break;
                _stroke.Add(new Point2(e.X, e.Y));
                Finish(new Point2(e.X, e.Y));
                break;

            case EngineEventKind.GestureCancelled:
                Cancel();
                break;

            case EngineEventKind.ReplayClick:
                if (!ObserveOnly) _injector.Click(e.Button);
                Log.Debug("replay click " + e.Button);
                break;

            case EngineEventKind.ReplayDown:
                if (!ObserveOnly) _injector.ButtonDown(e.Button);
                Log.Debug("replay down " + e.Button);
                break;

            case EngineEventKind.HotkeyFired:
                OnHotkey(e.Data, e.Data2);
                break;

            case EngineEventKind.ReleaseWithMask:
                if (!ObserveOnly) _injector.ReleaseWithMask(e.Data);
                _releaseAcknowledged?.Invoke(e.Data);
                break;

            case EngineEventKind.TargetBlocked:
                OnBlocked(e);
                break;
        }
    }

    private void MaybeHint(int x, int y)
    {
        var now = _clock.NowMs;
        if (now - _lastHintAt < HintIntervalMs || _stroke.Count == _lastHintCount) return;
        _lastHintAt = now;
        _lastHintCount = _stroke.Count;
        var ev = Evaluate(_stroke, _targetApp);
        _overlay.ShowHint(ev.HintText, ev.Recognition.Accepted && ev.Resolution is not null, x, y);
    }

    private void Cancel()
    {
        if (_drawing) _overlay.End();
        _cancelled = true;
        _drawing = false;
        Log.Debug("gesture cancelled");
    }

    private void Finish(Point2 end)
    {
        var stroke = _stroke.ToArray();
        LastStroke = stroke;
        var ev = Evaluate(stroke, _targetApp);
        LastEvaluation = ev;
        var r = ev.Recognition;
        Log.Info($"gesture '{r.Name}' score={r.Score:F3} runnerUp='{r.RunnerUp}' {r.RunnerUpScore:F3} accepted={r.Accepted} " +
                 $"target={_target?.Identity.ProcessName} scope={ev.Resolution?.Scope}");
        if (ObserveOnly) return;

        if (!r.Accepted)
        {
            if (_config.NotifyUnrecognized) _notifier.Unrecognized(stroke);
            return;
        }

        if (ev.Resolution is null) return;
        _dispatcher.Dispatch(ev.Resolution.Actions, new ActionContext(_target, r.Name!, false, _start, end));
    }

    private void OnHotkey(int bindingId, int generation)
    {
        var cfg = _config;
        if (generation != cfg.Rules.Generation)
        {
            Log.Warn("hotkey from an older configuration ignored");
            return;
        }

        var actions = cfg.Rules.HotkeyActions(bindingId);
        if (actions is null || ObserveOnly) return;
        var fg = _windows.GetForegroundWindow();
        var cursor = _windows.GetCursorPosition();
        Log.Info($"hotkey binding #{bindingId} target={fg?.Identity.ProcessName}");
        _dispatcher.Dispatch(actions, new ActionContext(fg, "hotkey#" + bindingId, true, cursor, cursor));
    }

    private void OnBlocked(in EngineEvent e)
    {
        if ((TargetVerdict)e.Data != TargetVerdict.Elevated) return;
        var w = _windows.GetTopLevelWindowAt(e.X, e.Y);
        var name = w?.Identity.ProcessName ?? "?";
        var now = _clock.NowMs;
        if (_elevatedNoticeTimes.TryGetValue(name, out var last) && now - last < 10 * 60_000) return;
        _elevatedNoticeTimes[name] = now;
        _notifier.Warning(Loc.T("Notify.Elevated.Title"), Loc.T("Notify.Elevated.Body", name));
    }
}
