using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Gestrel.Core.Diagnostics;
using Gestrel.Core.Input;
using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows.Hooks;

/// <summary>
/// Owns WH_MOUSE_LL / WH_KEYBOARD_LL on a dedicated thread with its own message loop.
/// The callbacks decode the event, ask the <see cref="InputStateMachine"/> and return. They do no
/// I/O, take no locks and allocate nothing (NFR-01). Callback latency is recorded in a histogram.
/// </summary>
public sealed unsafe class LowLevelHooks : IDisposable
{
    /// <summary>dwExtraInfo tag on every event Gestrel injects ("GSTR").</summary>
    public const nuint InjectionTag = 0x47535452;

    private const uint MsgInstall = Win32.WM_APP + 1;
    private const uint MsgUninstall = Win32.WM_APP + 2;
    private const uint MsgKeyboard = Win32.WM_APP + 3;
    private const nuint TouchSignatureMask = 0xFFFFFF00;
    private const nuint TouchSignature = 0xFF515700;

    private static LowLevelHooks? s_instance;

    private readonly InputStateMachine _machine;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private nint _mouseHook;
    private nint _keyboardHook;
    private volatile bool _wantKeyboard;

    public LowLevelHooks(InputStateMachine machine)
    {
        _machine = machine;
        _thread = new Thread(Run) { IsBackground = true, Name = "Gestrel hooks", Priority = ThreadPriority.Highest };
    }

    /// <summary>When true, decisions are computed but every event is passed (--no-swallow).</summary>
    public bool ObserveOnly { get; set; }

    /// <summary>Treat events injected by other programs as physical (integration tests only).</summary>
    public bool AcceptForeignInjected { get; set; }

    public long LastEventTick => Volatile.Read(ref _lastEventTick);

    public (int X, int Y) LastPoint => (_lastPoint.X, _lastPoint.Y);

    public HookLatencyHistogram Latency { get; } = new();

    public int ReinstallCount => _reinstalls;

    public bool KeyboardInstalled => _keyboardHook != 0;

    private long _lastEventTick;
    private POINT _lastPoint;
    private int _reinstalls;

    public void Start(bool keyboard)
    {
        if (Interlocked.CompareExchange(ref s_instance, this, null) is not null)
            throw new InvalidOperationException("Only one hook owner per process.");
        _wantKeyboard = keyboard;
        _thread.Start();
        _ready.Wait();
    }

    /// <summary>FR-53: install or remove the keyboard hook when hotkeys are toggled.</summary>
    public void SetKeyboard(bool enabled)
    {
        _wantKeyboard = enabled;
        User32.PostThreadMessageW(_threadId, MsgKeyboard, 0, 0);
    }

    /// <summary>NFR-02: reinstall after Windows silently removed a hook (timeout, session change, resume).</summary>
    public void Reinstall(string reason)
    {
        Interlocked.Increment(ref _reinstalls);
        Log.Warn("reinstalling hooks: " + reason);
        User32.PostThreadMessageW(_threadId, MsgInstall, 0, 0);
    }

    /// <summary>NFR-03: called from crash handlers on any thread. Unhooks synchronously where possible.</summary>
    public void EmergencyUninstall()
    {
        var m = Interlocked.Exchange(ref _mouseHook, 0);
        var k = Interlocked.Exchange(ref _keyboardHook, 0);
        if (m != 0) User32.UnhookWindowsHookEx(m);
        if (k != 0) User32.UnhookWindowsHookEx(k);
    }

    public void Dispose()
    {
        if (_threadId != 0)
        {
            User32.PostThreadMessageW(_threadId, MsgUninstall, 0, 0);
            User32.PostThreadMessageW(_threadId, Win32.WM_QUIT, 0, 0);
            _thread.Join(2000);
        }

        EmergencyUninstall();
        Interlocked.CompareExchange(ref s_instance, null, this);
    }

    private void Run()
    {
        _threadId = Kernel32.GetCurrentThreadId();
        MSG msg;
        User32.PeekMessageW(&msg, 0, 0, 0, 0); // create the message queue
        Install();
        _ready.Set();
        while (User32.GetMessageW(&msg, 0, 0, 0) > 0)
        {
            switch (msg.message)
            {
                case MsgInstall:
                    Uninstall();
                    Install();
                    break;
                case MsgUninstall:
                    Uninstall();
                    break;
                case MsgKeyboard:
                    InstallKeyboardIfWanted();
                    break;
                default:
                    User32.TranslateMessage(&msg);
                    User32.DispatchMessageW(&msg);
                    break;
            }
        }

        Uninstall();
    }

