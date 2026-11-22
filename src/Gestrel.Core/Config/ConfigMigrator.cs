using System.Text.Json.Nodes;

namespace Gestrel.Core.Config;

/// <summary>
/// Upgrades older config documents to the current version. Version 0 is the pre-release
/// development format used by the prototype:
/// <code>
/// { "triggerButton": "right",
///   "gestures": { "Name": [[x0,y0,x1,y1,...], ...] },
///   "bindings": { "Name": "Ctrl+W" } }
/// </code>
/// </summary>
public static class ConfigMigrator
{
    public static JsonObject Migrate(JsonObject source, int fromVersion)
    {
        var doc = (JsonObject)source.DeepClone();
        if (fromVersion <= 0) doc = V0ToV1(doc);
        return doc;
    }

    private static JsonObject V0ToV1(JsonObject v0)
    {
        var v1 = new JsonObject { ["version"] = 1 };
        var settings = new JsonObject();
        if (v0["triggerButton"] is JsonValue tb && tb.TryGetValue<string>(out var button))
            settings["trigger"] = new JsonObject { ["button"] = button.ToLowerInvariant(), ["modifiers"] = new JsonArray() };
        v1["settings"] = settings;

        var gestures = new JsonArray();
        if (v0["gestures"] is JsonObject g)
        {
            foreach (var (name, samples) in g)
            {
                gestures.Add((JsonNode)new JsonObject { ["name"] = name, ["samples"] = samples?.DeepClone() ?? new JsonArray() });
            }
        }
        else if (v0["gestures"] is JsonArray already)
        {
            gestures = (JsonArray)already.DeepClone();
        }

        v1["gestures"] = gestures;

        var bindings = new JsonArray();
        if (v0["bindings"] is JsonObject b)
        {
            foreach (var (gesture, keys) in b)
            {
                if (keys is not JsonValue kv || !kv.TryGetValue<string>(out var k)) continue;
                bindings.Add((JsonNode)new JsonObject
                {
                    ["gesture"] = gesture,
                    ["actions"] = new JsonArray(new JsonObject { ["type"] = "keys", ["keys"] = k }),
                });
            }
        }

        v1["global"] = new JsonObject { ["gestures"] = bindings, ["hotkeys"] = new JsonArray() };
        v1["apps"] = new JsonArray();
        return v1;
    }
}
