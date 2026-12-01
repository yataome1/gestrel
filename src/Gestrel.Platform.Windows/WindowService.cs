using System.Runtime.InteropServices;
using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Platform;
using Gestrel.Core.Rules;
using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows;

/// <summary>Win32 implementation of window/process queries and window operations.</summary>
public sealed unsafe class WindowService : IWindowService
{
    private static readonly Lazy<bool> s_selfElevated = new(() => IsProcessElevated(Kernel32.GetCurrentProcess(), out _));

    public bool IsSelfElevated => s_selfElevated.Value;

    public WindowInfo? GetTopLevelWindowAt(int x, int y)
    {
        var hwnd = User32.WindowFromPoint(new POINT { X = x, Y = y });
        if (hwnd == 0) return null;
        var root = User32.GetAncestor(hwnd, Win32.GA_ROOT);
        return Describe(root != 0 ? root : hwnd);
    }

    public nint GetForegroundWindowHandle() => User32.GetForegroundWindow();

    public WindowInfo? GetForegroundWindow()
    {
        var h = User32.GetForegroundWindow();
        return h == 0 ? null : Describe(h);
    }

    public bool IsWindow(nint handle) => User32.IsWindow(handle);

    public Point2 GetCursorPosition()
    {
        POINT p;
        User32.GetCursorPos(&p);
        return new Point2(p.X, p.Y);
    }

    /// <summary>Identity of a top-level window. UWP frames are resolved to the hosted app's process.</summary>
    public static WindowInfo? Describe(nint hwnd)
    {
        if (hwnd == 0 || !User32.IsWindow(hwnd)) return null;
        uint pid;
        User32.GetWindowThreadProcessId(hwnd, &pid);
        var cls = GetClassName(hwnd);
        if (cls == "ApplicationFrameWindow")
        {
            var core = User32.FindWindowExW(hwnd, 0, "Windows.UI.Core.CoreWindow", null);
            if (core != 0)
            {
                uint corePid;
                User32.GetWindowThreadProcessId(core, &corePid);
                if (corePid != 0) pid = corePid;
            }
        }

        var path = GetProcessPath(pid, out var elevated);
        var name = path is null ? "" : Path.GetFileName(path);
        return new WindowInfo(hwnd, (int)pid, new AppIdentity(name, path, cls, GetTitle(hwnd)), elevated);
    }

    public static string GetClassName(nint hwnd)
    {
        var buf = stackalloc char[256];
        var n = User32.GetClassNameW(hwnd, buf, 256);
        return n > 0 ? new string(buf, 0, n) : "";
    }

    public static string GetTitle(nint hwnd)
    {
        var buf = stackalloc char[512];
        var n = User32.GetWindowTextW(hwnd, buf, 512);
        return n > 0 ? new string(buf, 0, n) : "";
    }

    /// <summary>Full image path, and whether the process runs elevated (or is inaccessible, which implies it).</summary>
    public static string? GetProcessPath(uint pid, out bool elevated)
    {
        elevated = false;
        var h = Kernel32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (h == 0)
        {
            elevated = !s_selfElevated.Value; // protected or higher-integrity process
            return null;
        }

        try
        {
            var buf = stackalloc char[1024];
            uint size = 1024;
            var path = Kernel32.QueryFullProcessImageNameW(h, 0, buf, &size) ? new string(buf, 0, (int)size) : null;
            if (!s_selfElevated.Value)
            {
                var isElevated = IsProcessElevated(h, out var accessDenied);
                elevated = isElevated || accessDenied;
            }

            return path;
        }
        finally
        {
            Kernel32.CloseHandle(h);
        }
    }

    private static bool IsProcessElevated(nint process, out bool accessDenied)
    {
        accessDenied = false;
        nint token;
        if (!Advapi32.OpenProcessToken(process, Win32.TOKEN_QUERY, &token))
        {
            accessDenied = Marshal.GetLastPInvokeError() == 5;
            return false;
        }

        try
        {
            int elevation;
            uint len;
            return Advapi32.GetTokenInformation(token, Win32.TokenElevation, &elevation, sizeof(int), &len) && elevation != 0;
        }
        finally
        {
            Kernel32.CloseHandle(token);
        }
    }

