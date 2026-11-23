using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Gestrel.Core.Recognition;
using Microsoft.Win32;
using MouseButton = Gestrel.Core.Input.MouseButton;
using WpfKey = System.Windows.Input.Key;

namespace Gestrel.Settings;

public sealed record GestureItem(GestureDefinition Def)
{
    public string Name => Def.Name;

    public double[]? FirstSample => Def.Samples.FirstOrDefault();

    public string Detail => $"{Def.Samples.Count} ×";
}

public sealed record RuleItem(AppRule? App, string Label);

public sealed record BindingItem(GestureBinding Binding, string Label);

public sealed record HotkeyItem(HotkeyBinding Binding, string Label);

public sealed record LanguageItem(string Code, string Label);

/// <summary>
/// The settings program. It edits a working copy of config.json and saves it atomically; the
/// daemon picks the change up by itself. No other channel to the daemon exists (plan §5.2).
/// </summary>
public partial class MainWindow : Window
{
    private readonly ConfigStore _store;
    private readonly List<double[]> _pending = new();
    private GestrelConfig _config;
    private bool _dirty;
    private bool _loading;
    private bool _savedElevated;

    public MainWindow(ConfigStore store, ConfigLoadResult loaded)
    {
        InitializeComponent();
        _store = store;
        _config = loaded.Config ?? DefaultConfig.Create();
        _savedElevated = _config.Settings.StartElevated;
        LearnCanvas.Placeholder = Loc.T("S.Gestures.AddSample");
        TestCanvas.Placeholder = Loc.T("S.Gestures.Test");
        LearnCanvas.StrokeCompleted += OnLearnStroke;
        TestCanvas.StrokeCompleted += OnTestStroke;
        BindingActions.Changed += () => { MarkDirty(); RefreshBindingLabels(); };
        HotkeyActions.Changed += () => { MarkDirty(); RefreshHotkeyLabels(); };
        TriggerButton.ItemsSource = new[] { MouseButton.Right, MouseButton.Middle, MouseButton.X1, MouseButton.X2 };
        LanguageBox.ItemsSource = new[] { new LanguageItem("auto", Loc.T("Lang.auto")), new LanguageItem("zh-CN", Loc.T("Lang.zh-CN")), new LanguageItem("en", Loc.T("Lang.en")) };

        LoadAll();
        if (!loaded.Success && loaded.Config is null)
            SetStatus(Loc.T("S.Validation") + " " + string.Join(" | ", loaded.Errors), error: true);

        if (App.LearnStroke is { } stroke)
        {
            Tabs.SelectedItem = GesturesTab;
            LearnBanner.Visibility = Visibility.Visible;
            AddPending(stroke);
        }

        Loaded += (_, _) => OfferToStartDaemon();
        Closing += OnClosing;
    }

    // ------------------------------------------------------------------ load / save

    private void LoadAll()
    {
        _loading = true;
        try
        {
            RefreshGestures(null);
            RefreshRules(0);
            RefreshHotkeyScopes(0);
            LoadGeneral();
            RefreshBackups();
        }
        finally
        {
            _loading = false;
        }
    }

    private void MarkDirty()
    {
        if (_loading) return;
        _dirty = true;
        SetStatus(Loc.T("S.Unsaved"));
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = error ? Brushes.OrangeRed : SystemColors.ControlTextBrush;
    }

    private void Save_Click(object sender, RoutedEventArgs e) => Save();

