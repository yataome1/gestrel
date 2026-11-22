using Gestrel.Core.Geometry;

namespace Gestrel.Core.Recognition;

/// <summary>
/// FR-15: the gesture set shipped on first start. Shapes are generated geometrically (screen
/// coordinates, y grows downwards) with a few variants each so they work without training.
/// </summary>
public static class BuiltInGestures
{
    public static IReadOnlyList<(string Name, IReadOnlyList<Point2[]> Samples)> Create()
    {
        var list = new List<(string, IReadOnlyList<Point2[]>)>
        {
            ("Up", Lines(0, -1)),
            ("Down", Lines(0, 1)),
            ("Left", Lines(-1, 0)),
            ("Right", Lines(1, 0)),
        };

        // L shapes: first leg direction, then second leg direction.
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
            list.Add((name, new[] { Poly(a * 1.0, b * 1.0), Poly(a * 1.0, b * 0.6), Poly(a * 0.6, b * 1.0) }));
        }

        list.Add(("Circle-CW", new[] { Circle(true, 1.0, 1.0, 1.0), Circle(true, 1.0, 0.75, 1.05), Circle(true, 0.75, 1.0, 0.95) }));
        list.Add(("Circle-CCW", new[] { Circle(false, 1.0, 1.0, 1.0), Circle(false, 1.0, 0.75, 1.05), Circle(false, 0.75, 1.0, 0.95) }));

        list.Add(("Up-Down", BackAndForth(new(0, -1))));
        list.Add(("Down-Up", BackAndForth(new(0, 1))));
        list.Add(("Left-Right", BackAndForth(new(-1, 0))));
        list.Add(("Right-Left", BackAndForth(new(1, 0))));

        list.Add(("Z", new[]
        {
            Poly(new(1, 0), new(-1, 1), new(1, 0)),
            Poly(new(1, 0), new(-1, 0.8), new(1, 0)),
            Poly(new(0.8, 0), new(-0.8, 1), new(0.8, 0)),
        }));
        list.Add(("N", new[]
        {
            Poly(new(0, -1), new(0.8, 1), new(0, -1)),
            Poly(new(0, -1), new(0.6, 1), new(0, -1)),
            Poly(new(0, -0.9), new(1, 0.9), new(0, -0.9)),
        }));
        return list;
    }

    private static Point2[][] Lines(double dx, double dy)
    {
        // A straight line; variants with a slight bow so the template is not degenerate.
        return
        [
            Poly(new Point2(dx, dy)),
            Bowed(dx, dy, 0.04),
            Bowed(dx, dy, -0.04),
        ];
    }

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
}
