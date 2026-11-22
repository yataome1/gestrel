using Microsoft.Win32;

namespace Gestrel.Platform.Windows;

/// <summary>FR-42: per-user autostart through HKCU\...\Run.</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Apply(string valueName, string exePath, bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled) key.SetValue(valueName, $"\"{exePath}\" --autostart");
        else if (key.GetValue(valueName) is not null) key.DeleteValue(valueName, throwOnMissingValue: false);
    }

    public static bool IsEnabled(string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(valueName) is string;
    }
}
