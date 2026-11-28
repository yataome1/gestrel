using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Core.Platform;
using Gestrel.Platform.Windows.Hooks;
using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows;

/// <summary>SendInput-based injection. Every event carries <see cref="LowLevelHooks.InjectionTag"/> (FR-06).</summary>
public sealed unsafe class SendInputInjector : IInputInjector
{
    private const int MouseChordSettleMs = 15;

    private static readonly int[] HeldModifierKeys =
        [VirtualKeys.LControl, VirtualKeys.RControl, VirtualKeys.LMenu, VirtualKeys.RMenu, VirtualKeys.LShift, VirtualKeys.RShift, VirtualKeys.LWin, VirtualKeys.RWin];

    public void Click(MouseButton button, int count = 1)
    {
        var inputs = stackalloc INPUT[4];
        var n = 0;
        for (var i = 0; i < Math.Clamp(count, 1, 2); i++)
        {
            inputs[n++] = Mouse(ButtonFlags(button, down: true), XData(button));
            inputs[n++] = Mouse(ButtonFlags(button, down: false), XData(button));
        }

        Send(inputs, n);
    }

    public void ButtonDown(MouseButton button)
    {
        var input = Mouse(ButtonFlags(button, down: true), XData(button));
        Send(&input, 1);
    }

    public void MoveTo(int x, int y) => User32.SetCursorPos(x, y);

    public void SendChords(IReadOnlyList<KeyCombo> chords)
    {
        var needed = Modifiers.None;
        foreach (var c in chords) needed |= c.Modifiers;
        ReleaseHeldModifiers(needed);

        var inputs = stackalloc INPUT[10];
        foreach (var c in chords)
        {
            if (VirtualKeys.IsMouseInput(c.Key))
            {
                SendMouseChord(c.Modifiers, c.Key, c.EffectiveRepeat);
                continue;
            }

            var n = 0;
            if (c.Modifiers.HasFlag(Modifiers.Ctrl)) inputs[n++] = Key(VirtualKeys.LControl, false);
            if (c.Modifiers.HasFlag(Modifiers.Alt)) inputs[n++] = Key(VirtualKeys.LMenu, false);
            if (c.Modifiers.HasFlag(Modifiers.Shift)) inputs[n++] = Key(VirtualKeys.LShift, false);
            if (c.Modifiers.HasFlag(Modifiers.Win)) inputs[n++] = Key(VirtualKeys.LWin, false);
            inputs[n++] = Key(c.Key, false);
            inputs[n++] = Key(c.Key, true);
            if (c.Modifiers.HasFlag(Modifiers.Win)) inputs[n++] = Key(VirtualKeys.LWin, true);
            if (c.Modifiers.HasFlag(Modifiers.Shift)) inputs[n++] = Key(VirtualKeys.LShift, true);
            if (c.Modifiers.HasFlag(Modifiers.Alt)) inputs[n++] = Key(VirtualKeys.LMenu, true);
            if (c.Modifiers.HasFlag(Modifiers.Ctrl)) inputs[n++] = Key(VirtualKeys.LControl, true);
            Send(inputs, n);
        }
    }

    public void SendText(string text)
    {
        ReleaseHeldModifiers(Modifiers.None);
        var inputs = stackalloc INPUT[2];
        foreach (var ch in text)
        {
            if (ch == '\n')
            {
                inputs[0] = Key(VirtualKeys.Return, false);
                inputs[1] = Key(VirtualKeys.Return, true);
            }
            else if (ch == '\r')
            {
                continue;
            }
            else
            {
                inputs[0] = Unicode(ch, false);
                inputs[1] = Unicode(ch, true);
            }

            Send(inputs, 2);
        }
    }

    public void KeyTap(int vk)
    {
        var inputs = stackalloc INPUT[2];
        inputs[0] = Key(vk, false);
        inputs[1] = Key(vk, true);
        Send(inputs, 2);
    }