    public bool Apply(nint handle, WindowOperation op)
    {
        var hwnd = handle;
        if (!User32.IsWindow(hwnd)) return false;
        switch (op)
        {
            case WindowOperation.Minimize:
                return User32.PostMessageW(hwnd, Win32.WM_SYSCOMMAND, Win32.SC_MINIMIZE, 0);
            case WindowOperation.Maximize:
                return User32.PostMessageW(hwnd, Win32.WM_SYSCOMMAND, Win32.SC_MAXIMIZE, 0);
            case WindowOperation.Restore:
                return User32.PostMessageW(hwnd, Win32.WM_SYSCOMMAND, Win32.SC_RESTORE, 0);
            case WindowOperation.ToggleMaximize:
                return User32.PostMessageW(hwnd, Win32.WM_SYSCOMMAND, User32.IsZoomed(hwnd) ? Win32.SC_RESTORE : Win32.SC_MAXIMIZE, 0);
            case WindowOperation.Close:
                return User32.PostMessageW(hwnd, Win32.WM_SYSCOMMAND, Win32.SC_CLOSE, 0);
            case WindowOperation.ToggleTopmost:
                {
                    var ex = (long)User32.GetWindowLongPtrW(hwnd, Win32.GWL_EXSTYLE);
                    var after = (ex & Win32.WS_EX_TOPMOST) != 0 ? Win32.HWND_NOTOPMOST : Win32.HWND_TOPMOST;
                    return User32.SetWindowPos(hwnd, after, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
                }

            case WindowOperation.Activate:
                return Activate(hwnd);
            case WindowOperation.MoveToNextMonitor:
                return MoveToNextMonitor(hwnd);
            default:
                return false;
        }
    }

    /// <summary>
    /// Brings a window to the foreground. Windows only allows this right after input, so a tagged
    /// no-op key (mask key) is injected first, which grants the foreground right.
    /// </summary>
    public static bool Activate(nint hwnd)
    {
        if (User32.GetForegroundWindow() == hwnd) return true;
        if (User32.IsIconic(hwnd)) User32.ShowWindow(hwnd, Win32.SW_RESTORE);
        SendInputInjector.TapMaskKey();
        return User32.SetForegroundWindow(hwnd);
    }

    private static bool MoveToNextMonitor(nint hwnd)
    {
        var monitors = Monitors.All();
        if (monitors.Count < 2) return false;
        var current = User32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST);
        var idx = monitors.FindIndex(m => m.Handle == current);
        var target = monitors[(idx + 1) % monitors.Count];
        var source = idx >= 0 ? monitors[idx] : monitors[0];

        var wp = new WINDOWPLACEMENT { length = (uint)sizeof(WINDOWPLACEMENT) };
        User32.GetWindowPlacement(hwnd, &wp);
        var wasMax = User32.IsZoomed(hwnd);
        if (wasMax) User32.ShowWindow(hwnd, Win32.SW_RESTORE);

        RECT r;
        User32.GetWindowRect(hwnd, &r);
        // Keep the relative position and size within the work area.
        var sx = (double)target.Work.Width / Math.Max(1, source.Work.Width);
        var sy = (double)target.Work.Height / Math.Max(1, source.Work.Height);
        var w = Math.Min((int)(r.Width * sx), target.Work.Width);
        var h = Math.Min((int)(r.Height * sy), target.Work.Height);
        var x = target.Work.Left + (int)((r.Left - source.Work.Left) * sx);
        var y = target.Work.Top + (int)((r.Top - source.Work.Top) * sy);
        x = Math.Clamp(x, target.Work.Left, target.Work.Right - w);
        y = Math.Clamp(y, target.Work.Top, target.Work.Bottom - h);
        var ok = User32.SetWindowPos(hwnd, 0, x, y, w, h, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        if (wasMax) User32.ShowWindow(hwnd, 3 /* SW_MAXIMIZE */);
        return ok;
    }
}

internal readonly record struct MonitorInfo(nint Handle, RECT Bounds, RECT Work, double Scale);

internal static unsafe class Monitors
{
    [ThreadStatic]
    private static List<MonitorInfo>? t_collect;

    public static List<MonitorInfo> All()
    {
        var list = new List<MonitorInfo>();
        t_collect = list;
        try
        {
            User32.EnumDisplayMonitors(0, null, &Collect, 0);
        }
        finally
        {
            t_collect = null;
        }

        return list;
    }

    public static double ScaleAt(int x, int y)
    {
        var mon = User32.MonitorFromPoint(new POINT { X = x, Y = y }, Win32.MONITOR_DEFAULTTONEAREST);
        return ScaleOf(mon);
    }

    public static RECT BoundsAt(int x, int y)
    {
        var mon = User32.MonitorFromPoint(new POINT { X = x, Y = y }, Win32.MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (User32.GetMonitorInfoW(mon, &mi)) return mi.rcMonitor;
        return new RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
    }

    public static double ScaleOf(nint monitor)
    {
        uint dx, dy;
        return Shcore.GetDpiForMonitor(monitor, Win32.MDT_EFFECTIVE_DPI, &dx, &dy) == 0 && dx > 0 ? dx / 96.0 : 1.0;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int Collect(nint monitor, nint hdc, RECT* rect, nint data)
    {
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (User32.GetMonitorInfoW(monitor, &mi)) t_collect?.Add(new MonitorInfo(monitor, mi.rcMonitor, mi.rcWork, ScaleOf(monitor)));
        return 1;
    }
}
