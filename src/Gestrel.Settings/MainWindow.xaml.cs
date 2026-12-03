using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Gestrel.Core.Platform;
using Gestrel.Core.Recognition;
using Microsoft.Win32;
using MouseButton = Gestrel.Core.Input.MouseButton;

namespace Gestrel.Settings;

public enum ScopeKind
{
    Global,
    Disabled,
    App,
}

public sealed record ScopeItem(ScopeKind Kind, AppRule? App, string IconKey, string Label)
{
    public Geometry? IconGeometry => Application.Current?.TryFindResource(IconKey) as Geometry;

    public FontWeight LabelWeight => FontWeights.Normal;

    public Visibility GripVisibility => Kind == ScopeKind.App ? Visibility.Visible : Visibility.Collapsed;
}

public sealed record GestureCardItem(GestureDefinition Def, int UsageCount, string UsageTooltip, string CardTooltip)
{
    public string Name => Def.Name;

    public double[]? FirstSample => Def.Samples.FirstOrDefault();

    public GestureKind Kind => Def.Kind;

    public bool IsCustom => !Def.BuiltIn;

    public string CategoryLabel => BuiltInGestures.CategoryOf(Def) switch
    {
        GestureCategory.Custom => Loc.T("S.Gestures.CustomBadge"),
        GestureCategory.Rocker => Loc.T("S.Gestures.CatRocker"),
        GestureCategory.Direction => Loc.T("S.Gestures.CatDirection"),
        GestureCategory.Bend => Loc.T("S.Gestures.CatBend"),
        _ => Loc.T("S.Gestures.CatSymbol"),
    };

    public Visibility UsageVisibility => UsageCount > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility UnusedVisibility => UsageCount == 0 ? Visibility.Visible : Visibility.Collapsed;

    public string UsageText => UsageCount > 0 ? Loc.T("S.Gestures.UsedCount", UsageCount) : "";

    public string UnusedText => Loc.T("S.Gestures.Unused");

    public Visibility LockVisibility => Def.BuiltIn ? Visibility.Visible : Visibility.Collapsed;

    public Visibility MenuButtonVisibility => Def.BuiltIn && Def.Kind == GestureKind.Rocker
        ? Visibility.Collapsed
        : Visibility.Visible;
}

public sealed record BindingItem(
    GestureBinding Binding,
    double[]? Sample,
    GestureKind Kind,
    string GestureName,
    string Description,
    string ActionSummary,
    string ActionTooltip,
    int StepCount)
{
    public Visibility StepBadgeVisibility => StepCount > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string StepBadgeText => StepCount == 1
        ? Loc.T("S.Rules.StepCountSingle", StepCount)
        : Loc.T("S.Rules.StepCount", StepCount);
}

public sealed record DisabledRuleItem(DisabledAppRule Rule, string TargetLabel, string Pattern, bool Fuzzy)
{
    private static readonly char[] s_parenSeparators = ['（', '('];

    public Visibility FuzzyVisibility => Fuzzy ? Visibility.Visible : Visibility.Collapsed;

    public string FuzzyLabel => Loc.T("S.Rules.Fuzzy").Split(s_parenSeparators)[0].Trim();
}

/// <summary>
/// Streamlined 4-tab Settings window with live Light/Dark/System theme switching, real-time
/// auto-save + status-bar undo, full-height unified Programs &amp; actions CRUD, Gesture library
/// card gallery, Finder Tool, and global Learning Mode launcher.
/// </summary>
public partial class MainWindow : Window
{
    private const string GitHubUrl = "https://github.com/yataome1/gestrel";
    private static readonly char[] s_parenSeparators = ['（', '('];

    private readonly ConfigStore _store;
    private readonly DispatcherTimer _saveTimer;
    private readonly IReadOnlyList<OptionItem<string>> _gestureFilters;
    private GestrelConfig _config;
    private bool _ready;
    private bool _loading;
    private bool _pendingSave;
    private WindowInfo? _lastDisabledPicked;
    private LearningWindow? _learningWindow;
    private Action? _pendingUndo;
    private Point _dragStart;
    private ScopeItem? _dragScope;
    private AppRule? _draggingApp;

    public MainWindow(ConfigStore store, ConfigLoadResult loaded)
    {
        InitializeComponent();
        _store = store;
        _config = loaded.Config ?? DefaultConfig.Create();
        DefaultConfig.EnsureBuiltInGestures(_config);

        Icon = KestrelIcon.CreateWindowIcon(_config.Settings.ColorScheme);
        SchemeBlueIcon.Source = KestrelIcon.CreateVectorImage("blue");
        SchemeTealIcon.Source = KestrelIcon.CreateVectorImage("teal");
        SchemeTerraIcon.Source = KestrelIcon.CreateVectorImage("terra");
        AboutHeroIcon.Source = KestrelIcon.CreateVectorImage(_config.Settings.ColorScheme);

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNow();
        };

        _gestureFilters =
        [
            new("all", "S.Gestures.FilterAll"),
            new("custom", "S.Gestures.FilterCustom"),
            new("rocker", "S.Gestures.FilterRocker"),
            new("system", "S.Gestures.FilterSystem"),
        ];
        GestureFilterBox.ItemsSource = _gestureFilters;
        _loading = true;
        GestureFilterBox.SelectedValue = "all";
        _loading = false;

        WireFinder(DisabledFinder, DisabledFinderReadout, OnDisabledWindowPicked);

        LoadAll();
        _ready = true;
        if (!loaded.Success && loaded.Config is null)
            SetStatus(Loc.T("S.Validation") + " " + string.Join(" | ", loaded.Errors), error: true);
        else
            SetStatus(Loc.T("S.AutoSaved"));

        App.ThemeVisualChanged += OnThemeVisualChanged;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private void OnThemeVisualChanged()
    {
        AboutHeroIcon.Source = KestrelIcon.CreateVectorImage(App.CurrentColorScheme);
        UpdateColorSchemeCards();
    }

    /// <summary>Handles single-instance activation commands forwarded over the local pipe.</summary>
    public void HandleActivation(string command)
    {
        if (command == "exit")
        {
            if (_pendingSave)
            {
                _saveTimer.Stop();
                SaveNow();
            }

            _learningWindow?.Close();
            Application.Current?.Shutdown();
            return;
        }

        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();

        if (command == "learning-mode")
        {
            OpenLearningWindow(null, null);
        }
        else if (command.StartsWith("learn:", StringComparison.Ordinal))
        {
            OpenLearningWindow(App.DecodeStroke(command[6..]), null);
        }
    }

