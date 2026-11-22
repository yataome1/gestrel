using Gestrel.Core.Diagnostics;
using Gestrel.Core.Localization;
using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows.Tray;

public sealed record TrayMenuItem(int Id, string Text, bool Checked = false, bool Separator = false, bool Enabled = true);

/// <summary>
/// The daemon's hidden main window: tray icon (FR-24, FR-42), pause hotkey via RegisterHotKey,
/// power/session notifications (NFR-02) and periodic timers. Runs on the main thread.
/// </summary>
public sealed unsafe class TrayHost : NativeWindow
{
    public const int PauseHotkeyId = 1;
    private const uint CallbackMessage = Win32.WM_APP + 10;
    private const uint InvokeMessage = Win32.WM_APP + 11;
    private const uint IconId = 1;

    private readonly uint _taskbarCreated;
    private readonly Dictionary<TrayState, nint> _icons = new();
    private readonly Queue<Action> _invokes = new();
    private TrayState _state = TrayState.Running;
    private string _tooltip = "Gestrel";
    private bool _added;

    public TrayHost()
        : base("GestrelTrayHost", Win32.WS_EX_TOOLWINDOW, Win32.WS_POPUP, 0, 0, 0, 0)
    {
        _taskbarCreated = User32.RegisterWindowMessageW("TaskbarCreated");
        Wtsapi32.WTSRegisterSessionNotification(Handle, Win32.NOTIFY_FOR_THIS_SESSION);
    }

    public event Action? LeftClick;

    public event Action? BalloonClicked;

    /// <summary>Raised before the menu opens; return its items.</summary>
    public Func<IReadOnlyList<TrayMenuItem>>? MenuProvider { get; set; }

    public event Action<int>? MenuCommand;

    public event Action<int>? HotkeyPressed;

    public event Action<int>? Timer;

    /// <summary>Resume from sleep, session unlock or reconnect (NFR-02).</summary>
    public event Action<string>? SystemResumed;

    public event Action? DisplayChanged;

    public event Action? EndSession;

    public void Show(TrayState state, string tooltip)
    {
        _state = state;
        _tooltip = tooltip;
        Update(_added ? Win32.NIM_MODIFY : Win32.NIM_ADD);
    }

    public void SetState(TrayState state, string tooltip)
    {
        if (state == _state && tooltip == _tooltip && _added) return;
        _state = state;
        _tooltip = tooltip;
        Update(Win32.NIM_MODIFY);
    }

    public void Notify(string title, string text, bool warning = false)
    {
        var d = NewData();
        d.uFlags = Win32.NIF_INFO;
        d.dwInfoFlags = (warning ? Win32.NIIF_WARNING : Win32.NIIF_INFO) | Win32.NIIF_RESPECT_QUIET_TIME;
        Copy(title, d.szInfoTitle, 64);
        Copy(text, d.szInfo, 256);
        Shell32.Shell_NotifyIconW(Win32.NIM_MODIFY, &d);
    }

    public bool RegisterPauseHotkey(Core.Input.KeyCombo? combo)
    {
        User32.UnregisterHotKey(Handle, PauseHotkeyId);
        if (combo is not { } c) return true;
        uint mods = Win32.MOD_NOREPEAT;
        if (c.Modifiers.HasFlag(Core.Input.Modifiers.Ctrl)) mods |= Win32.MOD_CONTROL;
        if (c.Modifiers.HasFlag(Core.Input.Modifiers.Alt)) mods |= Win32.MOD_ALT;
        if (c.Modifiers.HasFlag(Core.Input.Modifiers.Shift)) mods |= Win32.MOD_SHIFT;
        if (c.Modifiers.HasFlag(Core.Input.Modifiers.Win)) mods |= Win32.MOD_WIN;
        var ok = User32.RegisterHotKey(Handle, PauseHotkeyId, mods, (uint)c.Key);
        if (!ok) Log.Warn($"RegisterHotKey failed for pause hotkey {c}");
        return ok;
    }

    public void StartTimer(int id, uint intervalMs) => User32.SetTimer(Handle, (nuint)id, intervalMs, 0);

    /// <summary>Runs <paramref name="action"/> on the tray thread.</summary>
    public void Invoke(Action action)
    {
        lock (_invokes) _invokes.Enqueue(action);
        User32.PostMessageW(Handle, InvokeMessage, 0, 0);
    }

    /// <summary>Standard message loop; returns when <see cref="Quit"/> is called.</summary>
    public static void RunMessageLoop()
    {
        MSG msg;
        while (User32.GetMessageW(&msg, 0, 0, 0) > 0)
        {
            User32.TranslateMessage(&msg);
            User32.DispatchMessageW(&msg);
        }
    }

    public static void Quit() => User32.PostQuitMessage(0);

