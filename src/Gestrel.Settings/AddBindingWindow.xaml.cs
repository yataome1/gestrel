using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;
using Gestrel.Core.Recognition;

namespace Gestrel.Settings;

public sealed record PickableGestureItem(GestureDefinition Def, bool AlreadyBound)
{
    public string Name => Def.Name;

    public double[]? FirstSample => Def.Samples.FirstOrDefault();

    public GestureKind Kind => Def.Kind;

    public GestureCategory Category => BuiltInGestures.CategoryOf(Def);

    public bool IsAvailable => !AlreadyBound;

    public double ItemOpacity => AlreadyBound ? 0.42 : 1.0;

    public string SubLabel => Kind == GestureKind.Rocker
        ? ActionOptions.RockerShort(Def.Name)
        : "";

    public Visibility SubLabelVisibility => SubLabel.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string BadgeText => AlreadyBound
        ? Loc.T("S.BindDlg.AlreadyBound")
        : !Def.BuiltIn ? Loc.T("S.Gestures.CustomBadge") : "";

    public Visibility BadgeVisibility => BadgeText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>
/// Unified two-column dialog for adding or editing a gesture binding:
/// Left column lists gestures in canonical order (Custom first, then Rockers, Directions, Turns, Symbols)
/// with category filtering and search; Right column keeps "+ Add action" pinned above a full-height action list.
/// </summary>
public partial class AddBindingWindow : Window
{
    private readonly List<PickableGestureItem> _all;
    private readonly List<ActionSpec> _draftActions;
    private readonly IReadOnlyList<OptionItem<string>> _categories;

    public AddBindingWindow(
        IEnumerable<GestureDefinition> gestures,
        IReadOnlySet<string> boundGestures,
        GestureBinding? editing = null)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);

        _categories =
        [
            new("all", "S.BindDlg.CatAll"),
            new("custom", "S.BindDlg.CatCustom"),
            new("rocker", "S.BindDlg.CatRocker"),
            new("direction", "S.BindDlg.CatDirection"),
            new("symbol", "S.BindDlg.CatSymbol"),
        ];
        CategoryBox.ItemsSource = _categories;

        var editingName = editing?.Gesture;
        _all = BuiltInGestures.OrderForDisplay(gestures).Select(g =>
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
            DescriptionBox.Text = Loc.LocalizeDescription(editing.Description);
        }

        UpdateDescriptionPlaceholder();
        ActionEditor.Changed += UpdateState;
        ActionEditor.Load(_draftActions);
        _ready = true;
        CategoryBox.SelectedValue = "all"; // fires Filter_Changed -> ApplyFilter(null); guarded until fields exist
        ApplyFilter(initialSelect: editingName);
        UpdateState();
    }

    // IsInitialized is already true after InitializeComponent(), so it cannot guard constructor-time events.
    private bool _ready;

    public GestureBinding? ResultBinding { get; private set; }

    private PickableGestureItem? SelectedGesture => GesturePickerList.SelectedItem as PickableGestureItem;

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        ApplyFilter(null);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        ApplyFilter(null);
    }

    private void DescriptionBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateDescriptionPlaceholder();

    private void UpdateDescriptionPlaceholder()
    {
        DescriptionPlaceholder.Visibility = DescriptionBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyFilter(string? initialSelect)
    {
        var query = SearchBox.Text.Trim();
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var cat = CategoryBox.SelectedValue as string ?? "all";
        var targetName = initialSelect ?? SelectedGesture?.Name;
        var filtered = _all.Where(g =>
        {
            var catOk = cat switch
            {
                "custom" => g.Category == GestureCategory.Custom,
                "rocker" => g.Category == GestureCategory.Rocker,
                "direction" => g.Category is GestureCategory.Direction or GestureCategory.Bend,
                "symbol" => g.Category == GestureCategory.Symbol,
                _ => true,
            };
            if (!catOk) return false;
            if (query.Length == 0) return true;
            return g.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                   || (g.SubLabel.Length > 0 && g.SubLabel.Contains(query, StringComparison.OrdinalIgnoreCase));
        }).ToList();

        GesturePickerList.ItemsSource = filtered;
        EmptyMatchText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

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

    private void AddAction_Click(object sender, RoutedEventArgs e)
    {
        ActionEditor.AddNewAction();
        ActionsScroll.UpdateLayout();
        ActionsScroll.ScrollToEnd();
    }

    private void UpdateState()
    {
        Step2HeaderText.Text = Loc.T("S.BindDlg.Step2Count", ActionEditor.ActionCount);

        var g = SelectedGesture;
        var ready = g is { IsAvailable: true } && ActionEditor.IsValid && ActionEditor.ActionCount > 0;
        ConfirmButton.IsEnabled = ready;

        if (g is not { IsAvailable: true })
        {
            HintText.Text = Loc.T("S.BindDlg.PickHint");
            HintText.ToolTip = null;
        }
        else
        {
            HintText.Text = $"{g.Name}  →  {ActionDescriber.DescribeChain(_draftActions)}";
            HintText.ToolTip = _draftActions.Count == 0
                ? g.Name
                : $"{g.Name}\n{ActionDescriber.DescribeStepsTooltip(_draftActions)}";
        }
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGesture is not { IsAvailable: true } g || !ActionEditor.IsValid || _draftActions.Count == 0)
            return;
        var desc = DescriptionBox.Text.Trim();
        ResultBinding = new GestureBinding
        {
            Gesture = g.Name,
            Description = desc.Length > 0 ? desc : null,
            Actions = _draftActions.ToList(),
        };
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
