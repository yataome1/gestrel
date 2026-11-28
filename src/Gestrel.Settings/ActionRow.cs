using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using Gestrel.Core.Config;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Gestrel.Core.Recognition;

namespace Gestrel.Settings;

/// <summary>Localized option item whose label updates in place when the UI language changes.</summary>
public sealed class OptionItem<T> : INotifyPropertyChanged
{
    private readonly string _locKey;

    public OptionItem(T value, string locKey)
    {
        Value = value;
        _locKey = locKey;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public T Value { get; }

    public string Label => Loc.T(_locKey);

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
}

public sealed record KeyPresetItem(string Keys, string LabelKey);

public sealed record PresetCategory(string LabelKey, IReadOnlyList<KeyPresetItem> Items);

/// <summary>Shared localized option lists for action dropdowns and general settings.</summary>
public sealed class ActionOptions
{
    public static ActionOptions Instance { get; } = new();

    private ActionOptions()
    {
        ActionTypes =
        [
            new("keys", "ActionType.keys"),
            new("window", "ActionType.window"),
            new("media", "ActionType.media"),
            new("scroll", "ActionType.scroll"),
            new("click", "ActionType.click"),
            new("run", "ActionType.run"),
            new("text", "ActionType.text"),
            new("delay", "ActionType.delay"),
            new("command", "ActionType.command"),
        ];

        WindowOps =
        [
            new(WindowOperation.Minimize, "Action.window.Minimize"),
            new(WindowOperation.Maximize, "Action.window.Maximize"),
            new(WindowOperation.Restore, "Action.window.Restore"),
            new(WindowOperation.ToggleMaximize, "Action.window.ToggleMaximize"),
            new(WindowOperation.Close, "Action.window.Close"),
            new(WindowOperation.MoveToNextMonitor, "Action.window.MoveToNextMonitor"),
            new(WindowOperation.ToggleTopmost, "Action.window.ToggleTopmost"),
            new(WindowOperation.Activate, "Action.window.Activate"),
        ];

        MediaKeys =
        [
            new(MediaKey.PlayPause, "Action.media.PlayPause"),
            new(MediaKey.Next, "Action.media.Next"),
            new(MediaKey.Previous, "Action.media.Previous"),
            new(MediaKey.Stop, "Action.media.Stop"),
            new(MediaKey.VolumeUp, "Action.media.VolumeUp"),
            new(MediaKey.VolumeDown, "Action.media.VolumeDown"),
            new(MediaKey.Mute, "Action.media.Mute"),
        ];

        ScrollDirections =
        [
            new(ScrollDirection.Up, "Action.scroll.Up"),
            new(ScrollDirection.Down, "Action.scroll.Down"),
            new(ScrollDirection.Left, "Action.scroll.Left"),
            new(ScrollDirection.Right, "Action.scroll.Right"),
        ];

        ClickButtons =
        [
            new(MouseButton.Left, "Button.Left"),
            new(MouseButton.Right, "Button.Right"),
            new(MouseButton.Middle, "Button.Middle"),
            new(MouseButton.X1, "Button.X1"),
            new(MouseButton.X2, "Button.X2"),
        ];

        ClickPositions =
        [
            new(ClickPosition.Current, "ClickAt.Current"),
            new(ClickPosition.Start, "ClickAt.Start"),
        ];

        TriggerButtons =
        [
            new(MouseButton.Right, "Button.Right"),
            new(MouseButton.Middle, "Button.Middle"),
            new(MouseButton.X1, "Button.X1"),
            new(MouseButton.X2, "Button.X2"),
        ];

        BypassKeys =
        [
            new(BypassModifier.Ctrl, "Bypass.Ctrl"),
            new(BypassModifier.Alt, "Bypass.Alt"),
            new(BypassModifier.Shift, "Bypass.Shift"),
        ];

        Languages =
        [
            new("auto", "Lang.auto"),
            new("zh-CN", "Lang.zh-CN"),
            new("en", "Lang.en"),
        ];

        Themes =
        [
            new("system", "Theme.system"),
            new("light", "Theme.light"),
            new("dark", "Theme.dark"),
        ];

        ColorSchemes =
        [
            new("blue", "Scheme.blue"),
            new("teal", "Scheme.teal"),
            new("terra", "Scheme.terra"),
        ];

        Loc.Changed += RefreshAll;
    }

    public IReadOnlyList<OptionItem<string>> ActionTypes { get; }

    public IReadOnlyList<OptionItem<WindowOperation>> WindowOps { get; }

    public IReadOnlyList<OptionItem<MediaKey>> MediaKeys { get; }

    public IReadOnlyList<OptionItem<ScrollDirection>> ScrollDirections { get; }

    public IReadOnlyList<OptionItem<MouseButton>> ClickButtons { get; }

