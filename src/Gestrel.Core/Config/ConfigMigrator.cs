using System.Text.Json.Nodes;
using Gestrel.Core.Recognition;

namespace Gestrel.Core.Config;

/// <summary>
/// Upgrades older config documents to the current version (v2).
/// - Version 0: prototype format ({ triggerButton, gestures: map, bindings: map }).
/// - Version 1: 0.9.x format (included hotkeys, trigger.modifiers, app.disabled).
/// </summary>
public static class ConfigMigrator
{
    public static JsonObject Migrate(JsonObject source, int fromVersion)
    {
        var doc = (JsonObject)source.DeepClone();
        if (fromVersion <= 0) doc = V0ToV1(doc);
        if (fromVersion <= 1) doc = V1ToV2(doc);
        return doc;
    }

    private static JsonObject V0ToV1(JsonObject v0)
    {
        var v1 = new JsonObject { ["version"] = 1 };
        var settings = new JsonObject();
        if (v0["triggerButton"] is JsonValue tb && tb.TryGetValue<string>(out var button))
            settings["trigger"] = new JsonObject { ["button"] = button.ToLowerInvariant() };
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

        v1["global"] = new JsonObject { ["gestures"] = bindings };
        v1["apps"] = new JsonArray();
        return v1;
    }

    private static JsonObject V1ToV2(JsonObject v1)
    {
        var v2 = (JsonObject)v1.DeepClone();
        v2["version"] = GestrelConfig.CurrentVersion;
        if (v2["$schema"] is not null)
            v2["$schema"] = "https://raw.githubusercontent.com/yataome1/gestrel/main/schemas/config.v2.schema.json";

        if (v2["settings"] is JsonObject settings)
        {
            settings.Remove("hotkeysEnabled");
            settings.Remove("pauseHotkey");
            if (settings["trigger"] is JsonObject trigger)
                trigger.Remove("modifiers");
            settings["bypassKey"] ??= "ctrl";
            if (settings["recognition"] is JsonObject rec &&
                rec["rotationToleranceDegrees"] is JsonValue rv &&
                rv.TryGetValue<double>(out var deg) &&
                Math.Abs(deg - 20.0) < 0.01)
            {
                rec["rotationToleranceDegrees"] = 10;
            }
        }

        if (v2["global"] is JsonObject global)
            global.Remove("hotkeys");

        if (v2["gestures"] is JsonArray gestures)
        {
            foreach (var node in gestures)
            {
                if (node is JsonObject g && g["name"] is JsonValue nv && nv.TryGetValue<string>(out var name) && BuiltInGestures.IsBuiltIn(name))
                    g["builtIn"] = true;
            }
        }

        var disabledApps = v2["disabledApps"] as JsonArray ?? new JsonArray();
        if (v2["apps"] is JsonArray apps)
        {
            var kept = new JsonArray();
            foreach (var node in apps)
            {
                if (node is not JsonObject app) continue;
                app.Remove("hotkeys");
                var isDisabled = app["disabled"] is JsonValue dv && dv.TryGetValue<bool>(out var d) && d;
                app.Remove("disabled");
                if (isDisabled && app["match"] is JsonObject match)
                {
                    ConvertDisabledMatch(match, disabledApps);
                    continue;
                }

                kept.Add(app.DeepClone());
            }

            v2["apps"] = kept;
        }

        v2["disabledApps"] = disabledApps;
        return v2;
    }

    private static void ConvertDisabledMatch(JsonObject match, JsonArray disabledApps)
    {
        if (match["process"] is JsonValue pv && pv.TryGetValue<string>(out var proc) && !string.IsNullOrWhiteSpace(proc))
        {
            foreach (var token in proc.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                disabledApps.Add((JsonNode)new JsonObject { ["target"] = "process", ["pattern"] = token });
            return;
        }

        if (match["windowClass"] is JsonValue cv && cv.TryGetValue<string>(out var cls) && !string.IsNullOrWhiteSpace(cls))
        {
            disabledApps.Add((JsonNode)new JsonObject { ["target"] = "windowClass", ["pattern"] = cls });
            return;
        }

        if (match["title"] is JsonValue tv && tv.TryGetValue<string>(out var title) && !string.IsNullOrWhiteSpace(title))
        {
            disabledApps.Add((JsonNode)new JsonObject { ["target"] = "windowTitle", ["pattern"] = title });
            return;
        }

        if (match["path"] is JsonValue pathV && pathV.TryGetValue<string>(out var path) && !string.IsNullOrWhiteSpace(path))
        {
            disabledApps.Add((JsonNode)new JsonObject { ["target"] = "process", ["pattern"] = Path.GetFileName(path) });
        }
    }
}
