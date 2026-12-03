using System.ComponentModel;
using System.Windows;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

public sealed class PatchConflictRow : INotifyPropertyChanged
{
    private bool _overwrite;
    private bool _isEditable = true;

    public PatchConflictRow(PatchBindingConflict conflict)
    {
        BindingConflict = conflict;
        GestureName = conflict.GestureName;
        ScopeLabel = conflict.IsGlobal ? Loc.T("S.Rules.Global") : conflict.TargetGroupName;
        ExistingSummary = Loc.T("S.Patch.CurrentLabel") + " " + FormatBinding(conflict.Existing);
        IncomingSummary = Loc.T("S.Patch.IncomingLabel") + " " + FormatBinding(conflict.Incoming);
    }

    public PatchConflictRow(PatchGestureConflict conflict)
    {
        GestureConflict = conflict;
        GestureName = conflict.GestureName;
        ScopeLabel = Loc.T("S.Patch.CustomGestureScope");
        ExistingSummary = Loc.T("S.Patch.CustomGestureExisting", conflict.Existing.Samples.Count);
        IncomingSummary = Loc.T("S.Patch.CustomGestureIncoming", conflict.Incoming.Samples.Count);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public PatchBindingConflict? BindingConflict { get; }

    public PatchGestureConflict? GestureConflict { get; }

    public string GestureName { get; }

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

    private static string FormatBinding(GestureBinding b)
    {
        var chain = ActionDescriber.DescribeChain(b.Actions);
        var desc = Loc.LocalizeDescription(b.Description);
        return desc.Length == 0 ? chain : $"{desc} ({chain})";
    }
}

/// <summary>
/// Review dialog for merging an incremental rule pack (FR-46, FR-33).
/// </summary>
public partial class PatchImportWindow : Window
{
    private readonly PatchMergePlan _plan;
    private readonly List<PatchConflictRow> _rows;
    private readonly bool _ready;

    public PatchImportWindow(PatchMergePlan plan)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);

        _plan = plan;
        _rows = new List<PatchConflictRow>(plan.Conflicts.Count + plan.GestureConflicts.Count);
        foreach (var c in plan.Conflicts) _rows.Add(new PatchConflictRow(c));
        foreach (var gc in plan.GestureConflicts) _rows.Add(new PatchConflictRow(gc));
        foreach (var r in _rows)
            r.PropertyChanged += (_, _) => UpdateFooterSummary();

        SummaryText.Text = Loc.T(
            "S.Patch.ImportSummary",
            plan.NewGroupCount,
            plan.MergedGroupCount,
            plan.Additions.Count,
            plan.Conflicts.Count);

        if (plan.NewGestures.Count > 0 || plan.GestureConflicts.Count > 0)
        {
            GesturesSummaryText.Text = Loc.T("S.Patch.ImportGesturesSummary", plan.NewGestures.Count, plan.GestureConflicts.Count);
            GesturesSummaryText.Visibility = Visibility.Visible;
        }

        if (plan.ExternalCommands.Count > 0)
        {
            ExternalCommandsHeader.Text = Loc.T("S.Patch.ExternalWarn", plan.ExternalCommands.Count);
            ExternalCommandsList.Text = string.Join("\n", plan.ExternalCommands.Take(10));
            ExternalCommandsBanner.Visibility = Visibility.Visible;
        }

        if (_rows.Count > 0)
        {
            ConflictsPanel.Visibility = Visibility.Visible;
            ConflictsHeaderText.Text = Loc.T("S.Patch.ConflictsHeader", _rows.Count);
            ConflictList.ItemsSource = _rows;
        }

        _ready = true;
        ApplyConflictMode();
        UpdateFooterSummary();
    }

    public int OverwrittenCount { get; private set; }

    public int SkippedConflictCount { get; private set; }

    public bool ShouldOverwriteBinding(PatchBindingConflict conflict)
    {
        if (ModeOverwriteAll.IsChecked == true) return true;
        if (ModeSkipAll.IsChecked == true) return false;
        return _rows.FirstOrDefault(r => ReferenceEquals(r.BindingConflict, conflict))?.Overwrite == true;
    }

    public bool ShouldOverwriteGesture(PatchGestureConflict conflict)
    {
        if (ModeOverwriteAll.IsChecked == true) return true;
        if (ModeSkipAll.IsChecked == true) return false;
        return _rows.FirstOrDefault(r => ReferenceEquals(r.GestureConflict, conflict))?.Overwrite == true;
    }

    private void ConflictMode_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        ApplyConflictMode();
        UpdateFooterSummary();
    }

    private void ExternalConfirm_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) UpdateFooterSummary();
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
        var overwrite = _rows.Count(r => r.BindingConflict is not null ? ShouldOverwriteBinding(r.BindingConflict) : ShouldOverwriteGesture(r.GestureConflict!));
        var skip = _rows.Count - overwrite;
        var addedTotal = _plan.Additions.Count + _plan.NewGestures.Count;
        FooterSummaryText.Text = Loc.T("S.Patch.Done", addedTotal, overwrite, skip);

        var commandsConfirmed = _plan.ExternalCommands.Count == 0 || ExternalConfirmCheck.IsChecked == true;
        ConfirmButton.IsEnabled = commandsConfirmed && (addedTotal + overwrite > 0);
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        OverwrittenCount = _rows.Count(r => r.BindingConflict is not null ? ShouldOverwriteBinding(r.BindingConflict) : ShouldOverwriteGesture(r.GestureConflict!));
        SkippedConflictCount = _rows.Count - OverwrittenCount;
        DialogResult = true;
    }
}
