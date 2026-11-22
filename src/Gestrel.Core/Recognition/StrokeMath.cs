using Gestrel.Core.Geometry;

namespace Gestrel.Core.Recognition;

/// <summary>
/// Stroke preprocessing shared by the recognizer, the learning UI and the corpus tools.
/// Pipeline: resample to N equidistant points → translate centroid to origin →
/// uniform scale (aspect ratio preserved) → flatten to a unit-length vector.
/// Rotation is deliberately NOT normalised: direction is meaningful (FR-10).
/// </summary>
public static class StrokeMath
{
    public const int ResampleCount = 64;

    /// <summary>Total path length.</summary>
    public static double PathLength(IReadOnlyList<Point2> points)
    {
        double d = 0;
        for (var i = 1; i < points.Count; i++)
            d += points[i - 1].DistanceTo(points[i]);
        return d;
    }

    /// <summary>Resamples a stroke into <paramref name="n"/> points evenly spaced along its path.</summary>
    public static Point2[] Resample(IReadOnlyList<Point2> points, int n = ResampleCount)
    {
        if (points.Count == 0) throw new ArgumentException("Stroke is empty.", nameof(points));
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 2);
        var result = new Point2[n];
        var total = PathLength(points);
        if (total <= double.Epsilon)
        {
            Array.Fill(result, points[0]);
            return result;
        }

        var interval = total / (n - 1);
        double accumulated = 0;
        result[0] = points[0];
        var count = 1;
        var prev = points[0];
        var i = 1;
        while (i < points.Count && count < n)
        {
            var cur = points[i];
            var d = prev.DistanceTo(cur);
            if (d > 0 && accumulated + d >= interval)
            {
                var t = (interval - accumulated) / d;
                var q = new Point2(prev.X + (t * (cur.X - prev.X)), prev.Y + (t * (cur.Y - prev.Y)));
                result[count++] = q;
                prev = q;          // q becomes the start of the remaining segment
                accumulated = 0;
                continue;          // re-examine the same 'cur'
            }

            accumulated += d;
            prev = cur;
            i++;
        }

        while (count < n) result[count++] = points[^1]; // rounding shortfall
        return result;
    }

    public static Point2 Centroid(ReadOnlySpan<Point2> points)
    {
        double x = 0, y = 0;
        foreach (var p in points) { x += p.X; y += p.Y; }
        return new Point2(x / points.Length, y / points.Length);
    }

    /// <summary>
    /// Produces the normalised feature vector [x0,y0,x1,y1,...] with unit Euclidean length.
    /// Translation and scale invariant; rotation and direction sensitive.
    /// </summary>
    public static double[] Vectorize(IReadOnlyList<Point2> stroke, int n = ResampleCount)
    {
        var pts = Resample(stroke, n);
        var c = Centroid(pts);
        var v = new double[n * 2];
        double sum = 0;
        for (var i = 0; i < n; i++)
        {
            var x = pts[i].X - c.X;
            var y = pts[i].Y - c.Y;
            v[2 * i] = x;
            v[(2 * i) + 1] = y;
            sum += (x * x) + (y * y);
        }

        var mag = Math.Sqrt(sum);
        if (mag > double.Epsilon)
        {
            for (var i = 0; i < v.Length; i++) v[i] /= mag;
        }

        return v;
    }

    /// <summary>
    /// Normalises a stroke for storage: resampled to <paramref name="n"/> points, translated so its
    /// bounding box starts at the origin and uniformly scaled into a 100×100 box. Rounded to 0.1.
    /// Stored samples therefore never contain absolute screen positions (NFR-06).
    /// </summary>
    public static Point2[] NormalizeForStorage(IReadOnlyList<Point2> stroke, int n = 32)
    {
        var pts = Resample(stroke, n);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in pts)
        {
            minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y);
        }

        var size = Math.Max(maxX - minX, maxY - minY);
        var k = size > double.Epsilon ? 100.0 / size : 1.0;
        for (var i = 0; i < pts.Length; i++)
        {
            pts[i] = new Point2(Math.Round((pts[i].X - minX) * k, 1), Math.Round((pts[i].Y - minY) * k, 1));
        }

        return pts;
    }

    /// <summary>Converts a flat [x0,y0,x1,y1,...] array (the config storage format) into points.</summary>
    public static Point2[] FromFlat(IReadOnlyList<double> flat)
    {
        if (flat.Count % 2 != 0) throw new ArgumentException("Flat point array must have an even length.", nameof(flat));
        var pts = new Point2[flat.Count / 2];
        for (var i = 0; i < pts.Length; i++) pts[i] = new Point2(flat[2 * i], flat[(2 * i) + 1]);
        return pts;
    }

    public static double[] ToFlat(IReadOnlyList<Point2> points)
    {
        var flat = new double[points.Count * 2];
        for (var i = 0; i < points.Count; i++)
        {
            flat[2 * i] = points[i].X;
            flat[(2 * i) + 1] = points[i].Y;
        }

        return flat;
    }

    /// <summary>Largest side of the bounding box.</summary>
    public static double Extent(IReadOnlyList<Point2> points)
    {
        if (points.Count == 0) return 0;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in points)
        {
            minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y);
        }

        return Math.Max(maxX - minX, maxY - minY);
    }
}
