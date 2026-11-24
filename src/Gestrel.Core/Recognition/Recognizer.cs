using Gestrel.Core.Geometry;

namespace Gestrel.Core.Recognition;

/// <summary>Tunable recognizer parameters (FR-10, FR-11). Defaults come from the corpus evaluation.</summary>
public sealed record RecognizerOptions
{
    /// <summary>Minimum cosine similarity for a match to be accepted.</summary>
    public double MinScore { get; init; } = 0.88;

    /// <summary>
    /// Maximum rotation (degrees) the matcher may apply (FR-10). Bounded to ±10° so cardinal
    /// lines (0°/90°) and 45° diagonals (/ Up, \ Down, ...) stay cleanly separated while still
    /// tolerating natural hand tilt.
    /// </summary>
    public double RotationToleranceDegrees { get; init; } = 10;

    /// <summary>Best match must beat the best different gesture by this much, otherwise reject as ambiguous.</summary>
    public double MinMargin { get; init; } = 0.02;

    /// <summary>Similarity at or above which two gestures are reported as conflicting (FR-13).</summary>
    public double ConflictScore { get; init; } = 0.85;

    /// <summary>Weight of the position (shape) term versus the tangent-direction term (tuned on the corpus).</summary>
    public double ShapeWeight { get; init; } = 0.4;

    public static RecognizerOptions Default { get; } = new();
}

/// <summary>A precomputed template: one sample of one gesture.</summary>
public sealed record GestureTemplate(string Name, StrokeFeatures Features)
{
    public GestureTemplate(string name, IReadOnlyList<Point2> stroke)
        : this(name, StrokeFeatures.From(stroke))
    {
    }
}

/// <summary>
/// Features of one stroke: the Protractor position vector (shape) and a vector of unit tangent
/// directions (drawing direction along the path). Lines and L shapes with a short leg look alike
/// by position but differ clearly by direction; scribbles fail on direction too.
/// </summary>
public sealed class StrokeFeatures
{
    public const int DirectionCount = 24;

    private StrokeFeatures(double[] positions, double[] directions)
    {
        Positions = positions;
        Directions = directions;
    }

    public double[] Positions { get; }

    public double[] Directions { get; }

    public static StrokeFeatures From(IReadOnlyList<Point2> stroke)
    {
        var pos = StrokeMath.Vectorize(stroke);
        var pts = StrokeMath.Resample(stroke, DirectionCount + 1);
        var dir = new double[DirectionCount * 2];
        for (var i = 0; i < DirectionCount; i++)
        {
            var dx = pts[i + 1].X - pts[i].X;
            var dy = pts[i + 1].Y - pts[i].Y;
            var len = Math.Sqrt((dx * dx) + (dy * dy));
            if (len > double.Epsilon)
            {
                dir[2 * i] = dx / len;
                dir[(2 * i) + 1] = dy / len;
            }
        }

        return new StrokeFeatures(pos, dir);
    }
}

/// <summary>Result of a recognition attempt.</summary>
public readonly record struct RecognitionResult(
    string? Name,
    double Score,
    string? RunnerUp,
    double RunnerUpScore,
    bool Accepted)
{
    public static RecognitionResult None { get; } = new(null, 0, null, 0, false);
}

/// <summary>
/// Template matcher in the Protractor family (Li, 2010) with a bounded rotation search, plus a
/// tangent-direction term. Score = w·shape + (1−w)·direction, both cosine similarities under the
/// same clamped rotation. Each gesture may have many samples; its score is its best sample's.
/// Thread-safe: instances are immutable after construction.
/// </summary>
public sealed class Recognizer
{
    private readonly GestureTemplate[] _templates;
    private readonly double _maxAngle;

    public Recognizer(IEnumerable<GestureTemplate> templates, RecognizerOptions? options = null)
    {
        Options = options ?? RecognizerOptions.Default;
        _templates = templates.ToArray();
        _maxAngle = Options.RotationToleranceDegrees * Math.PI / 180.0;
    }

    public RecognizerOptions Options { get; }

    public IReadOnlyList<GestureTemplate> Templates => _templates;

