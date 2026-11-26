using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Input;

namespace Gestrel.Core.Recognition;

public enum GestureCategory
{
    Custom = 0,
    Rocker = 1,
    Direction = 2,
    Bend = 3,
    Symbol = 4,
}

/// <summary>
/// FR-15: non-deletable system gesture library inspired by the StrokeIt Wiki
/// (https://tcbmi.com/strokeit/wiki/). Curated high-distinction single-stroke gestures:
/// cardinals, diagonals, L-corners, back-and-forth, circles/arcs, and single-stroke letters/symbols,
/// plus 6 built-in Right + mouse button / wheel chord gestures (FR-07).
/// All shapes are generated geometrically in screen coordinates (y grows downward) and verified
/// pairwise conflict-free by tests and corpus evaluation.
/// </summary>
public static class BuiltInGestures
{
    public const string RockerLeftName = "Right+Left";
    public const string RockerMiddleName = "Right+Middle";
    public const string RockerX1Name = "Right+X1";
    public const string RockerX2Name = "Right+X2";
    public const string RockerWheelUpName = "Right+WheelUp";
    public const string RockerWheelDownName = "Right+WheelDown";

    public static IReadOnlyList<string> RockerNames { get; } =
    [
        RockerLeftName,
        RockerMiddleName,
        RockerX1Name,
        RockerX2Name,
        RockerWheelUpName,
        RockerWheelDownName,
    ];

    private static readonly Lazy<IReadOnlyList<(string Name, IReadOnlyList<Point2[]> Samples)>> s_all = new(Build);
    private static readonly Lazy<Dictionary<string, IReadOnlyList<Point2[]>>> s_byName = new(() =>
        s_all.Value.ToDictionary(g => g.Name, g => g.Samples, StringComparer.Ordinal));
    private static readonly Lazy<Dictionary<string, int>> s_displayRank = new(BuildDisplayRank);

    public static IReadOnlyList<(string Name, IReadOnlyList<Point2[]> Samples)> Create() => s_all.Value;

    public static bool IsBuiltIn(string name) =>
        s_byName.Value.ContainsKey(name) || TryParseRocker(name, out _);

    public static bool TryParseRocker(string? name, out RockerKind kind)
    {
        kind = name switch
        {
            RockerLeftName => RockerKind.Left,
            RockerMiddleName => RockerKind.Middle,
            RockerX1Name => RockerKind.X1,
            RockerX2Name => RockerKind.X2,
            RockerWheelUpName => RockerKind.WheelUp,
            RockerWheelDownName => RockerKind.WheelDown,
            _ => RockerKind.None,
        };
        return kind != RockerKind.None;
    }

    public static string RockerName(RockerKind kind) => kind switch
    {
        RockerKind.Middle => RockerMiddleName,
        RockerKind.X1 => RockerX1Name,
        RockerKind.X2 => RockerX2Name,
        RockerWheelUp => RockerWheelUpName,
        RockerWheelDown => RockerWheelDownName,
        _ => RockerLeftName,
    };

    public static RockerMask RockerMaskOf(string? name) => name switch
    {
        RockerLeftName => RockerMask.Left,
        RockerMiddleName => RockerMask.Middle,
        RockerX1Name => RockerMask.X1,
        RockerX2Name => RockerMask.X2,
        RockerWheelUpName => RockerMask.WheelUp,
        RockerWheelDownName => RockerMask.WheelDown,
        _ => RockerMask.None,
    };

    public static GestureCategory CategoryOf(GestureDefinition g)
    {
        if (!g.BuiltIn) return GestureCategory.Custom;
        if (g.Kind == GestureKind.Rocker || TryParseRocker(g.Name, out _)) return GestureCategory.Rocker;
        if (!s_displayRank.Value.TryGetValue(g.Name, out var rank)) return GestureCategory.Symbol;
        var strokeIndex = rank - RockerNames.Count;
        if (strokeIndex < 8) return GestureCategory.Direction;
        if (strokeIndex < 20) return GestureCategory.Bend;
        return GestureCategory.Symbol;
    }

    public static int CompareForDisplay(GestureDefinition a, GestureDefinition b)
    {
        if (a.BuiltIn != b.BuiltIn)
            return a.BuiltIn ? 1 : -1; // Custom gestures always come first.

        if (!a.BuiltIn)
        {
            var cmp = StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
            return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Name, b.Name);
        }

