using Gestrel.Core.Config;

namespace Gestrel.Core.Input;

/// <summary>Windows virtual-key codes used by the core logic. Kept here so Core has no Win32 dependency.</summary>
public static class VirtualKeys
{
    public const int MouseLeft = 0x01, MouseRight = 0x02, MouseMiddle = 0x04, MouseX1 = 0x05, MouseX2 = 0x06,
        Back = 0x08, Tab = 0x09, Return = 0x0D, Shift = 0x10, Control = 0x11, Menu = 0x12,
        Pause = 0x13, CapsLock = 0x14, Escape = 0x1B, Space = 0x20, PageUp = 0x21, PageDown = 0x22,
        End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, PrintScreen = 0x2C,
        Insert = 0x2D, Delete = 0x2E, LWin = 0x5B, RWin = 0x5C, Apps = 0x5D, NumPad0 = 0x60, Multiply = 0x6A,
        Add = 0x6B, Subtract = 0x6D, Decimal = 0x6E, Divide = 0x6F, F1 = 0x70, NumLock = 0x90, ScrollLock = 0x91,
        LShift = 0xA0, RShift = 0xA1, LControl = 0xA2, RControl = 0xA3, LMenu = 0xA4, RMenu = 0xA5,
        BrowserBack = 0xA6, BrowserForward = 0xA7, BrowserRefresh = 0xA8, VolumeMute = 0xAD, VolumeDown = 0xAE,
        VolumeUp = 0xAF, MediaNext = 0xB0, MediaPrev = 0xB1, MediaStop = 0xB2, MediaPlayPause = 0xB3,
        OemSemicolon = 0xBA, OemPlus = 0xBB, OemComma = 0xBC, OemMinus = 0xBD, OemPeriod = 0xBE, OemQuestion = 0xBF,
        OemTilde = 0xC0, OemOpenBrackets = 0xDB, OemPipe = 0xDC, OemCloseBrackets = 0xDD, OemQuotes = 0xDE,
        WheelUp = 0x101, WheelDown = 0x102, WheelLeft = 0x103, WheelRight = 0x104;

    /// <summary>Unassigned VK used to "mask" Win/Alt releases so Start menu / menu bar do not open.</summary>
    public const int MaskKey = 0xE8;

    public static bool IsModifier(int vk) => ModifierOf(vk) != Modifiers.None;

    public static bool IsWheel(int vk) =>
        vk is WheelUp or WheelDown or WheelLeft or WheelRight;

    public static bool IsMouseInput(int vk) =>
        vk is MouseLeft or MouseRight or MouseMiddle or MouseX1 or MouseX2 || IsWheel(vk);

    public static bool TryGetMouseButton(int vk, out MouseButton button)
    {
        button = vk switch
        {
            MouseLeft => MouseButton.Left,
            MouseRight => MouseButton.Right,
            MouseMiddle => MouseButton.Middle,
            MouseX1 => MouseButton.X1,
            MouseX2 => MouseButton.X2,
            _ => MouseButton.None,
        };
        return button != MouseButton.None;
    }

    public static bool TryGetWheelDirection(int vk, out ScrollDirection direction)
    {
        switch (vk)
        {
            case WheelUp:
                direction = ScrollDirection.Up;
                return true;
            case WheelDown:
                direction = ScrollDirection.Down;
                return true;
            case WheelLeft:
                direction = ScrollDirection.Left;
                return true;
            case WheelRight:
                direction = ScrollDirection.Right;
                return true;
            default:
                direction = default;
                return false;
        }
    }

    public static Modifiers ModifierOf(int vk) => vk switch
    {
        Shift or LShift or RShift => Modifiers.Shift,
        Control or LControl or RControl => Modifiers.Ctrl,
        Menu or LMenu or RMenu => Modifiers.Alt,
        LWin or RWin => Modifiers.Win,
        _ => Modifiers.None,
    };

    private static readonly Dictionary<string, int> Names = BuildNames();

