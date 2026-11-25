using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Gestrel.Core.Config;
using Gestrel.Core.Diagnostics;
using Gestrel.Core.Input;
using Gestrel.Core.Localization;
using Gestrel.Core.Platform;

namespace Gestrel.Actions;

public sealed class ActionFailedException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Opens files/URLs through the shell. Abstracted for tests.</summary>
public interface IShellLauncher
{
    void Open(string target, string? arguments, string? workingDirectory);
}

public sealed class ShellLauncher : IShellLauncher
{
    public void Open(string target, string? arguments, string? workingDirectory)
    {
        var psi = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(target))
        {
            UseShellExecute = true,
            Arguments = arguments is null ? "" : Environment.ExpandEnvironmentVariables(arguments),
        };
        if (!string.IsNullOrEmpty(workingDirectory)) psi.WorkingDirectory = Environment.ExpandEnvironmentVariables(workingDirectory);
        using var p = Process.Start(psi);
    }
}

/// <summary>
/// Executes actions (FR-30) and sequences (FR-31). Window-affecting actions act on the context's
/// target window (FR-20); keystrokes first bring that window to the foreground.
/// </summary>
public sealed class ActionRunner
{
    private readonly IWindowService _windows;
    private readonly IInputInjector _input;
    private readonly IShellLauncher _shell;
    private readonly ExternalCommandRunner _commands;

    public ActionRunner(IWindowService windows, IInputInjector input, IShellLauncher? shell = null, ExternalCommandRunner? commands = null)
    {
        _windows = windows;
        _input = input;
        _shell = shell ?? new ShellLauncher();
        _commands = commands ?? new ExternalCommandRunner();
    }

    /// <summary>Delay between a window activation and the keystrokes that follow it.</summary>
    public int ActivationSettleMs { get; set; } = 40;

    /// <summary>Runs the actions in order; the first failure aborts the rest (FR-31). Returns the failure, if any.</summary>
    public ActionFailedException? RunSequence(IReadOnlyList<ActionSpec> actions, ActionContext ctx, CancellationToken ct = default)
    {
        for (var i = 0; i < actions.Count; i++)
        {
            if (ct.IsCancellationRequested) return new ActionFailedException("cancelled");
            try
            {
                Run(actions[i], ctx, ct);
            }
            catch (Exception ex)
            {
                var failure = ex as ActionFailedException ?? new ActionFailedException(ex.Message, ex);
                Log.Warn($"action {i + 1}/{actions.Count} ({actions[i].TypeName}) failed for '{ctx.TriggerName}': {failure.Message}; sequence aborted");
                return failure;
            }
        }

        return null;
    }

    public void Run(ActionSpec action, ActionContext ctx, CancellationToken ct = default)
    {
        switch (action)
        {
            case KeysAction k:
                if (!KeySequence.TryParse(k.Keys, out var chords, out var err)) throw new ActionFailedException($"invalid keys '{k.Keys}': {err}");
                EnsureForeground(ctx);
                if (chords.Any(c => VirtualKeys.IsMouseInput(c.Key)))
                    _input.MoveTo((int)ctx.Start.X, (int)ctx.Start.Y);
                _input.SendChords(chords);
                break;

            case TextAction t:
                EnsureForeground(ctx);
                _input.SendText(t.Text);
                break;

            case WindowAction w:
                if (ctx.Target is null) throw new ActionFailedException("no target window");
                if (!_windows.Apply(ctx.Target.Handle, w.Op)) throw new ActionFailedException($"window operation {w.Op} failed");
                break;

            case RunAction r:
                _shell.Open(r.Target, r.Arguments, r.WorkingDirectory);
                break;

            case ScrollAction s:
                {
                    var mods = ToModifiers(s.Modifiers);
                    if (mods != Modifiers.None)
                    {
                        EnsureForeground(ctx);
                        _input.MoveTo((int)ctx.Start.X, (int)ctx.Start.Y);
                    }

                    _input.Wheel(s.Direction, s.Amount, mods);
                    break;
                }

            case ClickAction c:
                if (c.At == ClickPosition.Start) _input.MoveTo((int)ctx.Start.X, (int)ctx.Start.Y);
                _input.Click(c.Button, c.Double ? 2 : 1);
                break;

            case MediaAction m:
                _input.KeyTap(m.Key switch
                {
                    MediaKey.PlayPause => VirtualKeys.MediaPlayPause,
                    MediaKey.Next => VirtualKeys.MediaNext,
                    MediaKey.Previous => VirtualKeys.MediaPrev,
                    MediaKey.Stop => VirtualKeys.MediaStop,
                    MediaKey.VolumeUp => VirtualKeys.VolumeUp,
                    MediaKey.VolumeDown => VirtualKeys.VolumeDown,
                    _ => VirtualKeys.VolumeMute,
                });
                break;

            case DelayAction d:
                if (ct.WaitHandle.WaitOne(Math.Clamp(d.Ms, 0, 60_000))) throw new ActionFailedException("cancelled");
                break;

            case CommandAction cmd:
                _commands.Run(cmd, ctx, ct);
                break;

            default:
                throw new ActionFailedException("unknown action " + action.GetType().Name);
        }
    }

    private static Modifiers ToModifiers(List<BypassModifier>? list)
    {
        if (list is not { Count: > 0 }) return Modifiers.None;
        var mods = Modifiers.None;
        foreach (var m in list) mods |= m.ToModifiers();
        return mods;
    }