    private bool Save()
    {
        if (!BindingActions.IsValid || !HotkeyActions.IsValid)
        {
            SetStatus(Loc.T("S.Validation"), error: true);
            return false;
        }

        var issues = ConfigValidator.Validate(_config);
        var errors = issues.Where(i => i.IsError).ToList();
        if (errors.Count > 0)
        {
            MessageBox.Show(this, Loc.T("S.Validation") + "\n\n" + string.Join("\n", errors.Take(10)), Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        try
        {
            _store.Save(_config);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        if (_config.Settings.StartElevated != _savedElevated)
        {
            var err = ElevatedTask.Apply(_config.Settings.StartElevated);
            if (err is null) _savedElevated = _config.Settings.StartElevated;
            else MessageBox.Show(this, err, Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        ApplyLanguage();
        _dirty = false;
        var warnings = issues.Where(i => !i.IsError).ToList();
        SetStatus(warnings.Count == 0 ? Loc.T("S.Saved") : Loc.T("S.Saved") + "  ⚠ " + string.Join(" | ", warnings.Take(3)));
        RefreshBackups();
        return true;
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
            LearnCanvas.Placeholder = Loc.T("S.Gestures.AddSample");
            TestCanvas.Placeholder = Loc.T("S.Gestures.Test");
            RefreshLanguageOptions();
            RefreshRules(RuleList.SelectedIndex);
            RefreshHotkeyScopes(HotkeyScope.SelectedIndex);
            UpdatePendingStatus();
            TestResult.Text = "";
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    private void RefreshLanguageOptions()
    {
        var items = new[]
        {
            new LanguageItem("auto", Loc.T("Lang.auto")),
            new LanguageItem("zh-CN", Loc.T("Lang.zh-CN")),
            new LanguageItem("en", Loc.T("Lang.en")),
        };
        LanguageBox.ItemsSource = items;
        LanguageBox.SelectedItem = items.FirstOrDefault(l => l.Code == _config.Settings.Language);
    }

    private void Revert_Click(object sender, RoutedEventArgs e)
    {
        var r = _store.Load();
        if (r.Config is null) return;
        _config = r.Config;
        _dirty = false;
        ApplyLanguage();
        LoadAll();
        SetStatus("");
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_dirty) return;
        var answer = MessageBox.Show(this, Loc.T("S.Unsaved") + "\n" + Loc.T("S.Save") + "?", Loc.T("S.Title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel) e.Cancel = true;
        else if (answer == MessageBoxResult.Yes && !Save()) e.Cancel = true;
    }

    private void OfferToStartDaemon()
    {
        var dev = _store.Directory.EndsWith("-dev", StringComparison.OrdinalIgnoreCase);
        if (Mutex.TryOpenExisting(@"Local\" + (dev ? "Gestrel.Daemon.Dev" : "Gestrel.Daemon"), out var m))
        {
            m.Dispose();
            return;
        }

        var exe = Path.Combine(AppContext.BaseDirectory, "Gestrel.exe");
        if (!File.Exists(exe)) return;
        if (MessageBox.Show(this, Loc.T("S.DaemonNotRunning"), Loc.T("S.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })?.Dispose();
    }

    // ------------------------------------------------------------------ gestures (FR-12..14)

    private GestureDefinition? SelectedGesture => (GestureList.SelectedItem as GestureItem)?.Def;

    private void RefreshGestures(string? select)
    {
        var items = _config.Gestures.Select(g => new GestureItem(g)).ToList();
        GestureList.ItemsSource = items;
        GestureList.SelectedItem = items.FirstOrDefault(i => i.Name == select) ?? items.FirstOrDefault();
        BindingGesture.ItemsSource = _config.Gestures.Select(g => g.Name).ToList();
    }

    private void GestureList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var g = SelectedGesture;
        SampleList.ItemsSource = g?.Samples.ToList();
        RenameBox.Text = g?.Name ?? "";
        UpdatePendingStatus();
    }

    private void DeleteSample_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not double[] sample || SelectedGesture is not { } g) return;
        if (g.Samples.Count <= 1) return; // keep at least one; delete the gesture instead
        g.Samples.Remove(sample);
        RefreshGestures(g.Name);
        MarkDirty();
    }

    private void DeleteGesture_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGesture is not { } g) return;
        if (MessageBox.Show(this, $"{Loc.T("S.Gestures.Delete")}: {g.Name}?", Loc.T("S.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _config.Gestures.Remove(g);
        _config.Global.Gestures.RemoveAll(b => b.Gesture == g.Name);
        foreach (var a in _config.Apps) a.Gestures.RemoveAll(b => b.Gesture == g.Name);
        RefreshGestures(null);
        RefreshBindings();
        MarkDirty();
    }

    private void RenameGesture_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGesture is not { } g) return;
        var name = RenameBox.Text.Trim();
        if (name.Length == 0 || name == g.Name) return;
        if (_config.Gestures.Any(x => x.Name == name))
        {
            SetStatus(Loc.T("S.Gestures.NameTaken"), error: true);
            return;
        }

        foreach (var b in _config.Global.Gestures.Concat(_config.Apps.SelectMany(a => a.Gestures)).Where(b => b.Gesture == g.Name)) b.Gesture = name;
        g.Name = name;
        RefreshGestures(name);
        RefreshBindings();
        MarkDirty();
    }

    private void OnLearnStroke(IReadOnlyList<Point2> stroke) =>
        AddPending(StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(stroke)));

    private void AddPending(double[] flat)
    {
        _pending.Add(flat);
        PendingList.ItemsSource = _pending.ToList();
        LearnCanvas.Show(StrokeMath.FromFlat(flat));
        UpdatePendingStatus();
    }

    private void UpdatePendingStatus()
    {
        PendingStatus.Text = Loc.T("S.Gestures.NeedThree", _pending.Count);
        if (_pending.Count == 0)
        {
            ConflictText.Text = "";
            return;
        }

        // FR-13: compare against every other gesture (the selected one counts when creating a new gesture).
        var lib = BuildRecognizer();
        var samples = _pending.Select(p => (IReadOnlyList<Point2>)StrokeMath.FromFlat(p));
        var conflicts = GestureConflicts.Find(samples, lib);
        ConflictText.Foreground = conflicts.Count > 0 ? Brushes.DarkOrange : Brushes.SeaGreen;
        ConflictText.Text = conflicts.Count > 0
            ? string.Join("\n", conflicts.Take(3).Select(c => Loc.T("S.Gestures.Conflict", c.OtherGesture, c.Similarity)))
            : Loc.T("S.Gestures.NoConflict");
    }

    private void CreateGesture_Click(object sender, RoutedEventArgs e)
    {
        var name = NewGestureName.Text.Trim();
        if (_pending.Count < 3)
        {
            SetStatus(Loc.T("S.Gestures.NeedThree", _pending.Count), error: true);
            return;
        }

        if (name.Length == 0 || _config.Gestures.Any(g => g.Name == name))
        {
            SetStatus(Loc.T("S.Gestures.NameTaken"), error: true);
            return;
        }

        _config.Gestures.Add(new GestureDefinition { Name = name, Samples = _pending.ToList() });
        ClearPending();
        NewGestureName.Text = "";
        RefreshGestures(name);
        MarkDirty();
    }

    private void AppendSamples_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGesture is not { } g || _pending.Count == 0) return;
        var lib = BuildRecognizer();
        var conflicts = GestureConflicts.Find(_pending.Select(p => (IReadOnlyList<Point2>)StrokeMath.FromFlat(p)), lib, g.Name);
        if (conflicts.Count > 0 &&
            MessageBox.Show(this, Loc.T("S.Gestures.Conflict", conflicts[0].OtherGesture, conflicts[0].Similarity) + "\n\n" + Loc.T("S.Gestures.AppendTo") + "?",
                Loc.T("S.Title"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        g.Samples.AddRange(_pending);
        ClearPending();
        RefreshGestures(g.Name);
        MarkDirty();
    }

    private void ClearPending_Click(object sender, RoutedEventArgs e) => ClearPending();

    private void ClearPending()
    {
        _pending.Clear();
        PendingList.ItemsSource = null;
        LearnBanner.Visibility = Visibility.Collapsed;
        UpdatePendingStatus();
    }

    private void OnTestStroke(IReadOnlyList<Point2> stroke)
    {
        var r = BuildRecognizer().Recognize(stroke);
        TestResult.Text = r.Accepted
            ? Loc.T("S.Gestures.TestResult", r.Name, r.Score)
            : Loc.T("S.Gestures.TestNone", r.Name ?? "-", r.Score);
    }

    private Recognizer BuildRecognizer() => Recognizer.FromSamples(
        _config.Gestures.Select(g => (g.Name, g.Samples.Select(s => (IReadOnlyList<Point2>)StrokeMath.FromFlat(s)))),
        new RecognizerOptions
        {
            MinScore = _config.Settings.Recognition.MinScore,
            RotationToleranceDegrees = _config.Settings.Recognition.RotationToleranceDegrees,
        });

    // ------------------------------------------------------------------ program rules (FR-21..23, FR-30..32)

    private AppRule? SelectedApp => (RuleList.SelectedItem as RuleItem)?.App;

    private List<GestureBinding> CurrentBindings => SelectedApp?.Gestures ?? _config.Global.Gestures;

    private void RefreshRules(int index)
    {
        var items = new List<RuleItem> { new(null, Loc.T("S.Rules.Global")) };
        items.AddRange(_config.Apps.Select(a => new RuleItem(a, a.Disabled ? $"{a.Name}  ⛔" : a.Name)));
        RuleList.ItemsSource = items;
        RuleList.SelectedIndex = Math.Clamp(index, 0, items.Count - 1);
    }

    private void RuleList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var wasLoading = _loading;
        _loading = true;
        try
        {
            var app = SelectedApp;
            AppPanel.Visibility = app is null ? Visibility.Collapsed : Visibility.Visible;
            AppName.Text = app?.Name ?? "";
            AppProcess.Text = app?.Match.Process ?? "";
            AppPath.Text = app?.Match.Path ?? "";
            AppClass.Text = app?.Match.WindowClass ?? "";
            AppTitle.Text = app?.Match.TitleRegex ?? "";
            AppInherit.IsChecked = app?.InheritGlobal ?? true;
            AppDisabled.IsChecked = app?.Disabled ?? false;
            RefreshBindings();
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    private void AppField_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || SelectedApp is not { } app) return;
        static string? N(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        app.Name = AppName.Text.Trim();
        app.Match.Process = N(AppProcess.Text);
        app.Match.Path = N(AppPath.Text);
        app.Match.WindowClass = N(AppClass.Text);
        app.Match.TitleRegex = N(AppTitle.Text);
        app.InheritGlobal = AppInherit.IsChecked == true;
        app.Disabled = AppDisabled.IsChecked == true;
        MarkDirty();
        if (sender == AppDisabled || sender == AppName) Dispatcher.BeginInvoke(() =>
        {
            var idx = RuleList.SelectedIndex;
            _loading = true;
            RefreshRules(idx);
            _loading = false;
        });
    }

    private void AddApp_Click(object sender, RoutedEventArgs e) => AddApp("app.exe", null);

    private void AddApp(string process, string? name)
    {
        _config.Apps.Add(new AppRule { Name = name ?? Path.GetFileNameWithoutExtension(process), Match = new AppMatch { Process = process } });
        RefreshRules(_config.Apps.Count);
        MarkDirty();
    }

    private void PickApp_Click(object sender, RoutedEventArgs e)
    {
        var picked = WindowPicker.Pick(this);
        if (picked is not null) AddApp(picked.Value.Process, picked.Value.Name);
    }

    private void RemoveApp_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApp is not { } app) return;
        var idx = RuleList.SelectedIndex;
        _config.Apps.Remove(app);
        RefreshRules(idx - 1);
        MarkDirty();
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => Move(-1);

    private void MoveDown_Click(object sender, RoutedEventArgs e) => Move(1);

    private void Move(int delta)
    {
        if (SelectedApp is not { } app) return;
        var i = _config.Apps.IndexOf(app);
        var j = i + delta;
        if (j < 0 || j >= _config.Apps.Count) return;
        (_config.Apps[i], _config.Apps[j]) = (_config.Apps[j], _config.Apps[i]);
        RefreshRules(j + 1);
        MarkDirty();
    }

    private void RefreshBindings(GestureBinding? select = null)
    {
        var items = CurrentBindings.Select(b => new BindingItem(b, BindingLabel(b))).ToList();
        BindingList.ItemsSource = items;
        BindingList.SelectedItem = items.FirstOrDefault(i => ReferenceEquals(i.Binding, select)) ?? items.FirstOrDefault();
        if (items.Count == 0) BindingList_SelectionChanged(this, null!);
    }

    private void RefreshBindingLabels()
    {
        var sel = (BindingList.SelectedItem as BindingItem)?.Binding;
        var wasLoading = _loading;
        _loading = true;
        var items = CurrentBindings.Select(b => new BindingItem(b, BindingLabel(b))).ToList();
        BindingList.ItemsSource = items;
        BindingList.SelectedItem = items.FirstOrDefault(i => ReferenceEquals(i.Binding, sel));
        _loading = wasLoading;
    }

    private static string BindingLabel(GestureBinding b) => $"{b.Gesture}  →  {ActionDescriber.Describe(b.Actions)}";

    private void BindingList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading && sender == BindingList && e is not null && BindingList.SelectedItem is BindingItem && e.RemovedItems.Count > 0 && e.AddedItems.Count > 0
            && ReferenceEquals(((BindingItem)e.AddedItems[0]!).Binding, ((BindingItem)e.RemovedItems[0]!).Binding)) return;
        var b = (BindingList.SelectedItem as BindingItem)?.Binding;
        BindingEditor.IsEnabled = b is not null;
        var wasLoading = _loading;
        _loading = true;
        BindingGesture.SelectedItem = b?.Gesture;
        _loading = wasLoading;
        BindingActions.Load(b?.Actions);
    }

    private void BindingGesture_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || (BindingList.SelectedItem as BindingItem)?.Binding is not { } b || BindingGesture.SelectedItem is not string g) return;
        b.Gesture = g;
        RefreshBindingLabels();
        MarkDirty();
    }

    private void AddBinding_Click(object sender, RoutedEventArgs e)
    {
        var used = CurrentBindings.Select(b => b.Gesture).ToHashSet();
        var gesture = _config.Gestures.Select(g => g.Name).FirstOrDefault(n => !used.Contains(n)) ?? _config.Gestures.FirstOrDefault()?.Name ?? "";
        var binding = new GestureBinding { Gesture = gesture, Actions = [new KeysAction { Keys = "Ctrl+W" }] };
        CurrentBindings.Add(binding);
        RefreshBindings(binding);
        MarkDirty();
    }

    private void RemoveBinding_Click(object sender, RoutedEventArgs e)
    {
        if ((BindingList.SelectedItem as BindingItem)?.Binding is not { } b) return;
        CurrentBindings.Remove(b);
        RefreshBindings();
        MarkDirty();
    }

    // ------------------------------------------------------------------ hotkeys (FR-50..53)

    private List<HotkeyBinding> CurrentHotkeys => (HotkeyScope.SelectedItem as RuleItem)?.App?.Hotkeys ?? _config.Global.Hotkeys;

    private void RefreshHotkeyScopes(int index)
    {
        var items = new List<RuleItem> { new(null, Loc.T("S.Rules.Global")) };
        items.AddRange(_config.Apps.Select(a => new RuleItem(a, a.Name)));
        HotkeyScope.ItemsSource = items;
        HotkeyScope.SelectedIndex = Math.Clamp(index, 0, items.Count - 1);
    }

    private void HotkeyScope_Changed(object sender, SelectionChangedEventArgs e) => RefreshHotkeys();

    private void RefreshHotkeys(HotkeyBinding? select = null)
    {
        var items = CurrentHotkeys.Select(h => new HotkeyItem(h, $"{h.Keys}  →  {ActionDescriber.Describe(h.Actions)}")).ToList();
        HotkeyList.ItemsSource = items;
        HotkeyList.SelectedItem = items.FirstOrDefault(i => ReferenceEquals(i.Binding, select)) ?? items.FirstOrDefault();
        if (items.Count == 0) HotkeyList_SelectionChanged(this, null!);
    }

    private void RefreshHotkeyLabels()
    {
        var sel = (HotkeyList.SelectedItem as HotkeyItem)?.Binding;
        var items = CurrentHotkeys.Select(h => new HotkeyItem(h, $"{h.Keys}  →  {ActionDescriber.Describe(h.Actions)}")).ToList();
        var wasLoading = _loading;
        _loading = true;
        HotkeyList.ItemsSource = items;
        HotkeyList.SelectedItem = items.FirstOrDefault(i => ReferenceEquals(i.Binding, sel));
        _loading = wasLoading;
    }

    private void HotkeyList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var h = (HotkeyList.SelectedItem as HotkeyItem)?.Binding;
        HotkeyEditor.IsEnabled = h is not null;
        HotkeyKeys.Text = h?.Keys ?? "";
        HotkeyConflictText.Text = h is not null && KeyCombo.TryParse(h.Keys, out var c, out _) ? HotkeyConflicts.CheckCandidate(c.Value, CurrentHotkeys, h) ?? "" : "";
        HotkeyActions.Load(h?.Actions);
    }

    private void AddHotkey_Click(object sender, RoutedEventArgs e)
    {
        var h = new HotkeyBinding { Keys = "Ctrl+Alt+Shift+F12", Actions = [new KeysAction { Keys = "Ctrl+C" }] };
        CurrentHotkeys.Add(h);
        RefreshHotkeys(h);
        MarkDirty();
    }

    private void RemoveHotkey_Click(object sender, RoutedEventArgs e)
    {
        if ((HotkeyList.SelectedItem as HotkeyItem)?.Binding is not { } h) return;
        CurrentHotkeys.Remove(h);
        RefreshHotkeys();
        MarkDirty();
    }

    private void HotkeyKeys_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if ((HotkeyList.SelectedItem as HotkeyItem)?.Binding is not { } h || Record(e) is not { } combo) return;
        h.Keys = combo.ToString();
        HotkeyKeys.Text = h.Keys;
        HotkeyConflictText.Text = HotkeyConflicts.CheckCandidate(combo, CurrentHotkeys, h) ?? ""; // FR-52
        RefreshHotkeyLabels();
        MarkDirty();
    }

    private void PauseHotkey_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key is WpfKey.Back or WpfKey.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            _config.Settings.PauseHotkey = null;
            PauseHotkey.Text = "";
            MarkDirty();
            return;
        }