    private static Dictionary<string, int> BuildNames()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["MouseLeft"] = MouseLeft,
            ["LButton"] = MouseLeft,
            ["MouseRight"] = MouseRight,
            ["RButton"] = MouseRight,
            ["MouseMiddle"] = MouseMiddle,
            ["MButton"] = MouseMiddle,
            ["MouseX1"] = MouseX1,
            ["XButton1"] = MouseX1,
            ["MouseX2"] = MouseX2,
            ["XButton2"] = MouseX2,
            ["WheelUp"] = WheelUp,
            ["WheelDown"] = WheelDown,
            ["WheelLeft"] = WheelLeft,
            ["WheelRight"] = WheelRight,
            ["Backspace"] = Back,
            ["Back"] = Back,
            ["Tab"] = Tab,
            ["Enter"] = Return,
            ["Return"] = Return,
            ["Pause"] = Pause,
            ["CapsLock"] = CapsLock,
            ["Esc"] = Escape,
            ["Escape"] = Escape,
            ["Space"] = Space,
            ["PageUp"] = PageUp,
            ["PgUp"] = PageUp,
            ["PageDown"] = PageDown,
            ["PgDn"] = PageDown,
            ["End"] = End,
            ["Home"] = Home,
            ["Left"] = Left,
            ["Up"] = Up,
            ["Right"] = Right,
            ["Down"] = Down,
            ["PrintScreen"] = PrintScreen,
            ["Insert"] = Insert,
            ["Ins"] = Insert,
            ["Delete"] = Delete,
            ["Del"] = Delete,
            ["Apps"] = Apps,
            ["Menu"] = Apps,
            ["NumLock"] = NumLock,
            ["ScrollLock"] = ScrollLock,
            ["BrowserBack"] = BrowserBack,
            ["BrowserForward"] = BrowserForward,
            ["BrowserRefresh"] = BrowserRefresh,
            ["VolumeMute"] = VolumeMute,
            ["VolumeDown"] = VolumeDown,
            ["VolumeUp"] = VolumeUp,
            ["MediaNext"] = MediaNext,
            ["MediaPrev"] = MediaPrev,
            ["MediaStop"] = MediaStop,
            ["MediaPlayPause"] = MediaPlayPause,
            [";"] = OemSemicolon,
            ["="] = OemPlus,
            ["Plus"] = OemPlus,
            [","] = OemComma,
            ["-"] = OemMinus,
            ["Minus"] = OemMinus,
            ["."] = OemPeriod,
            ["/"] = OemQuestion,
            ["`"] = OemTilde,
            ["["] = OemOpenBrackets,
            ["\\"] = OemPipe,
            ["]"] = OemCloseBrackets,
            ["'"] = OemQuotes,
            ["NumMultiply"] = Multiply,
            ["NumAdd"] = Add,
            ["NumSubtract"] = Subtract,
            ["NumDecimal"] = Decimal,
            ["NumDivide"] = Divide,
        };
        for (var c = 'A'; c <= 'Z'; c++) d[c.ToString()] = c;
        for (var c = '0'; c <= '9'; c++) d[c.ToString()] = c;
        for (var i = 1; i <= 24; i++) d["F" + i] = F1 + i - 1;
        for (var i = 0; i <= 9; i++) d["Num" + i] = NumPad0 + i;
        return d;
    }

    public static bool TryParse(string name, out int vk) => Names.TryGetValue(name.Trim(), out vk);

    public static string NameOf(int vk)
    {
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9') return ((char)vk).ToString();
        if (vk >= F1 && vk < F1 + 24) return "F" + (vk - F1 + 1);
        foreach (var kv in Names)
        {
            if (kv.Value == vk && kv.Key.Length > 1) return kv.Key;
        }

        foreach (var kv in Names)
        {
            if (kv.Value == vk) return kv.Key;
        }

        return "VK" + vk.ToString("X2");
    }
}
