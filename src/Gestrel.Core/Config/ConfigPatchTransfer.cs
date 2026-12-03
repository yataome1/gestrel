using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Gestrel.Core.Recognition;

namespace Gestrel.Core.Config;

public sealed record PatchAppGroupMatch(
    AppRule Incoming,
    string TargetGroupName,
    bool IsNewGroup);

public sealed record PatchBindingAddition(
    string TargetGroupName,
    bool IsGlobal,
    GestureBinding Binding);

public sealed record PatchBindingConflict(
    string Id,
    string TargetGroupName,
    bool IsGlobal,
    string GestureName,
    GestureBinding Existing,
    GestureBinding Incoming);

public sealed record PatchGestureConflict(
    string GestureName,
    GestureDefinition Existing,
    GestureDefinition Incoming);

public sealed record PatchMergePlan(
    ConfigPatch Patch,
    IReadOnlyList<PatchAppGroupMatch> AppGroups,
    IReadOnlyList<PatchBindingAddition> Additions,
    IReadOnlyList<PatchBindingConflict> Conflicts,
    IReadOnlyList<GestureDefinition> NewGestures,
    IReadOnlyList<PatchGestureConflict> GestureConflicts,
    IReadOnlyList<string> ExternalCommands)
{
    public int NewGroupCount => AppGroups.Count(g => g.IsNewGroup);

    public int MergedGroupCount => AppGroups.Count(g => !g.IsNewGroup);

    public bool HasAnyConflict => Conflicts.Count > 0 || GestureConflicts.Count > 0;
}

/// <summary>
/// Incremental rule pack export and smart-merge import (FR-45, FR-46, FR-33).
/// </summary>
public static class ConfigPatchTransfer
{
    private static JsonTypeInfo<ConfigPatch> PatchInfo => ConfigSerializer.Info<ConfigPatch>();

    /// <summary>
    /// Detects whether a JSON string represents an incremental rule pack rather than a full configuration.
    /// Returns false on malformed JSON so callers fall back to standard parsing with line-numbered errors.
    /// </summary>
    public static bool IsPatchJson(string json)
    {
        try
        {
            var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            if (node is not JsonObject obj)
                return false;

            if (obj["kind"] is JsonValue kv && kv.TryGetValue<string>(out var kind))
                return string.Equals(kind, ConfigPatch.PatchKind, StringComparison.OrdinalIgnoreCase);

            // Implicit patch detection: no "settings" key, and at least one rule section present.
            if (obj["settings"] is null && (obj["apps"] is not null || obj["global"] is not null || obj["gestures"] is not null))
                return true;

            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Builds a clean incremental rule pack containing only the selected program groups,
    /// optional global bindings, and custom gestures actually referenced by those bindings (FR-45).
    /// </summary>
    public static ConfigPatch ExportPatch(GestrelConfig source, IEnumerable<string> appNames, bool includeGlobal = false)
    {
        var selected = new HashSet<string>(appNames, StringComparer.OrdinalIgnoreCase);
        var apps = source.Apps
            .Where(a => selected.Contains(a.Name))
            .ToList();

        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in apps)
        {
            foreach (var b in app.Gestures)
            {
                if (!string.IsNullOrWhiteSpace(b.Gesture))
                    referenced.Add(b.Gesture);
            }
        }

        BindingGroup? global = null;
        if (includeGlobal)
        {
            global = source.Global;
            foreach (var b in source.Global.Gestures)
            {
                if (!string.IsNullOrWhiteSpace(b.Gesture))
                    referenced.Add(b.Gesture);
            }
        }

        var gestures = source.Gestures
            .Where(g => !g.BuiltIn && !BuiltInGestures.IsBuiltIn(g.Name) && referenced.Contains(g.Name))
            .ToList();

        var raw = new ConfigPatch
        {
            Schema = source.Schema,
            Version = GestrelConfig.CurrentVersion,
            Kind = ConfigPatch.PatchKind,
            Gestures = gestures,
            Global = global,
            Apps = apps,
        };

        // Round-trip through JSON to guarantee an isolated deep clone.
        return JsonSerializer.Deserialize(SerializePatch(raw), PatchInfo)!;
    }

    /// <summary>Serializes a <see cref="ConfigPatch"/> with AOT source-generated options.</summary>
    public static string SerializePatch(ConfigPatch patch)
    {
        var dto = new ConfigPatch
        {
            Schema = patch.Schema,
            Version = GestrelConfig.CurrentVersion,
            Kind = ConfigPatch.PatchKind,
            Gestures = patch.Gestures
                .Where(g => !g.BuiltIn && !BuiltInGestures.IsBuiltIn(g.Name))
                .ToList(),
            Global = patch.Global,
            Apps = patch.Apps,
        };
        return JsonSerializer.Serialize(dto, PatchInfo);
    }

    /// <summary>Parses and semantically validates a patch JSON string.</summary>
    public static ConfigPatch ParsePatch(string json)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(ex.Message, ex);
        }

        if (root is not JsonObject obj)
            throw new InvalidDataException("The root must be a JSON object.");

