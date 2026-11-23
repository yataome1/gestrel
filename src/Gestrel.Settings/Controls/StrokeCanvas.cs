using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Gestrel.Core.Geometry;

namespace Gestrel.Settings.Controls;

/// <summary>
/// Drawing surface for learning and testing gestures. Captures strokes inside this window, so the
/// daemon does not interfere (it ignores Gestrel's own windows).
/// </summary>
public sealed class StrokeCanvas : Border
{
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent, ClipToBounds = true };
    private readonly TextBlock _placeholder = new() { Opacity = 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12) };
    private Polyline? _line;
    private List<Point2>? _points;

    public StrokeCanvas()
    {
        BorderThickness = new Thickness(1);
        BorderBrush = SystemColors.ActiveBorderBrush;
        CornerRadius = new CornerRadius(6);
        Background = Brushes.Transparent;
        MinHeight = 180;
        var grid = new Grid();
        grid.Children.Add(_placeholder);
        grid.Children.Add(_canvas);
        Child = grid;
        _canvas.MouseDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseUp += OnUp;
        _canvas.LostMouseCapture += (_, _) => Finish();
    }

    public event Action<IReadOnlyList<Point2>>? StrokeCompleted;

    public string Placeholder
    {
        get => _placeholder.Text;
        set => _placeholder.Text = value;
    }

    public void Show(IReadOnlyList<Point2> points)
    {
        _canvas.Children.Clear();
        if (points.Count < 2) return;
        var w = Math.Max(10, _canvas.ActualWidth - 20);
        var h = Math.Max(10, _canvas.ActualHeight - 20);
        double minX = points.Min(p => p.X), minY = points.Min(p => p.Y);
        var size = Math.Max(points.Max(p => p.X) - minX, points.Max(p => p.Y) - minY);
        var k = size > 0 ? Math.Min(w, h) / size : 1;
        var line = NewLine();
        foreach (var p in points) line.Points.Add(new Point(10 + ((p.X - minX) * k), 10 + ((p.Y - minY) * k)));
        _canvas.Children.Add(line);
    }

    private Polyline NewLine() => new()
    {
        Stroke = SystemColors.AccentColorBrush,
        StrokeThickness = 3,
        StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
    };

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;
        _canvas.Children.Clear();
        _line = NewLine();
        _canvas.Children.Add(_line);
        _points = new List<Point2>();
        Add(e.GetPosition(_canvas));
        _canvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_points is null) return;
        Add(e.GetPosition(_canvas));
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_points is null) return;
        Add(e.GetPosition(_canvas));
        e.Handled = true;
        _canvas.ReleaseMouseCapture();
    }

    private void Finish()
    {
        var pts = _points;
        _points = null;
        if (pts is null || pts.Count < 3) return;
        var len = 0.0;
        for (var i = 1; i < pts.Count; i++) len += pts[i - 1].DistanceTo(pts[i]);
        if (len < 20) return; // a click, not a stroke
        StrokeCompleted?.Invoke(pts);
    }

    private void Add(Point p)
    {
        _points!.Add(new Point2(p.X, p.Y));
        _line!.Points.Add(p);
    }
}

/// <summary>Small preview of a stored sample; the dot marks where the stroke starts (direction matters).</summary>
public sealed class GestureThumb : FrameworkElement
{
    public static readonly DependencyProperty SampleProperty = DependencyProperty.Register(
        nameof(Sample), typeof(object), typeof(GestureThumb), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>A flat [x0,y0,...] sample. Typed as object because WPF templates reject array-typed properties.</summary>
    public object? Sample
    {
        get => GetValue(SampleProperty);
        set => SetValue(SampleProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(Width) || double.IsNaN(Width) ? 48 : Width, double.IsNaN(Height) ? 48 : Height);

    private static Color s_penColor;
    private static Pen? s_pen;

    private static Pen AccentPen()
    {
        var color = SystemColors.AccentColor;
        if (s_pen is not null && s_penColor == color) return s_pen;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        s_penColor = color;
        s_pen = pen;
        return pen;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        if (Sample is not double[] s || s.Length < 4) return;
        var pad = 6.0;
        var w = ActualWidth - (2 * pad);
        var h = ActualHeight - (2 * pad);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        for (var i = 0; i + 1 < s.Length; i += 2)
        {
            minX = Math.Min(minX, s[i]); maxX = Math.Max(maxX, s[i]);
            minY = Math.Min(minY, s[i + 1]); maxY = Math.Max(maxY, s[i + 1]);
        }

        var size = Math.Max(maxX - minX, maxY - minY);
        var k = size > 0 ? Math.Min(w, h) / size : 1;
        var ox = pad + ((w - ((maxX - minX) * k)) / 2);
        var oy = pad + ((h - ((maxY - minY) * k)) / 2);
        Point P(int i) => new(ox + ((s[i] - minX) * k), oy + ((s[i + 1] - minY) * k));
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(P(0), false, false);
            for (var i = 2; i + 1 < s.Length; i += 2) ctx.LineTo(P(i), true, true);
        }

        geo.Freeze();
        dc.DrawGeometry(null, AccentPen(), geo);
        dc.DrawEllipse(Brushes.OrangeRed, null, P(0), 3.5, 3.5);
    }
}