        if (Record(e) is not { } combo) return;
        _config.Settings.PauseHotkey = combo.ToString();
        PauseHotkey.Text = _config.Settings.PauseHotkey;
        MarkDirty();
    }

    /// <summary>Turns a key press into a chord; ignores lone modifiers.</summary>
    private static KeyCombo? Record(KeyEventArgs e)
    {
        var key = e.Key == WpfKey.System ? e.SystemKey : e.Key;
        if (key is WpfKey.LeftCtrl or WpfKey.RightCtrl or WpfKey.LeftAlt or WpfKey.RightAlt or WpfKey.LeftShift or WpfKey.RightShift or WpfKey.LWin or WpfKey.RWin)
            return null;
        var vk = KeyInterop.VirtualKeyFromKey(key);
        var mods = Modifiers.None;
        var m = Keyboard.Modifiers;
        if (m.HasFlag(ModifierKeys.Control)) mods |= Modifiers.Ctrl;
        if (m.HasFlag(ModifierKeys.Alt)) mods |= Modifiers.Alt;
        if (m.HasFlag(ModifierKeys.Shift)) mods |= Modifiers.Shift;
        if (m.HasFlag(ModifierKeys.Windows) || Keyboard.IsKeyDown(WpfKey.LWin) || Keyboard.IsKeyDown(WpfKey.RWin)) mods |= Modifiers.Win;
        return new KeyCombo(mods, vk);
    }

    // ------------------------------------------------------------------ general

    private void LoadGeneral()
    {
        var s = _config.Settings;
        TriggerButton.SelectedItem = s.Trigger.Button;
        ModCtrl.IsChecked = s.Trigger.Modifiers.Contains(Modifiers.Ctrl);
        ModAlt.IsChecked = s.Trigger.Modifiers.Contains(Modifiers.Alt);
        ModShift.IsChecked = s.Trigger.Modifiers.Contains(Modifiers.Shift);
        ModWin.IsChecked = s.Trigger.Modifiers.Contains(Modifiers.Win);
        Threshold.Text = s.MoveThresholdDip.ToString(System.Globalization.CultureInfo.InvariantCulture);
        HoldMs.Text = s.HoldTimeoutMs.ToString(System.Globalization.CultureInfo.InvariantCulture);
        TrailEnabled.IsChecked = s.Trail.Enabled;
        TrailColor.Text = s.Trail.Color;
        TrailWidth.Value = s.Trail.Width;
        HintsEnabled.IsChecked = s.Hints.Enabled;
        MinScore.Value = s.Recognition.MinScore;
        Fullscreen.IsChecked = s.DisableInFullscreen;
        PauseHotkey.Text = s.PauseHotkey ?? "";
        LanguageBox.SelectedItem = ((IEnumerable<LanguageItem>)LanguageBox.ItemsSource).FirstOrDefault(l => l.Code == s.Language);
        Autostart.IsChecked = s.StartWithWindows;
        Elevated.IsChecked = s.StartElevated;
        NotifyUnrecognized.IsChecked = s.NotifyUnrecognized;
        HotkeysEnabled.IsChecked = s.HotkeysEnabled;
        UpdateSwatch();
    }

    private void General_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        var s = _config.Settings;
        if (TriggerButton.SelectedItem is MouseButton b) s.Trigger.Button = b;
        s.Trigger.Modifiers = new List<Modifiers>();
        if (ModCtrl.IsChecked == true) s.Trigger.Modifiers.Add(Modifiers.Ctrl);
        if (ModAlt.IsChecked == true) s.Trigger.Modifiers.Add(Modifiers.Alt);
        if (ModShift.IsChecked == true) s.Trigger.Modifiers.Add(Modifiers.Shift);
        if (ModWin.IsChecked == true) s.Trigger.Modifiers.Add(Modifiers.Win);
        if (double.TryParse(Threshold.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)) s.MoveThresholdDip = t;
        if (int.TryParse(HoldMs.Text, out var h)) s.HoldTimeoutMs = h;
        s.Trail.Enabled = TrailEnabled.IsChecked == true;
        s.Trail.Color = TrailColor.Text.Trim();
        s.Trail.Width = Math.Round(TrailWidth.Value, 1);
        s.Hints.Enabled = HintsEnabled.IsChecked == true;
        s.Recognition.MinScore = Math.Round(MinScore.Value, 2);
        s.DisableInFullscreen = Fullscreen.IsChecked == true;
        if (LanguageBox.SelectedItem is LanguageItem l) s.Language = l.Code;
        s.StartWithWindows = Autostart.IsChecked == true;
        s.StartElevated = Elevated.IsChecked == true;
        s.NotifyUnrecognized = NotifyUnrecognized.IsChecked == true;
        s.HotkeysEnabled = HotkeysEnabled.IsChecked == true;
        UpdateSwatch();
        MarkDirty();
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

    // ------------------------------------------------------------------ import / export (FR-41, FR-33)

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
        if (MessageBox.Show(this, text, Loc.T("S.Import.Confirm.Title"), MessageBoxButton.OKCancel, icon, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;

        _config = preview.Result;
        LoadAll();
        _dirty = true;
        SetStatus(Loc.T("S.Import.Done") + " " + Loc.T("S.Unsaved"));
    }

    private void ExportAll_Click(object sender, RoutedEventArgs e) =>
        SaveText("gestrel-config.json", ConfigTransfer.ExportAll(_config));

    private void ExportGroup_Click(object sender, RoutedEventArgs e)
    {
        var app = SelectedApp ?? (HotkeyScope.SelectedItem as RuleItem)?.App;
        if (app is null)
        {
            Tabs.SelectedItem = RulesTab;
            return;
        }

        SaveText($"gestrel-{app.Name}.json", ConfigTransfer.ExportAppGroup(_config, app.Name));
    }

    private void SaveText(string fileName, string text)
    {
        var dlg = new SaveFileDialog { FileName = fileName, Filter = "JSON (*.json)|*.json" };
        if (dlg.ShowDialog(this) == true) File.WriteAllText(dlg.FileName, text);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(_store.Directory) { UseShellExecute = true })?.Dispose();

    private void EditJson_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_store.ConfigPath}\"") { UseShellExecute = true })?.Dispose();

    private void RefreshBackups() => BackupList.ItemsSource = _store.ListBackups().Select(Path.GetFileName).ToList();

    private void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        if (BackupList.SelectedItem is not string name) return;
        var r = ConfigSerializer.Parse(ConfigStore.ReadShared(Path.Combine(_store.BackupDirectory, name)));
        if (r.Config is null)
        {
            MessageBox.Show(this, string.Join("\n", r.Errors), Loc.T("S.Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _config = r.Config;
        LoadAll();
        _dirty = true;
        SetStatus(Loc.T("S.Unsaved"));
    }
}
