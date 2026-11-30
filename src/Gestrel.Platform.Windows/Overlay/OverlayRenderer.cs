using Gestrel.Core.Config;
using Gestrel.Core.Platform;
using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows.Overlay;

/// <summary>
/// FR-05 / FR-16. One layered surface per monitor, sized in physical pixels, so the trail stays
/// under the cursor on mixed-DPI setups (the process is Per-Monitor V2 aware). A monitor's buffer
/// is only allocated once the stroke reaches it and is freed when the gesture ends.
/// Must be used from a thread that pumps messages (the engine thread).
/// </summary>
public sealed unsafe class OverlayRenderer : IOverlay, IDisposable
{
    private const int PresentIntervalMs = 12;

    private readonly List<(MonitorInfo Monitor, LayeredSurface Surface, bool Dirty)> _surfaces = new();
    private LayeredSurface? _hint;
    private nint _hintFont;
    private double _hintFontScale;
    private nint _measureDc;
    private int _lastX;
    private int _lastY;
    private long _lastPresent;
    private bool _active;
    private string? _hintText;
    private bool _hintRecognized;
    private int _hintX;
    private int _hintY;
    private string? _renderedHintText;
    private bool _renderedHintRecognized;
    private double _renderedHintScale;
    private bool _hintContentDirty;
    private bool _hintPosDirty;

    public uint Color { get; set; } = 0xFF2E9BD6;

    public double WidthDip { get; set; } = 3;

    public void Apply(TrailSettings trail)
    {
        if (ColorUtil.TryParse(trail.Color, out var c)) Color = c;
        WidthDip = trail.Width;
    }

    public void Begin(int x, int y)
    {
        _active = true;
        _lastX = x;
        _lastY = y;
        var monitors = Monitors.All();
        while (_surfaces.Count < monitors.Count) _surfaces.Add((default, new LayeredSurface(), false));
        for (var i = 0; i < _surfaces.Count; i++)
        {
            var s = _surfaces[i].Surface;
            s.Release();
            _surfaces[i] = i < monitors.Count ? (monitors[i], s, false) : (default, s, false);
        }
    }

    public void AddPoint(int x, int y)
    {
        if (!_active) return;
        for (var i = 0; i < _surfaces.Count; i++)
        {
            var (mon, surface, dirty) = _surfaces[i];
            if (mon.Handle == 0) continue;
            var w = WidthDip * mon.Scale;
            var b = mon.Bounds;
            var minX = Math.Min(_lastX, x) - w;
            var maxX = Math.Max(_lastX, x) + w;
            var minY = Math.Min(_lastY, y) - w;
            var maxY = Math.Max(_lastY, y) + w;
            if (maxX < b.Left || minX >= b.Right || maxY < b.Top || minY >= b.Bottom) continue;
            if (!surface.HasBuffer) surface.Allocate(b.Left, b.Top, b.Width, b.Height);
            if (!surface.HasBuffer) continue;
            Rasterizer.Segment(surface.Pixels, surface.Width, surface.Height,
                _lastX - b.Left, _lastY - b.Top, x - b.Left, y - b.Top, w, Color);
            _surfaces[i] = (mon, surface, true);
            _ = dirty;
        }

        _lastX = x;
        _lastY = y;
        if (_hintText is not null)
        {
            _hintX = x;
            _hintY = y;
            _hintPosDirty = true;
        }
    }

    public void ShowHint(string text, bool recognized, int x, int y)
    {
        if (!string.Equals(_hintText, text, StringComparison.Ordinal) || _hintRecognized != recognized)
        {
            _hintText = text;
            _hintRecognized = recognized;
            _hintContentDirty = true;
        }

        _hintX = x;
        _hintY = y;
        _hintPosDirty = true;
    }

    /// <summary>Called by the engine loop after draining its queue: uploads dirty surfaces at most every 12 ms.</summary>
    public void Flush(bool force = false)
    {
        if (!_active) return;
        var now = Environment.TickCount64;
        if (!force && now - _lastPresent < PresentIntervalMs) return;
        _lastPresent = now;
        for (var i = 0; i < _surfaces.Count; i++)
        {
            var (mon, surface, dirty) = _surfaces[i];
            if (!dirty) continue;
            surface.Present();
            _surfaces[i] = (mon, surface, false);
        }

        if (_hintText is not null)
        {
            if (_hintContentDirty)
            {
                _hintContentDirty = false;
                _hintPosDirty = false;
                DrawHint();
            }
            else if (_hintPosDirty && _hint is { Visible: true })
            {
                _hintPosDirty = false;
                var scale = Monitors.ScaleAt(_hintX, _hintY);
                if (Math.Abs(scale - _renderedHintScale) > 0.01)
                {
                    DrawHint();
                }
                else
                {
                    var (hx, hy) = ComputeHintOrigin(_hint.Width, _hint.Height, scale);
                    _hint.MoveTo(hx, hy);
                }
            }
        }
    }

