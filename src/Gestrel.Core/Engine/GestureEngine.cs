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
/// When <see cref="LearningHandler"/> is set (FR-14), actions are suppressed and every completed
/// stroke is forwarded with its top candidate matches to the Learning Mode UI.
/// </summary>
public sealed class GestureEngine
{
    private const int HintIntervalMs = 20;

    private readonly IWindowService _windows;
    private readonly IInputInjector _injector;
    private readonly IOverlay _overlay;
    private readonly INotifier _notifier;
    private readonly IActionDispatcher _dispatcher;
    private readonly IKeyState _keys;
    private readonly IClock _clock;
    private readonly List<Point2> _stroke = new(1024);
    private readonly Dictionary<string, long> _elevatedNoticeTimes = new(StringComparer.OrdinalIgnoreCase);

    private volatile EngineConfig _config;
    private volatile Action<LearnStrokeMessage>? _learningHandler;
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
        IClock? clock = null)
    {
        _config = config;
        _windows = windows;
        _injector = injector;
        _overlay = overlay;
        _notifier = notifier;
        _dispatcher = dispatcher;
        _keys = keys;
        _clock = clock ?? SystemClock.Instance;
    }

    public EngineConfig Config
    {
        get => _config;
        set => _config = value;
    }

    /// <summary>FR-14: when non-null, gestures are captured for learning instead of executing actions.</summary>
    public Action<LearnStrokeMessage>? LearningHandler
    {
        get => _learningHandler;
        set => _learningHandler = value;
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

    /// <summary>Polled by the engine loop while drawing so pressing Esc cancels immediately even when stationary.</summary>
    public void CheckCancelKey()
    {
        if (_drawing && !_cancelled && _keys.IsDown(VirtualKeys.Escape))
            Cancel();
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
                    // FR-04: poll Esc without needing a keyboard hook.
                    Cancel();
                    break;
                }

                if (cfg.HintsEnabled || _learningHandler is not null) MaybeHint(e.X, e.Y);
                break;

            case EngineEventKind.GestureEnded:
                if (!_drawing) break;
                if (!_cancelled && _keys.IsDown(VirtualKeys.Escape))
                {
                    Cancel();
                    break;
                }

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

            case EngineEventKind.RockerTriggered:
                if (ObserveOnly || _learningHandler is not null) break;
                {
                    var rk = (RockerKind)e.Data;
                    var name = BuiltInGestures.RockerName(rk == RockerKind.None ? RockerKind.Left : rk);
                    var res = cfg.Rules.ResolveGesture(_targetApp, name);
                    Log.Info($"rocker '{name}' target={_target?.Identity.ProcessName} scope={res?.Scope}");
                    if (res is not null)
                        _dispatcher.Dispatch(res.Actions, new ActionContext(_target, name, _start, new Point2(e.X, e.Y)));
                }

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
        if (_learningHandler is not null)
        {
            var rec = _config.Recognizer.Recognize(_stroke);
            var text = rec.Accepted && rec.Name is not null
                ? Loc.T("Hint.Learning", rec.Name, rec.Score)
                : Loc.T("Hint.LearningUnrecognized");
            _overlay.ShowHint(text, rec.Accepted, x, y);
            return;
        }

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

        if (_learningHandler is { } learn)
        {
            var candidates = _config.Recognizer.TopCandidates(stroke, 3);
            var msg = new LearnStrokeMessage
            {
                Stroke = StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(stroke)),
                Accepted = r.Accepted,
                RecognizedName = r.Accepted ? r.Name : null,
                BestScore = r.Score,
                Candidates = candidates,
            };
            Log.Info($"learning stroke captured best='{r.Name}' score={r.Score:F3} accepted={r.Accepted}");
            learn(msg);
            return;
        }

        Log.Info($"gesture '{r.Name}' score={r.Score:F3} runnerUp='{r.RunnerUp}' {r.RunnerUpScore:F3} accepted={r.Accepted} " +
                 $"target={_target?.Identity.ProcessName} scope={ev.Resolution?.Scope}");
        if (ObserveOnly) return;

        if (!r.Accepted)
        {
            if (_config.NotifyUnrecognized) _notifier.Unrecognized(stroke);
            return;
        }

        if (ev.Resolution is null) return;
        _dispatcher.Dispatch(ev.Resolution.Actions, new ActionContext(_target, r.Name!, _start, end));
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