        var ra = s_displayRank.Value.GetValueOrDefault(a.Name, int.MaxValue);
        var rb = s_displayRank.Value.GetValueOrDefault(b.Name, int.MaxValue);
        return ra != rb ? ra.CompareTo(rb) : StringComparer.Ordinal.Compare(a.Name, b.Name);
    }

    public static List<GestureDefinition> OrderForDisplay(IEnumerable<GestureDefinition> gestures)
    {
        var list = gestures.ToList();
        list.Sort(CompareForDisplay);
        return list;
    }

    public static IReadOnlyList<double[]>? DefaultNormalizedSamples(string name) =>
        s_byName.Value.TryGetValue(name, out var samples)
            ? samples.Select(s => StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(s))).ToList()
            : null;

    private const RockerKind RockerWheelUp = RockerKind.WheelUp;
    private const RockerKind RockerWheelDown = RockerKind.WheelDown;

    private static Dictionary<string, int> BuildDisplayRank()
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        var rank = 0;
        foreach (var r in RockerNames) d[r] = rank++;
        foreach (var (name, _) in s_all.Value) d[name] = rank++;
        return d;
    }

    private static IReadOnlyList<(string Name, IReadOnlyList<Point2[]> Samples)> Build()
    {
        var d = Math.Sqrt(0.5);
        var list = new List<(string, IReadOnlyList<Point2[]>)>
        {
            // Group: 4 cardinal directions + 4 diagonals (8)
            ("Up", Lines(0, -1)),
            ("Down", Lines(0, 1)),
            ("Left", Lines(-1, 0)),
            ("Right", Lines(1, 0)),
            ("/ Up", Lines(d, -d)),
            ("/ Down", Lines(-d, d)),
            ("\\ Up", Lines(-d, -d)),
            ("\\ Down", Lines(d, d)),
        };

        // Group: 4 back-and-forth strokes + 8 L-shapes (12)
        list.Add(("Up-Down", BackAndForth(new(0, -1))));
        list.Add(("Down-Up", BackAndForth(new(0, 1))));
        list.Add(("Left-Right", BackAndForth(new(-1, 0))));
        list.Add(("Right-Left", BackAndForth(new(1, 0))));

        (string Name, Point2 A, Point2 B)[] ls =
        [
            ("Down-Right", new(0, 1), new(1, 0)),
            ("Down-Left", new(0, 1), new(-1, 0)),
            ("Up-Right", new(0, -1), new(1, 0)),
            ("Up-Left", new(0, -1), new(-1, 0)),
            ("Right-Down", new(1, 0), new(0, 1)),
            ("Right-Up", new(1, 0), new(0, -1)),
            ("Left-Down", new(-1, 0), new(0, 1)),
            ("Left-Up", new(-1, 0), new(0, -1)),
        ];
        foreach (var (name, a, b) in ls)
        {
            list.Add((name, [Poly(a * 1.0, b * 1.0), Poly(a * 1.0, b * 0.65), Poly(a * 0.65, b * 1.0)]));
        }

        // Group: 2 circles + alphabetical letters (A..Z) + 3 + ? (23)
        list.Add(("Circle-CW", [Circle(true, 1.0, 1.0, 1.0), Circle(true, 1.0, 0.78, 1.03), Circle(true, 0.78, 1.0, 0.96)]));
        list.Add(("Circle-CCW", [Circle(false, 1.0, 1.0, 1.0), Circle(false, 1.0, 0.78, 1.03), Circle(false, 0.78, 1.0, 0.96)]));
        list.Add(("A", [PolyPts((0, 96), (58, 0), (116, 96)), PolyPts((0, 100), (58, 0), (116, 100)), PolyPts((0, 92), (58, 0), (116, 92))]));
        list.Add(("A Reversed", [PolyPts((116, 96), (58, 0), (0, 96)), PolyPts((116, 100), (58, 0), (0, 100)), PolyPts((116, 92), (58, 0), (0, 92))]));
        list.Add(("B", [LetterB(1.0), LetterB(0.85), LetterB(1.12)]));
        list.Add(("C", [Arc(-45, -270, 1.0, 1.0), Arc(-50, -260, 0.85, 1.0), Arc(-40, -280, 1.0, 0.85)]));
        list.Add(("C Reversed", [Arc(225, 270, 1.0, 1.0), Arc(230, 260, 0.85, 1.0), Arc(220, 280, 1.0, 0.85)]));
        list.Add(("E", [Three(true, 1.0), Three(true, 0.85), Three(true, 1.12)]));
        list.Add(("G", [LetterG(1.0), LetterG(0.88), LetterG(1.12)]));
        list.Add(("H", [LetterH(1.0), LetterH(0.85), LetterH(1.15)]));
        list.Add(("M", [PolyPts((0, 100), (0, 0), (50, 65), (100, 0), (100, 100)), PolyPts((0, 100), (10, 0), (50, 75), (90, 0), (100, 100)), PolyPts((0, 95), (0, 0), (45, 60), (90, 0), (90, 95))]));
        list.Add(("N", [Poly(new(0, -1), new(0.8, 1), new(0, -1)), Poly(new(0, -1), new(0.6, 1), new(0, -1)), Poly(new(0, -0.9), new(1, 0.9), new(0, -0.9))]));
        list.Add(("N Reversed", [Poly(new(0, -1), new(-0.8, 1), new(0, -1)), Poly(new(0, -1), new(-0.6, 1), new(0, -1)), Poly(new(0, -0.9), new(-1, 0.9), new(0, -0.9))]));
        list.Add(("P", [LetterP(1.0), LetterP(0.85), LetterP(1.12)]));
        list.Add(("R", [LetterR(1.0), LetterR(0.85), LetterR(1.12)]));
        list.Add(("S", [SCurve(1.0), SCurve(0.85), SCurve(1.15)]));
        list.Add(("V", [PolyPts((0, 0), (58, 96), (116, 0)), PolyPts((0, 0), (58, 100), (116, 0)), PolyPts((0, 0), (58, 92), (116, 0))]));
        list.Add(("V Reversed", [PolyPts((116, 0), (58, 96), (0, 0)), PolyPts((116, 0), (58, 100), (0, 0)), PolyPts((116, 0), (58, 92), (0, 0))]));
        list.Add(("W", [PolyPts((0, 0), (20, 100), (50, 35), (80, 100), (100, 0)), PolyPts((0, 0), (25, 100), (50, 25), (75, 100), (100, 0)), PolyPts((0, 0), (15, 95), (45, 40), (75, 95), (90, 0))]));
        list.Add(("X", [PolyPts((0, 0), (90, 100), (90, 0), (0, 100)), PolyPts((0, 0), (80, 100), (80, 0), (0, 100)), PolyPts((0, 0), (100, 90), (100, 0), (0, 90))]));
        list.Add(("Z", [Poly(new(1, 0), new(-1, 1), new(1, 0)), Poly(new(1, 0), new(-1, 0.8), new(1, 0)), Poly(new(0.8, 0), new(-0.8, 1), new(0.8, 0))]));
        list.Add(("3", [Three(false, 1.0), Three(false, 0.85), Three(false, 1.12)]));
        list.Add(("?", [QuestionMark(1.0), QuestionMark(0.88), QuestionMark(1.12)]));

        return list;
    }

    private static Point2[][] Lines(double dx, double dy) =>
    [
        Poly(new Point2(dx, dy)),
        Bowed(dx, dy, 0.04),
        Bowed(dx, dy, -0.04),
    ];

    private static Point2[] Bowed(double dx, double dy, double bow)
    {
        var pts = new Point2[17];
        for (var i = 0; i < pts.Length; i++)
        {
            var t = i / (double)(pts.Length - 1);
            var off = Math.Sin(t * Math.PI) * bow;
            pts[i] = new Point2((dx * t * 100) + (-dy * off * 100), (dy * t * 100) + (dx * off * 100));
        }

        return pts;
    }

    private static Point2[][] BackAndForth(Point2 dir) =>
    [
        Poly(dir, dir * -1),
        Poly(dir, dir * -0.8),
        Poly(dir * 0.8, dir * -1),
    ];

    /// <summary>Polyline from the origin following relative legs (unit = 100 px), densely sampled.</summary>
    private static Point2[] Poly(params Point2[] legs)
    {
        var pts = new List<Point2> { new(0, 0) };
        var cur = new Point2(0, 0);
        foreach (var leg in legs)
        {
            var next = cur + (leg * 100);
            for (var i = 1; i <= 16; i++)
            {
                var t = i / 16.0;
                pts.Add(new Point2(cur.X + ((next.X - cur.X) * t), cur.Y + ((next.Y - cur.Y) * t)));
            }

            cur = next;
        }

        return pts.ToArray();
    }

    /// <summary>Polyline through absolute vertices, densely sampled along each segment.</summary>
    private static Point2[] PolyPts(params (double X, double Y)[] vertices)
    {
        var pts = new List<Point2> { new(vertices[0].X, vertices[0].Y) };
        for (var v = 1; v < vertices.Length; v++)
        {
            var (x0, y0) = vertices[v - 1];
            var (x1, y1) = vertices[v];
            for (var i = 1; i <= 16; i++)
            {
                var t = i / 16.0;
                pts.Add(new Point2(x0 + ((x1 - x0) * t), y0 + ((y1 - y0) * t)));
            }
        }

        return pts.ToArray();
    }

    /// <summary>Circle starting at the top. Clockwise on screen means x increases first.</summary>
    private static Point2[] Circle(bool clockwise, double rx, double ry, double turns)
    {
        var n = 48;
        var pts = new Point2[n + 1];
        for (var i = 0; i <= n; i++)
        {
            var a = turns * 2 * Math.PI * i / n;
            var x = Math.Sin(a) * rx * 50;
            var y = -Math.Cos(a) * ry * 50;
            pts[i] = new Point2(clockwise ? x : -x, y);
        }

        return pts;
    }

    /// <summary>Elliptical arc in screen coordinates (0° = right, +90° = down, -90° = up).</summary>
    private static Point2[] Arc(double startDeg, double sweepDeg, double rx, double ry, int steps = 36)
    {
        var pts = new Point2[steps + 1];
        for (var i = 0; i <= steps; i++)
        {
            var rad = (startDeg + (sweepDeg * i / steps)) * Math.PI / 180.0;
            pts[i] = new Point2(Math.Cos(rad) * rx * 50, Math.Sin(rad) * ry * 50);
        }

        return pts;
    }

    /// <summary>Smooth S shape: top CCW half-arc + bottom CW half-arc.</summary>
    private static Point2[] SCurve(double widthScale)
    {
        var pts = new List<Point2>();
        const int half = 20;
        for (var i = 0; i <= half; i++)
        {
            var deg = -35.0 - (235.0 * i / half);
            var rad = deg * Math.PI / 180.0;
            pts.Add(new Point2(Math.Cos(rad) * 38 * widthScale, (Math.Sin(rad) * 28) - 28));
        }

        for (var i = 1; i <= half; i++)
        {
            var deg = -90.0 + (235.0 * i / half);
            var rad = deg * Math.PI / 180.0;
            pts.Add(new Point2(Math.Cos(rad) * 38 * widthScale, (Math.Sin(rad) * 28) + 28));
        }

        return pts.ToArray();
    }

    /// <summary>Digit 3 (two CW lobes) or letter E (mirrored, two CCW lobes).</summary>
    private static Point2[] Three(bool reversed, double widthScale)
    {
        var pts = new List<Point2>();
        const int half = 20;
        var sx = reversed ? -1.0 : 1.0;
        for (var i = 0; i <= half; i++)
        {
            var deg = -145.0 + (235.0 * i / half);
            var rad = deg * Math.PI / 180.0;
            pts.Add(new Point2(sx * Math.Cos(rad) * 40 * widthScale, (Math.Sin(rad) * 28) - 28));
        }

        for (var i = 1; i <= half; i++)
        {
            var deg = -90.0 + (235.0 * i / half);
            var rad = deg * Math.PI / 180.0;
            pts.Add(new Point2(sx * Math.Cos(rad) * 40 * widthScale, (Math.Sin(rad) * 28) + 28));
        }

        return pts.ToArray();
    }

    /// <summary>Letter B: vertical stem up, then two clockwise lobes down the right side.</summary>
    private static Point2[] LetterB(double widthScale)
    {
        var pts = new List<Point2>();
        for (var i = 0; i <= 16; i++)
            pts.Add(new Point2(0, 100.0 - (100.0 * i / 16.0)));
        var rx = 44.0 * widthScale;
        for (var i = 1; i <= 16; i++)
        {
            var rad = (-90.0 + (180.0 * i / 16.0)) * Math.PI / 180.0;
            pts.Add(new Point2(Math.Cos(rad) * rx, 25.0 + (Math.Sin(rad) * 25.0)));
        }

        for (var i = 1; i <= 16; i++)
        {
            var rad = (-90.0 + (180.0 * i / 16.0)) * Math.PI / 180.0;
            pts.Add(new Point2(Math.Cos(rad) * rx * 1.1, 75.0 + (Math.Sin(rad) * 25.0)));
        }

        return pts.ToArray();
    }

    /// <summary>Letter G: CCW C-arc continuing up on the right, then horizontal inward bar left.</summary>
    private static Point2[] LetterG(double widthScale)
    {
        var pts = new List<Point2>();
        var rx = 50.0 * widthScale;
        const double ry = 50.0;
        // Start top-right (-40°) -> sweep CCW (-310°) to right-middle (+10°)
        for (var i = 0; i <= 32; i++)
        {
            var rad = (-40.0 - (310.0 * i / 32.0)) * Math.PI / 180.0;
            pts.Add(new Point2(Math.Cos(rad) * rx, Math.Sin(rad) * ry));
        }

        var end = pts[^1];
        // Sharp inward bar left to center-left, then short tick down
        for (var i = 1; i <= 16; i++)
        {
            var t = i / 16.0;
            pts.Add(new Point2(end.X - (rx * 1.15 * t), end.Y));
        }

        return pts.ToArray();
    }

    /// <summary>Letter P: vertical stem upwards, then clockwise top loop back to the middle of the stem.</summary>
    private static Point2[] LetterP(double loopScale)
    {
        var pts = new List<Point2>();
        for (var i = 0; i <= 18; i++)
            pts.Add(new Point2(0, 100.0 - (100.0 * i / 18.0)));
        var rx = 46.0 * loopScale;
        var ry = 26.0;
        for (var i = 1; i <= 24; i++)
        {
            var rad = (-90.0 + (180.0 * i / 24.0)) * Math.PI / 180.0;
            pts.Add(new Point2(Math.Cos(rad) * rx, ry + (Math.Sin(rad) * ry)));
        }

        return pts.ToArray();
    }

    /// <summary>Letter R: stem up, CW top loop to middle, diagonal leg down-right.</summary>
    private static Point2[] LetterR(double widthScale)
    {
        var pts = new List<Point2>(LetterP(widthScale));
        for (var i = 1; i <= 14; i++)
        {
            var t = i / 14.0;
            pts.Add(new Point2(60.0 * widthScale * t, 52.0 + (48.0 * t)));
        }

        return pts.ToArray();
    }

    /// <summary>Letter H (lowercase single-stroke h): down left stem, up halfway, arch over right and down.</summary>
    private static Point2[] LetterH(double widthScale)
    {
        var pts = new List<Point2>();
        for (var i = 0; i <= 16; i++)
            pts.Add(new Point2(0, 100.0 * i / 16.0));
        for (var i = 1; i <= 10; i++)
            pts.Add(new Point2(0, 100.0 - (48.0 * i / 10.0)));
        var rx = 34.0 * widthScale;
        for (var i = 1; i <= 14; i++)
        {
            var rad = (180.0 + (180.0 * i / 14.0)) * Math.PI / 180.0;
            pts.Add(new Point2(rx + (Math.Cos(rad) * rx), 52.0 + (Math.Sin(rad) * 26.0)));
        }

        for (var i = 1; i <= 10; i++)
            pts.Add(new Point2(2 * rx, 52.0 + (48.0 * i / 10.0)));
        return pts.ToArray();
    }

    /// <summary>Question mark: full upper CW hook curving up, right, and back left to center, then straight stem down.</summary>
    private static Point2[] QuestionMark(double widthScale)
    {
        var pts = new List<Point2>();
        for (var i = 0; i <= 28; i++)
        {
            var rad = (155.0 + (315.0 * i / 28.0)) * Math.PI / 180.0; // 155° (lower-left) -> 470° (past bottom-left)
            pts.Add(new Point2(Math.Cos(rad) * 44 * widthScale, Math.Sin(rad) * 34));
        }

        var last = pts[^1];
        for (var i = 1; i <= 14; i++)
        {
            var t = i / 14.0;
            pts.Add(new Point2(last.X * (1 - t), last.Y + (62.0 * t)));
        }

        return pts.ToArray();
    }
}
