using System.ComponentModel;
using System.Windows;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

public sealed class StrokeItConflictRow : INotifyPropertyChanged
{
    private bool _overwrite;
    private bool _isEditable = true;

    public StrokeItConflictRow(StrokeItConflict conflict)
    {
        Conflict = conflict;
        ScopeLabel = conflict.IsGlobal ? Loc.T("S.Rules.Global") : conflict.ScopeDisplayName;
        ExistingSummary = Loc.T("S.StrokeIt.CurrentLabel") + " " + ActionDescriber.DescribeChain(conflict.ExistingActions);
        IncomingSummary = Loc.T("S.StrokeIt.IncomingLabel") + " " + ActionDescriber.DescribeChain(conflict.IncomingActions);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public StrokeItConflict Conflict { get; }

    public string GestureName => Conflict.GestureName;

    public string ScopeLabel { get; }

    public string ExistingSummary { get; }

    public string IncomingSummary { get; }

    public bool Overwrite
    {
        get => _overwrite;
        set
        {
            if (_overwrite == value) return;
            _overwrite = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Overwrite)));
        }
    }

    public bool IsEditable
    {
        get => _isEditable;
        set
        {
            if (_isEditable == value) return;
            _isEditable = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEditable)));
        }
    }
}

/// <summary>
/// Review dialog for importing one or more StrokeIt .cfg files with per-conflict,
/// overwrite-all, or skip-all resolution plus external command audit.
/// </summary>
public partial class StrokeItImportWindow : Window
{
    private readonly StrokeItImportPlan _plan;
    private readonly List<StrokeItConflictRow> _rows;
    private readonly bool _ready;

    public StrokeItImportWindow(StrokeItImportPlan plan)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);

        _plan = plan;
        _rows = plan.Conflicts.Select(c => new StrokeItConflictRow(c)).ToList();
        foreach (var r in _rows)
            r.PropertyChanged += (_, _) => UpdateFooterSummary();

        SummaryText.Text = Loc.T(
            "S.StrokeIt.Summary",
            plan.TotalConverted,
            plan.Additions.Count,
            plan.Conflicts.Count,
            plan.DisabledStepsSkipped);

        if (plan.UnmappedGestures.Count > 0)
        {
            UnmappedText.Text = Loc.T("S.StrokeIt.Unmapped", plan.UnmappedGestures.Count, string.Join(", ", plan.UnmappedGestures.Take(12)));
            UnmappedText.Visibility = Visibility.Visible;
        }

        if (plan.UnsupportedPlugins.Count > 0)
        {
            UnsupportedText.Text = Loc.T("S.StrokeIt.Unsupported", plan.UnsupportedPlugins.Count, string.Join(", ", plan.UnsupportedPlugins.Take(8)));
            UnsupportedText.Visibility = Visibility.Visible;
        }

        if (plan.ExternalCommands.Count > 0)
        {
            ExternalCommandsHeader.Text = Loc.T("S.StrokeIt.ExternalWarn", plan.ExternalCommands.Count);
            ExternalCommandsList.Text = string.Join("\n", plan.ExternalCommands.Take(8));
            ExternalCommandsBanner.Visibility = Visibility.Visible;
        }

        if (_rows.Count > 0)
        {
            ConflictsPanel.Visibility = Visibility.Visible;
            ConflictsHeaderText.Text = Loc.T("S.StrokeIt.ConflictsHeader", _rows.Count);
            ConflictList.ItemsSource = _rows;
        }

        _ready = true;
        ApplyConflictMode();
        UpdateFooterSummary();
    }

    public int OverwrittenCount { get; private set; }

    public int SkippedConflictCount { get; private set; }

    public bool ShouldOverwrite(StrokeItConflict conflict)
    {
        if (ModeOverwriteAll.IsChecked == true) return true;
        if (ModeSkipAll.IsChecked == true) return false;
        return _rows.FirstOrDefault(r => ReferenceEquals(r.Conflict, conflict))?.Overwrite == true;
    }

    private void ConflictMode_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        ApplyConflictMode();
        UpdateFooterSummary();
    }

    private void ApplyConflictMode()
    {
        var overwriteAll = ModeOverwriteAll.IsChecked == true;
        var skipAll = ModeSkipAll.IsChecked == true;
        var editable = ModeChooseEach.IsChecked == true;

        foreach (var row in _rows)
        {
            row.IsEditable = editable;
            if (overwriteAll) row.Overwrite = true;
            else if (skipAll) row.Overwrite = false;
        }
    }

    private void UpdateFooterSummary()
    {
        var overwrite = _rows.Count(r => ShouldOverwrite(r.Conflict));
        var skip = _rows.Count - overwrite;
        FooterSummaryText.Text = Loc.T("S.StrokeIt.Done", _plan.Additions.Count, overwrite, skip);
        ConfirmButton.IsEnabled = _plan.Additions.Count + overwrite > 0;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        OverwrittenCount = _rows.Count(r => ShouldOverwrite(r.Conflict));
        SkippedConflictCount = _rows.Count - OverwrittenCount;
        DialogResult = true;
    }
}
