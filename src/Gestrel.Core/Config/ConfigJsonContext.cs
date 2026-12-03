using System.Text.Json;
using System.Text.Json.Serialization;
using Gestrel.Core.Recognition;

namespace Gestrel.Core.Config;

/// <summary>Enum ↔ camelCase string without reflection (Native AOT, ADR 0003).</summary>
public sealed class CamelCaseEnumConverter<TEnum>() : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    where TEnum : struct, Enum;

/// <summary>
/// Source-generated serialisation metadata for the configuration format and learning IPC messages,
/// so the daemon can be compiled with Native AOT (no runtime reflection).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    AllowOutOfOrderMetadataProperties = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(GestrelConfig))]
[JsonSerializable(typeof(ConfigPatch))]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(LearnStrokeMessage))]
internal sealed partial class ConfigJsonContext : JsonSerializerContext;
