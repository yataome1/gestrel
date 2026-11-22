using System.Text.Json;

namespace Gestrel.Core.Config;

/// <summary>A single program group exported together with the gestures it references (FR-41).</summary>
public sealed class AppGroupExport
{
    public int Version { get; set; } = GestrelConfig.CurrentVersion;

    public string Kind { get; set; } = "appGroup";

    public AppRule App { get; set; } = new();

    public List<GestureDefinition> Gestures { get; set; } = new();
}

public sealed record ImportPreview(
    GestrelConfig Result,
    IReadOnlyList<string> ExternalCommands,
    IReadOnlyList<string> Notes);

/// <summary>Import/export of whole configs and single program groups (FR-41, FR-33).</summary>
public static class ConfigTransfer
{
    public static string ExportAll(GestrelConfig c) => ConfigSerializer.Serialize(c);

    public static string ExportAppGroup(GestrelConfig c, string appName)
    {
        var app = c.Apps.FirstOrDefault(a => string.Equals(a.Name, appName, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"No program group named '{appName}'.", nameof(appName));
        var used = app.Gestures.Select(g => g.Gesture).ToHashSet(StringComparer.Ordinal);
        var export = new AppGroupExport
        {
            App = app,
            Gestures = c.Gestures.Where(g => used.Contains(g.Name)).ToList(),
        };
        return JsonSerializer.Serialize(export, ConfigSerializer.Info<AppGroupExport>());
    }

    /// <summary>
    /// Builds the config that would result from importing <paramref name="json"/> into
    /// <paramref name="current"/> without touching disk, and lists every external command it
    /// would enable so the user can confirm first (FR-33).
    /// </summary>
    public static ImportPreview PreviewImport(GestrelConfig current, string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var isGroup = doc.RootElement.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String && kind.GetString() == "appGroup";
        var notes = new List<string>();
        GestrelConfig result;
        if (!isGroup)
        {
            var parsed = ConfigSerializer.Parse(json);
            if (!parsed.Success) throw new InvalidDataException(string.Join(Environment.NewLine, parsed.Errors));
            result = parsed.Config!;
            notes.Add("Replaces the whole configuration.");
            return new ImportPreview(result, ExternalCommandAudit.List(result), notes);
        }

        var group = JsonSerializer.Deserialize(json, ConfigSerializer.Info<AppGroupExport>())
            ?? throw new InvalidDataException("Empty program group.");
        result = ConfigSerializer.Clone(current);
        var existing = result.Apps.FindIndex(a => string.Equals(a.Name, group.App.Name, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            result.Apps[existing] = group.App;
            notes.Add($"Replaces program group '{group.App.Name}'.");
        }
        else
        {
            result.Apps.Insert(0, group.App);
            notes.Add($"Adds program group '{group.App.Name}'.");
        }

        foreach (var g in group.Gestures)
        {
            if (result.Gestures.Any(x => string.Equals(x.Name, g.Name, StringComparison.Ordinal)))
            {
                notes.Add($"Gesture '{g.Name}' already exists; the existing shape is kept.");
                continue;
            }

            result.Gestures.Add(g);
            notes.Add($"Adds gesture '{g.Name}'.");
        }

        var errors = ConfigValidator.Validate(result).Where(i => i.IsError).ToList();
        if (errors.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
        return new ImportPreview(result, ExternalCommandAudit.List(new GestrelConfig { Apps = [group.App] }), notes);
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
        foreach (var h in c.Global.Hotkeys) Scan(h.Actions, $"global / {h.Keys}");
        foreach (var app in c.Apps)
        {
            foreach (var b in app.Gestures) Scan(b.Actions, $"{app.Name} / {b.Gesture}");
            foreach (var h in app.Hotkeys) Scan(h.Actions, $"{app.Name} / {h.Keys}");
        }

        return list;
    }
}