    public void End()
    {
        _active = false;
        foreach (var (_, surface, _) in _surfaces)
        {
            surface.Hide();
            surface.Release();
        }

        _hint?.Hide();
        _hint?.Release();
        _hintText = null;
        _renderedHintText = null;
        _hintContentDirty = false;
        _hintPosDirty = false;
    }

    public void Dispose()
    {
        foreach (var (_, s, _) in _surfaces) s.Dispose();
        _surfaces.Clear();
        _hint?.Dispose();
        if (_hintFont != 0)
        {
            Gdi32.DeleteObject(_hintFont);
            _hintFont = 0;
        }

        if (_measureDc != 0)
        {
            Gdi32.DeleteDC(_measureDc);
            _measureDc = 0;
        }
    }

    private (int X, int Y) ComputeHintOrigin(int w, int h, double scale)
    {
        var offset = (int)Math.Round(18 * scale);
        var mon = Monitors.BoundsAt(_hintX, _hintY);
        var hx = _hintX + offset;
        var hy = _hintY + offset;
        if (hx + w > mon.Right) hx = _hintX - offset - w;
        if (hy + h > mon.Bottom) hy = _hintY - offset - h;
        hx = Math.Clamp(hx, mon.Left, Math.Max(mon.Left, mon.Right - w));
        hy = Math.Clamp(hy, mon.Top, Math.Max(mon.Top, mon.Bottom - h));
        return (hx, hy);
    }

    private nint EnsureHintFont(double scale)
    {
        if (_hintFont != 0 && Math.Abs(_hintFontScale - scale) < 0.01)
            return _hintFont;
        if (_hintFont != 0) Gdi32.DeleteObject(_hintFont);
        var fontPx = (int)Math.Round(14 * scale);
        _hintFont = Gdi32.CreateFontW(-fontPx, 0, 0, 0, Win32.FW_SEMIBOLD, 0, 0, 0, Win32.DEFAULT_CHARSET,
            Win32.OUT_DEFAULT_PRECIS, Win32.CLIP_DEFAULT_PRECIS, Win32.CLEARTYPE_QUALITY, Win32.DEFAULT_PITCH, "Segoe UI");
        _hintFontScale = scale;
        return _hintFont;
    }

    private nint EnsureMeasureDc()
    {
        if (_measureDc != 0) return _measureDc;
        var screen = User32.GetDC(0);
        _measureDc = Gdi32.CreateCompatibleDC(screen);
        User32.ReleaseDC(0, screen);
        return _measureDc;
    }

    private void DrawHint()
    {
        _hint ??= new LayeredSurface();
        var scale = Monitors.ScaleAt(_hintX, _hintY);
        if (_hint.Visible
            && string.Equals(_renderedHintText, _hintText, StringComparison.Ordinal)
            && _renderedHintRecognized == _hintRecognized
            && Math.Abs(_renderedHintScale - scale) < 0.01)
        {
            var (mx, my) = ComputeHintOrigin(_hint.Width, _hint.Height, scale);
            _hint.MoveTo(mx, my);
            return;
        }

        var font = EnsureHintFont(scale);
        var measureDc = EnsureMeasureDc();
        var pad = (int)Math.Round(6 * scale);
        var oldFont = Gdi32.SelectObject(measureDc, font);
        var rc = new RECT();
        User32.DrawTextW(measureDc, _hintText!, -1, &rc, Win32.DT_CALCRECT | Win32.DT_SINGLELINE | Win32.DT_NOPREFIX);
        Gdi32.SelectObject(measureDc, oldFont);

        var w = rc.Width + (2 * pad);
        var h = rc.Height + (2 * pad);
        var (hx, hy) = ComputeHintOrigin(w, h, scale);
        _hint.Allocate(hx, hy, w, h);
        if (!_hint.HasBuffer) return;
        var bg = _hintRecognized ? 0xFF1F3A2Bu : 0xFF3A2A1Fu;
        new Span<uint>(_hint.Pixels, w * h).Fill(bg);
        var dc = _hint.DeviceContext;
        var old = Gdi32.SelectObject(dc, font);
        Gdi32.SetBkMode(dc, Win32.TRANSPARENT);
        Gdi32.SetTextColor(dc, _hintRecognized ? 0x00B4F0C8u : 0x0090C8F0u); // COLORREF is 0x00BBGGRR
        var text = new RECT { Left = pad, Top = pad, Right = w - pad, Bottom = h - pad };
        User32.DrawTextW(dc, _hintText!, -1, &text, Win32.DT_SINGLELINE | Win32.DT_NOPREFIX | Win32.DT_VCENTER);
        Gdi32.SelectObject(dc, old);
        Gdi32.GdiFlush();
        // GDI leaves alpha at 0 where it drew; the box is opaque, so force alpha to 255.
        var px = new Span<uint>(_hint.Pixels, w * h);
        for (var i = 0; i < px.Length; i++) px[i] |= 0xFF000000;
        _hint.Present();
        _renderedHintText = _hintText;
        _renderedHintRecognized = _hintRecognized;
        _renderedHintScale = scale;
    }
}
