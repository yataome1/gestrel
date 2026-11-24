namespace Gestrel.Core.Config;

public sealed record ImportPreview(
    GestrelConfig Result,
    IReadOnlyList<string> ExternalCommands,
    IReadOnlyList<string> Notes);

/// <summary>Full configuration import/export with external command audit (FR-41, FR-33).</summary>
public static class ConfigTransfer
{
    public static string ExportAll(GestrelConfig c) => ConfigSerializer.Serialize(c);

    /// <summary>
    /// Parses, migrates (if needed), validates and ensures built-in system gestures exist without
    /// touching disk, and lists every external command it would enable so the user can confirm first (FR-33).
    /// </summary>
    public static ImportPreview PreviewImport(GestrelConfig current, string json)
    {
        _ = current;
        var parsed = ConfigSerializer.Parse(json);
        if (!parsed.Success || parsed.Config is null)
            throw new InvalidDataException(string.Join(Environment.NewLine, parsed.Errors));

        var result = parsed.Config;
        DefaultConfig.EnsureBuiltInGestures(result);
        var notes = new List<string> { "Replaces the whole configuration." };
        if (parsed.Migrated)
            notes.Add($"Migrated from format version {parsed.SourceVersion} to {GestrelConfig.CurrentVersion}.");
        return new ImportPreview(result, ExternalCommandAudit.List(result), notes);
    }
}

/// <summary>FR-33: every command line a configuration would execute.</summary>
public static class ExternalCommandAudit
{
    public static IReadOnlyList<string> List(GestrelConfig c)
    {
        var list = new List<string>();
        void Scan(IEnumerable<ActionSpec> actions, string where)
        {
            foreach (var a in actions)
            {
                switch (a)
                {
                    case CommandAction cmd:
                        list.Add($"[{where}] {cmd.Command} {cmd.Arguments}".TrimEnd());
                        break;
                    case RunAction run:
                        list.Add($"[{where}] {run.Target} {run.Arguments}".TrimEnd());
                        break;
                }
            }
        }

        foreach (var b in c.Global.Gestures) Scan(b.Actions, $"global / {b.Gesture}");
        foreach (var app in c.Apps)
        {
            foreach (var b in app.Gestures) Scan(b.Actions, $"{app.Name} / {b.Gesture}");
        }

        return list;
    }
}
