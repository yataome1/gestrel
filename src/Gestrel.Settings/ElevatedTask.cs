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

    /// <summary>Returns true if the elevated logon task currently exists (no UAC needed).</summary>
    public static bool IsRegistered()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{TaskName}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (p is null) return false;
            p.WaitForExit(5_000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsDaemonRunning(bool isDev)
    {
        if (!Mutex.TryOpenExisting(@"Local\" + (isDev ? "Gestrel.Daemon.Dev" : "Gestrel.Daemon"), out var m))
            return false;
        m.Dispose();
        return true;
    }

    public static bool IsDaemonElevated(bool isDev)
    {
        if (!Mutex.TryOpenExisting(@"Local\" + (isDev ? "Gestrel.Daemon.Dev.Elevated" : "Gestrel.Daemon.Elevated"), out var m))
            return false;
        m.Dispose();
        return true;
    }

    /// <summary>Launches Gestrel.exe elevated with --replace so it cleanly replaces the running daemon.</summary>
    public static string? RestartDaemonElevated(bool isDev, string configDir)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Gestrel.exe");
        if (!File.Exists(exe)) return "Gestrel.exe not found";
        var args = isDev ? $"--dev --config-dir \"{configDir}\" --replace --no-elevate" : "--replace --no-elevate";
        try
        {
            Process.Start(new ProcessStartInfo(exe, args)
            {
                UseShellExecute = true,
                Verb = "runas",
            })?.Dispose();
            return null;
        }
        catch (Win32Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Returns null on success, otherwise an error message.</summary>
    public static string? Apply(bool enabled)
    {
        if (!enabled && !IsRegistered())
            return null;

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
