using Gestrel.Platform.Windows.Native;
using Gestrel.Platform.Windows.Overlay;

namespace Gestrel.Platform.Windows.Tray;

public enum TrayState
{
    Running,
    Paused,
    DisabledHere,
}

/// <summary>
/// FR-24: the three tray states of the origami-kestrel icon (design 02, assets/icon-concepts),
/// drawn at the system small-icon size so no icon files are needed.
/// Running: full colour. Paused: greyscale. Disabled in the current program: colour with a red badge.
/// </summary>
internal static unsafe class TrayIcons
{
    private const double Design = 16;

    // Four facets of the kestrel's head in a 16×16 design grid (geometry kept in sync with tools/scripts/make_icon.py).
    private static readonly (double X, double Y)[][] FacetPolygons =
    [
        [(2, 11), (8, 2), (9, 9)],
        [(8, 2), (14, 7), (9, 9)],
        [(2, 11), (9, 9), (7, 14)],
        [(9, 9), (14, 7), (12, 13)],
    ];

    private static uint[] PaletteOf(string? colorScheme) => colorScheme switch
    {
        "teal" => [0xFF0E8A9C, 0xFF0A5E6E, 0xFF59C3CE, 0xFF0B4F5E],
        "terra" => [0xFFD85A30, 0xFF993C1D, 0xFFF0997B, 0xFF8F3517],
        _ => [0xFF0078D4, 0xFF005A9E, 0xFF50B8F5, 0xFF004E8C],
    };

    public static nint Create(TrayState state, string? colorScheme = null)
    {
        var size = Math.Max(16, User32.GetSystemMetrics(Win32.SM_CXSMICON));
        var palette = PaletteOf(colorScheme);
        var shapes = new List<SceneShape>();
        for (var i = 0; i < FacetPolygons.Length; i++)
        {
            var argb = palette[i];
            shapes.Add(new PolygonShape(state == TrayState.Paused ? Grey(argb) : argb, FacetPolygons[i]));
        }

        if (state == TrayState.DisabledHere)
        {
            // "No entry" badge in the corner; the white ring keeps it legible on any taskbar.
            shapes.Add(new CapsuleShape(0xFFFFFFFF, 12, 12, 12, 12, 4));
            shapes.Add(new CapsuleShape(0xFFC62828, 12, 12, 12, 12, 3.2));
            shapes.Add(new CapsuleShape(0xFFFFFFFF, 10.2, 12, 13.8, 12, 0.75));
        }

        var bih = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = size,
            biHeight = -size,
            biPlanes = 1,
            biBitCount = 32,
            biCompression = Win32.BI_RGB,
        };
        void* bits;
        var color = Gdi32.CreateDIBSection(0, &bih, Win32.DIB_RGB_COLORS, &bits, 0, 0);
        SceneRasterizer.Render((uint*)bits, size, Design, shapes);

        var mask = Gdi32.CreateBitmap(size, size, 1, 1, null);
        var info = new ICONINFO { fIcon = 1, hbmColor = color, hbmMask = mask };
        var icon = User32.CreateIconIndirect(&info);
        Gdi32.DeleteObject(color);
        Gdi32.DeleteObject(mask);
        return icon;
    }

    /// <summary>Luminance-preserving grey, lightened so it stays visible on dark taskbars.</summary>
    private static uint Grey(uint argb)
    {
        var r = (argb >> 16) & 0xFF;
        var g = (argb >> 8) & 0xFF;
        var b = argb & 0xFF;
        var l = (uint)Math.Clamp((0.299 * r) + (0.587 * g) + (0.114 * b) + 40, 0, 255);
        return (argb & 0xFF000000) | (l << 16) | (l << 8) | l;
    }
}
