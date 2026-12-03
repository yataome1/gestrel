using System.Runtime.InteropServices;
using Gestrel.Core.Input;

namespace Gestrel.Settings;

/// <summary>
/// Focus-scoped transient <c>WH_KEYBOARD_LL</c> hook used strictly inside <c>Gestrel.Settings.exe</c>
/// while a shortcut-recorder <c>TextBox</c> has keyboard focus (FR-47).
/// Intercepts <c>Win</c> and <c>Win + Key</c> combinations before Windows shell hotkeys (<c>Win+D</c>,
/// <c>Win+E</c>, <c>Win+Tab</c>, <c>Win+Shift+S</c>, etc.) or the Start Menu can trigger.
/// Immediately unhooked on focus loss or window close; <c>Gestrel.exe</c> daemon remains zero keyboard hooks.
/// </summary>
internal sealed partial class KeyRecorderHook : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int LlkhfInjected = 0x10;

    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;

    private delegate nint HookProc(int nCode, nint wParam, nint lParam);

    private readonly Func<bool> _isRecordingActive;
    private readonly Action<KeyCombo> _onWinComboCaptured;
    private readonly HookProc _proc; // rooted for the lifetime of the hook
    private nint _hook;
    private bool _lwinDown;
    private bool _rwinDown;
    private int _swallowedKey;

    public KeyRecorderHook(Func<bool> isRecordingActive, Action<KeyCombo> onWinComboCaptured)
    {
        _isRecordingActive = isRecordingActive;
        _onWinComboCaptured = onWinComboCaptured;
        _proc = OnKeyEvent;
    }

    public void Attach()
    {
        if (_hook != 0) return;
        ResetState();
        var fn = Marshal.GetFunctionPointerForDelegate(_proc);
        _hook = SetWindowsHookExW(WhKeyboardLl, fn, GetModuleHandleW(null), 0);
    }

    public void Detach()
    {
        var h = _hook;
        _hook = 0;
        ResetState();
        if (h != 0)
            UnhookWindowsHookEx(h);
    }

    public void Dispose() => Detach();

    private void ResetState()
    {
        _lwinDown = false;
        _rwinDown = false;
        _swallowedKey = 0;
    }

    private nint OnKeyEvent(int nCode, nint wParam, nint lParam)
    {
        if (nCode < 0 || _hook == 0)
            return CallNextHookEx(0, nCode, wParam, lParam);

        try
        {
            var flags = Marshal.ReadInt32(lParam, 8);
            if ((flags & LlkhfInjected) != 0)
                return CallNextHookEx(0, nCode, wParam, lParam);

            var msg = (int)wParam;
            var vk = Marshal.ReadInt32(lParam);

            if (!_isRecordingActive())
            {
                ResetState();
                return CallNextHookEx(0, nCode, wParam, lParam);
            }

            var isDown = msg is WmKeyDown or WmSysKeyDown;
            var isUp = msg is WmKeyUp or WmSysKeyUp;

            // Swallow LWin / RWin down & up while recording so Start Menu and shell Win-hotkeys never fire.
            if (vk is VkLWin or VkRWin)
            {
                if (isDown)
                {
                    if (vk == VkLWin) _lwinDown = true;
                    else _rwinDown = true;
                    return 1;
                }

                if (isUp)
                {
                    var wasSwallowed = (vk == VkLWin && _lwinDown) || (vk == VkRWin && _rwinDown);
                    if (vk == VkLWin) _lwinDown = false;
                    else _rwinDown = false;
                    if (wasSwallowed) return 1;
                }

                return CallNextHookEx(0, nCode, wParam, lParam);
            }

            // Swallow matching key-up for a key we captured under Win.
            if (isUp && _swallowedKey != 0 && vk == _swallowedKey)
            {
                _swallowedKey = 0;
                return 1;
            }

            // Capture Win + non-modifier key combinations directly.
            if (isDown && (_lwinDown || _rwinDown) && !VirtualKeys.IsModifier(vk))
            {
                var mods = Modifiers.Win;
                if ((GetAsyncKeyState(VkControl) & 0x8000) != 0) mods |= Modifiers.Ctrl;
                if ((GetAsyncKeyState(VkMenu) & 0x8000) != 0) mods |= Modifiers.Alt;
                if ((GetAsyncKeyState(VkShift) & 0x8000) != 0) mods |= Modifiers.Shift;

                _swallowedKey = vk;
                _onWinComboCaptured(new KeyCombo(mods, vk));
                return 1;
            }
        }
        catch
        {
            // Never stall keyboard input on unexpected errors; unhook and pass through.
            Detach();
        }

        return CallNextHookEx(0, nCode, wParam, lParam);
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetWindowsHookExW(int idHook, nint lpfn, nint hmod, uint dwThreadId);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWindowsHookEx(nint hhk);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int vKey);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? lpModuleName);
}
