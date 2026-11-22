using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Core.Platform;
using Gestrel.Platform.Windows.Hooks;
using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows;

/// <summary>SendInput-based injection. Every event carries <see cref="LowLevelHooks.InjectionTag"/> (FR-06).</summary>
public sealed unsafe class SendInputInjector : IInputInjector
{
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
        ReleaseHeldModifiers(chords);
        var inputs = stackalloc INPUT[10];
        foreach (var c in chords)
        {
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
        ReleaseHeldModifiers([]);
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

    public void Wheel(ScrollDirection direction, int notches)
    {
        var amount = 120 * Math.Clamp(notches, 1, 100);
        var input = direction switch
        {
            ScrollDirection.Up => Mouse(Win32.MOUSEEVENTF_WHEEL, (uint)amount),
            ScrollDirection.Down => Mouse(Win32.MOUSEEVENTF_WHEEL, unchecked((uint)-amount)),
            ScrollDirection.Right => Mouse(Win32.MOUSEEVENTF_HWHEEL, (uint)amount),
            _ => Mouse(Win32.MOUSEEVENTF_HWHEEL, unchecked((uint)-amount)),
        };
        Send(&input, 1);
    }

    public void ReleaseWithMask(int vk)
    {
        var inputs = stackalloc INPUT[3];
        inputs[0] = Key(VirtualKeys.MaskKey, false);
        inputs[1] = Key(VirtualKeys.MaskKey, true);
        inputs[2] = Key(vk, true);
        Send(inputs, 3);
    }

    /// <summary>A no-op key press; prevents Start/menu activation and grants foreground rights.</summary>
    public static void TapMaskKey()
    {
        var inputs = stackalloc INPUT[2];
        inputs[0] = Key(VirtualKeys.MaskKey, false);
        inputs[1] = Key(VirtualKeys.MaskKey, true);
        Send(inputs, 2);
    }

    /// <summary>NFR-03: release keys whose physical release we swallowed but never re-injected.</summary>
    public static void ForceRelease(IEnumerable<int> vks)
    {
        foreach (var vk in vks)
        {
            var input = Key(vk, true);
            Send(&input, 1);
        }
    }

    /// <summary>
    /// A hotkey is typically still held (e.g. Ctrl+Alt) when its action sends keys. Release held
    /// modifiers the chord does not need, masked so Alt/Win do not open menus.
    /// </summary>
    private static void ReleaseHeldModifiers(IReadOnlyList<KeyCombo> chords)
    {
        var needed = Modifiers.None;
        foreach (var c in chords) needed |= c.Modifiers;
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
