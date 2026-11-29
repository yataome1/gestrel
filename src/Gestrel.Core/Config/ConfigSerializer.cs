using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Gestrel.Core.Config;

public sealed record ConfigIssue(string Message, bool IsError = true, long? Line = null, string? Path = null)
{
    public override string ToString()
    {
        var where = Line is not null ? $"line {Line}" : Path;
        return where is null ? Message : $"{where}: {Message}";
    }
}

public sealed class ConfigLoadResult
{
    public GestrelConfig? Config { get; init; }

    public List<ConfigIssue> Issues { get; } = new();

    public int SourceVersion { get; init; } = GestrelConfig.CurrentVersion;

    public bool Migrated => SourceVersion != GestrelConfig.CurrentVersion;

    public bool Success => Config is not null && !Issues.Any(i => i.IsError);

    public IEnumerable<ConfigIssue> Errors => Issues.Where(i => i.IsError);

    public IEnumerable<ConfigIssue> Warnings => Issues.Where(i => !i.IsError);
}

/// <summary>JSON (de)serialisation of <see cref="GestrelConfig"/> with migration and validation (FR-40).</summary>
public static class ConfigSerializer
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions(ConfigJsonContext.Default.Options)
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            TypeInfoResolver = ConfigJsonContext.Default,
        };
        o.MakeReadOnly();
        return o;
    }

    private static readonly JsonSerializerOptions s_compactOptions = CreateCompactOptions();

    private static JsonSerializerOptions CreateCompactOptions()
    {
        var o = new JsonSerializerOptions(ConfigJsonContext.Default.Options)
        {
            WriteIndented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            TypeInfoResolver = ConfigJsonContext.Default,
        };
        o.MakeReadOnly();
        return o;
    }

    private static JsonTypeInfo<GestrelConfig> ConfigInfo => (JsonTypeInfo<GestrelConfig>)Options.GetTypeInfo(typeof(GestrelConfig));

    private static JsonTypeInfo<Recognition.LearnStrokeMessage> LearnInfo => (JsonTypeInfo<Recognition.LearnStrokeMessage>)s_compactOptions.GetTypeInfo(typeof(Recognition.LearnStrokeMessage));

    internal static JsonTypeInfo<T> Info<T>() => (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));

    /// <summary>
    /// Serializes the configuration to JSON. Built-in system gestures are omitted from disk/export
    /// because <see cref="DefaultConfig.EnsureBuiltInGestures"/> re-hydrates them on load/import,
    /// keeping config.json and exported files compact and human-readable.
    /// </summary>
    public static string Serialize(GestrelConfig config)
    {
        var dto = new GestrelConfig
        {
            Schema = config.Schema,
            Version = config.Version,
            Settings = config.Settings,
            Gestures = config.Gestures
                .Where(g => !g.BuiltIn && !Recognition.BuiltInGestures.IsBuiltIn(g.Name))
                .ToList(),
            Global = config.Global,
            Apps = config.Apps,
            DisabledApps = config.DisabledApps,
        };
        return JsonSerializer.Serialize(dto, ConfigInfo);
    }

    public static GestrelConfig Clone(GestrelConfig config)
    {
        var clone = JsonSerializer.Deserialize(Serialize(config), ConfigInfo)!;
        DefaultConfig.EnsureBuiltInGestures(clone);
        return clone;
    }

    public static string SerializeLearnMessage(Recognition.LearnStrokeMessage msg) => JsonSerializer.Serialize(msg, LearnInfo);

    public static Recognition.LearnStrokeMessage? DeserializeLearnMessage(string line) => JsonSerializer.Deserialize(line, LearnInfo);

    /// <summary>
    /// Parses, migrates and validates. Syntax and type errors carry 1-based line numbers.
    /// Never throws for bad input.
    /// </summary>
    public static ConfigLoadResult Parse(string json)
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
            return Fail(ex);
        }

        if (root is not JsonObject obj)
        {
            var r = new ConfigLoadResult();
            r.Issues.Add(new ConfigIssue("The root must be a JSON object.", Line: 1));
            return r;
        }

        var version = obj["version"] is JsonValue v && v.TryGetValue<int>(out var ver) ? ver : 0;
        if (version > GestrelConfig.CurrentVersion)
        {
            var r = new ConfigLoadResult();
            r.Issues.Add(new ConfigIssue($"Config version {version} is newer than this Gestrel supports ({GestrelConfig.CurrentVersion}).", Path: "version"));
            return r;
        }

        GestrelConfig? config;
        try
        {
            if (version == GestrelConfig.CurrentVersion)
            {
                // Deserialize from text so type errors keep their line numbers.
                config = JsonSerializer.Deserialize(json, ConfigInfo);
            }
            else
            {
                var migrated = ConfigMigrator.Migrate(obj, version);
                config = migrated.Deserialize(ConfigInfo);
            }
        }
        catch (JsonException ex)
        {
            return Fail(ex, version);
        }
        catch (NotSupportedException ex)
        {
            var r = new ConfigLoadResult { SourceVersion = version };
            r.Issues.Add(new ConfigIssue(ex.Message));
            return r;
        }

        if (config is null)
        {
            var r = new ConfigLoadResult { SourceVersion = version };
            r.Issues.Add(new ConfigIssue("Config is null."));
            return r;
        }

        var result = new ConfigLoadResult { Config = config, SourceVersion = version };
        result.Issues.AddRange(ConfigValidator.Validate(config));
        return result;
    }

    private static ConfigLoadResult Fail(JsonException ex, int version = GestrelConfig.CurrentVersion)
    {
        var r = new ConfigLoadResult { SourceVersion = version };
        var line = ex.LineNumber is { } l ? l + 1 : (long?)null;
        var msg = ex.Message;
        var cut = msg.IndexOf(" Path:", StringComparison.Ordinal);
        if (cut > 0) msg = msg[..cut];
        r.Issues.Add(new ConfigIssue(msg, true, line, ex.Path));
        return r;
    }
}
