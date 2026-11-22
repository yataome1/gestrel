using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Gestrel.Core.Config;
using Gestrel.Core.Input;

namespace Gestrel.Settings;

/// <summary>Editable row for one action: a type plus up to two text parameters (see S.Rules.ParamHelp).</summary>
public sealed class ActionRow : INotifyPropertyChanged
{
    public static IReadOnlyList<string> Types { get; } = ["keys", "window", "run", "text", "scroll", "click", "media", "delay", "command"];

    private string _type = "keys";
    private string _p1 = "";
    private string _p2 = "";
    private CommandAction? _command; // keeps timeout/wait/hidden of an existing command

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Type
    {
        get => _type;
        set => Set(ref _type, value);
    }

    public string Param
    {
        get => _p1;
        set => Set(ref _p1, value);
    }

    public string Param2
    {
        get => _p2;
        set => Set(ref _p2, value);
    }

    public static ActionRow From(ActionSpec a)
    {
        var r = new ActionRow { Type = a.TypeName };
        (r.Param, r.Param2) = a switch
        {
            KeysAction k => (k.Keys, ""),
            WindowAction w => (Camel(w.Op.ToString()), ""),
            RunAction run => (run.Target, run.Arguments ?? ""),
            TextAction t => (t.Text, ""),
            ScrollAction s => (Camel(s.Direction.ToString()), s.Amount.ToString(CultureInfo.InvariantCulture)),
            ClickAction c => (Camel(c.Button.ToString()), Camel(c.At.ToString())),
            MediaAction m => (Camel(m.Key.ToString()), ""),
            DelayAction d => (d.Ms.ToString(CultureInfo.InvariantCulture), ""),
            CommandAction cmd => (cmd.Command, cmd.Arguments ?? ""),
            _ => ("", ""),
        };
        r._command = a as CommandAction;
        return r;
    }

    /// <summary>Converts back; throws FormatException with a readable message on bad input.</summary>
    public ActionSpec ToSpec()
    {
        var p1 = Param.Trim();
        var p2 = Param2.Trim();
        switch (Type)
        {
            case "keys":
                if (!KeySequence.TryParse(p1, out _, out var err)) throw new FormatException($"keys '{p1}': {err}");
                return new KeysAction { Keys = p1 };
            case "window":
                return new WindowAction { Op = ParseEnum<WindowOperation>(p1) };
            case "run":
                if (p1.Length == 0) throw new FormatException("run: target is empty");
                return new RunAction { Target = p1, Arguments = p2.Length == 0 ? null : p2 };
            case "text":
                return new TextAction { Text = Param };
            case "scroll":
                return new ScrollAction { Direction = ParseEnum<ScrollDirection>(p1), Amount = p2.Length == 0 ? 3 : ParseInt(p2) };
            case "click":
                return new ClickAction { Button = ParseEnum<MouseButton>(p1.Length == 0 ? "left" : p1), At = p2.Length == 0 ? ClickPosition.Current : ParseEnum<ClickPosition>(p2) };
            case "media":
                return new MediaAction { Key = ParseEnum<MediaKey>(p1) };
            case "delay":
                return new DelayAction { Ms = ParseInt(p1) };
            case "command":
                if (p1.Length == 0) throw new FormatException("command: program is empty");
                return new CommandAction
                {
                    Command = p1,
                    Arguments = p2.Length == 0 ? null : p2,
                    TimeoutMs = _command?.TimeoutMs ?? 10_000,
                    Wait = _command?.Wait ?? false,
                    Hidden = _command?.Hidden ?? true,
                    WorkingDirectory = _command?.WorkingDirectory,
                };
            default:
                throw new FormatException("unknown action type " + Type);
        }
    }

    private static T ParseEnum<T>(string s)
        where T : struct, Enum =>
        Enum.TryParse<T>(s, ignoreCase: true, out var v) && Enum.IsDefined(v)
            ? v
            : throw new FormatException($"'{s}' is not one of: {string.Join(", ", Enum.GetNames<T>().Select(Camel))}");

    private static int ParseInt(string s) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : throw new FormatException($"'{s}' is not a number");

    private static string Camel(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    private void Set(ref string field, string value, [CallerMemberName] string? name = null)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