        var version = obj["version"] is JsonValue v && v.TryGetValue<int>(out var ver) ? ver : GestrelConfig.CurrentVersion;
        if (version > GestrelConfig.CurrentVersion)
            throw new InvalidDataException($"Config version {version} is newer than this Gestrel supports ({GestrelConfig.CurrentVersion}).");

        ConfigPatch? patch;
        try
        {
            patch = JsonSerializer.Deserialize(json, PatchInfo);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(ex.Message, ex);
        }

        if (patch is null)
            throw new InvalidDataException("Patch config is null.");

        patch.Kind = ConfigPatch.PatchKind;
        patch.Version = GestrelConfig.CurrentVersion;

        var wrapper = ToValidationConfig(patch);
        var issues = ConfigValidator.Validate(wrapper);
        var errors = issues.Where(i => i.IsError).ToList();
        if (errors.Count > 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));

        return patch;
    }

    /// <summary>
    /// Computes a dry-run merge plan between <paramref name="current"/> and <paramref name="patch"/>
    /// without mutating either object (FR-46, FR-33).
    /// </summary>
    public static PatchMergePlan PreviewMerge(GestrelConfig current, ConfigPatch patch)
    {
        var appGroups = new List<PatchAppGroupMatch>();
        var additions = new List<PatchBindingAddition>();
        var conflicts = new List<PatchBindingConflict>();
        var newGestures = new List<GestureDefinition>();
        var gestureConflicts = new List<PatchGestureConflict>();
        var conflictIndex = 0;

        // 1. Custom gestures
        foreach (var g in patch.Gestures)
        {
            if (g.BuiltIn || BuiltInGestures.IsBuiltIn(g.Name))
                continue;

            var existing = current.Gestures.FirstOrDefault(x =>
                string.Equals(x.Name, g.Name, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                newGestures.Add(g);
            }
            else if (!existing.BuiltIn && !BuiltInGestures.IsBuiltIn(existing.Name) && !SamplesEqual(existing.Samples, g.Samples))
            {
                gestureConflicts.Add(new PatchGestureConflict(existing.Name, existing, g));
            }
        }

        // 2. Optional global bindings
        if (patch.Global is not null)
        {
            var seenGlobal = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in patch.Global.Gestures)
            {
                if (!seenGlobal.Add(b.Gesture))
                    continue;

                var existing = current.Global.Gestures.FirstOrDefault(x =>
                    string.Equals(x.Gesture, b.Gesture, StringComparison.OrdinalIgnoreCase));
                if (existing is not null)
                {
                    conflicts.Add(new PatchBindingConflict(
                        $"c{conflictIndex++}",
                        string.Empty,
                        IsGlobal: true,
                        existing.Gesture,
                        existing,
                        b));
                }
                else
                {
                    additions.Add(new PatchBindingAddition(string.Empty, IsGlobal: true, b));
                }
            }
        }

        // 3. Program groups
        foreach (var incomingApp in patch.Apps)
        {
            var matched = FindMatchingAppGroup(current.Apps, incomingApp);
            var targetName = matched?.Name ?? incomingApp.Name;
            var isNew = matched is null;
            appGroups.Add(new PatchAppGroupMatch(incomingApp, targetName, isNew));

            var seenInGroup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in incomingApp.Gestures)
            {
                if (!seenInGroup.Add(b.Gesture))
                    continue;

                var existing = matched?.Gestures.FirstOrDefault(x =>
                    string.Equals(x.Gesture, b.Gesture, StringComparison.OrdinalIgnoreCase));
                if (existing is not null)
                {
                    conflicts.Add(new PatchBindingConflict(
                        $"c{conflictIndex++}",
                        targetName,
                        IsGlobal: false,
                        existing.Gesture,
                        existing,
                        b));
                }
                else
                {
                    additions.Add(new PatchBindingAddition(targetName, IsGlobal: false, b));
                }
            }
        }

        var externalCommands = ExternalCommandAudit.List(ToValidationConfig(patch));

        return new PatchMergePlan(
            patch,
            appGroups,
            additions,
            conflicts,
            newGestures,
            gestureConflicts,
            externalCommands);
    }

    /// <summary>
    /// Applies a <see cref="PatchMergePlan"/> to a deep clone of <paramref name="current"/>.
    /// Never modifies <see cref="GestrelConfig.Settings"/>, <see cref="GestrelConfig.DisabledApps"/>,
    /// or unrelated program groups (FR-46).
    /// </summary>
    public static GestrelConfig ApplyMerge(
        GestrelConfig current,
        PatchMergePlan plan,
        Func<PatchBindingConflict, bool> overwriteBinding,
        Func<PatchGestureConflict, bool>? overwriteGesture = null)
    {
        var merged = ConfigSerializer.Clone(current);

        // 1. Apply custom gestures
        foreach (var g in plan.NewGestures)
        {
            merged.Gestures.Add(CloneGesture(g));
        }

        foreach (var gc in plan.GestureConflicts)
        {
            if (overwriteGesture is null || !overwriteGesture(gc))
                continue;

            var target = merged.Gestures.FirstOrDefault(x =>
                string.Equals(x.Name, gc.GestureName, StringComparison.OrdinalIgnoreCase));
            if (target is not null && !target.BuiltIn)
            {
                target.Samples = gc.Incoming.Samples.Select(s => (double[])s.Clone()).ToList();
                target.Kind = gc.Incoming.Kind;
            }
        }

        // 2. Ensure new program groups exist (bindings will be populated via Additions)
        foreach (var groupMatch in plan.AppGroups)
        {
            if (!groupMatch.IsNewGroup)
                continue;

            if (merged.Apps.Any(a => string.Equals(a.Name, groupMatch.TargetGroupName, StringComparison.OrdinalIgnoreCase)))
                continue;

            merged.Apps.Add(new AppRule
            {
                Name = groupMatch.Incoming.Name,
                Match = CloneMatch(groupMatch.Incoming.Match),
                InheritGlobal = groupMatch.Incoming.InheritGlobal,
                Gestures = new List<GestureBinding>(),
            });
        }

        // 3. Apply non-conflicting additions
        foreach (var add in plan.Additions)
        {
            var binding = CloneBinding(add.Binding);
            if (add.IsGlobal)
            {
                merged.Global.Gestures.Add(binding);
            }
            else
            {
                var target = merged.Apps.FirstOrDefault(a =>
                    string.Equals(a.Name, add.TargetGroupName, StringComparison.OrdinalIgnoreCase));
                target?.Gestures.Add(binding);
            }
        }

        // 4. Apply resolved conflicts
        foreach (var conflict in plan.Conflicts)
        {
            if (!overwriteBinding(conflict))
                continue;

            var list = conflict.IsGlobal
                ? merged.Global.Gestures
                : merged.Apps.FirstOrDefault(a =>
                    string.Equals(a.Name, conflict.TargetGroupName, StringComparison.OrdinalIgnoreCase))?.Gestures;
            if (list is null)
                continue;

            var idx = list.FindIndex(b => string.Equals(b.Gesture, conflict.GestureName, StringComparison.OrdinalIgnoreCase));
            var replacement = CloneBinding(conflict.Incoming);
            if (idx >= 0)
                list[idx] = replacement;
            else
                list.Add(replacement);
        }

        DefaultConfig.EnsureBuiltInGestures(merged);
        return merged;
    }

    private static AppRule? FindMatchingAppGroup(List<AppRule> existingApps, AppRule incoming)
    {
        // Priority 1: equivalent AppMatch rule
        foreach (var app in existingApps)
        {
            if (MatchesEquivalent(app.Match, incoming.Match))
                return app;
        }

        // Priority 2: case-insensitive group name
        foreach (var app in existingApps)
        {
            if (string.Equals(app.Name, incoming.Name, StringComparison.OrdinalIgnoreCase))
                return app;
        }

        return null;
    }

    private static bool MatchesEquivalent(AppMatch a, AppMatch b)
    {
        return a.Fuzzy == b.Fuzzy
            && NormalizePipeList(a.Process) == NormalizePipeList(b.Process)
            && NormalizeField(a.Path) == NormalizeField(b.Path)
            && NormalizeField(a.WindowClass) == NormalizeField(b.WindowClass)
            && NormalizeField(a.Title) == NormalizeField(b.Title)
            && NormalizeField(a.TitleRegex) == NormalizeField(b.TitleRegex);
    }

    private static string NormalizeField(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToLowerInvariant();

    private static string NormalizePipeList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var parts = value
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(p => p, StringComparer.Ordinal);
        return string.Join('|', parts);
    }

    private static bool SamplesEqual(List<double[]> a, List<double[]> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].Length != b[i].Length) return false;
            for (var j = 0; j < a[i].Length; j++)
            {
                if (Math.Abs(a[i][j] - b[i][j]) > 1e-6)
                    return false;
            }
        }

        return true;
    }

    private static GestrelConfig ToValidationConfig(ConfigPatch patch)
    {
        return new GestrelConfig
        {
            Schema = patch.Schema,
            Version = patch.Version,
            Gestures = patch.Gestures,
            Global = patch.Global ?? new BindingGroup(),
            Apps = patch.Apps,
        };
    }

    private static GestureDefinition CloneGesture(GestureDefinition g) => new()
    {
        Name = g.Name,
        BuiltIn = false,
        Kind = g.Kind,
        Samples = g.Samples.Select(s => (double[])s.Clone()).ToList(),
    };

    private static AppMatch CloneMatch(AppMatch m) => new()
    {
        Process = m.Process,
        Path = m.Path,
        WindowClass = m.WindowClass,
        Title = m.Title,
        TitleRegex = m.TitleRegex,
        Fuzzy = m.Fuzzy,
    };

    private static GestureBinding CloneBinding(GestureBinding b)
    {
        var json = JsonSerializer.Serialize(
            new ConfigPatch
            {
                Apps = [new AppRule { Name = "_", Match = new AppMatch { Process = "_" }, Gestures = [b] }],
            },
            PatchInfo);
        var roundTrip = JsonSerializer.Deserialize(json, PatchInfo)!;
        return roundTrip.Apps[0].Gestures[0];
    }
}