    public IReadOnlyList<OptionItem<ClickPosition>> ClickPositions { get; }

    public IReadOnlyList<OptionItem<MouseButton>> TriggerButtons { get; }

    public IReadOnlyList<OptionItem<BypassModifier>> BypassKeys { get; }

    public IReadOnlyList<OptionItem<string>> Languages { get; }

    public IReadOnlyList<OptionItem<string>> Themes { get; }

    public IReadOnlyList<OptionItem<string>> ColorSchemes { get; }

    public static IReadOnlyList<PresetCategory> KeyPresetCategories { get; } =
    [
        new("S.Preset.CatTabs",
        [
            new("Ctrl+W", "S.Preset.CloseTab"),
            new("Ctrl+T", "S.Preset.NewTab"),
            new("Ctrl+Shift+T", "S.Preset.ReopenTab"),
            new("Ctrl+Tab", "S.Preset.NextTab"),
            new("Ctrl+Shift+Tab", "S.Preset.PrevTab"),
            new("F5", "S.Preset.Refresh"),
        ]),
        new("S.Preset.CatNav",
        [
            new("Alt+Left", "S.Preset.Back"),
            new("Alt+Right", "S.Preset.Forward"),
            new("Alt+Up", "S.Preset.ParentFolder"),
            new("Home", "S.Preset.PageTop"),
            new("End", "S.Preset.PageBottom"),
            new("PageUp", "S.Preset.PageUp"),
            new("PageDown", "S.Preset.PageDown"),
            new("Ctrl+WheelUp", "S.Preset.ZoomIn"),
            new("Ctrl+WheelDown", "S.Preset.ZoomOut"),
        ]),
        new("S.Preset.CatEdit",
        [
            new("Ctrl+C", "S.Preset.Copy"),
            new("Ctrl+V", "S.Preset.Paste"),
            new("Ctrl+X", "S.Preset.Cut"),
            new("Ctrl+Z", "S.Preset.Undo"),
            new("Ctrl+Y", "S.Preset.Redo"),
            new("Ctrl+A", "S.Preset.SelectAll"),
        ]),
        new("S.Preset.CatSystem",
        [
            new("Alt+F4", "S.Preset.CloseWindow"),
            new("Alt+Tab", "S.Preset.SwitchWindow"),
            new("Win+D", "S.Preset.ShowDesktop"),
            new("Win+Tab", "S.Preset.TaskView"),
            new("Win+L", "S.Preset.LockScreen"),
        ]),
    ];

    public static string RockerShort(string gestureName) =>
        BuiltInGestures.TryParseRocker(gestureName, out var rk)
            ? Loc.T("S.Gestures.RockerShort." + rk)
            : Loc.T("S.Gestures.RockerShort");

    public static string RockerDescription(string gestureName) =>
        BuiltInGestures.TryParseRocker(gestureName, out var rk)
            ? Loc.T("S.Gestures.RockerDesc." + rk)
            : Loc.T("S.Gestures.RockerDesc");

    private void RefreshAll()
    {
        foreach (var i in ActionTypes) i.Refresh();
        foreach (var i in WindowOps) i.Refresh();
        foreach (var i in MediaKeys) i.Refresh();
        foreach (var i in ScrollDirections) i.Refresh();
        foreach (var i in ClickButtons) i.Refresh();
        foreach (var i in ClickPositions) i.Refresh();
        foreach (var i in TriggerButtons) i.Refresh();
        foreach (var i in BypassKeys) i.Refresh();
        foreach (var i in Languages) i.Refresh();
        foreach (var i in Themes) i.Refresh();
        foreach (var i in ColorSchemes) i.Refresh();
    }
}

/// <summary>Option-driven editable model for a single action step inside ActionsEditor.</summary>
public sealed class ActionRow : INotifyPropertyChanged
{
    private string _type = "keys";
    private string _keys = "Ctrl+W";
    private WindowOperation _windowOp = WindowOperation.Minimize;
    private MediaKey _mediaKey = MediaKey.PlayPause;
    private ScrollDirection _scrollDir = ScrollDirection.Down;
    private string _scrollAmount = "3";
    private bool _scrollCtrl;
    private bool _scrollAlt;
    private bool _scrollShift;
    private MouseButton _clickButton = MouseButton.Left;
    private ClickPosition _clickAt = ClickPosition.Current;
    private bool _clickDouble;
    private string _runTarget = "";
    private string _runArgs = "";
    private string _textValue = "";
    private string _delayMs = "100";
    private string _commandProgram = "";
    private string _commandArgs = "";
    private bool _commandHidden = true;
    private bool _commandWait;
    private int _stepNumber = 1;
    private bool _isRecordingKeys;
    private int _commandTimeoutMs = 10_000;
    private string? _commandWorkingDir;

