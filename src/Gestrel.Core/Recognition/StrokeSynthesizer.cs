using Gestrel.Core.Geometry;

namespace Gestrel.Core.Recognition;

/// <summary>
/// Produces SYNTHETIC human-like variations of template strokes and non-gesture strokes for the
/// corpus tool and tests. Synthetic data supplements but does not replace recordings from real
/// users (see tests/corpus/README.md).
/// </summary>
public sealed class StrokeSynthesizer(int seed)
{
    private readonly Random _rng = new(seed);

    public double Next(double min, double max) => min + (_rng.NextDouble() * (max - min));

    /// <summary>A plausible hand-drawn rendition of <paramref name="template"/>.</summary>
    public Point2[] Perturb(IReadOnlyList<Point2> template, double maxRotationDeg = 10, double noise = 0.03)
    {
        // Hand tremor is low-frequency: a few random sinusoids along the path, plus sensor jitter of a pixel or two.
        var wobble = new (double Freq, double Phase, double Amp, bool Y)[4];
        for (var w = 0; w < wobble.Length; w++) wobble[w] = (Next(0.5, 3.0), Next(0, 2 * Math.PI), Next(0.3, 1.0) * noise, w % 2 == 1);
        var size = Next(60, 600);                          // 60..600 px: covers a 10x size range
        var aspect = Next(0.8, 1.25);
        var rot = Next(-maxRotationDeg, maxRotationDeg) * Math.PI / 180;
        var extent = Math.Max(StrokeMath.Extent(template), 1e-9);
        var k = size / extent;
        var cos = Math.Cos(rot);
        var sin = Math.Sin(rot);
        var ox = Next(0, 3000);
        var oy = Next(0, 2000);

        // Variable drawing speed: resample at an uneven number of points, then add tremor.
        var dense = StrokeMath.Resample(template, 200);
        var outPts = new List<Point2>();
        var t = 0.0;
        var step = Next(0.6, 3.0);
        while (t < dense.Length - 1)
        {
            var i = (int)t;
            var f = t - i;
            var a = dense[i];
            var b = dense[Math.Min(i + 1, dense.Length - 1)];
            var p = new Point2(a.X + ((b.X - a.X) * f), a.Y + ((b.Y - a.Y) * f));
            var x = p.X * k * aspect;
            var y = p.Y * k / aspect;
            var rx = (x * cos) - (y * sin);
            var ry = (x * sin) + (y * cos);
            var u = t / (dense.Length - 1);
            foreach (var (freq, phase, amp, isY) in wobble)
            {
                var off = Math.Sin((u * freq * 2 * Math.PI) + phase) * amp * size;
                if (isY) ry += off;
                else rx += off;
            }

            rx += Gaussian() * 0.7;
            ry += Gaussian() * 0.7;
            outPts.Add(new Point2(Math.Round(rx + ox), Math.Round(ry + oy)));
            t += step * Next(0.5, 1.5);
        }

        outPts.Add(new Point2(Math.Round((dense[^1].X * k * aspect * cos) - (dense[^1].Y * k / aspect * sin) + ox),
                              Math.Round((dense[^1].X * k * aspect * sin) + (dense[^1].Y * k / aspect * cos) + oy)));
        return outPts.ToArray();
    }

    /// <summary>Strokes that are not meant as gestures: wandering drags, jitter, tight scribbles.</summary>
    public Point2[] NonGesture() => NonGesture(out _);

    public Point2[] NonGesture(out int kind)
    {
        kind = _rng.Next(4);
        var pts = new List<Point2>();
        var p = new Point2(Next(0, 2000), Next(0, 1200));
        pts.Add(p);
        switch (kind)
        {
            case 0: // random walk with momentum
                {
                    var angle = Next(0, 2 * Math.PI);
                    var n = _rng.Next(40, 160);
                    for (var i = 0; i < n; i++)
                    {
                        angle += Gaussian() * 0.6;
                        p = new Point2(p.X + (Math.Cos(angle) * 6), p.Y + (Math.Sin(angle) * 6));
                        pts.Add(p);
                    }

                    break;
                }

            case 1: // aimless zigzag: many similar-length segments with sharp random turns
                {
                    var segs = _rng.Next(5, 9);
                    var a = Next(0, 2 * Math.PI);
                    for (var s = 0; s < segs; s++)
                    {
                        a += Next(Math.PI / 3, Math.PI * 5 / 3);
                        var len = Next(70, 140);
                        for (var i = 1; i <= 10; i++) pts.Add(new Point2(p.X + (Math.Cos(a) * len * i / 10), p.Y + (Math.Sin(a) * len * i / 10)));
                        p = pts[^1];
                    }

                    break;
                }

            case 2: // scribble back and forth in random directions
                {
                    var n = _rng.Next(6, 14);
                    for (var s = 0; s < n; s++)
                    {
                        var target = new Point2(p.X + Next(-150, 150), p.Y + Next(-150, 150));
                        for (var i = 1; i <= 8; i++) pts.Add(new Point2(p.X + ((target.X - p.X) * i / 8), p.Y + ((target.Y - p.Y) * i / 8)));
                        p = target;
                    }

                    break;
                }

            default: // spiral
                {
                    var turns = Next(1.6, 3.5);
                    var dir = _rng.Next(2) == 0 ? 1 : -1;
                    var n = 120;
                    for (var i = 1; i <= n; i++)
                    {
                        var a = dir * turns * 2 * Math.PI * i / n;
                        var r = 10 + (150.0 * i / n);
                        pts.Add(new Point2(p.X + (Math.Cos(a) * r), p.Y + (Math.Sin(a) * r)));
                    }

                    break;
                }
        }

        return pts.ToArray();
    }

    private double Gaussian()
    {
        var u1 = 1.0 - _rng.NextDouble();
        var u2 = _rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
    }
}
