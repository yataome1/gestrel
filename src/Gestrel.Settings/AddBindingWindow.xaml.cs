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
/// Explicit two-step dialog for adding a gesture binding:
/// 1) Choose an unbound trigger gesture (starts unselected, never auto-binds an arbitrary gesture);
/// 2) Configure one or more actions;
/// 3) Confirm to add, or Cancel without modifying the configuration.
/// </summary>
public partial class AddBindingWindow : Window
{
    private readonly List<PickableGestureItem> _all;
    private readonly List<ActionSpec> _draftActions = [new KeysAction { Keys = "Ctrl+W" }];

    public AddBindingWindow(IEnumerable<GestureDefinition> gestures, IReadOnlySet<string> boundGestures)
    {
        InitializeComponent();
        _all = gestures.Select(g => new PickableGestureItem(g, boundGestures.Contains(g.Name))).ToList();
        ActionEditor.Changed += UpdateState;
        ActionEditor.Load(_draftActions);
        ApplyFilter();
        UpdateState();
    }

    public GestureBinding? ResultBinding { get; private set; }

    private PickableGestureItem? SelectedGesture => GesturePickerList.SelectedItem as PickableGestureItem;

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        var query = SearchBox.Text.Trim();
        var prev = SelectedGesture?.Name;
        var filtered = query.Length == 0
            ? _all
            : _all.Where(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        GesturePickerList.ItemsSource = filtered;
        if (prev is not null)
            GesturePickerList.SelectedItem = filtered.FirstOrDefault(i => i.Name == prev && i.IsAvailable);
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
            : $"{g.Name}  →  {ActionDescriber.Describe(_draftActions)}";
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
