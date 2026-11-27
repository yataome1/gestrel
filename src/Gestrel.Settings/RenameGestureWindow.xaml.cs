using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

/// <summary>Compact dialog for renaming a custom gesture from the gallery card menu.</summary>
public partial class RenameGestureWindow : Window
{
    private readonly IReadOnlySet<string> _existingNames;

    public RenameGestureWindow(string currentName, IReadOnlySet<string> existingNames)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);
        _existingNames = existingNames;
        NameBox.Text = currentName;
        Validate();
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    public string ResultName { get; private set; } = "";

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e) => Validate();

    private void Validate()
    {
        var candidate = NameBox.Text.Trim();
        var taken = candidate.Length > 0 && _existingNames.Contains(candidate);
        ErrorText.Text = taken ? Loc.T("S.Gestures.NameTaken") : "";
        ErrorText.Visibility = taken ? Visibility.Visible : Visibility.Collapsed;
        ConfirmButton.IsEnabled = candidate.Length > 0 && !taken;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        Validate();
        if (!ConfirmButton.IsEnabled) return;
        ResultName = NameBox.Text.Trim();
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