    internal static string FormatWindowSummary(WindowInfo info)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(info.Identity.ProcessName)) parts.Add(info.Identity.ProcessName);
        if (!string.IsNullOrEmpty(info.Identity.WindowClass)) parts.Add($"[{info.Identity.WindowClass}]");
        if (!string.IsNullOrEmpty(info.Identity.Title)) parts.Add($"\"{Truncate(info.Identity.Title, 42)}\"");
        var text = string.Join("  ", parts);
        if (info.IsElevated) text += " " + Loc.T("S.Finder.ElevatedNote");
        return text;
    }

    // ------------------------------------------------------------------ lifecycle & auto-save

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        OfferToStartDaemon();
        if (App.OpenLearningMode)
            OpenLearningWindow(App.LearnStroke, null);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        App.ThemeVisualChanged -= OnThemeVisualChanged;
        if (_pendingSave)
        {
            _saveTimer.Stop();
            SaveNow();
        }
    }

    private void LoadAll()
    {
        _loading = true;
        try
        {
            RefreshGestures();
            RefreshScopes(ScopeKind.Global, null);
            RefreshDisabledRules();
            LoadGeneral();
            UpdateAboutInfo();
            DisabledFinderReadout.Text = Loc.T("S.Finder.Tip");
        }
        finally
        {
            _loading = false;
        }
    }

    private void ScheduleAutoSave(bool immediate = false)
    {
        if (_loading) return;
        _pendingSave = true;
        _saveTimer.Stop();
        if (immediate) SaveNow();
        else _saveTimer.Start();
    }

    private bool SaveNow()
    {
        _pendingSave = false;
        var issues = ConfigValidator.Validate(_config);
        var errors = issues.Where(i => i.IsError).ToList();
        if (errors.Count > 0)
        {
            SetStatus(Loc.T("S.Validation") + " " + string.Join(" | ", errors.Take(2)), error: true);
            return false;
        }

        try
        {
            _store.Save(_config);
            var warnings = issues.Where(i => !i.IsError).ToList();
            SetStatus(warnings.Count == 0
                ? Loc.T("S.AutoSaved")
                : Loc.T("S.AutoSaved") + " · " + string.Join(" | ", warnings.Take(2)));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(ex.Message, error: true);
            return false;
        }
    }

    private void SaveWithUndo(string message, Action undoAction)
    {
        if (SaveNow())
            SetStatus(message, undoAction: undoAction);
    }

    private void SetStatus(string text, bool error = false, Action? undoAction = null)
    {
        StatusText.Text = text;
        if (error)
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "GestrelDangerBrush");
        else
            StatusText.ClearValue(TextBlock.ForegroundProperty);

        _pendingUndo = error ? null : undoAction;
        UndoStatusButton.Visibility = _pendingUndo is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UndoStatus_Click(object sender, RoutedEventArgs e)
    {
        var action = _pendingUndo;
        _pendingUndo = null;
        UndoStatusButton.Visibility = Visibility.Collapsed;
        action?.Invoke();
    }

    private void ApplyLanguage()
    {
        var previous = Loc.Language;
        Loc.SetLanguage(_config.Settings.Language);
        if (Loc.Language == previous) return;

        var wasLoading = _loading;
        _loading = true;
        try
        {
            foreach (var f in _gestureFilters) f.Refresh();
            var curScope = SelectedScope;
            RefreshScopes(curScope?.Kind ?? ScopeKind.Global, curScope?.App);
            RefreshDisabledRules();
            RefreshGestures();
            UpdateAboutInfo();
            UpdateConfigPathCaption();
            DisabledFinderReadout.Text = Loc.T("S.Finder.Tip");
            SetStatus(Loc.T("S.AutoSaved"));
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    private void OfferToStartDaemon()
    {
        if (Mutex.TryOpenExisting(@"Local\" + (App.IsDev ? "Gestrel.Daemon.Dev" : "Gestrel.Daemon"), out var m))
        {
            m.Dispose();
            return;
        }

        var exe = Path.Combine(AppContext.BaseDirectory, "Gestrel.exe");
        if (!File.Exists(exe)) return;
        if (MessageBox.Show(this, Loc.T("S.DaemonNotRunning"), Loc.T("S.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })?.Dispose();
    }

    // ------------------------------------------------------------------ Finder Tool wiring

    private static void WireFinder(Controls.WindowFinderControl finder, TextBlock readout, Action<WindowInfo> onPicked)
    {
        finder.DragStateChanged += dragging =>
        {
            if (dragging) readout.Text = Loc.T("S.Finder.Dragging");
        };
        finder.WindowHovered += info =>
        {
            readout.Text = info is null ? Loc.T("S.Finder.Dragging") : FormatWindowSummary(info);
        };
        finder.WindowPicked += info =>
        {
            if (info is null)
            {
                readout.Text = Loc.T("S.Finder.Tip");
                return;
            }

            readout.Text = FormatWindowSummary(info);
            onPicked(info);
        };
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..(max - 1)] + "…";

    // ------------------------------------------------------------------ Tab 1: Programs & actions + drag reorder

    private ScopeItem? SelectedScope => RuleList.SelectedItem as ScopeItem;

    private AppRule? SelectedApp => SelectedScope?.App;

    private GestureBinding? SelectedBinding => (BindingList.SelectedItem as BindingItem)?.Binding;

    private List<GestureBinding> CurrentBindings => SelectedApp?.Gestures ?? _config.Global.Gestures;

    private void RefreshScopes(ScopeKind selectKind, AppRule? selectApp)
    {
        UpdateScopeListOnly(selectKind, selectApp);
        ShowSelectedScope();
    }

    private void UpdateScopeListOnly(ScopeKind selectKind, AppRule? selectApp)
    {
        var disabledCount = _config.DisabledApps.Count;
        var disabledLabel = disabledCount > 0
            ? $"{Loc.T("S.Rules.DisabledList")} ({disabledCount})"
            : Loc.T("S.Rules.DisabledList");

        var items = new List<ScopeItem>
        {
            new(ScopeKind.Global, null, "IconGlobe", Loc.T("S.Rules.Global")),
            new(ScopeKind.Disabled, null, "IconBlock", disabledLabel),
        };
        items.AddRange(_config.Apps.Select(a => new ScopeItem(ScopeKind.App, a, "IconWindow", a.Name)));

        var wasLoading = _loading;
        _loading = true;
        RuleList.ItemsSource = items;
        RuleList.SelectedItem = selectKind switch
        {
            ScopeKind.Disabled => items[1],
            ScopeKind.App when selectApp is not null => items.FirstOrDefault(i => ReferenceEquals(i.App, selectApp)) ?? items[0],
            _ => items[0],
        };
        _loading = wasLoading;
    }

    private void RuleList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ShowSelectedScope();
    }

    private void RuleList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as ScopeItem;
        if (item is { Kind: ScopeKind.App, App: { } app })
            EditAppMatch(app);
    }

    private void RuleList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var menu = RuleList.ContextMenu;
        if (menu is null) return;
        menu.Items.Clear();

        var container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        var item = container?.DataContext as ScopeItem ?? SelectedScope;
        if (item is null || item.Kind == ScopeKind.Disabled)
        {
            e.Handled = true;
            return;
        }

        if (container is not null)
            RuleList.SelectedItem = item;

        if (item is { Kind: ScopeKind.App, App: { } app })
        {
            var editItem = new MenuItem { Header = Loc.T("S.Rules.MatchRulesBtn") };
            editItem.Click += (_, _) => EditAppMatch(app);
            menu.Items.Add(editItem);

            var exportItem = new MenuItem { Header = Loc.T("S.Patch.ExportGroup") };
            exportItem.Click += (_, _) =>
            {
                var patch = ConfigPatchTransfer.ExportPatch(_config, [app.Name], includeGlobal: false);
                SavePatchWithDialog(patch, SanitizeFileName(app.Name) + "-gestures.json");
            };
            menu.Items.Add(exportItem);

            menu.Items.Add(new Separator());

            var removeItem = new MenuItem { Header = Loc.T("S.Rules.RemoveApp") };
            removeItem.Click += (_, _) => RemoveApp_Click(sender, new RoutedEventArgs());
            menu.Items.Add(removeItem);
        }
        else if (item.Kind == ScopeKind.Global)
        {
            var exportGlobal = new MenuItem { Header = Loc.T("S.Patch.ExportGlobal") };
            exportGlobal.Click += (_, _) =>
            {
                var patch = ConfigPatchTransfer.ExportPatch(_config, [], includeGlobal: true);
                SavePatchWithDialog(patch, "gestrel-global-pack.json");
            };
            menu.Items.Add(exportGlobal);
        }
    }

    private void RuleList_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(RuleList);
        var container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        _dragScope = container?.DataContext is ScopeItem { Kind: ScopeKind.App } item ? item : null;
    }

    private void RuleList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragScope is not { Kind: ScopeKind.App, App: { } app })
            return;

        var pos = e.GetPosition(RuleList);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _dragScope = null;
        _draggingApp = app;
        try
        {
            DragDrop.DoDragDrop(RuleList, "Gestrel.AppReorder", DragDropEffects.Move);
        }
        finally
        {
            _draggingApp = null;
        }
    }

    private void RuleList_DragOver(object sender, DragEventArgs e)
    {
        if (_draggingApp is null)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var target = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as ScopeItem;
        e.Effects = target is { Kind: ScopeKind.App } ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void RuleList_Drop(object sender, DragEventArgs e)
    {
        if (_draggingApp is not { } sourceApp)
            return;

        var target = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as ScopeItem;
        if (target is not { Kind: ScopeKind.App, App: { } targetApp } || ReferenceEquals(sourceApp, targetApp))
            return;

        var oldIndex = _config.Apps.IndexOf(sourceApp);
        var newIndex = _config.Apps.IndexOf(targetApp);
        if (oldIndex < 0 || newIndex < 0 || oldIndex == newIndex)
            return;

        _config.Apps.RemoveAt(oldIndex);
        _config.Apps.Insert(newIndex, sourceApp);
        RefreshScopes(ScopeKind.App, sourceApp);
        ScheduleAutoSave(immediate: true);
    }

    private static TAncestor? FindAncestor<TAncestor>(DependencyObject? current)
        where TAncestor : DependencyObject
    {
        while (current is not null)
        {
            if (current is TAncestor match) return match;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return null;
    }

    private void ShowSelectedScope()
    {
        var scope = SelectedScope;
        var app = scope?.App;
        RemoveAppButton.IsEnabled = app is not null;

        if (scope?.Kind == ScopeKind.Disabled)
        {
            DisabledPanel.Visibility = Visibility.Visible;
            BindingsScopePanel.Visibility = Visibility.Collapsed;
            RefreshDisabledRules();
            return;
        }

        DisabledPanel.Visibility = Visibility.Collapsed;
        BindingsScopePanel.Visibility = Visibility.Visible;
        EditAppMatchButton.Visibility = app is null ? Visibility.Collapsed : Visibility.Visible;

        ScopeTitleText.Text = app is null ? Loc.T("S.Rules.Global") : app.Name;
        ScopeSummaryText.Text = app is null ? Loc.T("S.Rules.GlobalSummary") : FormatAppSummary(app);

        if (BindingSearchBox.Text.Length > 0)
        {
            var wasLoading = _loading;
            _loading = true;
            BindingSearchBox.Text = "";
            _loading = wasLoading;
        }

        RefreshBindingList(null);
    }

    private static string FormatAppSummary(AppRule app)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(app.Match.Process)) parts.Add(app.Match.Process);
        if (!string.IsNullOrWhiteSpace(app.Match.WindowClass)) parts.Add($"[{app.Match.WindowClass}]");
        if (!string.IsNullOrWhiteSpace(app.Match.Title)) parts.Add($"\"{Truncate(app.Match.Title, 32)}\"");
        if (!string.IsNullOrWhiteSpace(app.Match.Path)) parts.Add(app.Match.Path);
        if (app.Match.Fuzzy) parts.Add(Loc.T("S.Rules.Fuzzy").Split(s_parenSeparators)[0].Trim());
        parts.Add(Loc.T(app.InheritGlobal ? "S.Rules.Inherit" : "S.Rules.NoGlobalInherit"));
        return string.Join("  ·  ", parts);
    }

    private void AddApp_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AppMatchWindow(null) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var app = new AppRule
        {
            Name = dlg.ResultName,
            Match = dlg.ResultMatch,
            InheritGlobal = dlg.ResultInheritGlobal,
        };
        _config.Apps.Add(app);
        RefreshScopes(ScopeKind.App, app);
        ScheduleAutoSave(immediate: true);
    }

    private void EditAppMatch_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApp is { } app)
            EditAppMatch(app);
    }

    private void EditAppMatch(AppRule app)
    {
        var dlg = new AppMatchWindow(app) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        app.Name = dlg.ResultName;
        app.Match = dlg.ResultMatch;
        app.InheritGlobal = dlg.ResultInheritGlobal;
        RefreshScopes(ScopeKind.App, app);
        RefreshGestures();
        ScheduleAutoSave(immediate: true);
    }

    private void RemoveApp_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApp is not { } app) return;
        var idx = _config.Apps.IndexOf(app);
        if (idx < 0) return;

        _config.Apps.RemoveAt(idx);
        RefreshScopes(ScopeKind.Global, null);
        RefreshGestures();

        SaveWithUndo(Loc.T("S.Rules.AppDeleted", app.Name), () =>
        {
            if (!_config.Apps.Contains(app))
                _config.Apps.Insert(Math.Clamp(idx, 0, _config.Apps.Count), app);
            RefreshScopes(ScopeKind.App, app);
            RefreshGestures();
            if (SaveNow())
                SetStatus(Loc.T("S.Rules.AppRestored", app.Name));
        });
    }

    private void BindingSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || !_ready) return;
        RefreshBindingList(SelectedBinding);
    }

    private void SortBindings(List<GestureBinding> bindings, Dictionary<string, GestureDefinition> defs)
    {
        bindings.Sort((a, b) =>
        {
            var da = defs.GetValueOrDefault(a.Gesture) ?? new GestureDefinition { Name = a.Gesture, BuiltIn = false };
            var db = defs.GetValueOrDefault(b.Gesture) ?? new GestureDefinition { Name = b.Gesture, BuiltIn = false };
            return BuiltInGestures.CompareForDisplay(da, db);
        });
    }

    private void RefreshBindingList(GestureBinding? select)
    {
        var defs = _config.Gestures.ToDictionary(g => g.Name, StringComparer.Ordinal);
        SortBindings(CurrentBindings, defs);

        var rawQuery = BindingSearchBox?.Text ?? "";
        if (BindingSearchPlaceholder is not null)
            BindingSearchPlaceholder.Visibility = rawQuery.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var query = rawQuery.Trim();
        var allItems = CurrentBindings.Select(b =>
        {
            defs.TryGetValue(b.Gesture, out var def);
            var chain = ActionDescriber.DescribeChain(b.Actions);
            var desc = Loc.LocalizeDescription(b.Description);
            return new BindingItem(
                b,
                def?.Samples.FirstOrDefault(),
                def?.Kind ?? GestureKind.Stroke,
                b.Gesture,
                desc.Length > 0 ? desc : chain,
                chain,
                ActionDescriber.DescribeStepsTooltip(b.Actions),
                b.Actions.Count);
        }).ToList();

        var items = query.Length == 0
            ? allItems
            : allItems.Where(i =>
                i.GestureName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || i.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
                || i.ActionSummary.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        BindingsCountText.Text = Loc.T("S.Rules.BindingCount", allItems.Count);
        BindingsEmptyText.Text = allItems.Count == 0
            ? Loc.T("S.Rules.NoBindingsYet")
            : Loc.T("S.Rules.NoBindingsMatch");
        BindingsEmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var wasLoading = _loading;
        _loading = true;
        BindingList.ItemsSource = items;
        if (select is not null)
        {
            var match = items.FirstOrDefault(i => ReferenceEquals(i.Binding, select));
            BindingList.SelectedItem = match;
            if (match is not null)
                BindingList.ScrollIntoView(match);
        }

        _loading = wasLoading;
    }

    private void AddBinding_Click(object sender, RoutedEventArgs e)
    {
        var bound = CurrentBindings.Select(b => b.Gesture).ToHashSet(StringComparer.Ordinal);
        var dlg = new AddBindingWindow(_config.Gestures, bound) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultBinding is not { } binding)
            return;

        CurrentBindings.Add(binding);
        RefreshBindingList(binding);
        RefreshGestures();
        ScheduleAutoSave(immediate: true);
    }

    private void EditBindingRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is GestureBinding binding)
            EditBinding(binding);
    }

    private void BindingList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null)
            return;
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as BindingItem;
        if (item is not null)
            EditBinding(item.Binding);
    }

    private void BindingList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && SelectedBinding is { } binding)
        {
            e.Handled = true;
            RemoveBinding(binding);
        }
    }

    private void EditBinding(GestureBinding existing)
    {
        var bound = CurrentBindings.Select(b => b.Gesture).ToHashSet(StringComparer.Ordinal);
        var dlg = new AddBindingWindow(_config.Gestures, bound, existing) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultBinding is not { } updated)
            return;

        existing.Gesture = updated.Gesture;
        existing.Description = updated.Description;
        existing.Actions = updated.Actions;
        RefreshBindingList(existing);
        RefreshGestures();
        ScheduleAutoSave(immediate: true);
    }

    private void RemoveBindingRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is GestureBinding binding)
            RemoveBinding(binding);
    }

    private void RemoveBinding(GestureBinding binding)
    {
        var targetList = CurrentBindings;
        var scopeKind = SelectedScope?.Kind ?? ScopeKind.Global;
        var scopeApp = SelectedApp;
        var idx = targetList.IndexOf(binding);
        if (idx < 0) return;

        targetList.RemoveAt(idx);
        var nextSelect = targetList.Count == 0
            ? null
            : targetList[Math.Min(idx, targetList.Count - 1)];
        RefreshBindingList(nextSelect);
        RefreshGestures();

        SaveWithUndo(Loc.T("S.Rules.BindingDeleted", binding.Gesture), () =>
        {
            if (scopeApp is not null && !_config.Apps.Contains(scopeApp))
                return;
            if (!targetList.Any(b => string.Equals(b.Gesture, binding.Gesture, StringComparison.Ordinal)))
                targetList.Insert(Math.Clamp(idx, 0, targetList.Count), binding);

            RefreshScopes(scopeKind, scopeApp);
            RefreshBindingList(binding);
            RefreshGestures();
            if (SaveNow())
                SetStatus(Loc.T("S.Rules.BindingRestored", binding.Gesture));
        });
    }

    // ------------------------------------------------------------------ Disabled programs (FR-23)

    private MatchTarget SelectedDisabledTarget() =>
        DisableByClass.IsChecked == true ? MatchTarget.WindowClass
        : DisableByTitle.IsChecked == true ? MatchTarget.WindowTitle
        : MatchTarget.Process;

    private void OnDisabledWindowPicked(WindowInfo info)
    {
        _lastDisabledPicked = info;
        ApplyPickedToDisabledPattern();
    }

    private void DisabledTarget_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _lastDisabledPicked is null) return;
        ApplyPickedToDisabledPattern();
    }

    private void ApplyPickedToDisabledPattern()
    {
        if (_lastDisabledPicked is not { } info) return;
        DisabledPatternBox.Text = SelectedDisabledTarget() switch
        {
            MatchTarget.Process => info.Identity.ProcessName,
            MatchTarget.WindowClass => info.Identity.WindowClass,
            MatchTarget.WindowTitle => info.Identity.Title,
            _ => "",
        };
    }

    private void AddDisabled_Click(object sender, RoutedEventArgs e)
    {
        var pattern = DisabledPatternBox.Text.Trim();
        if (pattern.Length == 0) return;

        var target = SelectedDisabledTarget();
        var fuzzy = DisabledFuzzyCheck.IsChecked == true;
        var duplicate = _config.DisabledApps.Any(r =>
            r.Target == target && r.Fuzzy == fuzzy && string.Equals(r.Pattern, pattern, StringComparison.OrdinalIgnoreCase));
        if (!duplicate)
            _config.DisabledApps.Add(new DisabledAppRule { Target = target, Pattern = pattern, Fuzzy = fuzzy });

        DisabledPatternBox.Text = "";
        _lastDisabledPicked = null;
        RefreshScopes(ScopeKind.Disabled, null);
        ScheduleAutoSave(immediate: true);
    }

    private void RemoveDisabledRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not DisabledAppRule rule) return;
        RemoveDisabledRule(rule);
    }

    private void DisabledList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && DisabledList.SelectedItem is DisabledRuleItem item)
        {
            e.Handled = true;
            RemoveDisabledRule(item.Rule);
        }
    }

    private void RemoveDisabledRule(DisabledAppRule rule)
    {
        var idx = _config.DisabledApps.IndexOf(rule);
        if (idx < 0) return;
        _config.DisabledApps.RemoveAt(idx);
        RefreshScopes(ScopeKind.Disabled, null);
        SaveWithUndo(Loc.T("S.Rules.BindingDeleted", rule.Pattern), () =>
        {
            if (!_config.DisabledApps.Contains(rule))
                _config.DisabledApps.Insert(Math.Clamp(idx, 0, _config.DisabledApps.Count), rule);
            RefreshScopes(ScopeKind.Disabled, null);
            if (SaveNow())
                SetStatus(Loc.T("S.Rules.BindingRestored", rule.Pattern));
        });
    }

    private void RefreshDisabledRules()
    {
        var items = _config.DisabledApps.Select(r => new DisabledRuleItem(
            r,
            r.Target switch
            {
                MatchTarget.WindowClass => Loc.T("S.Disabled.TargetClass"),
                MatchTarget.WindowTitle => Loc.T("S.Disabled.TargetTitle"),
                _ => Loc.T("S.Disabled.TargetProcess"),
            },
            r.Pattern,
            r.Fuzzy)).ToList();

        DisabledList.ItemsSource = items;
        DisabledEmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ------------------------------------------------------------------ Tab 2: Gesture library gallery + Learning Mode

    private void RefreshGestures()
    {
        var usagesByGesture = BuildGestureUsageMap();
        var rawSearch = GestureSearchBox?.Text ?? "";
        if (GestureSearchPlaceholder is not null)
            GestureSearchPlaceholder.Visibility = rawSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var search = rawSearch.Trim();
        var filter = GestureFilterBox?.SelectedValue as string ?? "all";

        var cards = BuiltInGestures.OrderForDisplay(_config.Gestures)
            .Where(g =>
            {
                if (filter == "system" && !g.BuiltIn) return false;
                if (filter == "custom" && g.BuiltIn) return false;
                if (filter == "rocker" && g.Kind != GestureKind.Rocker) return false;
                if (search.Length > 0
                    && !g.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                    && !(g.Kind == GestureKind.Rocker && ActionOptions.RockerShort(g.Name).Contains(search, StringComparison.OrdinalIgnoreCase)))
                {
                    return false;
                }

                return true;
            })
            .Select(g =>
            {
                var usages = usagesByGesture.GetValueOrDefault(g.Name);
                var count = usages?.Count ?? 0;
                var usageTip = count == 0
                    ? ""
                    : Loc.T("S.Gestures.BoundCountTip", count) + "\n" + string.Join("\n", usages!);

                var cardTipParts = new List<string> { g.Name };
                if (g.Kind == GestureKind.Rocker)
                    cardTipParts.Add(ActionOptions.RockerDescription(g.Name));
                else if (g.BuiltIn)
                    cardTipParts.Add(Loc.T("S.Gestures.SystemLockTip"));
                if (usageTip.Length > 0)
                    cardTipParts.Add(usageTip);

                return new GestureCardItem(g, count, usageTip, string.Join("\n\n", cardTipParts));
            })
            .ToList();

        GestureGallery.ItemsSource = cards;
        GesturesCountText.Text = Loc.T("S.Gestures.Count", cards.Count);
        GesturesEmptyText.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Dictionary<string, List<string>> BuildGestureUsageMap()
    {
        var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string gesture, string desc)
        {
            if (!map.TryGetValue(gesture, out var list))
            {
                list = new List<string>();
                map[gesture] = list;
            }

            list.Add(desc);
        }

        var globalLabel = Loc.T("S.Rules.Global");
        foreach (var b in _config.Global.Gestures)
            Add(b.Gesture, $"{globalLabel}  →  {ActionDescriber.DescribeChain(b.Actions)}");
        foreach (var app in _config.Apps)
        {
            foreach (var b in app.Gestures)
                Add(b.Gesture, $"{app.Name}  →  {ActionDescriber.DescribeChain(b.Actions)}");
        }

        return map;
    }

    private void GestureFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !_ready) return;
        RefreshGestures();
    }

    private void GestureCardMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not GestureCardItem card) return;
        OpenGestureMenu(card, btn, belowTarget: true);
    }

    private void GestureCard_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement el || el.Tag is not GestureCardItem card) return;
        e.Handled = true;
        OpenGestureMenu(card, el, belowTarget: false);
    }

    private void OpenGestureMenu(GestureCardItem card, UIElement target, bool belowTarget)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = target,
            Placement = belowTarget ? PlacementMode.Bottom : PlacementMode.MousePoint,
            FontFamily = FontFamily,
        };

        var g = card.Def;
        if (g.Kind == GestureKind.Rocker)
        {
            menu.Items.Add(new MenuItem
            {
                Header = Loc.T("S.Gestures.RockerMenuFmt", ActionOptions.RockerShort(g.Name)),
                IsEnabled = false,
            });
        }
        else if (g.BuiltIn)
        {
            var practice = new MenuItem { Header = Loc.T("S.Gestures.Practice") };
            practice.Click += (_, _) => OpenLearningWindow(null, g.Name);
            menu.Items.Add(practice);
        }
        else
        {
            var practice = new MenuItem { Header = Loc.T("S.Gestures.Practice") };
            practice.Click += (_, _) => OpenLearningWindow(null, g.Name);
            menu.Items.Add(practice);

            var rename = new MenuItem { Header = Loc.T("S.Gestures.RenameMenu") };
            rename.Click += (_, _) => RenameGesture(g);
            menu.Items.Add(rename);

            menu.Items.Add(new Separator());

            var delete = new MenuItem { Header = Loc.T("S.Gestures.Delete") };
            delete.Click += (_, _) => DeleteGesture(g);
            menu.Items.Add(delete);
        }

        menu.IsOpen = true;
    }

    private void RenameGesture(GestureDefinition g)
    {
        if (g.BuiltIn) return;
        var others = _config.Gestures
            .Where(x => !ReferenceEquals(x, g))
            .Select(x => x.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var dlg = new RenameGestureWindow(g.Name, others) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var next = dlg.ResultName;
        if (string.Equals(next, g.Name, StringComparison.Ordinal)) return;

        var old = g.Name;
        g.Name = next;
        foreach (var b in _config.Global.Gestures.Where(b => b.Gesture == old)) b.Gesture = next;
        foreach (var b in _config.Apps.SelectMany(a => a.Gestures).Where(b => b.Gesture == old)) b.Gesture = next;
        RefreshGestures();
        RefreshBindingList(SelectedBinding);
        ScheduleAutoSave(immediate: true);
    }

    private void DeleteGesture(GestureDefinition g)
    {
        if (g.BuiltIn) return;
        var gestureIdx = _config.Gestures.IndexOf(g);
        if (gestureIdx < 0) return;

        var removedBindings = new List<(List<GestureBinding> List, int Index, GestureBinding Binding)>();
        void CollectAndRemove(List<GestureBinding> list)
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Gesture == g.Name)
                {
                    removedBindings.Add((list, i, list[i]));
                    list.RemoveAt(i);
                }
            }
        }

        _config.Gestures.RemoveAt(gestureIdx);
        CollectAndRemove(_config.Global.Gestures);
        foreach (var app in _config.Apps) CollectAndRemove(app.Gestures);

        RefreshGestures();
        RefreshBindingList(null);

        SaveWithUndo(Loc.T("S.Gestures.Deleted", g.Name), () =>
        {
            if (!_config.Gestures.Any(x => string.Equals(x.Name, g.Name, StringComparison.OrdinalIgnoreCase)))
                _config.Gestures.Insert(Math.Clamp(gestureIdx, 0, _config.Gestures.Count), g);

            for (var i = removedBindings.Count - 1; i >= 0; i--)
            {
                var (list, idx, b) = removedBindings[i];
                if (!list.Any(existing => string.Equals(existing.Gesture, b.Gesture, StringComparison.Ordinal)))
                    list.Insert(Math.Clamp(idx, 0, list.Count), b);
            }

            RefreshGestures();
            RefreshBindingList(SelectedBinding);
            if (SaveNow())
                SetStatus(Loc.T("S.Gestures.Restored", g.Name));
        });
    }

    private void OpenLearning_Click(object sender, RoutedEventArgs e) => OpenLearningWindow(null, null);

    private void OpenLearningWindow(double[]? initialStroke, string? targetGesture)
    {
        if (_learningWindow is not null && _learningWindow.IsLoaded)
        {
            if (_learningWindow.WindowState == WindowState.Minimized) _learningWindow.WindowState = WindowState.Normal;
            _learningWindow.Activate();
            if (initialStroke is not null) _learningWindow.LoadInitialStroke(initialStroke);
            else if (targetGesture is not null) _learningWindow.SelectTargetGesture(targetGesture);
            return;
        }

        var win = new LearningWindow(_config, App.IsDev, OnLearningMutated, initialStroke, targetGesture) { Owner = this };
        win.Closed += (_, _) => _learningWindow = null;
        _learningWindow = win;
        win.Show();
    }

    private void OnLearningMutated(string? _)
    {
        RefreshGestures();
        RefreshBindingList(SelectedBinding);
        ScheduleAutoSave(immediate: true);
    }

    // ------------------------------------------------------------------ Tab 3: General & Backup

    private void LoadGeneral()
    {
        var s = _config.Settings;
        TriggerButton.SelectedValue = s.Trigger.Button;
        BypassKeyBox.SelectedValue = s.BypassKey;
        Fullscreen.IsChecked = s.DisableInFullscreen;
        TrailEnabled.IsChecked = s.Trail.Enabled;
        TrailColor.Text = s.Trail.Color;
        TrailWidth.Value = s.Trail.Width;
        HintsEnabled.IsChecked = s.Hints.Enabled;
        NotifyUnrecognized.IsChecked = s.NotifyUnrecognized;
        LanguageBox.SelectedValue = s.Language;
        ThemeBox.SelectedValue = s.Theme;
        Autostart.IsChecked = s.StartWithWindows;
        Elevated.IsChecked = s.StartElevated;
        UpdateColorSchemeCards();
        UpdateConfigPathCaption();
        UpdateSwatch();
        UpdateTrailSubRowsState();
        UpdateAdminRestartBanner();
    }

    private void UpdateConfigPathCaption()
    {
        var key = ConfigStore.IsPortableMode(_store.Directory)
            ? "S.Backup.PortableMode"
            : "S.Backup.AppDataMode";
        ConfigPathCaption.Text = Loc.T(key, _store.Directory);
        ConfigPathCaption.ToolTip = _store.ConfigPath;
    }

    private void UpdateColorSchemeCards()
    {
        var active = KestrelIcon.Normalize(_config.Settings.ColorScheme);
        ApplySchemeCardStyle(SchemeBlueCard, active == "blue");
        ApplySchemeCardStyle(SchemeTealCard, active == "teal");
        ApplySchemeCardStyle(SchemeTerraCard, active == "terra");
    }

    private static void ApplySchemeCardStyle(Button card, bool selected)
    {
        card.BorderThickness = new Thickness(selected ? 2 : 1);
        card.SetResourceReference(Control.BorderBrushProperty, selected ? "GestrelAccentBrush" : "GestrelBorderBrush");
        card.SetResourceReference(Control.BackgroundProperty, selected ? "GestrelAccentSoftBrush" : "GestrelCardBgBrush");
    }

    private void ColorSchemeCard_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || !_ready) return;
        if ((sender as FrameworkElement)?.Tag is not string raw) return;
        var scheme = KestrelIcon.Normalize(raw);
        if (string.Equals(_config.Settings.ColorScheme, scheme, StringComparison.Ordinal)) return;

        _config.Settings.ColorScheme = scheme;
        App.ApplyColorScheme(scheme);
        UpdateColorSchemeCards();
        AboutHeroIcon.Source = KestrelIcon.CreateVectorImage(scheme);
        ScheduleAutoSave(immediate: true);
    }

    private void UpdateTrailSubRowsState()
    {
        var on = TrailEnabled.IsChecked == true;
        TrailSubRows.IsEnabled = on;
        TrailSubRows.Opacity = on ? 1.0 : 0.42;
    }

    private void UpdateAdminRestartBanner()
    {
        var needRestart = _config.Settings.StartElevated
            && ElevatedTask.IsDaemonRunning(App.IsDev)
            && !ElevatedTask.IsDaemonElevated(App.IsDev);
        AdminRestartBanner.Visibility = needRestart ? Visibility.Visible : Visibility.Collapsed;
    }

    private void GeneralControl_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !_ready) return;
        var s = _config.Settings;
        if (TriggerButton.SelectedValue is MouseButton b) s.Trigger.Button = b;
        if (BypassKeyBox.SelectedValue is BypassModifier bm) s.BypassKey = bm;
        s.DisableInFullscreen = Fullscreen.IsChecked == true;
        s.Trail.Enabled = TrailEnabled.IsChecked == true;
        s.Hints.Enabled = HintsEnabled.IsChecked == true;
        s.NotifyUnrecognized = NotifyUnrecognized.IsChecked == true;
        UpdateTrailSubRowsState();
        ScheduleAutoSave(immediate: true);
    }

    private void GeneralSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || !_ready) return;
        _config.Settings.Trail.Width = Math.Round(TrailWidth.Value, 1);
        ScheduleAutoSave();
    }

    private void ColorPreset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string hex) return;
        TrailColor.Text = hex;
        _config.Settings.Trail.Color = hex;
        UpdateSwatch();
        ScheduleAutoSave(immediate: true);
    }

    private void TrailColor_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading || !_ready) return;
        _config.Settings.Trail.Color = TrailColor.Text.Trim();
        UpdateSwatch();
        ScheduleAutoSave();
    }

    private void UpdateSwatch()
    {
        if (!ColorUtil.TryParse(TrailColor.Text.Trim(), out var argb))
        {
            TrailSwatch.Background = Brushes.Transparent;
            return;
        }

        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        TrailSwatch.Background = brush;
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !_ready) return;
        if (LanguageBox.SelectedValue is not string code) return;
        _config.Settings.Language = code;
        ApplyLanguage();
        ScheduleAutoSave(immediate: true);
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !_ready) return;
        if (ThemeBox.SelectedValue is not string theme) return;
        _config.Settings.Theme = theme;
        App.ApplyTheme(theme, _config.Settings.ColorScheme);
        ScheduleAutoSave(immediate: true);
    }

    private void Autostart_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || !_ready) return;
        var enabled = Autostart.IsChecked == true;

        // Sync the elevated ONLOGON scheduled task only when needed; never mutate StartElevated.
        if (enabled && _config.Settings.StartElevated)
        {
            var err = ElevatedTask.Apply(true);
            if (err is not null)
            {
                MessageBox.Show(this, err, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                var wasLoading = _loading;
                _loading = true;
                Autostart.IsChecked = false;
                _loading = wasLoading;
                return;
            }
        }
        else if (!enabled)
        {
            var err = ElevatedTask.Apply(false);
            if (err is not null)
                MessageBox.Show(this, err, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        _config.Settings.StartWithWindows = enabled;
        ScheduleAutoSave(immediate: true);
    }

    private void Elevated_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || !_ready) return;
        var target = Elevated.IsChecked == true;

        // Only touch the ONLOGON scheduled task if Autostart is enabled; never mutate StartWithWindows.
        if (_config.Settings.StartWithWindows)
        {
            var err = ElevatedTask.Apply(target);
            if (err is not null)
            {
                MessageBox.Show(this, err, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                var wasLoading = _loading;
                _loading = true;
                Elevated.IsChecked = !target;
                _loading = wasLoading;
                return;
            }
        }

        _config.Settings.StartElevated = target;
        UpdateAdminRestartBanner();
        ScheduleAutoSave(immediate: true);
    }

    private void RestartElevated_Click(object sender, RoutedEventArgs e)
    {
        var err = ElevatedTask.RestartDaemonElevated(App.IsDev, App.ConfigDir);
        if (err is not null)
        {
            MessageBox.Show(this, err, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        AdminRestartBanner.Visibility = Visibility.Collapsed;
        SetStatus(Loc.T("S.General.RestartedElevated"));
    }

    private void ExportAll_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { FileName = "gestrel-config.json", Filter = "Gestrel JSON (*.json)|*.json" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, ConfigTransfer.ExportAll(_config));
            SetStatus(Loc.T("S.Export.Done"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportPatch_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ExportPatchWindow(_config) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultPatch is null) return;
        var defaultName = dlg.ResultPatch.Apps.Count == 1 && dlg.ResultPatch.Global is null
            ? SanitizeFileName(dlg.ResultPatch.Apps[0].Name) + "-gestures.json"
            : "gestrel-rule-pack.json";
        SavePatchWithDialog(dlg.ResultPatch, defaultName);
    }

    private void SavePatchWithDialog(ConfigPatch patch, string defaultFileName)
    {
        var dlg = new SaveFileDialog { FileName = defaultFileName, Filter = "Gestrel JSON (*.json)|*.json" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, ConfigPatchTransfer.SerializePatch(patch));
            var bindingCount = patch.Apps.Sum(a => a.Gestures.Count) + (patch.Global?.Gestures.Count ?? 0);
            SetStatus(Loc.T("S.Patch.ExportDone", bindingCount, patch.Gestures.Count));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Trim().Select(c => Array.IndexOf(invalid, c) >= 0 ? '-' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "gestrel-pack" : cleaned.Replace(' ', '-').ToLowerInvariant();
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Gestrel / StrokeIt (*.json;*.cfg)|*.json;*.cfg|Gestrel JSON (*.json)|*.json|StrokeIt (*.cfg)|*.cfg|*.*|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog(this) != true || dlg.FileNames.Length == 0) return;

        var savedOffset = GeneralScrollViewer.VerticalOffset;
        var allCfg = dlg.FileNames.All(f => f.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase));
        if (allCfg)
        {
            ImportStrokeItFiles(dlg.FileNames, savedOffset);
            return;
        }

        string json;
        try
        {
            json = File.ReadAllText(dlg.FileNames[0]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (ConfigPatchTransfer.IsPatchJson(json))
        {
            ImportPatchJson(json, savedOffset);
            return;
        }

        ImportPreview preview;
        try
        {
            preview = ConfigTransfer.PreviewImport(_config, json);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException)
        {
            MessageBox.Show(this, ex.Message, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var text = string.Join("\n", preview.Notes) + "\n\n" +
                   (preview.ExternalCommands.Count == 0
                       ? Loc.T("S.Import.Confirm.None")
                       : Loc.T("S.Import.Confirm.Commands") + "\n\n" + string.Join("\n", preview.ExternalCommands));
        var icon = preview.ExternalCommands.Count == 0 ? MessageBoxImage.Question : MessageBoxImage.Warning;
        if (MessageBox.Show(this, text, Loc.T("S.Import.Confirm.Title"), MessageBoxButton.OKCancel, icon, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            return;

        _config = preview.Result;
        ApplyLanguage();
        App.ApplyTheme(_config.Settings.Theme, _config.Settings.ColorScheme);
        LoadAll();
        RestoreGeneralScroll(savedOffset);
        ScheduleAutoSave(immediate: true);
        SetStatus(Loc.T("S.Import.Done"));
    }

    private void ImportPatchJson(string json, double savedOffset)
    {
        ConfigPatch patch;
        try
        {
            patch = ConfigPatchTransfer.ParsePatch(json);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
        {
            MessageBox.Show(this, ex.Message, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var plan = ConfigPatchTransfer.PreviewMerge(_config, patch);
        if (plan.Additions.Count == 0 && plan.Conflicts.Count == 0 && plan.NewGestures.Count == 0 && plan.GestureConflicts.Count == 0)
        {
            MessageBox.Show(this, Loc.T("S.Patch.ImportEmpty"), Loc.T("S.Patch.ImportTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new PatchImportWindow(plan) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        _config = ConfigPatchTransfer.ApplyMerge(_config, plan, dlg.ShouldOverwriteBinding, dlg.ShouldOverwriteGesture);
        LoadAll();
        RestoreGeneralScroll(savedOffset);
        ScheduleAutoSave(immediate: true);
        SetStatus(Loc.T("S.Patch.Done", plan.Additions.Count + plan.NewGestures.Count, dlg.OverwrittenCount, dlg.SkippedConflictCount));
    }

    private void ImportStrokeItFiles(string[] paths, double savedOffset)
    {
        var sources = new List<StrokeItSourceFile>(paths.Length);
        try
        {
            foreach (var p in paths)
                sources.Add(new StrokeItSourceFile(Path.GetFileName(p), File.ReadAllText(p)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var plan = StrokeItImporter.Preview(_config, sources);
        if (plan.TotalConverted == 0)
        {
            MessageBox.Show(this, Loc.T("S.StrokeIt.NoBindings"), Loc.T("S.StrokeIt.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new StrokeItImportWindow(plan) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        _config = StrokeItImporter.Apply(_config, plan, dlg.ShouldOverwrite);
        LoadAll();
        RestoreGeneralScroll(savedOffset);
        ScheduleAutoSave(immediate: true);
        SetStatus(Loc.T("S.StrokeIt.Done", plan.Additions.Count, dlg.OverwrittenCount, dlg.SkippedConflictCount));
    }

    private void RestoreGeneralScroll(double offset)
    {
        if (offset <= 0.5) return;
        _ = Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            () => GeneralScrollViewer.ScrollToVerticalOffset(offset));
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(_store.Directory) { UseShellExecute = true })?.Dispose();

    // ------------------------------------------------------------------ Tab 4: About

    private static string GetAppVersion()
    {
        var ver = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                  ?? typeof(MainWindow).Assembly.GetName().Version?.ToString(3)
                  ?? "1.0.0";
        var plusIdx = ver.IndexOf('+');
        return plusIdx > 0 ? ver[..plusIdx] : ver;
    }

    private void UpdateAboutInfo()
    {
        AboutVersionText.Text = Loc.T("S.About.Version", GetAppVersion());
        AboutHeroIcon.Source = KestrelIcon.CreateVectorImage(_config.Settings.ColorScheme);
    }

    private void CopyVersion_Click(object sender, RoutedEventArgs e)
    {
        var info = $"Gestrel v{GetAppVersion()}\nOS: {Environment.OSVersion}\nArch: {RuntimeInformation.ProcessArchitecture}";
        try
        {
            Clipboard.SetText(info);
            SetStatus(Loc.T("S.About.Copied"));
        }
        catch (ExternalException ex)
        {
            SetStatus(ex.Message, error: true);
        }
    }

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) => OpenExternalUrl(GitHubUrl);

    private void OpenReleases_Click(object sender, RoutedEventArgs e) => OpenExternalUrl(GitHubUrl + "/releases");

    private void OpenIssues_Click(object sender, RoutedEventArgs e) => OpenExternalUrl(GitHubUrl + "/issues");

    private void OpenLicense_Click(object sender, RoutedEventArgs e) => OpenExternalUrl(GitHubUrl + "/blob/main/LICENSE");

    private static void OpenExternalUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
}
