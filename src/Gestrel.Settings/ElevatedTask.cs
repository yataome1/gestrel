using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Gestrel.Settings;

/// <summary>
/// FR-26: "start as administrator at logon" via a scheduled task with highest privileges.
/// Creating or deleting it needs elevation, so schtasks runs through a UAC prompt.
/// </summary>
internal static class ElevatedTask
{
    private const string TaskName = "Gestrel (elevated)";

    /// <summary>Returns null on success, otherwise an error message.</summary>
    public static string? Apply(bool enabled)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Gestrel.exe");
        var args = enabled
            ? $"/Create /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" --autostart\" /SC ONLOGON /RL HIGHEST /F"
            : $"/Delete /TN \"{TaskName}\" /F";
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (p is null) return "schtasks did not start";
            p.WaitForExit(30_000);
            return p.ExitCode == 0 || !enabled ? null : $"schtasks exit code {p.ExitCode}";
        }
        catch (Win32Exception ex)
        {
            return ex.Message; // includes "operation cancelled by the user"
        }
    }
}
