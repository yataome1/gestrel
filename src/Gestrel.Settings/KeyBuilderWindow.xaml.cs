using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

public sealed record KeyChoiceItem(string Value, string Label);

/// <summary>
/// D6 / D8 / R2: custom key and mouse combination builder supporting Win/Alt/Ctrl/Shift modifiers,
/// mouse buttons (MouseLeft..MouseX2), vertical &amp; horizontal scroll wheel (WheelUp/Down/Left/Right)
/// with 1..100 step multiplier (*N), standalone modifiers, extended keys, and multi-chord sequences.
/// </summary>
public partial class KeyBuilderWindow : Window
{
    private readonly List<KeyChoiceItem> _choices;
    private bool _ready;

    public KeyBuilderWindow(string initialKeys)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);

        _choices = BuildChoices();
        KeyChoiceBox.ItemsSource = _choices;
        KeyChoiceBox.SelectedIndex = 0;

        ExpressionBox.Text = initialKeys.Trim();
        PrefillComposer(initialKeys);
        _ready = true;
        UpdateComposerButtons();
        ValidateExpression();
        Loaded += (_, _) => ExpressionBox.Focus();
    }

    public string ResultKeys { get; private set; } = "";

    private static bool IsWheelKeyChoice(string key) =>
        key is "WheelUp" or "WheelDown" or "WheelLeft" or "WheelRight";

    private static List<KeyChoiceItem> BuildChoices()
    {
        var list = new List<KeyChoiceItem>
        {
            new("", Loc.T("S.KeyDlg.NoneKey")),
            new("MouseLeft", Loc.T("S.KeyDlg.MouseLeft")),
            new("MouseRight", Loc.T("S.KeyDlg.MouseRight")),
            new("MouseMiddle", Loc.T("S.KeyDlg.MouseMiddle")),
            new("MouseX1", Loc.T("S.KeyDlg.MouseX1")),
            new("MouseX2", Loc.T("S.KeyDlg.MouseX2")),
            new("WheelUp", Loc.T("S.KeyDlg.WheelUp")),
            new("WheelDown", Loc.T("S.KeyDlg.WheelDown")),
            new("WheelLeft", Loc.T("S.KeyDlg.WheelLeft")),
            new("WheelRight", Loc.T("S.KeyDlg.WheelRight")),
        };

        string[] namedKeys =
        [
            "Enter", "Tab", "Escape", "Space", "Backspace", "Delete", "Insert",
            "Home", "End", "PageUp", "PageDown", "Up", "Down", "Left", "Right",
            "PrintScreen", "Pause", "CapsLock", "Apps",
            "BrowserBack", "BrowserForward", "BrowserRefresh",
        ];
        foreach (var k in namedKeys)
            list.Add(new(k, k));

        for (var c = 'A'; c <= 'Z'; c++)
            list.Add(new(c.ToString(), c.ToString()));
        for (var c = '0'; c <= '9'; c++)
            list.Add(new(c.ToString(), c.ToString()));
        for (var i = 1; i <= 24; i++)
            list.Add(new("F" + i, "F" + i));

        string[] symbols = ["`", "-", "=", "[", "]", "\\", ";", "'", ",", ".", "/"];
        foreach (var s in symbols)
            list.Add(new(s, s));

        for (var i = 0; i <= 9; i++)
            list.Add(new("Num" + i, "Num" + i));
        foreach (var nk in new[] { "NumAdd", "NumSubtract", "NumMultiply", "NumDivide", "NumDecimal" })
            list.Add(new(nk, nk));

        return list;
    }

    private void PrefillComposer(string initialKeys)
    {
        if (!KeySequence.TryParse(initialKeys, out var chords, out _) || chords.Count == 0)
            return;

        var first = chords[0];
        if (first.Modifiers == Modifiers.None && VirtualKeys.IsModifier(first.Key))
        {
            var mod = VirtualKeys.ModifierOf(first.Key);
            ModCtrl.IsChecked = mod == Modifiers.Ctrl;
            ModAlt.IsChecked = mod == Modifiers.Alt;
            ModShift.IsChecked = mod == Modifiers.Shift;
            ModWin.IsChecked = mod == Modifiers.Win;
            KeyChoiceBox.SelectedValue = "";
            return;
        }

        ModCtrl.IsChecked = first.Modifiers.HasFlag(Modifiers.Ctrl);
        ModAlt.IsChecked = first.Modifiers.HasFlag(Modifiers.Alt);
        ModShift.IsChecked = first.Modifiers.HasFlag(Modifiers.Shift);
        ModWin.IsChecked = first.Modifiers.HasFlag(Modifiers.Win);

        if (VirtualKeys.IsWheel(first.Key))
            WheelStepsBox.Text = first.EffectiveRepeat.ToString(CultureInfo.InvariantCulture);

        var keyName = VirtualKeys.NameOf(first.Key);
        var match = _choices.FirstOrDefault(c => string.Equals(c.Value, keyName, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
            KeyChoiceBox.SelectedItem = match;
    }

    private string? BuildComposedChord()
    {
        var key = KeyChoiceBox.SelectedValue as string ?? "";
        var mods = new List<string>();
        if (ModCtrl.IsChecked == true) mods.Add("Ctrl");
        if (ModAlt.IsChecked == true) mods.Add("Alt");
        if (ModShift.IsChecked == true) mods.Add("Shift");
        if (ModWin.IsChecked == true) mods.Add("Win");

        if (key.Length == 0)
            return mods.Count == 1 ? mods[0] : null;

        if (IsWheelKeyChoice(key))
        {
            if (!int.TryParse(WheelStepsBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var steps) ||
                steps is < 1 or > 100)
            {
                return null;
            }

            if (steps > 1)
                key = $"{key}*{steps.ToString(CultureInfo.InvariantCulture)}";
        }

        if (mods.Count == 0)
            return key;

        return string.Join("+", mods) + "+" + key;
    }

    private void Composer_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        UpdateComposerButtons();
    }

    private void WheelStepsBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        UpdateComposerButtons();
    }

    private void UpdateComposerButtons()
    {
        var selectedKey = KeyChoiceBox.SelectedValue as string ?? "";
        var wheelVisible = IsWheelKeyChoice(selectedKey) ? Visibility.Visible : Visibility.Collapsed;
        WheelStepsLabel.Visibility = wheelVisible;
        WheelStepsPanel.Visibility = wheelVisible;

        var chord = BuildComposedChord();
        var ok = chord is not null && KeySequence.TryParse(chord, out _, out _);
        SetChordButton.IsEnabled = ok;
        AppendChordButton.IsEnabled = ok;
    }

    private void SetChord_Click(object sender, RoutedEventArgs e)
    {
        if (BuildComposedChord() is not { } chord) return;
        ExpressionBox.Text = chord;
    }

    private void AppendChord_Click(object sender, RoutedEventArgs e)
    {
        if (BuildComposedChord() is not { } chord) return;
        var current = ExpressionBox.Text.Trim();
        ExpressionBox.Text = current.Length == 0 ? chord : $"{current} {chord}";
    }

    private void ExpressionBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        ValidateExpression();
    }

    private void ValidateExpression()
    {
        var text = ExpressionBox.Text.Trim();
        if (text.Length == 0)
        {
            StatusText.ClearValue(TextBlock.ForegroundProperty);
            StatusText.Opacity = 0.72;
            StatusText.Text = Loc.T("S.KeyDlg.HintEmpty");
            ConfirmButton.IsEnabled = false;
            return;
        }

        if (KeySequence.TryParse(text, out var chords, out var err))
        {
            var canonical = string.Join(" ", chords.Select(FormatChord));
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "GestrelSuccessBrush");
            StatusText.Opacity = 1.0;
            StatusText.Text = Loc.T("S.KeyDlg.Valid", canonical);
            ConfirmButton.IsEnabled = true;
        }
        else
        {
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "GestrelDangerBrush");
            StatusText.Opacity = 1.0;
            StatusText.Text = Loc.T("S.KeyDlg.Invalid", err ?? "");
            ConfirmButton.IsEnabled = false;
        }
    }

    private static string FormatChord(KeyCombo combo)
    {
        if (combo.Modifiers == Modifiers.None && VirtualKeys.IsModifier(combo.Key))
        {
            return VirtualKeys.ModifierOf(combo.Key) switch
            {
                Modifiers.Win => "Win",
                Modifiers.Alt => "Alt",
                Modifiers.Ctrl => "Ctrl",
                Modifiers.Shift => "Shift",
                _ => combo.ToString(),
            };
        }

        return combo.ToString();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        var text = ExpressionBox.Text.Trim();
        if (!KeySequence.TryParse(text, out var chords, out _)) return;
        ResultKeys = string.Join(" ", chords.Select(FormatChord));
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
