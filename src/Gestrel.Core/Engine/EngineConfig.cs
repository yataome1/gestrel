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

    public bool NotifyUnrecognized { get; init; } = true;

    public bool DisableInFullscreen { get; init; } = true;

    public static EngineConfig From(GestrelConfig c)
    {
        var options = new RecognizerOptions
        {
            MinScore = c.Settings.Recognition.MinScore,
            RotationToleranceDegrees = c.Settings.Recognition.RotationToleranceDegrees,
        };
        var recognizer = Recognizer.FromSamples(
            c.Gestures.Select(g => (g.Name, g.Samples.Select(s => (IReadOnlyList<Point2>)StrokeMath.FromFlat(s)))),
            options);
        return new EngineConfig
        {
            Recognizer = recognizer,
            Rules = RuleSet.Compile(c),
            Input = new InputSettings
            {
                TriggerButton = c.Settings.Trigger.Button,
                TriggerModifiers = c.Settings.Trigger.ModifierFlags(),
                MoveThresholdDip = c.Settings.MoveThresholdDip,
                HoldTimeoutMs = c.Settings.HoldTimeoutMs,
            },
            TrailEnabled = c.Settings.Trail.Enabled,
            HintsEnabled = c.Settings.Hints.Enabled,
            NotifyUnrecognized = c.Settings.NotifyUnrecognized,
            DisableInFullscreen = c.Settings.DisableInFullscreen,
        };
    }
}
