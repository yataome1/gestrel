using System.ComponentModel;
using System.Windows;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

public sealed class ExportGroupRow : INotifyPropertyChanged
{
    private bool _isSelected = true;

    public ExportGroupRow(AppRule app)
    {
        App = app;
        BindingCountLabel = Loc.T("S.Patch.GroupBindingCount", app.Gestures.Count);
        MatchSummary = FormatMatch(app.Match);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppRule App { get; }

    public string Name => App.Name;

    public string BindingCountLabel { get; }

    public string MatchSummary { get; }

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
/// </summary>
public partial class ExportPatchWindow : Window
{
    private readonly GestrelConfig _config;
    private readonly List<ExportGroupRow> _rows;
    private readonly bool _ready;

    public ExportPatchWindow(GestrelConfig config)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);

        _config = config;
        IncludeGlobalCheck.Content = Loc.T("S.Patch.IncludeGlobal", config.Global.Gestures.Count);
        IncludeGlobalCheck.IsChecked = false;

        _rows = config.Apps.Select(a => new ExportGroupRow(a)).ToList();
        foreach (var r in _rows)
            r.PropertyChanged += (_, _) => UpdateSummary();

        GroupList.ItemsSource = _rows;
        _ready = true;
        UpdateSummary();
    }

    public ConfigPatch? ResultPatch { get; private set; }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows) r.IsSelected = true;
        UpdateSummary();
    }

    private void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows) r.IsSelected = false;
        IncludeGlobalCheck.IsChecked = false;
        UpdateSummary();
    }

    private void Selection_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) UpdateSummary();
    }

    private void UpdateSummary()
    {
        var selectedNames = _rows.Where(r => r.IsSelected).Select(r => r.Name).ToList();
        var includeGlobal = IncludeGlobalCheck.IsChecked == true;
        var preview = ConfigPatchTransfer.ExportPatch(_config, selectedNames, includeGlobal);
        var bindingCount = preview.Apps.Sum(a => a.Gestures.Count) + (preview.Global?.Gestures.Count ?? 0);

        FooterSummaryText.Text = Loc.T("S.Patch.ExportSummary", selectedNames.Count, bindingCount, preview.Gestures.Count);
        ConfirmButton.IsEnabled = selectedNames.Count > 0 || includeGlobal;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        var selectedNames = _rows.Where(r => r.IsSelected).Select(r => r.Name).ToList();
        var includeGlobal = IncludeGlobalCheck.IsChecked == true;
        ResultPatch = ConfigPatchTransfer.ExportPatch(_config, selectedNames, includeGlobal);
        DialogResult = true;
    }
}