    public override void Dispose()
    {
        if (_added)
        {
            var d = NewData();
            Shell32.Shell_NotifyIconW(Win32.NIM_DELETE, &d);
            _added = false;
        }

        User32.UnregisterHotKey(Handle, PauseHotkeyId);
        Wtsapi32.WTSUnRegisterSessionNotification(Handle);
        foreach (var icon in _icons.Values) User32.DestroyIcon(icon);
        _icons.Clear();
        base.Dispose();
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam)
    {
        if (msg == _taskbarCreated && _taskbarCreated != 0)
        {
            // FR-42: Explorer restarted; re-add the icon.
            _added = false;
            Update(Win32.NIM_ADD);
            return 0;
        }

        switch (msg)
        {
            case CallbackMessage:
                OnTrayCallback(Win32.LoWord(lParam), wParam);
                return 0;
            case InvokeMessage:
                DrainInvokes();
                return 0;
            case Win32.WM_HOTKEY:
                HotkeyPressed?.Invoke((int)wParam);
                return 0;
            case Win32.WM_TIMER:
                Timer?.Invoke((int)wParam);
                return 0;
            case Win32.WM_POWERBROADCAST:
                if ((uint)wParam is Win32.PBT_APMRESUMEAUTOMATIC or Win32.PBT_APMRESUMESUSPEND) SystemResumed?.Invoke("resume");
                return 1;
            case Win32.WM_WTSSESSION_CHANGE:
                if ((uint)wParam is Win32.WTS_SESSION_UNLOCK or Win32.WTS_CONSOLE_CONNECT or Win32.WTS_REMOTE_CONNECT)
                    SystemResumed?.Invoke("session " + wParam);
                return 0;
            case Win32.WM_DISPLAYCHANGE:
                DisplayChanged?.Invoke();
                break;
            case Win32.WM_ENDSESSION:
                if (wParam != 0) EndSession?.Invoke();
                return 0;
        }

        return base.WndProc(msg, wParam, lParam);
    }

    private void OnTrayCallback(uint evt, nint wParam)
    {
        switch (evt)
        {
            case Win32.NIN_SELECT or Win32.NIN_KEYSELECT:
                LeftClick?.Invoke();
                break;
            case Win32.NIN_BALLOONUSERCLICK:
                BalloonClicked?.Invoke();
                break;
            case Win32.WM_CONTEXTMENU:
                ShowMenu((short)Win32.LoWord(wParam), (short)Win32.HiWord(wParam));
                break;
        }
    }

    private void ShowMenu(int x, int y)
    {
        var items = MenuProvider?.Invoke();
        if (items is null || items.Count == 0) return;
        var menu = User32.CreatePopupMenu();
        foreach (var item in items)
        {
            if (item.Separator)
            {
                User32.AppendMenuW(menu, Win32.MF_SEPARATOR, 0, null);
                continue;
            }

            var flags = Win32.MF_STRING | (item.Checked ? Win32.MF_CHECKED : 0) | (item.Enabled ? 0 : Win32.MF_GRAYED);
            User32.AppendMenuW(menu, flags, (nuint)item.Id, item.Text);
        }

        User32.SetForegroundWindow(Handle); // required so the menu closes when clicking elsewhere
        var cmd = User32.TrackPopupMenuEx(menu, Win32.TPM_RETURNCMD | Win32.TPM_RIGHTBUTTON | Win32.TPM_NONOTIFY, x, y, Handle, 0);
        User32.PostMessageW(Handle, Win32.WM_NULL, 0, 0);
        User32.DestroyMenu(menu);
        if (cmd != 0) MenuCommand?.Invoke(cmd);
    }

    private void DrainInvokes()
    {
        while (true)
        {
            Action? a;
            lock (_invokes)
            {
                if (!_invokes.TryDequeue(out a)) return;
            }

            try
            {
                a();
            }
            catch (Exception ex)
            {
                Log.Error("tray invoke failed", ex);
            }
        }
    }

    private void Update(uint message)
    {
        if (!_icons.TryGetValue(_state, out var icon)) _icons[_state] = icon = TrayIcons.Create(_state);
        var d = NewData();
        d.uFlags = Win32.NIF_MESSAGE | Win32.NIF_ICON | Win32.NIF_TIP | Win32.NIF_SHOWTIP;
        d.uCallbackMessage = CallbackMessage;
        d.hIcon = icon;
        Copy(_tooltip, d.szTip, 128);
        if (Shell32.Shell_NotifyIconW(message, &d))
        {
            if (message == Win32.NIM_ADD)
            {
                _added = true;
                d.uVersion = Win32.NOTIFYICON_VERSION_4;
                Shell32.Shell_NotifyIconW(Win32.NIM_SETVERSION, &d);
            }
        }
        else if (message == Win32.NIM_MODIFY && !_added)
        {
            Update(Win32.NIM_ADD);
        }
    }

    private NOTIFYICONDATAW NewData() => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = Handle,
        uID = IconId,
    };

    private static void Copy(string text, char* dest, int capacity)
    {
        var n = Math.Min(text.Length, capacity - 1);
        for (var i = 0; i < n; i++) dest[i] = text[i];
        dest[n] = '\0';
    }
}
