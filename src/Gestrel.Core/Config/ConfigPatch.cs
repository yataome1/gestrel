using System.Text.Json.Serialization;

namespace Gestrel.Core.Config;

/// <summary>
/// Incremental configuration rule pack (FR-45, FR-46).
/// Contains only selected program groups, optional global bindings, and custom gestures referenced by them.
/// Never carries <see cref="AppSettings"/> or <see cref="DisabledAppRule"/>.
/// </summary>
public sealed class ConfigPatch
{
    public const string PatchKind = "patch";

    [JsonPropertyName("$schema")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Schema { get; set; } = "https://raw.githubusercontent.com/yataome1/gestrel/main/schemas/config.v2.schema.json";

    public int Version { get; set; } = GestrelConfig.CurrentVersion;

    public string Kind { get; set; } = PatchKind;

    /// <summary>Custom gestures referenced by bindings in this patch (built-in gestures are omitted).</summary>
    public List<GestureDefinition> Gestures { get; set; } = new();

    /// <summary>Optional global bindings; omitted when the exporter did not include global rules.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BindingGroup? Global { get; set; }

    /// <summary>Selected program groups included in this patch.</summary>
    public List<AppRule> Apps { get; set; } = new();
}
