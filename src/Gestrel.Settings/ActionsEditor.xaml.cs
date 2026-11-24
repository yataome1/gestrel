using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Microsoft.Win32;
using WpfKey = System.Windows.Input.Key;

namespace Gestrel.Settings;

/// <summary>Edits an action sequence in place with type-specific option controls; valid edits commit immediately.</summary>
public partial class ActionsEditor : UserControl
{
    private readonly ObservableCollection<ActionRow> _rows = new();
    private List<ActionSpec>? _target;

    public ActionsEditor()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
    }

    /// <summary>Raised after a successful write-back.</summary>
    public event Action? Changed;

    public bool IsValid { get; private set; } = true;

    public void Load(List<ActionSpec>? target)
    {
        foreach (var r in _rows) r.PropertyChanged -= OnRowChanged;
        _rows.Clear();
        _target = target;
        IsEnabled = target is not null;
        ErrorText.Text = "";
        IsValid = true;
        if (target is null) return;
        foreach (var a in target) AddRow(ActionRow.From(a));
    }

    private void AddRow(ActionRow row)
    {
        row.PropertyChanged += OnRowChanged;
        _rows.Add(row);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        AddRow(new ActionRow { Type = "keys", Keys = "Ctrl+W" });
        Commit();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        row.PropertyChanged -= OnRowChanged;
        _rows.Remove(row);
        Commit();
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        var idx = _rows.IndexOf(row);
        if (idx <= 0) return;
        _rows.Move(idx, idx - 1);
        Commit();
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        var idx = _rows.IndexOf(row);
        if (idx < 0 || idx >= _rows.Count - 1) return;
        _rows.Move(idx, idx + 1);
        Commit();
    }

    private void KeyRecorder_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        if (e.Key is WpfKey.Back or WpfKey.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            row.Keys = "";
            return;
        }

        if (RecordKey(e) is { } combo)
            row.Keys = combo.ToString();
    }

    private void ClearKeys_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ActionRow row)
            row.Keys = "";
    }

    private void Presets_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ActionRow row) return;
        var menu = new ContextMenu { PlacementTarget = btn, Placement = PlacementMode.Bottom };
        foreach (var preset in ActionOptions.KeyPresets)
        {
            var item = new MenuItem { Header = preset };
            item.Click += (_, _) => row.Keys = preset;
            menu.Items.Add(item);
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

    private static KeyCombo? RecordKey(KeyEventArgs e)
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
