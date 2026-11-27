using System.IO;
using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Config;
using Gestrel.Core.Localization;
using Gestrel.Core.Platform;

namespace Gestrel.Settings;

/// <summary>
/// Dedicated dialog for creating a custom program group or editing its window-matching rules,
/// keeping the main Programs &amp; actions view focused on the full-height binding list.
/// </summary>
public partial class AppMatchWindow : Window
{
    private readonly string? _preservedTitleRegex;

    public AppMatchWindow(AppRule? existing = null)
    {
        InitializeComponent();
        Icon = KestrelIcon.CreateWindowIcon(App.CurrentColorScheme);

        _preservedTitleRegex = existing?.Match.TitleRegex;
        Title = Loc.T(existing is null ? "S.Rules.AppMatchTitleAdd" : "S.Rules.AppMatchTitleEdit");
        ConfirmButton.Content = Loc.T(existing is null ? "S.Rules.AppMatchConfirmAdd" : "S.Rules.AppMatchConfirmSave");
        AppFinderReadout.Text = Loc.T("S.Finder.Tip");

        if (existing is not null)
        {
            AppName.Text = existing.Name;
            AppProcess.Text = existing.Match.Process ?? "";
            AppClass.Text = existing.Match.WindowClass ?? "";
            AppTitle.Text = existing.Match.Title ?? "";
            AppPath.Text = existing.Match.Path ?? "";
            AppFuzzy.IsChecked = existing.Match.Fuzzy;
            AppInherit.IsChecked = existing.InheritGlobal;
        }

        AppFinder.DragStateChanged += dragging =>
        {
            if (dragging) AppFinderReadout.Text = Loc.T("S.Finder.Dragging");
        };
        AppFinder.WindowHovered += info =>
        {
            AppFinderReadout.Text = info is null ? Loc.T("S.Finder.Dragging") : MainWindow.FormatWindowSummary(info);
        };
        AppFinder.WindowPicked += OnWindowPicked;

        Validate();
        Loaded += (_, _) => AppName.Focus();
    }

    public string ResultName { get; private set; } = "";

    public AppMatch ResultMatch { get; private set; } = new();

    public bool ResultInheritGlobal { get; private set; } = true;

    private void OnWindowPicked(WindowInfo? info)
    {
        if (info is null)
        {
            AppFinderReadout.Text = Loc.T("S.Finder.Tip");
            return;
        }

        AppFinderReadout.Text = MainWindow.FormatWindowSummary(info);

        if (!string.IsNullOrEmpty(info.Identity.ProcessName))
        {
            AppProcess.Text = info.Identity.ProcessName;
            if (string.IsNullOrWhiteSpace(AppName.Text))
                AppName.Text = Path.GetFileNameWithoutExtension(info.Identity.ProcessName);
        }

        if (!string.IsNullOrEmpty(info.Identity.WindowClass))
            AppClass.Text = info.Identity.WindowClass;

        if (!string.IsNullOrEmpty(info.Identity.Title) && string.IsNullOrWhiteSpace(AppProcess.Text))
        {
            AppTitle.Text = info.Identity.Title;
            if (string.IsNullOrWhiteSpace(AppName.Text))
                AppName.Text = info.Identity.Title;
        }

        Validate();
    }

    private void Field_Changed(object sender, TextChangedEventArgs e) => Validate();

    private void Validate()
    {
        var name = AppName.Text.Trim();
        var hasRule = !string.IsNullOrWhiteSpace(AppProcess.Text)
            || !string.IsNullOrWhiteSpace(AppClass.Text)
            || !string.IsNullOrWhiteSpace(AppTitle.Text)
            || !string.IsNullOrWhiteSpace(AppPath.Text)
            || !string.IsNullOrWhiteSpace(_preservedTitleRegex);

        string? error = null;
        if (name.Length == 0)
            error = Loc.T("S.Rules.AppMatchNeedName");
        else if (!hasRule)
            error = Loc.T("S.Rules.AppMatchNeedRule");

        ValidationText.Text = error ?? "";
        ValidationText.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
        ConfirmButton.IsEnabled = error is null;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        Validate();
        if (!ConfirmButton.IsEnabled) return;

        ResultName = AppName.Text.Trim();
        ResultMatch = new AppMatch
        {
            Process = NullIfBlank(AppProcess.Text),
            WindowClass = NullIfBlank(AppClass.Text),
            Title = NullIfBlank(AppTitle.Text),
            Path = NullIfBlank(AppPath.Text),
            TitleRegex = _preservedTitleRegex,
            Fuzzy = AppFuzzy.IsChecked == true,
        };
        ResultInheritGlobal = AppInherit.IsChecked == true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private static string? NullIfBlank(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