    public static Recognizer FromSamples(
        IEnumerable<(string Name, IEnumerable<IReadOnlyList<Point2>> Samples)> gestures,
        RecognizerOptions? options = null)
    {
        var list = new List<GestureTemplate>();
        foreach (var (name, samples) in gestures)
        {
            foreach (var s in samples)
            {
                if (s.Count >= 2) list.Add(new GestureTemplate(name, s));
            }
        }

        return new Recognizer(list, options);
    }

    /// <summary>
    /// Cosine similarity of two unit vectors after the best rotation within ±tolerance.
    /// Closed form: maximise a·cosθ + b·sinθ, which is unimodal, so clamping θ is optimal.
    /// </summary>
    public double Similarity(StrokeFeatures f1, StrokeFeatures f2)
    {
        var (a, b) = Correlate(f1.Positions, f2.Positions);
        var angle = Math.Atan2(b, a);
        if (angle > _maxAngle) angle = _maxAngle;
        else if (angle < -_maxAngle) angle = -_maxAngle;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var shape = Math.Clamp((a * cos) + (b * sin), -1.0, 1.0);

        // Same rotation applied to the tangent directions; mean cosine of the angle between them.
        var (da, db) = Correlate(f1.Directions, f2.Directions);
        var direction = Math.Clamp(((da * cos) + (db * sin)) / StrokeFeatures.DirectionCount, -1.0, 1.0);
        return (Options.ShapeWeight * shape) + ((1 - Options.ShapeWeight) * direction);
    }

    private static (double A, double B) Correlate(double[] v1, double[] v2)
    {
        double a = 0, b = 0;
        var len = Math.Min(v1.Length, v2.Length);
        for (var i = 0; i + 1 < len; i += 2)
        {
            a += (v1[i] * v2[i]) + (v1[i + 1] * v2[i + 1]);
            b += (v1[i] * v2[i + 1]) - (v1[i + 1] * v2[i]);
        }

        return (a, b);
    }

    public RecognitionResult Recognize(IReadOnlyList<Point2> stroke)
    {
        if (stroke.Count < 2 || _templates.Length == 0) return RecognitionResult.None;
        return Recognize(StrokeFeatures.From(stroke));
    }

    public RecognitionResult Recognize(StrokeFeatures vector)
    {
        string? best = null, second = null;
        double bestScore = double.MinValue, secondScore = double.MinValue;
        foreach (var t in _templates)
        {
            var s = Similarity(vector, t.Features);
            if (s > bestScore)
            {
                if (best is not null && !string.Equals(best, t.Name, StringComparison.Ordinal))
                {
                    second = best;
                    secondScore = bestScore;
                }

                best = t.Name;
                bestScore = s;
            }
            else if (s > secondScore && !string.Equals(best, t.Name, StringComparison.Ordinal))
            {
                second = t.Name;
                secondScore = s;
            }
        }

        if (best is null) return RecognitionResult.None;
        if (second is null) secondScore = 0;
        var accepted = bestScore >= Options.MinScore && bestScore - secondScore >= Options.MinMargin;
        return new RecognitionResult(best, bestScore, second, secondScore, accepted);
    }

    /// <summary>Best similarity between <paramref name="vector"/> and any sample of each gesture.</summary>
    public Dictionary<string, double> ScoresByGesture(StrokeFeatures vector)
    {
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var t in _templates)
        {
            var s = Similarity(vector, t.Features);
            if (!map.TryGetValue(t.Name, out var cur) || s > cur) map[t.Name] = s;
        }

        return map;
    }

    /// <summary>Top <paramref name="count"/> candidate gestures sorted by descending similarity (FR-14).</summary>
    public List<LearnCandidate> TopCandidates(IReadOnlyList<Point2> stroke, int count = 3)
    {
        if (stroke.Count < 2 || _templates.Length == 0 || count <= 0) return [];
        return ScoresByGesture(StrokeFeatures.From(stroke))
            .OrderByDescending(kv => kv.Value)
            .Take(count)
            .Select(kv => new LearnCandidate { Name = kv.Key, Score = kv.Value })
            .ToList();
    }
}
