using Gestrel.Core.Input;
using Gestrel.Core.Platform;
using Gestrel.Core.Rules;
using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows.Hooks;

/// <summary>
/// <see cref="IInputEnvironment"/> for the hook thread. Window → rule lookups are cached per
/// top-level window for one second, so the steady state is a couple of cheap user32 calls and
/// an array scan; process queries (which allocate) only happen on a cache miss.
/// </summary>
public sealed unsafe class HookEnvironment : IInputEnvironment
{
    private const int CacheSize = 32;
    private const long CacheTtlMs = 1000;

    private readonly Entry[] _cache = new Entry[CacheSize];
    private readonly bool _selfElevated;
    private int _next;
    private volatile RuleSet _rules;
    private volatile bool _paused;
    private volatile bool _fullscreen;
    private volatile bool _disableInFullscreen = true;

    public HookEnvironment(RuleSet rules, bool selfElevated)
    {
        _rules = rules;
        _selfElevated = selfElevated;
    }

    /// <summary>FR-24.</summary>
    public bool Paused
    {
        get => _paused;
        set => _paused = value;
    }

    /// <summary>Updated by the daemon's timer (FR-25).</summary>
    public bool FullscreenActive
    {
        get => _fullscreen;
        set => _fullscreen = value;
    }

    public bool DisableInFullscreen
    {
        get => _disableInFullscreen;
        set => _disableInFullscreen = value;
    }

    public RuleSet Rules
    {
        get => _rules;
        set => _rules = value; // entries carry the generation and are re-resolved lazily
    }

    public TargetVerdict QueryTarget(int x, int y, out double dpiScale)
    {
        dpiScale = 1;
        if (_paused) return TargetVerdict.Paused;
        if (_disableInFullscreen && _fullscreen) return TargetVerdict.Fullscreen;

        var hwnd = User32.WindowFromPoint(new POINT { X = x, Y = y });
        var root = hwnd == 0 ? 0 : User32.GetAncestor(hwnd, Win32.GA_ROOT);
        dpiScale = Monitors.ScaleAt(x, y);
        if (root == 0) return TargetVerdict.Allowed;

        ref var e = ref Lookup(root);
        if (e.Own) return TargetVerdict.Disabled; // the settings program draws its own strokes
        if (e.Elevated && !_selfElevated) return TargetVerdict.Elevated;
        return _rules.IsDisabled(e.App) ? TargetVerdict.Disabled : TargetVerdict.Allowed;
    }

    public bool TryResolveHotkey(KeyCombo combo, out int bindingId, out int generation)
    {
        var rules = _rules;
        generation = rules.Generation;
        bindingId = -1;
        if (_paused || !rules.HotkeysEnabled) return false;
        var fg = User32.GetForegroundWindow();
        CompiledApp? app = null;
        if (fg != 0)
        {
            ref var e = ref Lookup(fg);
            if (e.Own) return false;
            app = e.App;
        }

        return rules.TryResolveHotkey(app, combo, out bindingId);
    }

    private ref Entry Lookup(nint hwnd)
    {
        var now = Environment.TickCount64;
        var rules = _rules;
        for (var i = 0; i < CacheSize; i++)
        {
            ref var c = ref _cache[i];
            if (c.Hwnd == hwnd && now - c.Time < CacheTtlMs && c.Generation == rules.Generation) return ref c;
        }

        // Miss: query the process (allocates; rare).
        ref var slot = ref _cache[_next];
        _next = (_next + 1) % CacheSize;
        var info = WindowService.Describe(hwnd);
        slot.Hwnd = hwnd;
        slot.Time = now;
        slot.Generation = rules.Generation;
        slot.Elevated = info?.IsElevated == true;
        slot.Own = string.Equals(info?.Identity.ProcessName, "Gestrel.Settings.exe", StringComparison.OrdinalIgnoreCase);
        slot.App = info is null ? null : rules.MatchApp(info.Identity);
        return ref slot;
    }

    private struct Entry
    {
        public nint Hwnd;
        public long Time;
        public int Generation;
        public bool Elevated;
        public bool Own;
        public CompiledApp? App;
    }
}

/// <summary>FR-25: detects full-screen exclusive / D3D full-screen / presentation mode and borderless full-screen.</summary>
public static unsafe class FullscreenDetector
{
    public static bool IsActive()
    {
        int state;
        if (Shell32.SHQueryUserNotificationState(&state) == 0 &&
            state is Win32.QUNS_RUNNING_D3D_FULL_SCREEN or Win32.QUNS_PRESENTATION_MODE)
            return true;

        var fg = User32.GetForegroundWindow();
        if (fg == 0) return false;
        var cls = WindowService.GetClassName(fg);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        RECT r;
        if (!User32.GetWindowRect(fg, &r)) return false;
        var mon = User32.MonitorFromWindow(fg, Win32.MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!User32.GetMonitorInfoW(mon, &mi)) return false;
        return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom
               && !User32.IsZoomed(fg);
    }
}
