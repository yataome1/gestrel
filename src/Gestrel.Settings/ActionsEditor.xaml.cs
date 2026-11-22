using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Config;

namespace Gestrel.Settings;

/// <summary>Edits an action sequence in place; valid edits are written straight back to the model list.</summary>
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
        foreach (var a in target) Add(ActionRow.From(a));
    }

    private void Add(ActionRow row)
    {
        row.PropertyChanged += OnRowChanged;
        _rows.Add(row);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        Add(new ActionRow { Type = "keys", Param = "Ctrl+W" });
        Commit();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActionRow row) return;
        row.PropertyChanged -= OnRowChanged;
        _rows.Remove(row);
        Commit();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => Commit();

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
}