    public void Wheel(ScrollDirection direction, int notches, Modifiers modifiers = Modifiers.None)
    {
        if (modifiers == Modifiers.None)
        {
            SendWheelNotches(direction, notches);
            return;
        }

        // D9: split modifier down -> settle -> discrete wheel notches -> settle -> modifier up so
        // Excel and other apps reading async key state observe held modifiers reliably.
        ReleaseHeldModifiers(modifiers);
        SendModifiers(modifiers, up: false);
        Thread.Sleep(MouseChordSettleMs);
        SendWheelNotches(direction, notches);
        Thread.Sleep(MouseChordSettleMs);
        SendModifiers(modifiers, up: true);
    }

    /// <summary>A no-op key press; prevents Start/menu activation and grants foreground rights.</summary>
    public static void TapMaskKey()
    {
        var inputs = stackalloc INPUT[2];
        inputs[0] = Key(VirtualKeys.MaskKey, false);
        inputs[1] = Key(VirtualKeys.MaskKey, true);
        Send(inputs, 2);
    }

    private static void SendWheelNotches(ScrollDirection direction, int notches)
    {
        var count = Math.Clamp(notches, 1, 100);
        var step = WheelStepInput(direction);
        for (var i = 0; i < count; i++)
            Send(&step, 1);
    }

    private static INPUT WheelStepInput(ScrollDirection direction)
    {
        const int delta = 120;
        return direction switch
        {
            ScrollDirection.Up => Mouse(Win32.MOUSEEVENTF_WHEEL, (uint)delta),
            ScrollDirection.Down => Mouse(Win32.MOUSEEVENTF_WHEEL, unchecked((uint)-delta)),
            ScrollDirection.Right => Mouse(Win32.MOUSEEVENTF_HWHEEL, (uint)delta),
            _ => Mouse(Win32.MOUSEEVENTF_HWHEEL, unchecked((uint)-delta)),
        };
    }

    private static void SendMouseChord(Modifiers modifiers, int vk, int repeat)
    {
        if (modifiers != Modifiers.None)
        {
            SendModifiers(modifiers, up: false);
            Thread.Sleep(MouseChordSettleMs);
        }

        if (VirtualKeys.TryGetMouseButton(vk, out var button))
        {
            var inputs = stackalloc INPUT[2];
            inputs[0] = Mouse(ButtonFlags(button, down: true), XData(button));
            inputs[1] = Mouse(ButtonFlags(button, down: false), XData(button));
            Send(inputs, 2);
        }
        else if (VirtualKeys.TryGetWheelDirection(vk, out var direction))
        {
            SendWheelNotches(direction, repeat);
        }

        if (modifiers != Modifiers.None)
        {
            Thread.Sleep(MouseChordSettleMs);
            SendModifiers(modifiers, up: true);
        }
    }

    private static void SendModifiers(Modifiers modifiers, bool up)
    {
        var inputs = stackalloc INPUT[4];
        var n = 0;
        if (!up)
        {
            if (modifiers.HasFlag(Modifiers.Ctrl)) inputs[n++] = Key(VirtualKeys.LControl, false);
            if (modifiers.HasFlag(Modifiers.Alt)) inputs[n++] = Key(VirtualKeys.LMenu, false);
            if (modifiers.HasFlag(Modifiers.Shift)) inputs[n++] = Key(VirtualKeys.LShift, false);
            if (modifiers.HasFlag(Modifiers.Win)) inputs[n++] = Key(VirtualKeys.LWin, false);
        }
        else
        {
            if (modifiers.HasFlag(Modifiers.Win)) inputs[n++] = Key(VirtualKeys.LWin, true);
            if (modifiers.HasFlag(Modifiers.Shift)) inputs[n++] = Key(VirtualKeys.LShift, true);
            if (modifiers.HasFlag(Modifiers.Alt)) inputs[n++] = Key(VirtualKeys.LMenu, true);
            if (modifiers.HasFlag(Modifiers.Ctrl)) inputs[n++] = Key(VirtualKeys.LControl, true);
        }

        Send(inputs, n);
    }

