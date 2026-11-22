using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

/// <summary>Lists programs that currently have a visible main window.</summary>
internal static class WindowPicker
{
    public static (string Process, string Name)? Pick(Window owner)
    {
        var items = new List<(string Process, string Title)>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle == 0 || string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                items.Add((p.ProcessName + ".exe", p.MainWindowTitle));
            }
            catch (InvalidOperationException)
            {
            }
            finally
            {
                p.Dispose();
            }
        }

        var list = new ListBox
        {
            ItemsSource = items.OrderBy(i => i.Process, StringComparer.OrdinalIgnoreCase).Select(i => $"{i.Process}  —  {i.Title}").ToList(),
            Margin = new Thickness(12),
        };
        var ok = new Button { Content = Loc.T("Common.OK"), MinWidth = 90, Margin = new Thickness(12, 0, 12, 12), HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true };
        var panel = new DockPanel();
        DockPanel.SetDock(ok, Dock.Bottom);
        panel.Children.Add(ok);
        panel.Children.Add(list);
        var dlg = new Window
        {
            Owner = owner,
            Title = Loc.T("S.Rules.PickWindow"),
            Width = 560,
            Height = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel,
        };
        ok.Click += (_, _) => dlg.DialogResult = list.SelectedIndex >= 0;
        list.MouseDoubleClick += (_, _) => dlg.DialogResult = list.SelectedIndex >= 0;
        if (dlg.ShowDialog() != true || list.SelectedItem is not string s) return null;
        var process = s[..s.IndexOf("  —  ", StringComparison.Ordinal)];
        return (process, System.IO.Path.GetFileNameWithoutExtension(process));
    }
}
