using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Microsoft.Win32;
using WpfKey = System.Windows.Input.Key;

namespace Gestrel.Settings;

/// <summary>Edits an action sequence in place with type-specific option controls; valid edits commit immediately.</summary>
public partial class ActionsEditor : UserControl
{
    private const int WmKeyDown = 0x0100;
    private const int WmChar = 0x0102;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int WmSysChar = 0x0106;
    private const int WmSysCommand = 0x0112;
    private const int ScClose = 0xF060;
    private const int ScKeyMenu = 0xF100;

    private readonly ObservableCollection<ActionRow> _rows = new();
    private List<ActionSpec>? _target;
    private TextBox? _recordingBox;
    private ActionRow? _recordingRow;
    private HwndSource? _hookSource;
    private Window? _recordingWindow;
    private KeyRecorderHook? _winKeyHook;
    private bool _preprocessHooked;

    public ActionsEditor()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
        Unloaded += (_, _) => DetachKeyHook();
    }

    /// <summary>Raised after a successful write-back.</summary>
    public event Action? Changed;

    public bool IsValid { get; private set; } = true;

    public int ActionCount => _rows.Count;

    public bool ShowAddButton
    {
        get => AddActionButton.Visibility == Visibility.Visible;
        set => AddActionButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Load(List<ActionSpec>? target)
    {
        DetachKeyHook();
        foreach (var r in _rows) r.PropertyChanged -= OnRowChanged;
        _rows.Clear();
        _target = target;
        IsEnabled = target is not null;
        ErrorText.Text = "";
        IsValid = true;
        if (target is null) return;
        foreach (var a in target) AddRow(ActionRow.From(a));
        RenumberSteps();
    }

    public void AddNewAction()
    {
        AddRow(new ActionRow { Type = "keys", Keys = "Ctrl+W" });
        RenumberSteps();
        Commit();
    }

    private void AddRow(ActionRow row)
    {
        row.PropertyChanged += OnRowChanged;
        _rows.Add(row);
    }

    private void RenumberSteps()
    {
        for (var i = 0; i < _rows.Count; i++)
            _rows[i].StepNumber = i + 1;
    }

    private void Add_Click(object sender, RoutedEventArgs e) => AddNewAction();

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        if (ReferenceEquals(_recordingRow, row)) DetachKeyHook();
        row.PropertyChanged -= OnRowChanged;
        _rows.Remove(row);
        RenumberSteps();
        Commit();
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        var idx = _rows.IndexOf(row);
        if (idx <= 0) return;
        _rows.Move(idx, idx - 1);
        RenumberSteps();
        Commit();
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        var idx = _rows.IndexOf(row);
        if (idx < 0 || idx >= _rows.Count - 1) return;
        _rows.Move(idx, idx + 1);
        RenumberSteps();
        Commit();
    }

    private void KeyRecorder_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not TextBox tb || tb.Tag is not ActionRow row) return;
        DetachKeyHook();
        _recordingBox = tb;
        _recordingRow = row;
        row.IsRecordingKeys = true;
        tb.SetResourceReference(Control.BorderBrushProperty, "GestrelAccentBrush");
        tb.SetResourceReference(Control.BackgroundProperty, "GestrelAccentSoftBrush");
        tb.BorderThickness = new Thickness(1.5);
        tb.ToolTip = Loc.T("S.Rules.KeysRecording");

        ComponentDispatcher.ThreadPreprocessMessage += OnThreadPreprocessMessage;
        _preprocessHooked = true;

        if (PresentationSource.FromVisual(tb) is HwndSource src)
        {
            _hookSource = src;
            src.AddHook(OnRecorderWndProc);
        }

        _recordingWindow = Window.GetWindow(tb);
        if (_recordingWindow is not null)
        {
            _recordingWindow.Deactivated += OnRecordingWindowInactive;
            _recordingWindow.Closed += OnRecordingWindowInactive;
        }

        _winKeyHook ??= new KeyRecorderHook(
            () => _recordingRow is not null && _recordingBox is not null && _recordingBox.IsKeyboardFocusWithin,
            OnWinComboCaptured);
        _winKeyHook.Attach();
    }

    private void KeyRecorder_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _recordingBox))
            DetachKeyHook();
    }

    private void OnRecordingWindowInactive(object? sender, EventArgs e) => DetachKeyHook();

    private void OnWinComboCaptured(KeyCombo combo)
    {
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (_recordingRow is null || _recordingBox is null || !_recordingBox.IsKeyboardFocusWithin)
                return;

            var text = combo.ToString();
            if (KeyCombo.TryParse(text, out _, out _))
                _recordingRow.Keys = text;
        });
    }

    private void DetachKeyHook()
    {
        _winKeyHook?.Detach();

        if (_recordingWindow is not null)
        {
            _recordingWindow.Deactivated -= OnRecordingWindowInactive;
            _recordingWindow.Closed -= OnRecordingWindowInactive;
            _recordingWindow = null;
        }

        if (_preprocessHooked)
        {
            ComponentDispatcher.ThreadPreprocessMessage -= OnThreadPreprocessMessage;
            _preprocessHooked = false;
        }

        if (_hookSource is not null)
        {
            _hookSource.RemoveHook(OnRecorderWndProc);
            _hookSource = null;
        }

        if (_recordingBox is not null)
        {
            _recordingBox.ClearValue(Control.BorderBrushProperty);
            _recordingBox.ClearValue(Control.BackgroundProperty);
            _recordingBox.ClearValue(Control.BorderThicknessProperty);
            _recordingBox.ToolTip = Loc.T("S.Rules.KeysPlaceholder");
            _recordingBox = null;
        }

        if (_recordingRow is not null)
        {
            _recordingRow.IsRecordingKeys = false;
            _recordingRow = null;
        }
    }

    /// <summary>
    /// Intercepts Win32 keyboard messages at ComponentDispatcher.ThreadPreprocessMessage BEFORE
    /// WPF modal dialog dispatch, IsCancel/IsDefault, or DefWindowProc Alt+F4 can swallow or close the window.
    /// </summary>
    private void OnThreadPreprocessMessage(ref MSG msg, ref bool handled)
    {
        if (handled || _recordingRow is null || _recordingBox is null || !_recordingBox.IsKeyboardFocusWithin)
            return;

        if (msg.message is WmChar or WmSysKeyUp or WmSysChar)
        {
            handled = true;
            return;
        }

        if (msg.message is not (WmKeyDown or WmSysKeyDown))
            return;

        var vk = (int)(msg.wParam.ToInt64() & 0xFFFF);
        if (VirtualKeys.IsModifier(vk))
        {
            if (msg.message == WmSysKeyDown) handled = true;
            return;
        }

        var mods = Modifiers.None;
        var m = Keyboard.Modifiers;
        if (m.HasFlag(ModifierKeys.Control)) mods |= Modifiers.Ctrl;
        if (m.HasFlag(ModifierKeys.Alt) || ((msg.lParam.ToInt64() >> 29) & 1) != 0) mods |= Modifiers.Alt;
        if (m.HasFlag(ModifierKeys.Shift)) mods |= Modifiers.Shift;
        if (m.HasFlag(ModifierKeys.Windows) || Keyboard.IsKeyDown(WpfKey.LWin) || Keyboard.IsKeyDown(WpfKey.RWin)) mods |= Modifiers.Win;

        var text = new KeyCombo(mods, vk).ToString();
        if (KeyCombo.TryParse(text, out _, out _))
            _recordingRow.Keys = text;

        handled = true;
    }

    /// <summary>Secondary WndProc guard to suppress SC_CLOSE / SC_KEYMENU while recording.</summary>
    private IntPtr OnRecorderWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_recordingRow is null || _recordingBox is null || !_recordingBox.IsKeyboardFocusWithin)
            return IntPtr.Zero;

        if (msg == WmSysCommand)
        {
            var cmd = wParam.ToInt64() & 0xFFF0;
            if (cmd is ScKeyMenu or ScClose)
            {
                handled = true;
                return IntPtr.Zero;
            }
        }

        return IntPtr.Zero;
    }

    private void KeyRecorder_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Fallback if any key event reaches WPF directly without ThreadPreprocessMessage.
        e.Handled = true;
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;

        if (RecordKeyFallback(e) is { } combo)
            row.Keys = combo.ToString();
    }

    private void CustomKeys_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        DetachKeyHook();
        var dlg = new KeyBuilderWindow(row.Keys) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
            row.Keys = dlg.ResultKeys;
    }

    private void ClearKeys_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ActionRow row)
            row.Keys = "";
    }

    private void Presets_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ActionRow row) return;
        var menu = new ContextMenu { PlacementTarget = btn, Placement = PlacementMode.Bottom, FontFamily = FontFamily };
        foreach (var category in ActionOptions.KeyPresetCategories)
        {
            var catItem = new MenuItem { Header = Loc.T(category.LabelKey) };
            foreach (var preset in category.Items)
            {
                var sub = new MenuItem
                {
                    Header = Loc.T(preset.LabelKey),
                    InputGestureText = preset.Keys,
                };
                sub.Click += (_, _) => row.Keys = preset.Keys;
                catItem.Items.Add(sub);
            }

            menu.Items.Add(catItem);
        }

        menu.IsOpen = true;
    }

    private void BrowseRun_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        if (BrowseFile() is { } path) row.RunTarget = path;
    }

    private void BrowseCommand_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        if (BrowseFile() is { } path) row.CommandProgram = path;
    }

    private string? BrowseFile()
    {
        var dlg = new OpenFileDialog { Filter = "Programs (*.exe;*.bat;*.cmd;*.lnk)|*.exe;*.bat;*.cmd;*.lnk|All files (*.*)|*.*" };
        var owner = Window.GetWindow(this);
        return dlg.ShowDialog(owner) == true ? dlg.FileName : null;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ActionRow.StepNumber) or nameof(ActionRow.StepLabel))
            return;
        if (e.PropertyName is not null && e.PropertyName.EndsWith("Visibility", StringComparison.Ordinal))
            return;
        Commit();
    }

    private void Commit()
    {
        if (_target is null) return;
        var specs = new List<ActionSpec>();
        foreach (var r in _rows)
        {
            try
            {
                specs.Add(r.ToSpec());
            }
            catch (FormatException ex)
            {
                ErrorText.Text = ex.Message;
                IsValid = false;
                return;
            }
        }

        ErrorText.Text = "";
        IsValid = true;
        _target.Clear();
        _target.AddRange(specs);
        Changed?.Invoke();
    }

    private static KeyCombo? RecordKeyFallback(KeyEventArgs e)
    {
        var key = e.Key == WpfKey.System ? e.SystemKey : e.Key;
        if (key is WpfKey.LeftCtrl or WpfKey.RightCtrl or WpfKey.LeftAlt or WpfKey.RightAlt or WpfKey.LeftShift or WpfKey.RightShift or WpfKey.LWin or WpfKey.RWin)
            return null;
        var vk = KeyInterop.VirtualKeyFromKey(key);
        var mods = Modifiers.None;
        var m = Keyboard.Modifiers;
        if (m.HasFlag(ModifierKeys.Control)) mods |= Modifiers.Ctrl;
        if (m.HasFlag(ModifierKeys.Alt)) mods |= Modifiers.Alt;
        if (m.HasFlag(ModifierKeys.Shift)) mods |= Modifiers.Shift;
        if (m.HasFlag(ModifierKeys.Windows) || Keyboard.IsKeyDown(WpfKey.LWin) || Keyboard.IsKeyDown(WpfKey.RWin)) mods |= Modifiers.Win;
        return new KeyCombo(mods, vk);
    }
}
