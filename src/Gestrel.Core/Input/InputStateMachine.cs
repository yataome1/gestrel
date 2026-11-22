namespace Gestrel.Core.Input;

/// <summary>
/// The hook-thread decision maker: for every low-level mouse/keyboard event decide synchronously
/// whether to swallow or pass it, and post work for the engine thread. Contains no Win32 calls,
/// no I/O, no locks and allocates nothing after construction (NFR-01), so it can be tested by
/// replaying recorded event streams with a fake clock (FR-01..04, FR-06, FR-50..53).
/// Not thread-safe: <see cref="Process"/> must only be called from one thread.
/// </summary>
public sealed class InputStateMachine
{
    private readonly IInputEnvironment _env;
    private readonly IEngineSink _sink;
    private readonly ulong[] _swallowedKeys = new ulong[4];
    private volatile InputSettings _settings;
    private volatile bool _resetRequested;

    private MouseState _state;
    private MouseButton _active;
    private int _downX;
    private int _downY;
    private long _downTime;
    private double _thresholdSq;
    private int _suppressedButtons;

    private int _sideMods; // one bit per physical modifier key (L/R)
    private bool _maskWin;
    private bool _maskAlt;
    private bool _escSwallowed;
    private int _outstandingReleases; // bit per swallowed Win/Alt release not yet re-injected

    public InputStateMachine(IInputEnvironment env, IEngineSink sink, InputSettings? settings = null)
    {
        _env = env;
        _sink = sink;
        _settings = settings ?? InputSettings.Default;
    }

    public enum MouseState : byte
    {
        Idle,
        Pressed,
        Drawing,
        Cancelled,
        PassThrough,
    }

    public MouseState State => _state;