    public event PropertyChangedEventHandler? PropertyChanged;

    public int StepNumber
    {
        get => _stepNumber;
        set
        {
            if (_stepNumber == value) return;
            _stepNumber = value;
            Notify(nameof(StepNumber));
            Notify(nameof(StepLabel));
        }
    }

    public string StepLabel => Loc.T("S.Rules.StepBadge", _stepNumber);

    public bool IsRecordingKeys
    {
        get => _isRecordingKeys;
        set
        {
            if (_isRecordingKeys == value) return;
            _isRecordingKeys = value;
            Notify(nameof(IsRecordingKeys));
            Notify(nameof(KeysRecordStatusLabel));
        }
    }

    public string KeysRecordStatusLabel => Loc.T(_isRecordingKeys ? "S.Rules.KeysRecordingBadge" : "S.Rules.KeysRecordHint");

    public string Type
    {
        get => _type;
        set
        {
            if (_type == value) return;
            _type = value;
            Notify(nameof(Type));
            Notify(nameof(KeysVisibility));
            Notify(nameof(WindowVisibility));
            Notify(nameof(MediaVisibility));
            Notify(nameof(ScrollVisibility));
            Notify(nameof(ClickVisibility));
            Notify(nameof(RunVisibility));
            Notify(nameof(TextVisibility));
            Notify(nameof(DelayVisibility));
            Notify(nameof(CommandVisibility));
        }
    }

    public Visibility KeysVisibility => Type == "keys" ? Visibility.Visible : Visibility.Collapsed;

    public Visibility WindowVisibility => Type == "window" ? Visibility.Visible : Visibility.Collapsed;

    public Visibility MediaVisibility => Type == "media" ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ScrollVisibility => Type == "scroll" ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ClickVisibility => Type == "click" ? Visibility.Visible : Visibility.Collapsed;

    public Visibility RunVisibility => Type == "run" ? Visibility.Visible : Visibility.Collapsed;

    public Visibility TextVisibility => Type == "text" ? Visibility.Visible : Visibility.Collapsed;

    public Visibility DelayVisibility => Type == "delay" ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CommandVisibility => Type == "command" ? Visibility.Visible : Visibility.Collapsed;

    public string Keys { get => _keys; set => Set(ref _keys, value); }

    public WindowOperation WindowOp { get => _windowOp; set => Set(ref _windowOp, value); }

    public MediaKey MediaKey { get => _mediaKey; set => Set(ref _mediaKey, value); }

    public ScrollDirection ScrollDir { get => _scrollDir; set => Set(ref _scrollDir, value); }

    public string ScrollAmount { get => _scrollAmount; set => Set(ref _scrollAmount, value); }

    public bool ScrollCtrl { get => _scrollCtrl; set => Set(ref _scrollCtrl, value); }

    public bool ScrollAlt { get => _scrollAlt; set => Set(ref _scrollAlt, value); }

    public bool ScrollShift { get => _scrollShift; set => Set(ref _scrollShift, value); }

    public MouseButton ClickButton { get => _clickButton; set => Set(ref _clickButton, value); }

    public ClickPosition ClickAt { get => _clickAt; set => Set(ref _clickAt, value); }

    public bool ClickDouble { get => _clickDouble; set => Set(ref _clickDouble, value); }

    public string RunTarget { get => _runTarget; set => Set(ref _runTarget, value); }

    public string RunArgs { get => _runArgs; set => Set(ref _runArgs, value); }

    public string TextValue { get => _textValue; set => Set(ref _textValue, value); }

    public string DelayMs { get => _delayMs; set => Set(ref _delayMs, value); }

    public string CommandProgram { get => _commandProgram; set => Set(ref _commandProgram, value); }

    public string CommandArgs { get => _commandArgs; set => Set(ref _commandArgs, value); }

    public bool CommandHidden { get => _commandHidden; set => Set(ref _commandHidden, value); }

    public bool CommandWait { get => _commandWait; set => Set(ref _commandWait, value); }

