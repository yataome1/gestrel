using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Gestrel.Core.Platform;
using Gestrel.Platform.Windows;

namespace Gestrel.Settings.Controls;

/// <summary>
/// FR-21 / FR-23: drag-and-drop crosshair Finder Tool (Spy++ / StrokeIt style).
/// Press and drag onto any window on screen to capture its process name, class, and title.
/// </summary>
public sealed class WindowFinderControl : FrameworkElement
{
    private readonly WindowService _windows = new();
    private bool _dragging;
    private nint _selfHwnd;
    private WindowInfo? _lastHovered;

    public WindowFinderControl()
    {
        Width = 34;
        Height = 34;
        Cursor = Cursors.Hand;
        Focusable = false;
        Unloaded += (_, _) => EndDrag(cancel: true);
    }

    public event Action<bool>? DragStateChanged;

    public event Action<WindowInfo?>? WindowHovered;

    public event Action<WindowInfo?>? WindowPicked;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _selfHwnd = (PresentationSource.FromVisual(this) as HwndSource)?.Handle ?? 0;
        _lastHovered = null;
        _dragging = true;
        CaptureMouse();
        Mouse.OverrideCursor = Cursors.Cross;
        InvalidateVisual();
        DragStateChanged?.Invoke(true);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        var pos = _windows.GetCursorPosition();
        var info = _windows.GetTopLevelWindowAt((int)pos.X, (int)pos.Y);
        if (info is not null && info.Handle == _selfHwnd)
            info = null;

        if (info?.Handle != _lastHovered?.Handle)
        {
            _lastHovered = info;
            WindowHovered?.Invoke(info);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        EndDrag(cancel: false);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging) EndDrag(cancel: true);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 8 || h < 8) return;

        var accent = SystemColors.AccentColor;
        var borderColor = _dragging ? accent : Color.FromArgb(0x99, 0x80, 0x80, 0x80);
        var bgBrush = new SolidColorBrush(_dragging ? Color.FromArgb(0x1E, accent.R, accent.G, accent.B) : Color.FromArgb(0x0D, 0x80, 0x80, 0x80));
        bgBrush.Freeze();
        var borderPen = new Pen(CreateFrozenBrush(borderColor), _dragging ? 1.5 : 1.0);
        if (_dragging) borderPen.DashStyle = DashStyles.Dash;
        borderPen.Freeze();

        drawingContext.DrawRoundedRectangle(bgBrush, borderPen, new Rect(1, 1, w - 2, h - 2), 6, 6);
        if (_dragging) return; // classic Spy++ feedback: crosshair is currently being dragged

        var cx = w / 2;
        var cy = h / 2;
        var r = Math.Min(w, h) * 0.28;
        var tick = r + 4.0;
        var pen = new Pen(CreateFrozenBrush(accent), 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();

        drawingContext.DrawEllipse(null, pen, new Point(cx, cy), r, r);
        drawingContext.DrawLine(pen, new Point(cx - tick, cy), new Point(cx - 2.5, cy));
        drawingContext.DrawLine(pen, new Point(cx + 2.5, cy), new Point(cx + tick, cy));
        drawingContext.DrawLine(pen, new Point(cx, cy - tick), new Point(cx, cy - 2.5));
        drawingContext.DrawLine(pen, new Point(cx, cy + 2.5), new Point(cx, cy + tick));
        drawingContext.DrawEllipse(CreateFrozenBrush(accent), null, new Point(cx, cy), 1.8, 1.8);
    }

    private void EndDrag(bool cancel)
    {
        if (!_dragging) return;
        _dragging = false;
        Mouse.OverrideCursor = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
        DragStateChanged?.Invoke(false);
        if (!cancel) WindowPicked?.Invoke(_lastHovered);
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }
}
