using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows;

/// <summary>Small system queries and the message pump used by the daemon's threads.</summary>
public static unsafe class SystemInput
{
    /// <summary>Environment.TickCount64-based time of the last input the system received (any device).</summary>
    public static long LastInputTick()
    {
        var lii = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };
        if (!User32.GetLastInputInfo(&lii)) return 0;
        var since = unchecked((uint)Environment.TickCount - lii.dwTime);
        return Environment.TickCount64 - since;
    }

    public static (int X, int Y) CursorPosition()
    {
        POINT p;
        User32.GetCursorPos(&p);
        return (p.X, p.Y);
    }

    /// <summary>Waits for the handle or window messages (timeout in ms, -1 = infinite), then pumps pending messages.</summary>
    public static void WaitAndPump(nint handle, int timeoutMs)
    {
        var h = handle;
        User32.MsgWaitForMultipleObjectsEx(1, &h, timeoutMs < 0 ? 0xFFFFFFFFu : (uint)timeoutMs, Win32.QS_ALLINPUT, 0x0004 /* MWMO_INPUTAVAILABLE */);
    }

    public static void PumpPending()
    {
        MSG msg;
        while (User32.PeekMessageW(&msg, 0, 0, 0, Win32.PM_REMOVE))
        {
            User32.TranslateMessage(&msg);
            User32.DispatchMessageW(&msg);
        }
    }

    /// <summary>Asks Windows to trim unused pages from this process's working set during extended idle.</summary>
    public static void TrimWorkingSet() =>
        Kernel32.SetProcessWorkingSetSize(Kernel32.GetCurrentProcess(), -1, -1);
}