    public static ActionRow From(ActionSpec a)
    {
        var r = new ActionRow { Type = a.TypeName };
        switch (a)
        {
            case KeysAction k:
                r.Keys = k.Keys;
                break;
            case WindowAction w:
                r.WindowOp = w.Op;
                break;
            case MediaAction m:
                r.MediaKey = m.Key;
                break;
            case ScrollAction s:
                r.ScrollDir = s.Direction;
                r.ScrollAmount = s.Amount.ToString(CultureInfo.InvariantCulture);
                if (s.Modifiers is { Count: > 0 })
                {
                    r.ScrollCtrl = s.Modifiers.Contains(BypassModifier.Ctrl);
                    r.ScrollAlt = s.Modifiers.Contains(BypassModifier.Alt);
                    r.ScrollShift = s.Modifiers.Contains(BypassModifier.Shift);
                }

                break;
            case ClickAction c:
                r.ClickButton = c.Button != MouseButton.None ? c.Button : MouseButton.Left;
                r.ClickAt = c.At;
                r.ClickDouble = c.Double;
                break;
            case RunAction run:
                r.RunTarget = run.Target;
                r.RunArgs = run.Arguments ?? "";
                break;
            case TextAction t:
                r.TextValue = t.Text;
                break;
            case DelayAction d:
                r.DelayMs = d.Ms.ToString(CultureInfo.InvariantCulture);
                break;
            case CommandAction cmd:
                r.CommandProgram = cmd.Command;
                r.CommandArgs = cmd.Arguments ?? "";
                r.CommandHidden = cmd.Hidden;
                r.CommandWait = cmd.Wait;
                r._commandTimeoutMs = cmd.TimeoutMs;
                r._commandWorkingDir = cmd.WorkingDirectory;
                break;
        }

        return r;
    }

    public ActionSpec ToSpec()
    {
        switch (Type)
        {
            case "keys":
                {
                    var k = Keys.Trim();
                    if (!KeySequence.TryParse(k, out _, out var err)) throw new FormatException(err ?? "Invalid key shortcut");
                    return new KeysAction { Keys = k };
                }

            case "window":
                return new WindowAction { Op = WindowOp };
            case "media":
                return new MediaAction { Key = MediaKey };
            case "scroll":
                {
                    var amount = ParseInt(ScrollAmount.Trim(), 1, 100);
                    List<BypassModifier>? mods = null;
                    if (ScrollCtrl || ScrollAlt || ScrollShift)
                    {
                        mods = new List<BypassModifier>();
                        if (ScrollCtrl) mods.Add(BypassModifier.Ctrl);
                        if (ScrollAlt) mods.Add(BypassModifier.Alt);
                        if (ScrollShift) mods.Add(BypassModifier.Shift);
                    }

                    return new ScrollAction { Direction = ScrollDir, Amount = amount, Modifiers = mods };
                }

            case "click":
                return new ClickAction { Button = ClickButton, At = ClickAt, Double = ClickDouble };
            case "run":
                {
                    var target = RunTarget.Trim();
                    if (target.Length == 0) throw new FormatException(Loc.T("S.Rules.TargetPlaceholder"));
                    var args = RunArgs.Trim();
                    return new RunAction { Target = target, Arguments = args.Length == 0 ? null : args };
                }

            case "text":
                return new TextAction { Text = TextValue };
            case "delay":
                return new DelayAction { Ms = ParseInt(DelayMs.Trim(), 1, 30_000) };
            case "command":
                {
                    var prog = CommandProgram.Trim();
                    if (prog.Length == 0) throw new FormatException(Loc.T("S.Rules.CommandPlaceholder"));
                    var args = CommandArgs.Trim();
                    return new CommandAction
                    {
                        Command = prog,
                        Arguments = args.Length == 0 ? null : args,
                        Hidden = CommandHidden,
                        Wait = CommandWait,
                        TimeoutMs = _commandTimeoutMs,
                        WorkingDirectory = _commandWorkingDir,
                    };
                }

            default:
                throw new FormatException("Unknown action type: " + Type);
        }
    }

    public static ActionSpec Clone(ActionSpec spec) => spec switch
    {
        KeysAction k => new KeysAction { Keys = k.Keys },
        WindowAction w => new WindowAction { Op = w.Op },
        MediaAction m => new MediaAction { Key = m.Key },
        ScrollAction s => new ScrollAction
        {
            Direction = s.Direction,
            Amount = s.Amount,
            Modifiers = s.Modifiers is { Count: > 0 } ? s.Modifiers.ToList() : null,
        },
        ClickAction c => new ClickAction { Button = c.Button, At = c.At, Double = c.Double },
        RunAction r => new RunAction { Target = r.Target, Arguments = r.Arguments, WorkingDirectory = r.WorkingDirectory },
        TextAction t => new TextAction { Text = t.Text },
        DelayAction d => new DelayAction { Ms = d.Ms },
        CommandAction cmd => new CommandAction
        {
            Command = cmd.Command,
            Arguments = cmd.Arguments,
            WorkingDirectory = cmd.WorkingDirectory,
            TimeoutMs = cmd.TimeoutMs,
            Wait = cmd.Wait,
            Hidden = cmd.Hidden,
        },
        _ => spec,
    };

    private static int ParseInt(string s, int min, int max)
    {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) || v < min || v > max)
            throw new FormatException($"{s} ({min}..{max})");
        return v;
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Notify(name);
    }

    private void Notify(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