    /// <summary>
    /// A gesture or hotkey may leave modifiers held when an action sends keys. Release held
    /// modifiers the action does not need, masked so Alt/Win do not open menus.
    /// </summary>
    private static void ReleaseHeldModifiers(Modifiers needed)
    {
        var any = false;
        foreach (var vk in HeldModifierKeys)
        {
            if (User32.GetAsyncKeyState(vk) >= 0) continue;
            if ((needed & VirtualKeys.ModifierOf(vk)) != 0) continue;
            if (!any)
            {
                TapMaskKey();
                any = true;
            }

            var input = Key(vk, true);
            Send(&input, 1);
        }
    }

    private static void Send(INPUT* inputs, int count)
    {
        if (count > 0) User32.SendInput((uint)count, inputs, sizeof(INPUT));
    }

    private static INPUT Mouse(uint flags, uint data) => new()
    {
        type = Win32.INPUT_MOUSE,
        u = new INPUTUNION { mi = new MOUSEINPUT { dwFlags = flags, mouseData = data, dwExtraInfo = LowLevelHooks.InjectionTag } },
    };

    private static INPUT Key(int vk, bool up)
    {
        var flags = up ? Win32.KEYEVENTF_KEYUP : 0;
        if (IsExtended(vk)) flags |= Win32.KEYEVENTF_EXTENDEDKEY;
        return new INPUT
        {
            type = Win32.INPUT_KEYBOARD,
            u = new INPUTUNION
            {
                ki = new KEYBDINPUT
                {
                    wVk = (ushort)vk,
                    wScan = (ushort)User32.MapVirtualKeyW((uint)vk, Win32.MAPVK_VK_TO_VSC),
                    dwFlags = flags,
                    dwExtraInfo = LowLevelHooks.InjectionTag,
                },
            },
        };
    }

    private static INPUT Unicode(char ch, bool up) => new()
    {
        type = Win32.INPUT_KEYBOARD,
        u = new INPUTUNION
        {
            ki = new KEYBDINPUT
            {
                wScan = ch,
                dwFlags = Win32.KEYEVENTF_UNICODE | (up ? Win32.KEYEVENTF_KEYUP : 0),
                dwExtraInfo = LowLevelHooks.InjectionTag,
            },
        },
    };

    private static bool IsExtended(int vk) => vk is VirtualKeys.Insert or VirtualKeys.Delete or VirtualKeys.Home or VirtualKeys.End
        or VirtualKeys.PageUp or VirtualKeys.PageDown or VirtualKeys.Left or VirtualKeys.Right or VirtualKeys.Up or VirtualKeys.Down
        or VirtualKeys.RControl or VirtualKeys.RMenu or VirtualKeys.LWin or VirtualKeys.RWin or VirtualKeys.Apps or VirtualKeys.Divide
        or VirtualKeys.NumLock or VirtualKeys.PrintScreen
        or (>= VirtualKeys.BrowserBack and <= VirtualKeys.MediaPlayPause);

    private static uint ButtonFlags(MouseButton b, bool down) => b switch
    {
        MouseButton.Left => down ? Win32.MOUSEEVENTF_LEFTDOWN : Win32.MOUSEEVENTF_LEFTUP,
        MouseButton.Right => down ? Win32.MOUSEEVENTF_RIGHTDOWN : Win32.MOUSEEVENTF_RIGHTUP,
        MouseButton.Middle => down ? Win32.MOUSEEVENTF_MIDDLEDOWN : Win32.MOUSEEVENTF_MIDDLEUP,
        MouseButton.X1 or MouseButton.X2 => down ? Win32.MOUSEEVENTF_XDOWN : Win32.MOUSEEVENTF_XUP,
        _ => 0,
    };

    private static uint XData(MouseButton b) => b switch
    {
        MouseButton.X1 => 1,
        MouseButton.X2 => 2,
        _ => 0,
    };
}

public sealed class AsyncKeyState : IKeyState
{
    public bool IsDown(int vk) => User32.GetAsyncKeyState(vk) < 0;
}
