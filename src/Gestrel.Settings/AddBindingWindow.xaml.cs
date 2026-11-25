using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

public sealed record PickableGestureItem(GestureDefinition Def, bool AlreadyBound)
{
    public string Name => Def.Name;

    public double[]? FirstSample => Def.Samples.FirstOrDefault();

    public GestureKind Kind => Def.Kind;

    public bool IsAvailable => !AlreadyBound;

    public double ItemOpacity => AlreadyBound ? 0.42 : 1.0;

    public string SubLabel => AlreadyBound
        ? Loc.T("S.BindDlg.AlreadyBound")
        : Def.Kind == GestureKind.Rocker ? Loc.T("S.Gestures.RockerShort") : "";

    public Visibility SubLabelVisibility => SubLabel.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>
/// Unified two-step dialog for adding or editing a gesture binding:
/// 1) Choose trigger gesture (starts unselected when adding; pre-selects the current gesture when editing);
/// 2) Configure one or more actions on an isolated draft copy;
/// 3) Confirm to apply, or Cancel without mutating the configuration.
/// </summary>
public partial class AddBindingWindow : Window
{
    private readonly List<PickableGestureItem> _all;
    private readonly List<ActionSpec> _draftActions;

    public AddBindingWindow(
        IEnumerable<GestureDefinition> gestures,
        IReadOnlySet<string> boundGestures,
        GestureBinding? editing = null)
    {
        InitializeComponent();

        var editingName = editing?.Gesture;
        _all = gestures.Select(g =>
        {
            var blocked = boundGestures.Contains(g.Name)
                && !string.Equals(g.Name, editingName, StringComparison.Ordinal);
            return new PickableGestureItem(g, blocked);
        }).ToList();

        _draftActions = editing is { Actions.Count: > 0 }
            ? editing.Actions.Select(ActionRow.Clone).ToList()
            : [new KeysAction { Keys = "Ctrl+W" }];

        if (editing is not null)
        {
            Title = Loc.T("S.BindDlg.EditTitle");
            ConfirmButton.Content = Loc.T("S.BindDlg.Save");
        }

        ActionEditor.Changed += UpdateState;
        ActionEditor.Load(_draftActions);
        ApplyFilter(initialSelect: editingName);
        UpdateState();
    }

    public GestureBinding? ResultBinding { get; private set; }

    private PickableGestureItem? SelectedGesture => GesturePickerList.SelectedItem as PickableGestureItem;

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter(null);

    private void ApplyFilter(string? initialSelect)
    {
        var query = SearchBox.Text.Trim();
        var targetName = initialSelect ?? SelectedGesture?.Name;
        var filtered = query.Length == 0
            ? _all
            : _all.Where(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        GesturePickerList.ItemsSource = filtered;
        if (targetName is not null)
        {
            var match = filtered.FirstOrDefault(i => string.Equals(i.Name, targetName, StringComparison.Ordinal) && i.IsAvailable);
            GesturePickerList.SelectedItem = match;
            if (match is not null)
                GesturePickerList.ScrollIntoView(match);
        }

        UpdateState();
    }

    private void GesturePickerList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SelectedGesture is { IsAvailable: false })
        {
            GesturePickerList.SelectedItem = null;
            return;
        }

        UpdateState();
    }

    private void UpdateState()
    {
        var g = SelectedGesture;
        var ready = g is { IsAvailable: true } && ActionEditor.IsValid && ActionEditor.ActionCount > 0;
        ConfirmButton.IsEnabled = ready;
        HintText.Text = g is not { IsAvailable: true }
            ? Loc.T("S.BindDlg.PickHint")
            : $"{g.Name}  →  {ActionDescriber.DescribeChain(_draftActions)}";
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGesture is not { IsAvailable: true } g || !ActionEditor.IsValid || _draftActions.Count == 0)
            return;
        ResultBinding = new GestureBinding { Gesture = g.Name, Actions = _draftActions.ToList() };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
