using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Input;
using Gestrel.Core.Recognition;
using Gestrel.Core.Rules;

namespace Gestrel.Core.Engine;

/// <summary>Everything the engine derives from one configuration snapshot. Immutable.</summary>
public sealed class EngineConfig
{
    public required Recognizer Recognizer { get; init; }

    public required RuleSet Rules { get; init; }

    public required InputSettings Input { get; init; }

    public bool TrailEnabled { get; init; } = true;

    public bool HintsEnabled { get; init; } = true;

    public bool NotifyUnrecognized { get; init; }

    public bool DisableInFullscreen { get; init; } = true;

    public static EngineConfig From(GestrelConfig c)
    {
        var options = new RecognizerOptions
        {
            MinScore = c.Settings.Recognition.MinScore,
            RotationToleranceDegrees = c.Settings.Recognition.RotationToleranceDegrees,
        };
        var recognizer = Recognizer.FromSamples(
            c.Gestures
                .Where(g => g.Kind == GestureKind.Stroke && g.Samples.Count > 0)
                .Select(g => (g.Name, g.Samples.Select(s => (IReadOnlyList<Point2>)StrokeMath.FromFlat(s)))),
            options);
        var rockerLeftEnabled = c.Global.Gestures.Any(b => b.Gesture == BuiltInGestures.RockerLeftName)
                                || c.Apps.Any(a => a.Gestures.Any(b => b.Gesture == BuiltInGestures.RockerLeftName));
        return new EngineConfig
        {
            Recognizer = recognizer,
            Rules = RuleSet.Compile(c),
            Input = new InputSettings
            {
                TriggerButton = c.Settings.Trigger.Button,
                BypassModifier = c.Settings.BypassKey.ToModifiers(),
                MoveThresholdDip = c.Settings.MoveThresholdDip,
                HoldTimeoutMs = c.Settings.HoldTimeoutMs,
                RockerLeftEnabled = rockerLeftEnabled,
            },
            TrailEnabled = c.Settings.Trail.Enabled,
            HintsEnabled = c.Settings.Hints.Enabled,
            NotifyUnrecognized = c.Settings.NotifyUnrecognized,
            DisableInFullscreen = c.Settings.DisableInFullscreen,
        };
    }
}
