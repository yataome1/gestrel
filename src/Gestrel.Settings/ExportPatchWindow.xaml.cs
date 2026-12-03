using System.ComponentModel;
using System.Windows;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

public sealed class ExportScopeRow : INotifyPropertyChanged
{
    private bool _isSelected;

    public ExportScopeRow(int globalBindingCount)
    {
        IsGlobal = true;
        Name = Loc.T("S.Rules.Global");
        Subtitle = Loc.T("S.Patch.GlobalDesc");
        BindingCountLabel = Loc.T("S.Patch.GroupBindingCount", globalBindingCount);
        _isSelected = false;
    }

    public ExportScopeRow(AppRule app)
    {
        App = app;
        Name = app.Name;
        Subtitle = FormatMatch(app.Match);
        BindingCountLabel = Loc.T("S.Patch.GroupBindingCount", app.Gestures.Count);
        _isSelected = false;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsGlobal { get; }

    public AppRule? App { get; }

    public string Name { get; }

    public string Subtitle { get; }

    public string BindingCountLabel { get; }

    public Visibility GlobalBadgeVisibility => IsGlobal ? Visibility.Visible : Visibility.Collapsed;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    private static string FormatMatch(AppMatch m)
    {
        var parts = new List<string>(4);
        if (!string.IsNullOrWhiteSpace(m.Process)) parts.Add(m.Process);
        if (!string.IsNullOrWhiteSpace(m.WindowClass)) parts.Add(m.WindowClass);
        if (!string.IsNullOrWhiteSpace(m.Title)) parts.Add(m.Title);
        if (!string.IsNullOrWhiteSpace(m.Path)) parts.Add(m.Path);
        if (!string.IsNullOrWhiteSpace(m.TitleRegex)) parts.Add(m.TitleRegex);
        return string.Join(" · ", parts);
    }
}

/// <summary>
/// Multi-select dialog for exporting an incremental rule pack (FR-45).
/// Uses a unified scope list (Global pinned first, followed by program groups) with a
/// pixel-aligned tri-state Select All header checkbox.
/// </summary>
public partial class ExportPatchWindow : Window
{
    private readonly GestrelConfig _config;
    private readonly List<ExportScopeRow> _rows;
    private bool _updatingHeader;

    public ExportPatchWindow(GestrelConfig config)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);

        _config = config;
        _rows = new List<ExportScopeRow>(config.Apps.Count + 1)
        {
            new ExportScopeRow(config.Global.Gestures.Count),
        };
        foreach (var app in config.Apps)
            _rows.Add(new ExportScopeRow(app));

        foreach (var r in _rows)
            r.PropertyChanged += (_, _) => UpdateSummary();

        ScopeList.ItemsSource = _rows;
        UpdateSummary();
    }

    public ConfigPatch? ResultPatch { get; private set; }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        if (_updatingHeader) return;
        var allSelected = _rows.All(r => r.IsSelected);
        var target = !allSelected;
        foreach (var r in _rows) r.IsSelected = target;
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var includeGlobal = _rows.Any(r => r.IsGlobal && r.IsSelected);
        var selectedApps = _rows.Where(r => !r.IsGlobal && r.IsSelected).Select(r => r.App!.Name).ToList();
        var selectedCount = _rows.Count(r => r.IsSelected);

        _updatingHeader = true;
        SelectAllCheck.IsChecked = selectedCount == 0
            ? false
            : selectedCount == _rows.Count
                ? true
                : null;
        _updatingHeader = false;

        HeaderCountText.Text = Loc.T("S.Patch.HeaderSelected", selectedCount, _rows.Count);

        var preview = ConfigPatchTransfer.ExportPatch(_config, selectedApps, includeGlobal);
        var bindingCount = preview.Apps.Sum(a => a.Gestures.Count) + (preview.Global?.Gestures.Count ?? 0);

        FooterSummaryText.Text = Loc.T("S.Patch.ExportSummary", selectedCount, bindingCount, preview.Gestures.Count);
        ConfirmButton.IsEnabled = selectedCount > 0;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        var includeGlobal = _rows.Any(r => r.IsGlobal && r.IsSelected);
        var selectedApps = _rows.Where(r => !r.IsGlobal && r.IsSelected).Select(r => r.App!.Name).ToList();
        ResultPatch = ConfigPatchTransfer.ExportPatch(_config, selectedApps, includeGlobal);
        DialogResult = true;
    }
}
