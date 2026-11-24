using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Gestrel.Core.Config;
using Gestrel.Core.Diagnostics;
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

public sealed record ScopeItem(ScopeKind Kind, AppRule? App, string Icon, string Label)
{
    public FontWeight LabelWeight => Kind == ScopeKind.App ? FontWeights.Normal : FontWeights.SemiBold;

    public Visibility GripVisibility => Kind == ScopeKind.App ? Visibility.Visible : Visibility.Collapsed;
}

public sealed record GestureItem(GestureDefinition Def)
{
    public string Name => Def.Name;

    public double[]? FirstSample => Def.Samples.FirstOrDefault();

    public GestureKind Kind => Def.Kind;

    public string Badge => Loc.T(Def.BuiltIn ? "S.Gestures.SystemBadge" : "S.Gestures.CustomBadge");

    public string Detail => Def.Kind == GestureKind.Rocker
        ? Loc.T("S.Gestures.RockerShort")
        : $"{Def.Samples.Count} ×";
}

public sealed record BindingItem(GestureBinding Binding, double[]? Sample, GestureKind Kind, string GestureName, string ActionSummary);

public sealed record DisabledRuleItem(DisabledAppRule Rule, string TargetLabel, string Pattern, bool Fuzzy)
{
    private static readonly char[] s_parenSeparators = ['（', '('];

    public Visibility FuzzyVisibility => Fuzzy ? Visibility.Visible : Visibility.Collapsed;

    public string FuzzyLabel => Loc.T("S.Rules.Fuzzy").Split(s_parenSeparators)[0].Trim();
}

/// <summary>
/// Streamlined 4-tab Settings window with real-time auto-save, drag-and-drop program reordering,
/// explicit Add Binding dialog, Finder Tool, global Learning Mode launcher, option-driven action
/// editor, and arrow/rocker-annotated gesture library.
/// </summary>
public partial class MainWindow : Window
{
    private const string GitHubUrl = "https://github.com/yataome1/gestrel";

    private readonly ConfigStore _store;
    private readonly DispatcherTimer _saveTimer;
    private readonly IReadOnlyList<OptionItem<string>> _gestureFilters;
    private GestrelConfig _config;
    private bool _loading;
    private bool _pendingSave;
    private bool _savedElevated;
    private WindowInfo? _lastDisabledPicked;
    private LearningWindow? _learningWindow;
    private Point _dragStart;
    private ScopeItem? _dragScope;
    private AppRule? _draggingApp;

    public MainWindow(ConfigStore store, ConfigLoadResult loaded)
    {
        InitializeComponent();
        _store = store;
        _config = loaded.Config ?? DefaultConfig.Create();
        DefaultConfig.EnsureBuiltInGestures(_config);
        _savedElevated = _config.Settings.StartElevated;

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNow();
        };

        _gestureFilters =
        [
            new("all", "S.Gestures.FilterAll"),
            new("system", "S.Gestures.FilterSystem"),
            new("custom", "S.Gestures.FilterCustom"),
        ];
        GestureFilterBox.ItemsSource = _gestureFilters;
        GestureFilterBox.SelectedValue = "all";

        BindingActions.Changed += () =>
        {
            RefreshBindingList(SelectedBinding);
            RefreshGestureUsage();
            ScheduleAutoSave();
        };

        WireFinder(DisabledFinder, DisabledFinderReadout, OnDisabledWindowPicked);
        WireFinder(AppFinder, AppFinderReadout, OnAppWindowPicked);

        LoadAll();
        if (!loaded.Success && loaded.Config is null)
            SetStatus(Loc.T("S.Validation") + " " + string.Join(" | ", loaded.Errors), error: true);
        else
            SetStatus(Loc.T("S.AutoSaved"));

        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    /// <summary>Handles single-instance activation commands forwarded over the local pipe.</summary>
    public void HandleActivation(string command)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();

