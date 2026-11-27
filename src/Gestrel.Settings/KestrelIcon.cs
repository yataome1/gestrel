using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gestrel.Settings;

/// <summary>
/// Procedural WPF renderer for Gestrel's origami-kestrel icon in all 3 color schemes
/// ("blue" = 蓝晶冰, "teal" = 青玉温, "terra" = 赤陶暖), kept in exact geometric sync with
/// tools/scripts/make_icon.py and TrayIcons.cs.
/// </summary>
internal static class KestrelIcon
{
    private static readonly Dictionary<string, DrawingImage> s_vectorCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, BitmapSource> s_windowIconCache = new(StringComparer.Ordinal);

    public static string Normalize(string? colorScheme) =>
        colorScheme is "teal" or "terra" ? colorScheme : "blue";

    public static (Color TileBg, Color F0, Color F1, Color F2, Color F3) PaletteColors(string? colorScheme) =>
        Normalize(colorScheme) switch
        {
            "teal" => (Hex(0xE8F6F7), Hex(0x0E8A9C), Hex(0x0A5E6E), Hex(0x59C3CE), Hex(0x073E4B)),
            "terra" => (Hex(0xFBEFE6), Hex(0xD85A30), Hex(0x993C1D), Hex(0xF0997B), Hex(0x712B13)),
            _ => (Hex(0xEAF4FC), Hex(0x0078D4), Hex(0x005A9E), Hex(0x50B8F5), Hex(0x003E73)),
        };

    public static DrawingImage CreateVectorImage(string? colorScheme)
    {
        var key = Normalize(colorScheme);
        if (s_vectorCache.TryGetValue(key, out var cached))
            return cached;

        var group = BuildDrawing(key);
        var img = new DrawingImage(group);
        img.Freeze();
        s_vectorCache[key] = img;
        return img;
    }

    public static ImageSource CreateWindowIcon(string? colorScheme)
    {
        var key = Normalize(colorScheme);
        if (s_windowIconCache.TryGetValue(key, out var cached))
            return cached;

        const int size = 64;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawDrawing(BuildDrawing(key));

        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        s_windowIconCache[key] = rtb;
        return rtb;
    }

    private static DrawingGroup BuildDrawing(string key)
    {
        var (tileBg, f0, f1, f2, f3) = PaletteColors(key);
        var group = new DrawingGroup();

        // Transparent 64x64 bounds so DrawingImage preserves exact aspect and padding.
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 64, 64))));
        group.Children.Add(new GeometryDrawing(FrozenBrush(tileBg), null, new RectangleGeometry(new Rect(2, 2, 60, 60), 14, 14)));
        group.Children.Add(Polygon(f0, (12, 40), (32, 14), (34, 36)));
        group.Children.Add(Polygon(f1, (32, 14), (52, 30), (34, 36)));
        group.Children.Add(Polygon(f2, (12, 40), (34, 36), (26, 52)));
        group.Children.Add(Polygon(f3, (34, 36), (52, 30), (44, 48)));
        group.Children.Add(new GeometryDrawing(Brushes.White, null, new EllipseGeometry(new Point(38, 25), 2.4, 2.4)));
        group.Freeze();
        return group;
    }

    private static GeometryDrawing Polygon(Color color, params (double X, double Y)[] pts)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(pts[0].X, pts[0].Y), isFilled: true, isClosed: true);
            for (var i = 1; i < pts.Length; i++)
                ctx.LineTo(new Point(pts[i].X, pts[i].Y), isStroked: false, isSmoothJoin: false);
        }

        g.Freeze();
        return new GeometryDrawing(FrozenBrush(color), null, g);
    }

    private static Color Hex(int rgb) =>
        Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));

    private static SolidColorBrush FrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
