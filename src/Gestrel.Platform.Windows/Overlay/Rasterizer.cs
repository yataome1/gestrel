namespace Gestrel.Platform.Windows.Overlay;

/// <summary>
/// Minimal anti-aliased drawing into a premultiplied BGRA buffer (top-down). Enough for the trail
/// and tray icons without pulling in GDI+ or a UI framework.
/// </summary>
internal static unsafe class Rasterizer
{
    /// <summary>Draws a round-capped segment of the given width; returns the touched rectangle.</summary>
    public static (int L, int T, int R, int B) Segment(uint* pixels, int width, int height,
        double x0, double y0, double x1, double y1, double strokeWidth, uint argb)
    {
        var r = Math.Max(0.5, strokeWidth / 2);
        var left = Math.Max(0, (int)Math.Floor(Math.Min(x0, x1) - r - 1));
        var top = Math.Max(0, (int)Math.Floor(Math.Min(y0, y1) - r - 1));
        var right = Math.Min(width, (int)Math.Ceiling(Math.Max(x0, x1) + r + 2));
        var bottom = Math.Min(height, (int)Math.Ceiling(Math.Max(y0, y1) + r + 2));
        if (left >= right || top >= bottom) return (0, 0, 0, 0);

        var ca = ((argb >> 24) & 0xFF) / 255.0;
        var cr = (argb >> 16) & 0xFF;
        var cg = (argb >> 8) & 0xFF;
        var cb = argb & 0xFF;
        var dx = x1 - x0;
        var dy = y1 - y0;
        var len2 = (dx * dx) + (dy * dy);
        for (var y = top; y < bottom; y++)
        {
            var row = pixels + (y * width);
            var py = y + 0.5;
            for (var x = left; x < right; x++)
            {
                var px = x + 0.5;
                var t = len2 > 0 ? Math.Clamp((((px - x0) * dx) + ((py - y0) * dy)) / len2, 0, 1) : 0;
                var ex = px - (x0 + (t * dx));
                var ey = py - (y0 + (t * dy));
                var d = Math.Sqrt((ex * ex) + (ey * ey));
                var coverage = Math.Clamp(r + 0.5 - d, 0, 1);
                if (coverage <= 0) continue;
                var a = coverage * ca;
                var existing = (row[x] >> 24) / 255.0;
                if (a <= existing) continue; // same colour: keep the max to avoid dark overlaps
                var a8 = (uint)Math.Round(a * 255);
                row[x] = (a8 << 24) | ((uint)Math.Round(cr * a) << 16) | ((uint)Math.Round(cg * a) << 8) | (uint)Math.Round(cb * a);
            }
        }

        return (left, top, right, bottom);
    }

    public static void FillCircle(uint* pixels, int width, int height, double cx, double cy, double radius, uint argb) =>
        Segment(pixels, width, height, cx, cy, cx, cy, radius * 2, argb);
}

/// <summary>A filled shape for <see cref="SceneRasterizer"/>. Coordinates are in the scene's design units.</summary>
internal abstract record SceneShape(uint Argb)
{
    public abstract bool Contains(double x, double y);
}

internal sealed record PolygonShape(uint Argb, (double X, double Y)[] Points) : SceneShape(Argb)
{
    public override bool Contains(double x, double y)
    {
        var inside = false;
        for (int i = 0, j = Points.Length - 1; i < Points.Length; j = i++)
        {
            var (xi, yi) = Points[i];
            var (xj, yj) = Points[j];
            if ((yi > y) != (yj > y) && x < ((xj - xi) * (y - yi) / (yj - yi)) + xi) inside = !inside;
        }

        return inside;
    }
}

internal sealed record CapsuleShape(uint Argb, double X0, double Y0, double X1, double Y1, double Radius) : SceneShape(Argb)
{
    public override bool Contains(double x, double y)
    {
        double dx = X1 - X0, dy = Y1 - Y0;
        var len2 = (dx * dx) + (dy * dy);
        var t = len2 > 0 ? Math.Clamp((((x - X0) * dx) + ((y - Y0) * dy)) / len2, 0, 1) : 0;
        var ex = x - (X0 + (t * dx));
        var ey = y - (Y0 + (t * dy));
        return (ex * ex) + (ey * ey) <= Radius * Radius;
    }
}

/// <summary>
/// Renders a small vector scene (later shapes on top) with 4×4 supersampling into a premultiplied
/// BGRA buffer. Whole-scene sampling avoids seams between adjacent polygons. Meant for icons only.
/// </summary>
internal static unsafe class SceneRasterizer
{
    public static void Render(uint* pixels, int size, double designSize, IReadOnlyList<SceneShape> shapes)
    {
        const int n = 4;
        var k = designSize / size;
        for (var py = 0; py < size; py++)
        {
            for (var px = 0; px < size; px++)
            {
                double a = 0, r = 0, g = 0, b = 0;
                for (var sy = 0; sy < n; sy++)
                {
                    for (var sx = 0; sx < n; sx++)
                    {
                        var x = (px + ((sx + 0.5) / n)) * k;
                        var y = (py + ((sy + 0.5) / n)) * k;
                        for (var i = shapes.Count - 1; i >= 0; i--)
                        {
                            if (!shapes[i].Contains(x, y)) continue;
                            var c = shapes[i].Argb;
                            var ca = ((c >> 24) & 0xFF) / 255.0;
                            a += ca;
                            r += ((c >> 16) & 0xFF) * ca;
                            g += ((c >> 8) & 0xFF) * ca;
                            b += (c & 0xFF) * ca;
                            break;
                        }
                    }
                }

                const double samples = n * n;
                pixels[(py * size) + px] = ((uint)Math.Round(a / samples * 255) << 24)
                    | ((uint)Math.Round(r / samples) << 16) | ((uint)Math.Round(g / samples) << 8) | (uint)Math.Round(b / samples);
            }
        }
    }
}