    /// <summary>Settings swap is atomic; an ongoing gesture keeps its trigger button.</summary>
    public InputSettings Settings
    {
        get => _settings;
        set => _settings = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Asks the hook thread to drop any in-flight gesture on its next event (watchdog, NFR-02).</summary>
    public void RequestReset() => _resetRequested = true;

    /// <summary>Bit mask of Win/Alt releases swallowed but not yet re-injected (NFR-03 fail-safe).</summary>
    public int OutstandingReleases => Volatile.Read(ref _outstandingReleases);

    /// <summary>Called by the engine once it has injected the release for <paramref name="vk"/>.</summary>
    public void AcknowledgeRelease(int vk) => Interlocked.And(ref _outstandingReleases, ~ReleaseBit(vk));

    public static int ReleaseBit(int vk) => vk switch
    {
        VirtualKeys.LWin => 1,
        VirtualKeys.RWin => 2,
        VirtualKeys.LMenu or VirtualKeys.Menu => 4,
        VirtualKeys.RMenu => 8,
        _ => 0,
    };

    public static IEnumerable<int> VirtualKeysFromReleaseMask(int mask)
    {
        if ((mask & 1) != 0) yield return VirtualKeys.LWin;
        if ((mask & 2) != 0) yield return VirtualKeys.RWin;
        if ((mask & 4) != 0) yield return VirtualKeys.LMenu;
        if ((mask & 8) != 0) yield return VirtualKeys.RMenu;
    }

    public Modifiers CurrentModifiers => ToModifiers(_sideMods);

    public HookDecision Process(in RawInput e)
    {
        if (_resetRequested)
        {
            _resetRequested = false;
            if (_state is MouseState.Pressed or MouseState.Drawing)
                _sink.Post(new EngineEvent(EngineEventKind.GestureCancelled, _active, e.X, e.Y, e.Time));
            _state = MouseState.Idle;
            _suppressedButtons = 0;
        }

        // FR-06: only real mice/keyboards drive gestures and hotkeys; everything else passes untouched.
        if (e.Origin != EventOrigin.Physical) return HookDecision.Pass;

        return e.Kind switch
        {
            RawKind.MouseMove => OnMove(e),
            RawKind.MouseDown => OnDown(e),
            RawKind.MouseUp => OnUp(e),
            RawKind.KeyDown => OnKeyDown(e),
            RawKind.KeyUp => OnKeyUp(e),
            _ => HookDecision.Pass,
        };
    }

    private HookDecision OnDown(in RawInput e)
    {
        switch (_state)
        {
            case MouseState.Idle:
                {
                    var s = _settings;
                    if (!s.GesturesEnabled || e.Button != s.TriggerButton || e.Modifiers != s.TriggerModifiers)
                        return HookDecision.Pass;

                    var verdict = _env.QueryTarget(e.X, e.Y, out var scale);
                    if (verdict != TargetVerdict.Allowed)
                    {
                        if (verdict == TargetVerdict.Elevated)
                            _sink.Post(new EngineEvent(EngineEventKind.TargetBlocked, e.Button, e.X, e.Y, e.Time, (int)verdict));
                        return HookDecision.Pass; // FR-23/25/26: behave exactly as if not installed
                    }

                    if (scale <= 0) scale = 1;
                    var threshold = s.MoveThresholdDip * scale;
                    _thresholdSq = threshold * threshold;
                    _active = e.Button;
                    _downX = e.X;
                    _downY = e.Y;
                    _downTime = e.Time;
                    _state = MouseState.Pressed;
                    _sink.Post(new EngineEvent(EngineEventKind.Pressed, e.Button, e.X, e.Y, e.Time));
                    return HookDecision.Swallow;
                }

            case MouseState.Pressed:
                // Another button while the trigger is held: hand both to the application in order.
                _sink.Post(new EngineEvent(EngineEventKind.ReplayDown, _active, e.X, e.Y, e.Time));
                _sink.Post(new EngineEvent(EngineEventKind.ReplayDown, e.Button, e.X, e.Y, e.Time));
                _state = MouseState.PassThrough;
                return HookDecision.Swallow;

            case MouseState.Drawing:
                // FR-04: another button cancels; swallow it and its release, replay nothing.
                _sink.Post(new EngineEvent(EngineEventKind.GestureCancelled, e.Button, e.X, e.Y, e.Time));
                Suppress(e.Button);
                _state = MouseState.Cancelled;
                return HookDecision.Swallow;

            case MouseState.Cancelled:
                Suppress(e.Button);
                return HookDecision.Swallow;

            default:
                return HookDecision.Pass;
        }
    }

    private HookDecision OnUp(in RawInput e)
    {
        if (e.Button == _active)
        {
            switch (_state)
            {
                case MouseState.Pressed:
                    // FR-02: it was a click. Give the application its click back.
                    _state = MouseState.Idle;
                    _sink.Post(new EngineEvent(EngineEventKind.ReplayClick, _active, e.X, e.Y, e.Time));
                    return HookDecision.Swallow;
                case MouseState.Drawing:
                    _state = MouseState.Idle;
                    _sink.Post(new EngineEvent(EngineEventKind.GestureEnded, _active, e.X, e.Y, e.Time));
                    return HookDecision.Swallow;
                case MouseState.Cancelled:
                    _state = MouseState.Idle;
                    return HookDecision.Swallow;
                case MouseState.PassThrough:
                    _state = MouseState.Idle;
                    return HookDecision.Pass;
            }
        }

        if (IsSuppressed(e.Button))
        {
            Unsuppress(e.Button);
            return HookDecision.Swallow;
        }

        return HookDecision.Pass;
    }

    private HookDecision OnMove(in RawInput e)
    {
        // Moves always pass: the cursor must keep following the hand.
        if (_state == MouseState.Pressed)
        {
            double dx = e.X - _downX, dy = e.Y - _downY;
            if ((dx * dx) + (dy * dy) > _thresholdSq)
            {
                if (e.Time - _downTime >= _settings.HoldTimeoutMs)
                {
                    // FR-03: held still, then moved → native drag.
                    _sink.Post(new EngineEvent(EngineEventKind.ReplayDown, _active, e.X, e.Y, e.Time));
                    _state = MouseState.PassThrough;
                }
                else
                {
                    _state = MouseState.Drawing;
                    _sink.Post(new EngineEvent(EngineEventKind.GestureStarted, _active, _downX, _downY, _downTime));
                    _sink.Post(new EngineEvent(EngineEventKind.Point, _active, e.X, e.Y, e.Time));
                }
            }
        }
        else if (_state == MouseState.Drawing)
        {
            _sink.Post(new EngineEvent(EngineEventKind.Point, _active, e.X, e.Y, e.Time));
        }

        return HookDecision.Pass;
    }

    private HookDecision OnKeyDown(in RawInput e)
    {
        var vk = e.VirtualKey;
        var sideBit = SideBit(vk);
        if (sideBit != 0)
        {
            _sideMods |= sideBit;
            return HookDecision.Pass; // never swallow modifier presses (NFR-03)
        }

        if (vk == VirtualKeys.Escape && _state == MouseState.Drawing)
        {
            _sink.Post(new EngineEvent(EngineEventKind.GestureCancelled, _active, 0, 0, e.Time));
            _state = MouseState.Cancelled;
            _escSwallowed = true;
            return HookDecision.Swallow;
        }

        if (IsKeySwallowed(vk)) return HookDecision.Swallow; // auto-repeat of a fired hotkey

        var mods = ToModifiers(_sideMods);
        if (_env.TryResolveHotkey(new KeyCombo(mods, vk), out var id, out var gen))
        {
            _sink.Post(new EngineEvent(EngineEventKind.HotkeyFired, MouseButton.None, 0, 0, e.Time, id, gen));
            SetKeySwallowed(vk, true);
            if ((mods & Modifiers.Win) != 0) _maskWin = true;
            if ((mods & Modifiers.Alt) != 0) _maskAlt = true;
            return HookDecision.Swallow;
        }

        return HookDecision.Pass;
    }

    private HookDecision OnKeyUp(in RawInput e)
    {
        var vk = e.VirtualKey;
        if (vk == VirtualKeys.Escape && _escSwallowed)
        {
            _escSwallowed = false;
            return HookDecision.Swallow;
        }

        if (IsKeySwallowed(vk))
        {
            SetKeySwallowed(vk, false);
            return HookDecision.Swallow;
        }

        var sideBit = SideBit(vk);
        if (sideBit == 0) return HookDecision.Pass;
        _sideMods &= ~sideBit;
        var mod = VirtualKeys.ModifierOf(vk);
        if (mod == Modifiers.Win && _maskWin)
        {
            if ((ToModifiers(_sideMods) & Modifiers.Win) == 0) _maskWin = false;
            return SwallowForMaskedRelease(vk, e.Time);
        }

        if (mod == Modifiers.Alt && _maskAlt)
        {
            if ((ToModifiers(_sideMods) & Modifiers.Alt) == 0) _maskAlt = false;
            return SwallowForMaskedRelease(vk, e.Time);
        }

        return HookDecision.Pass;
    }

    private HookDecision SwallowForMaskedRelease(int vk, long time)
    {
        var bit = ReleaseBit(vk);
        if (bit == 0) return HookDecision.Pass;
        Interlocked.Or(ref _outstandingReleases, bit);
        if (!_sink.Post(new EngineEvent(EngineEventKind.ReleaseWithMask, MouseButton.None, 0, 0, time, vk)))
        {
            // Queue full: never risk a stuck modifier — let the release through unmasked.
            Interlocked.And(ref _outstandingReleases, ~bit);
            return HookDecision.Pass;
        }

        return HookDecision.Swallow;
    }

    private static int SideBit(int vk) => vk switch
    {
        VirtualKeys.LShift or VirtualKeys.Shift => 1 << 0,
        VirtualKeys.RShift => 1 << 1,
        VirtualKeys.LControl or VirtualKeys.Control => 1 << 2,
        VirtualKeys.RControl => 1 << 3,
        VirtualKeys.LMenu or VirtualKeys.Menu => 1 << 4,
        VirtualKeys.RMenu => 1 << 5,
        VirtualKeys.LWin => 1 << 6,
        VirtualKeys.RWin => 1 << 7,
        _ => 0,
    };

    private static Modifiers ToModifiers(int side)
    {
        var m = Modifiers.None;
        if ((side & 0b11) != 0) m |= Modifiers.Shift;
        if ((side & 0b1100) != 0) m |= Modifiers.Ctrl;
        if ((side & 0b110000) != 0) m |= Modifiers.Alt;
        if ((side & 0b11000000) != 0) m |= Modifiers.Win;
        return m;
    }

    private void Suppress(MouseButton b) => _suppressedButtons |= 1 << (int)b;

    private void Unsuppress(MouseButton b) => _suppressedButtons &= ~(1 << (int)b);

    private bool IsSuppressed(MouseButton b) => (_suppressedButtons & (1 << (int)b)) != 0;

    private bool IsKeySwallowed(int vk) => (uint)vk < 256 && (_swallowedKeys[vk >> 6] & (1UL << (vk & 63))) != 0;

    private void SetKeySwallowed(int vk, bool on)
    {
        if ((uint)vk >= 256) return;
        if (on) _swallowedKeys[vk >> 6] |= 1UL << (vk & 63);
        else _swallowedKeys[vk >> 6] &= ~(1UL << (vk & 63));
    }
}