    private void EnsureForeground(ActionContext ctx)
    {
        if (ctx.Target is null) return;
        var fg = _windows.GetForegroundWindow();
        if (fg?.Handle == ctx.Target.Handle) return;
        if (!_windows.IsWindow(ctx.Target.Handle)) throw new ActionFailedException("target window is gone");
        _windows.Apply(ctx.Target.Handle, WindowOperation.Activate);
        Thread.Sleep(ActivationSettleMs);
    }
}

/// <summary>
/// FR-32: starts external programs with the gesture context in GESTREL_* environment variables
/// and enforces the timeout by killing the process tree. Never elevates.
/// </summary>
public sealed class ExternalCommandRunner
{
    public static IReadOnlyDictionary<string, string> Environment(ActionContext ctx)
    {
        var id = ctx.Target?.Identity;
        return new Dictionary<string, string>
        {
            ["GESTREL_SOURCE"] = "gesture",
            ["GESTREL_GESTURE"] = ctx.TriggerName,
            ["GESTREL_HWND"] = (ctx.Target?.Handle ?? 0).ToString(CultureInfo.InvariantCulture),
            ["GESTREL_PID"] = (ctx.Target?.ProcessId ?? 0).ToString(CultureInfo.InvariantCulture),
            ["GESTREL_EXE"] = id?.ExePath ?? "",
            ["GESTREL_PROCESS"] = id?.ProcessName ?? "",
            ["GESTREL_TITLE"] = id?.Title ?? "",
            ["GESTREL_CLASS"] = id?.WindowClass ?? "",
            ["GESTREL_START_X"] = ((int)ctx.Start.X).ToString(CultureInfo.InvariantCulture),
            ["GESTREL_START_Y"] = ((int)ctx.Start.Y).ToString(CultureInfo.InvariantCulture),
            ["GESTREL_END_X"] = ((int)ctx.End.X).ToString(CultureInfo.InvariantCulture),
            ["GESTREL_END_Y"] = ((int)ctx.End.Y).ToString(CultureInfo.InvariantCulture),
        };
    }

    public void Run(CommandAction cmd, ActionContext ctx, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(System.Environment.ExpandEnvironmentVariables(cmd.Command))
        {
            UseShellExecute = false, // needed for environment variables; also guarantees no elevation
            CreateNoWindow = cmd.Hidden,
            Arguments = cmd.Arguments is null ? "" : System.Environment.ExpandEnvironmentVariables(cmd.Arguments),
        };
        if (!string.IsNullOrEmpty(cmd.WorkingDirectory)) psi.WorkingDirectory = System.Environment.ExpandEnvironmentVariables(cmd.WorkingDirectory);
        foreach (var (k, v) in Environment(ctx)) psi.Environment[k] = v;

        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new ActionFailedException("process did not start");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new ActionFailedException($"cannot start '{cmd.Command}': {ex.Message}", ex);
        }

        var timeout = Math.Clamp(cmd.TimeoutMs, 100, 3_600_000);
        if (cmd.Wait)
        {
            using (process)
            {
                using var reg = ct.Register(() => Kill(process));
                if (!process.WaitForExit(timeout))
                {
                    Kill(process);
                    throw new ActionFailedException($"'{cmd.Command}' timed out after {timeout} ms and was terminated");
                }

                if (process.ExitCode != 0) throw new ActionFailedException($"'{cmd.Command}' exited with code {process.ExitCode}");
            }

            return;
        }

        // Fire and forget, but still enforce the upper bound.
        _ = Task.Run(async () =>
        {
            using (process)
            {
                try
                {
                    await process.WaitForExitAsync(new CancellationTokenSource(timeout).Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    Log.Warn($"command '{Path.GetFileName(cmd.Command)}' exceeded {timeout} ms and was terminated");
                    Kill(process);
                }
            }
        }, CancellationToken.None);
    }

    private static void Kill(Process p)
    {
        try
        {
            if (!p.HasExited) p.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }
}

/// <summary>Runs action sequences on one background worker so the engine thread never blocks.</summary>
public sealed class ActionDispatcher : IActionDispatcher, IDisposable
{
    private readonly BlockingCollection<(IReadOnlyList<ActionSpec>, ActionContext)> _queue = new(64);
    private readonly ActionRunner _runner;
    private readonly Action<string, string>? _onFailure;
    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _thread;

    public ActionDispatcher(ActionRunner runner, Action<string, string>? onFailure = null)
    {
        _runner = runner;
        _onFailure = onFailure;
        _thread = new Thread(Run) { IsBackground = true, Name = "Gestrel actions" };
        _thread.Start();
    }

    public void Dispatch(IReadOnlyList<ActionSpec> actions, ActionContext context)
    {
        if (!_queue.TryAdd((actions, context))) Log.Warn("action queue full; sequence dropped");
    }

    public void Dispose()
    {
        _cts.Cancel();
        _queue.CompleteAdding();
        _thread.Join(2000);
        _cts.Dispose();
    }

    private void Run()
    {
        try
        {
            foreach (var (actions, ctx) in _queue.GetConsumingEnumerable(_cts.Token))
            {
                var failure = _runner.RunSequence(actions, ctx, _cts.Token);
                if (failure is not null) _onFailure?.Invoke(Loc.T("Notify.ActionFailed.Title"), $"{ctx.TriggerName}: {failure.Message}");
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