        if (command == "learning-mode")
        {
            OpenLearningWindow(null);
        }
        else if (command.StartsWith("learn:", StringComparison.Ordinal))
        {
            OpenLearningWindow(App.DecodeStroke(command[6..]));
        }
    }

    // ------------------------------------------------------------------ lifecycle & auto-save

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        OfferToStartDaemon();
        if (App.OpenLearningMode)
            OpenLearningWindow(App.LearnStroke);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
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
            RefreshGestures(null);
            RefreshScopes(ScopeKind.Global, null);
            RefreshDisabledRules();
            LoadGeneral();
            UpdateAboutInfo();
            DisabledFinderReadout.Text = Loc.T("S.Finder.Tip");
            AppFinderReadout.Text = Loc.T("S.Finder.Tip");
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

    private void SaveNow()
    {
        _pendingSave = false;
        if (!BindingActions.IsValid)
        {
            SetStatus(Loc.T("S.Validation"), error: true);
            return;
        }

        var issues = ConfigValidator.Validate(_config);
        var errors = issues.Where(i => i.IsError).ToList();
        if (errors.Count > 0)
        {
            SetStatus(Loc.T("S.Validation") + " " + string.Join(" | ", errors.Take(2)), error: true);
            return;
        }

        try
        {
            _store.Save(_config);
            var warnings = issues.Where(i => !i.IsError).ToList();
            SetStatus(warnings.Count == 0
                ? Loc.T("S.AutoSaved")
                : Loc.T("S.AutoSaved") + "  ⚠ " + string.Join(" | ", warnings.Take(2)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(ex.Message, error: true);
        }
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = error ? Brushes.OrangeRed : SystemColors.ControlTextBrush;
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
            RefreshGestures(SelectedGesture?.Name);
            UpdateAboutInfo();
            DisabledFinderReadout.Text = Loc.T("S.Finder.Tip");
            AppFinderReadout.Text = Loc.T("S.Finder.Tip");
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

    private static string FormatWindowSummary(WindowInfo info)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(info.Identity.ProcessName)) parts.Add(info.Identity.ProcessName);
        if (!string.IsNullOrEmpty(info.Identity.WindowClass)) parts.Add($"[{info.Identity.WindowClass}]");
        if (!string.IsNullOrEmpty(info.Identity.Title)) parts.Add($"\"{Truncate(info.Identity.Title, 42)}\"");
        var text = string.Join("  ", parts);
        if (info.IsElevated) text += " " + Loc.T("S.Finder.ElevatedNote");
        return text;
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
            new(ScopeKind.Global, null, "🌐", Loc.T("S.Rules.Global")),
            new(ScopeKind.Disabled, null, "🚫", disabledLabel),
        };
        items.AddRange(_config.Apps.Select(a => new ScopeItem(ScopeKind.App, a, "▸", a.Name)));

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
        AppMatchCard.Visibility = app is null ? Visibility.Collapsed : Visibility.Visible;

        var wasLoading = _loading;
        _loading = true;
        try
        {
            if (app is not null)
            {
                AppName.Text = app.Name;
                AppProcess.Text = app.Match.Process ?? "";
                AppClass.Text = app.Match.WindowClass ?? "";
                AppTitle.Text = app.Match.Title ?? "";
                AppPath.Text = app.Match.Path ?? "";
                AppFuzzy.IsChecked = app.Match.Fuzzy;
                AppInherit.IsChecked = app.InheritGlobal;
            }
        }
        finally
        {
            _loading = wasLoading;
        }

        RefreshBindingList(null);
    }

    private void OnAppWindowPicked(WindowInfo info)
    {
        if (SelectedApp is not { } app) return;
        var wasLoading = _loading;
        _loading = true;
        try
        {
            if (!string.IsNullOrEmpty(info.Identity.ProcessName))
            {
                app.Match.Process = info.Identity.ProcessName;
                AppProcess.Text = info.Identity.ProcessName;
                if (string.IsNullOrWhiteSpace(app.Name) || app.Name.StartsWith("New app", StringComparison.OrdinalIgnoreCase))
                {
                    app.Name = Path.GetFileNameWithoutExtension(info.Identity.ProcessName);
                    AppName.Text = app.Name;
                }
            }

            if (!string.IsNullOrEmpty(info.Identity.WindowClass))
            {
                app.Match.WindowClass = info.Identity.WindowClass;
                AppClass.Text = info.Identity.WindowClass;
            }

            if (!string.IsNullOrEmpty(info.Identity.Title) && string.IsNullOrEmpty(app.Match.Process))
            {
                app.Match.Title = info.Identity.Title;
                AppTitle.Text = info.Identity.Title;
            }
        }
        finally
        {
            _loading = wasLoading;
        }

        RefreshScopes(ScopeKind.App, app);
        ScheduleAutoSave(immediate: true);
    }

    private void AppField_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || SelectedApp is not { } app) return;
        app.Name = AppName.Text.Trim();
        app.Match.Process = NullIfBlank(AppProcess.Text);
        app.Match.WindowClass = NullIfBlank(AppClass.Text);
        app.Match.Title = NullIfBlank(AppTitle.Text);
        app.Match.Path = NullIfBlank(AppPath.Text);
        app.Match.Fuzzy = AppFuzzy.IsChecked == true;
        app.InheritGlobal = AppInherit.IsChecked == true;

        // Refresh only the left list label if the group name changed without resetting focus/caret.
        if (sender == AppName) UpdateScopeListOnly(ScopeKind.App, app);
        ScheduleAutoSave(immediate: sender is CheckBox);
    }

    private void AddApp_Click(object sender, RoutedEventArgs e)
    {
        var n = 1;
        while (_config.Apps.Any(a => string.Equals(a.Name, $"New app {n}", StringComparison.OrdinalIgnoreCase))) n++;
        var app = new AppRule { Name = $"New app {n}", Match = new AppMatch { Process = "example.exe" } };
        _config.Apps.Add(app);
        RefreshScopes(ScopeKind.App, app);
        ScheduleAutoSave(immediate: true);
    }

    private void RemoveApp_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApp is not { } app) return;
        _config.Apps.Remove(app);
        RefreshScopes(ScopeKind.Global, null);
        ScheduleAutoSave(immediate: true);
    }

    private void RefreshBindingList(GestureBinding? select)
    {
        var defs = _config.Gestures.ToDictionary(g => g.Name, StringComparer.Ordinal);
        var items = CurrentBindings.Select(b =>
        {
            defs.TryGetValue(b.Gesture, out var def);
            return new BindingItem(b, def?.Samples.FirstOrDefault(), def?.Kind ?? GestureKind.Stroke, b.Gesture, ActionDescriber.Describe(b.Actions));
        }).ToList();

        BindingsHeaderText.Text = items.Count > 0
            ? $"{Loc.T("S.Rules.Bindings")} ({items.Count})"
            : Loc.T("S.Rules.Bindings");
        BindingsEmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var wasLoading = _loading;
        _loading = true;
        BindingList.ItemsSource = items;
        BindingList.SelectedItem = select is null
            ? items.FirstOrDefault()
            : items.FirstOrDefault(i => ReferenceEquals(i.Binding, select)) ?? items.FirstOrDefault();
        _loading = wasLoading;

        LoadSelectedBinding();
    }

    private void BindingList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        LoadSelectedBinding();
    }

    private void LoadSelectedBinding()
    {
        var b = SelectedBinding;
        BindingDuplicateWarning.Text = "";
        EditBindingCard.Visibility = b is null ? Visibility.Collapsed : Visibility.Visible;
        SelectBindingHintText.Visibility = b is null ? Visibility.Visible : Visibility.Collapsed;

        var wasLoading = _loading;
        _loading = true;
        try
        {
            if (BindingGesture.ItemsSource is IEnumerable<GestureItem> gestureItems)
                BindingGesture.SelectedItem = b is null ? null : gestureItems.FirstOrDefault(g => g.Name == b.Gesture);
        }
        finally
        {
            _loading = wasLoading;
        }

        BindingActions.Load(b?.Actions);
    }

    private void BindingGesture_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SelectedBinding is not { } b || BindingGesture.SelectedItem is not GestureItem g) return;
        if (string.Equals(b.Gesture, g.Name, StringComparison.Ordinal)) return;

        // Prevent accidentally binding the same gesture twice in the same scope.
        if (CurrentBindings.Any(other => !ReferenceEquals(other, b) && string.Equals(other.Gesture, g.Name, StringComparison.Ordinal)))
        {
            BindingDuplicateWarning.Text = Loc.T("S.Rules.DuplicateGesture");
            var wasLoading = _loading;
            _loading = true;
            if (BindingGesture.ItemsSource is IEnumerable<GestureItem> gestureItems)
                BindingGesture.SelectedItem = gestureItems.FirstOrDefault(item => item.Name == b.Gesture);
            _loading = wasLoading;
            return;
        }

        BindingDuplicateWarning.Text = "";
        b.Gesture = g.Name;
        RefreshBindingList(b);
        RefreshGestureUsage();
        ScheduleAutoSave(immediate: true);
    }

    private void AddBinding_Click(object sender, RoutedEventArgs e)
    {
        var bound = CurrentBindings.Select(b => b.Gesture).ToHashSet(StringComparer.Ordinal);
        var dlg = new AddBindingWindow(_config.Gestures, bound) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultBinding is not { } binding)
            return;

        CurrentBindings.Add(binding);
        RefreshBindingList(binding);
        RefreshGestureUsage();
        ScheduleAutoSave(immediate: true);
    }

    private void RemoveBindingRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not GestureBinding binding) return;
        var idx = CurrentBindings.IndexOf(binding);
        if (idx < 0) return;

        CurrentBindings.RemoveAt(idx);
        var nextSelect = CurrentBindings.Count == 0
            ? null
            : CurrentBindings[Math.Min(idx, CurrentBindings.Count - 1)];
        RefreshBindingList(nextSelect);
        RefreshGestureUsage();
        ScheduleAutoSave(immediate: true);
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
        _config.DisabledApps.Remove(rule);
        RefreshScopes(ScopeKind.Disabled, null);
        ScheduleAutoSave(immediate: true);
    }

    private void RemoveDisabledSelected_Click(object sender, RoutedEventArgs e)
    {
        if (DisabledList.SelectedItem is not DisabledRuleItem item) return;
        _config.DisabledApps.Remove(item.Rule);
        RefreshScopes(ScopeKind.Disabled, null);
        ScheduleAutoSave(immediate: true);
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

    // ------------------------------------------------------------------ Tab 2: Gesture library + Learning Mode

    private GestureDefinition? SelectedGesture => (GestureList.SelectedItem as GestureItem)?.Def;

    private void RefreshGestures(string? selectName)
    {
        var allItems = _config.Gestures.Select(g => new GestureItem(g)).ToList();
        var search = GestureSearchBox?.Text.Trim() ?? "";
        var filter = GestureFilterBox?.SelectedValue as string ?? "all";

        var filtered = allItems.Where(i =>
        {
            if (filter == "system" && !i.Def.BuiltIn) return false;
            if (filter == "custom" && i.Def.BuiltIn) return false;
            if (search.Length > 0 && !i.Name.Contains(search, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }).ToList();

        var wasLoading = _loading;
        _loading = true;
        GestureList.ItemsSource = filtered;
        GestureList.SelectedItem = filtered.FirstOrDefault(i => i.Name == selectName) ?? filtered.FirstOrDefault();
        BindingGesture.ItemsSource = allItems;
        if (SelectedBinding is { } b)
            BindingGesture.SelectedItem = allItems.FirstOrDefault(i => i.Name == b.Gesture);
        _loading = wasLoading;

        ShowSelectedGesture();
    }

    private void GestureFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        RefreshGestures(SelectedGesture?.Name);
    }

    private void GestureList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ShowSelectedGesture();
    }

    private void ShowSelectedGesture()
    {
        var g = SelectedGesture;
        var isRocker = g?.Kind == GestureKind.Rocker;
        GestureLargePreview.Kind = g?.Kind ?? GestureKind.Stroke;
        GestureLargePreview.Sample = g?.Samples.FirstOrDefault();
        GestureDetailName.Text = g?.Name ?? "";
        GestureDetailBadge.Text = g is null ? "" : Loc.T(g.BuiltIn ? "S.Gestures.SystemBadge" : "S.Gestures.CustomBadge");
        SystemGestureControls.Visibility = g is { BuiltIn: true } ? Visibility.Visible : Visibility.Collapsed;
        CustomGestureControls.Visibility = g is { BuiltIn: false } ? Visibility.Visible : Visibility.Collapsed;
        GestureSystemInfoText.Text = isRocker ? Loc.T("S.Gestures.RockerDesc") : Loc.T("S.Gestures.SystemProtected");
        RestoreDefaultButton.Visibility = isRocker ? Visibility.Collapsed : Visibility.Visible;
        SamplesSection.Visibility = isRocker ? Visibility.Collapsed : Visibility.Visible;
        RenameBox.Text = g?.Name ?? "";
        SampleList.ItemsSource = isRocker ? null : g?.Samples.ToList();
        RefreshGestureUsage();
    }

    private void RefreshGestureUsage()
    {
        var g = SelectedGesture;
        var usages = new List<string>();
        if (g is not null)
        {
            foreach (var b in _config.Global.Gestures.Where(b => b.Gesture == g.Name))
                usages.Add($"{Loc.T("S.Rules.Global")}  →  {ActionDescriber.Describe(b.Actions)}");
            foreach (var app in _config.Apps)
            {
                foreach (var b in app.Gestures.Where(b => b.Gesture == g.Name))
                    usages.Add($"{app.Name}  →  {ActionDescriber.Describe(b.Actions)}");
            }
        }

        UsedByList.ItemsSource = usages;
        UsedByEmptyText.Visibility = usages.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RestoreDefaultSamples_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGesture is not { BuiltIn: true, Kind: GestureKind.Stroke } g) return;
        var defaults = BuiltInGestures.DefaultNormalizedSamples(g.Name);
        if (defaults is null) return;
        g.Samples = defaults.Select(s => (double[])s.Clone()).ToList();
        RefreshGestures(g.Name);
        RefreshBindingList(SelectedBinding);
        ScheduleAutoSave(immediate: true);
    }

    private void RenameGesture_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGesture is not { BuiltIn: false } g) return;
        var next = RenameBox.Text.Trim();
        if (next.Length == 0 || string.Equals(next, g.Name, StringComparison.Ordinal)) return;
        if (_config.Gestures.Any(x => !ReferenceEquals(x, g) && string.Equals(x.Name, next, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, Loc.T("S.Gestures.NameTaken"), Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var old = g.Name;
        g.Name = next;
        foreach (var b in _config.Global.Gestures.Where(b => b.Gesture == old)) b.Gesture = next;
        foreach (var b in _config.Apps.SelectMany(a => a.Gestures).Where(b => b.Gesture == old)) b.Gesture = next;
        RefreshGestures(next);
        RefreshBindingList(SelectedBinding);
        ScheduleAutoSave(immediate: true);
    }

    private void DeleteGesture_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGesture is not { BuiltIn: false } g) return;
        _config.Gestures.Remove(g);
        _config.Global.Gestures.RemoveAll(b => b.Gesture == g.Name);
        foreach (var app in _config.Apps) app.Gestures.RemoveAll(b => b.Gesture == g.Name);
        RefreshGestures(null);
        RefreshBindingList(null);
        ScheduleAutoSave(immediate: true);
    }

    private void DeleteSample_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not double[] sample || SelectedGesture is not { } g) return;
        if (g.Samples.Count <= 1) return;
        g.Samples.Remove(sample);
        RefreshGestures(g.Name);
        ScheduleAutoSave(immediate: true);
    }

    private void OpenLearning_Click(object sender, RoutedEventArgs e) => OpenLearningWindow(null);

    private void OpenLearningWindow(double[]? initialStroke)
    {
        if (_learningWindow is not null && _learningWindow.IsLoaded)
        {
            if (_learningWindow.WindowState == WindowState.Minimized) _learningWindow.WindowState = WindowState.Normal;
            _learningWindow.Activate();
            if (initialStroke is not null) _learningWindow.LoadInitialStroke(initialStroke);
            return;
        }

        var win = new LearningWindow(_config, App.IsDev, OnLearningMutated, initialStroke) { Owner = this };
        win.Closed += (_, _) => _learningWindow = null;
        _learningWindow = win;
        win.Show();
    }

    private void OnLearningMutated(string? selectGesture)
    {
        RefreshGestures(selectGesture ?? SelectedGesture?.Name);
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
        Autostart.IsChecked = s.StartWithWindows;
        Elevated.IsChecked = s.StartElevated;
        UpdateSwatch();
    }

    private void GeneralControl_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        var s = _config.Settings;
        if (TriggerButton.SelectedValue is MouseButton b) s.Trigger.Button = b;
        if (BypassKeyBox.SelectedValue is BypassModifier bm) s.BypassKey = bm;
        s.DisableInFullscreen = Fullscreen.IsChecked == true;
        s.Trail.Enabled = TrailEnabled.IsChecked == true;
        s.Hints.Enabled = HintsEnabled.IsChecked == true;
        s.NotifyUnrecognized = NotifyUnrecognized.IsChecked == true;
        ScheduleAutoSave(immediate: true);
    }

    private void GeneralSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || !IsInitialized) return;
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
        if (_loading || !IsInitialized) return;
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
        if (_loading || !IsInitialized) return;
        if (LanguageBox.SelectedValue is not string code) return;
        _config.Settings.Language = code;
        ApplyLanguage();
        ScheduleAutoSave(immediate: true);
    }

    private void Autostart_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var enabled = Autostart.IsChecked == true;
        _config.Settings.StartWithWindows = enabled;
        if (!enabled && _config.Settings.StartElevated)
        {
            var err = ElevatedTask.Apply(false);
            if (err is not null)
            {
                MessageBox.Show(this, err, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                _savedElevated = false;
                _config.Settings.StartElevated = false;
                var wasLoading = _loading;
                _loading = true;
                Elevated.IsChecked = false;
                _loading = wasLoading;
            }
        }

        ScheduleAutoSave(immediate: true);
    }

    private void Elevated_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var target = Elevated.IsChecked == true;
        if (target != _savedElevated)
        {
            var err = ElevatedTask.Apply(target);
            if (err is not null)
            {
                MessageBox.Show(this, err, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                var wasLoading = _loading;
                _loading = true;
                Elevated.IsChecked = _savedElevated;
                _loading = wasLoading;
                return;
            }

            _savedElevated = target;
        }

        _config.Settings.StartElevated = target;
        if (target && !_config.Settings.StartWithWindows)
        {
            _config.Settings.StartWithWindows = true;
            var wasLoading = _loading;
            _loading = true;
            Autostart.IsChecked = true;
            _loading = wasLoading;
        }

        ScheduleAutoSave(immediate: true);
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

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Gestrel JSON (*.json)|*.json|*.*|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        ImportPreview preview;
        try
        {
            preview = ConfigTransfer.PreviewImport(_config, File.ReadAllText(dlg.FileName));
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
        LoadAll();
        ScheduleAutoSave(immediate: true);
        SetStatus(Loc.T("S.Import.Done"));
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(_store.Directory) { UseShellExecute = true })?.Dispose();

    // ------------------------------------------------------------------ Tab 4: About

    private void UpdateAboutInfo()
    {
        var ver = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                  ?? typeof(MainWindow).Assembly.GetName().Version?.ToString(3)
                  ?? "1.0.0";
        var plusIdx = ver.IndexOf('+');
        if (plusIdx > 0) ver = ver[..plusIdx];
        AboutVersionText.Text = Loc.T("S.About.Version", ver);
    }

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(GitHubUrl) { UseShellExecute = true })?.Dispose();

    private void ExportDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = DiagnosticsPackage.Create(
                DiagnosticsPackage.DefaultLogDirectory(App.IsDev),
                _config,
                $"Exported from Gestrel Settings\nConfig dir: {_store.Directory}");
            MessageBox.Show(this, Loc.T("Diag.Exported", path), Loc.T("App.Name"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string? NullIfBlank(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