    private void Install()
    {
        var module = Kernel32.GetModuleHandleW(null);
        _mouseHook = User32.SetWindowsHookExW(Win32.WH_MOUSE_LL, &MouseProc, module, 0);
        if (_mouseHook == 0) Log.Error($"SetWindowsHookEx(WH_MOUSE_LL) failed: {Marshal.GetLastPInvokeError()}");
        InstallKeyboardIfWanted();
        _lastEventTick = Environment.TickCount64;
    }

    private void InstallKeyboardIfWanted()
    {
        if (_wantKeyboard && _keyboardHook == 0)
        {
            _keyboardHook = User32.SetWindowsHookExW(Win32.WH_KEYBOARD_LL, &KeyboardProc, Kernel32.GetModuleHandleW(null), 0);
            if (_keyboardHook == 0) Log.Error($"SetWindowsHookEx(WH_KEYBOARD_LL) failed: {Marshal.GetLastPInvokeError()}");
            else Log.Info("keyboard hook installed");
        }
        else if (!_wantKeyboard && _keyboardHook != 0)
        {
            User32.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = 0;
            Log.Info("keyboard hook removed");
        }
    }

    private void Uninstall()
    {
        if (_mouseHook != 0) User32.UnhookWindowsHookEx(_mouseHook);
        if (_keyboardHook != 0) User32.UnhookWindowsHookEx(_keyboardHook);
        _mouseHook = 0;
        _keyboardHook = 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint MouseProc(int nCode, nint wParam, nint lParam)
    {
        var self = s_instance;
        if (nCode >= 0 && self is not null)
        {
            try
            {
                if (self.OnMouse((uint)wParam, (MSLLHOOKSTRUCT*)lParam)) return 1;
            }
            catch
            {
                // Never let an exception cross the native boundary; pass the event.
            }
        }

        return User32.CallNextHookEx(0, nCode, wParam, lParam);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint KeyboardProc(int nCode, nint wParam, nint lParam)
    {
        var self = s_instance;
        if (nCode >= 0 && self is not null)
        {
            try
            {
                if (self.OnKeyboard((uint)wParam, (KBDLLHOOKSTRUCT*)lParam)) return 1;
            }
            catch
            {
            }
        }

        return User32.CallNextHookEx(0, nCode, wParam, lParam);
    }

    private bool OnMouse(uint message, MSLLHOOKSTRUCT* info)
    {
        var start = Stopwatch.GetTimestamp();
        var now = Environment.TickCount64;
        Volatile.Write(ref _lastEventTick, now);
        _lastPoint = info->pt;

        RawKind kind;
        var button = MouseButton.None;
        switch (message)
        {
            case Win32.WM_MOUSEMOVE: kind = RawKind.MouseMove; break;
            case Win32.WM_LBUTTONDOWN: kind = RawKind.MouseDown; button = MouseButton.Left; break;
            case Win32.WM_LBUTTONUP: kind = RawKind.MouseUp; button = MouseButton.Left; break;
            case Win32.WM_RBUTTONDOWN: kind = RawKind.MouseDown; button = MouseButton.Right; break;
            case Win32.WM_RBUTTONUP: kind = RawKind.MouseUp; button = MouseButton.Right; break;
            case Win32.WM_MBUTTONDOWN: kind = RawKind.MouseDown; button = MouseButton.Middle; break;
            case Win32.WM_MBUTTONUP: kind = RawKind.MouseUp; button = MouseButton.Middle; break;
            case Win32.WM_XBUTTONDOWN or Win32.WM_XBUTTONUP:
                kind = message == Win32.WM_XBUTTONDOWN ? RawKind.MouseDown : RawKind.MouseUp;
                button = (info->mouseData >> 16) == 1 ? MouseButton.X1 : MouseButton.X2;
                break;
            case Win32.WM_MOUSEWHEEL or Win32.WM_MOUSEHWHEEL: kind = RawKind.Wheel; break;
            default: return false;
        }

        var origin = Classify(info->flags & (Win32.LLMHF_INJECTED | Win32.LLMHF_LOWER_IL_INJECTED), info->dwExtraInfo);
        var mods = kind == RawKind.MouseDown ? CurrentModifiers() : Modifiers.None;
        var e = new RawInput(kind, button, info->pt.X, info->pt.Y, 0, now, origin, mods);
        var decision = _machine.Process(e);
        Latency.Record(Stopwatch.GetTimestamp() - start);
        return decision == HookDecision.Swallow && !ObserveOnly;
    }

    private bool OnKeyboard(uint message, KBDLLHOOKSTRUCT* info)
    {
        var start = Stopwatch.GetTimestamp();
        var up = message is Win32.WM_KEYUP or Win32.WM_SYSKEYUP;
        var origin = Classify(info->flags & (Win32.LLKHF_INJECTED | Win32.LLKHF_LOWER_IL_INJECTED), info->dwExtraInfo);
        var e = RawInput.Key(!up, (int)info->vkCode, Environment.TickCount64, origin);
        var decision = _machine.Process(e);
        Latency.Record(Stopwatch.GetTimestamp() - start);
        return decision == HookDecision.Swallow && !ObserveOnly;
    }

    private EventOrigin Classify(uint injectedFlags, nuint extra)
    {
        if (extra == InjectionTag) return EventOrigin.InjectedBySelf;
        if ((extra & TouchSignatureMask) == TouchSignature) return EventOrigin.TouchOrPen; // MI_WP_SIGNATURE
        if (injectedFlags != 0 && !AcceptForeignInjected) return EventOrigin.InjectedByOther;
        return EventOrigin.Physical;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Modifiers CurrentModifiers()
    {
        var m = Modifiers.None;
        if (User32.GetAsyncKeyState(VirtualKeys.Control) < 0) m |= Modifiers.Ctrl;
        if (User32.GetAsyncKeyState(VirtualKeys.Menu) < 0) m |= Modifiers.Alt;
        if (User32.GetAsyncKeyState(VirtualKeys.Shift) < 0) m |= Modifiers.Shift;
        if (User32.GetAsyncKeyState(VirtualKeys.LWin) < 0 || User32.GetAsyncKeyState(VirtualKeys.RWin) < 0) m |= Modifiers.Win;
        return m;
    }
}

/// <summary>Fixed-bucket latency histogram for hook callbacks (NFR-01). Lock-free, allocation-free.</summary>
public sealed class HookLatencyHistogram
{
    /// <summary>Upper bounds in microseconds; the last bucket is open-ended.</summary>
    public static readonly int[] BucketsUs = [25, 50, 100, 250, 500, 1000, 2000, 5000, int.MaxValue];

    private readonly long[] _counts = new long[BucketsUs.Length];
    private long _maxTicks;

    public void Record(long ticks)
    {
        var us = ticks * 1_000_000 / Stopwatch.Frequency;
        var i = 0;
        while (us > BucketsUs[i]) i++;
        Interlocked.Increment(ref _counts[i]);
        if (ticks > Volatile.Read(ref _maxTicks)) Volatile.Write(ref _maxTicks, ticks);
    }

    public long Total => _counts.Sum();

    public double MaxMs => Volatile.Read(ref _maxTicks) * 1000.0 / Stopwatch.Frequency;

    /// <summary>Upper bound (µs) of the bucket containing the given percentile.</summary>
    public int PercentileUpperBoundUs(double p)
    {
        var total = Total;
        if (total == 0) return 0;
        var target = (long)Math.Ceiling(total * p);
        long acc = 0;
        for (var i = 0; i < _counts.Length; i++)
        {
            acc += Volatile.Read(ref _counts[i]);
            if (acc >= target) return BucketsUs[i];
        }

        return int.MaxValue;
    }

    public string Describe() =>
        $"events={Total} p50<={PercentileUpperBoundUs(0.5)}us p99<={PercentileUpperBoundUs(0.99)}us max={MaxMs:F3}ms " +
        string.Join(' ', BucketsUs.Select((b, i) => $"[{(b == int.MaxValue ? ">5000" : "<=" + b)}:{Volatile.Read(ref _counts[i])}]"));
}
