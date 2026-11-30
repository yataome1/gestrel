using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Gestrel.Core.Config;
using Gestrel.Core.Geometry;
using Gestrel.Core.Recognition;
using RockerKind = Gestrel.Core.Input.RockerKind;

namespace Gestrel.Settings.Controls;

/// <summary>
/// Drawing and preview surface for Learning Mode. Accepts local mouse strokes (fallback when the
/// daemon is not running), displays completed or streamed strokes with directional arrows, and
/// supports animated trajectory playback over a translucent reference guide.
/// </summary>
public sealed class StrokeCanvas : Border
{
    private const double AnimationDurationMs = 900.0;

    private readonly Canvas _canvas = new() { Background = Brushes.Transparent, ClipToBounds = true };
    private readonly GestureThumb _referencePreview = new() { IsHitTestVisible = false, Margin = new Thickness(4), Opacity = 0.24 };
    private readonly GestureThumb _preview = new() { IsHitTestVisible = false, Margin = new Thickness(4) };
    private readonly TextBlock _placeholder = new()
    {
        Opacity = 0.55,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(14),
        IsHitTestVisible = false,
    };

    private readonly DispatcherTimer _animTimer;
    private readonly Stopwatch _animWatch = new();
    private Action? _animCompleted;
    private Polyline? _line;
    private List<Point2>? _points;

    public StrokeCanvas()
    {
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "GestrelBorderBrush");
        CornerRadius = new CornerRadius(6);
        Background = Brushes.Transparent;
        MinHeight = 120;
        var grid = new Grid();
        grid.Children.Add(_placeholder);
        grid.Children.Add(_referencePreview);
        grid.Children.Add(_preview);
        grid.Children.Add(_canvas);
        Child = grid;
        _canvas.MouseDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseUp += OnUp;
        _canvas.LostMouseCapture += (_, _) => Finish();

        _animTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _animTimer.Tick += OnAnimTick;
    }

    public event Action<IReadOnlyList<Point2>>? StrokeCompleted;

    public string Placeholder
    {
        get => _placeholder.Text;
        set => _placeholder.Text = value;
    }

    public void SetReference(double[]? flatSample)
    {
        _referencePreview.Sample = flatSample;
        UpdatePlaceholderVisibility();
    }

    public void PlayAnimation(double[]? flatSample, Action? onCompleted = null)
    {
        StopAnimation();
        if (flatSample is not { Length: >= 4 })
        {
            Clear();
            return;
        }

        _canvas.Children.Clear();
        _referencePreview.Sample = flatSample;
        _preview.Sample = flatSample;
        _preview.Progress = 0.0;
        _animCompleted = onCompleted;
        UpdatePlaceholderVisibility();

        _animWatch.Restart();
        _animTimer.Start();
    }

    public void StopAnimation()
    {
        if (_animTimer.IsEnabled) _animTimer.Stop();
        _animWatch.Reset();
        _animCompleted = null;
        _preview.Progress = 1.0;
    }

    public void Show(double[]? flatSample)
    {
        StopAnimation();
        _canvas.Children.Clear();
        _preview.Sample = flatSample;
        _preview.Progress = 1.0;
        UpdatePlaceholderVisibility();
    }

    public void Show(IReadOnlyList<Point2> points)
    {
        if (points.Count < 2)
        {
            Clear();
            return;
        }

        Show(StrokeMath.ToFlat(points));
    }

    public void Clear()
    {
        StopAnimation();
        _canvas.Children.Clear();
        _preview.Sample = null;
        UpdatePlaceholderVisibility();
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        var p = Math.Clamp(_animWatch.Elapsed.TotalMilliseconds / AnimationDurationMs, 0.0, 1.0);
        _preview.Progress = p;
        if (p >= 1.0)
        {
            var cb = _animCompleted;
            StopAnimation();
            cb?.Invoke();
        }
    }

    private void UpdatePlaceholderVisibility()
    {
        var hasPreview = _preview.Sample is double[] s1 && s1.Length >= 4;
        var hasRef = _referencePreview.Sample is double[] s2 && s2.Length >= 4;
        _placeholder.Visibility = (hasPreview || hasRef) ? Visibility.Collapsed : Visibility.Visible;
    }

    private Polyline NewLine() => new()
    {
        Stroke = (Application.Current?.TryFindResource("GestrelAccentBrush") as Brush) ?? SystemColors.AccentColorBrush,
        StrokeThickness = 3,
        StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
    };

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;
        StopAnimation();
        _canvas.Children.Clear();
        _preview.Sample = null;
        _placeholder.Visibility = Visibility.Collapsed;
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
        if (pts is null || pts.Count < 3)
        {
            if (_preview.Sample is null) Clear();
            return;
        }

        var len = 0.0;
        for (var i = 1; i < pts.Count; i++) len += pts[i - 1].DistanceTo(pts[i]);
        if (len < 20)
        {
            if (_preview.Sample is null) Clear();
            return;
        }

        Show(pts);
        StrokeCompleted?.Invoke(pts);
    }

    private void Add(Point p)
    {
        _points!.Add(new Point2(p.X, p.Y));
        _line!.Points.Add(p);
    }
}

/// <summary>
/// Renders a gesture stroke with clear direction cues: orange-red start dot, accent path,
/// filled end arrowhead, mid-path directional chevrons, and clean visual separation for
/// retraced back-and-forth strokes (e.g. Up-Down, Left-Right).
/// </summary>
public sealed class GestureThumb : FrameworkElement
{
    public static readonly DependencyProperty SampleProperty = DependencyProperty.Register(
        nameof(Sample), typeof(object), typeof(GestureThumb), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(GestureKind), typeof(GestureThumb), new FrameworkPropertyMetadata(GestureKind.Stroke, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GestureNameProperty = DependencyProperty.Register(
        nameof(GestureName), typeof(string), typeof(GestureThumb), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(GestureThumb), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly SolidColorBrush s_startBrush = CreateFrozenBrush(Color.FromRgb(0xE8, 0x5D, 0x2A));
    private static readonly Pen s_startStemPen = CreateFrozenPen(Color.FromRgb(0xE8, 0x5D, 0x2A), 2.0);
    private static readonly Pen s_startHaloPen = CreateFrozenPen(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF), 1.0);
    private static readonly Pen s_mouseOutlinePen = CreateFrozenPen(Color.FromArgb(0xB0, 0x80, 0x80, 0x80), 1.5);
    private static readonly Dictionary<(Color, int), Pen> s_penCache = new();
    private static Color s_accentBrushColor;
    private static SolidColorBrush? s_accentBrush;

    /// <summary>A flat [x0,y0,...] sample. Typed as object because WPF templates reject array-typed properties.</summary>
    public object? Sample
    {
        get => GetValue(SampleProperty);
        set => SetValue(SampleProperty, value);
    }

    public GestureKind Kind
    {
        get => GetValue(KindProperty) is GestureKind kind ? kind : GestureKind.Stroke;
        set => SetValue(KindProperty, value);
    }

    public string? GestureName
    {
        get => GetValue(GestureNameProperty) as string;
        set => SetValue(GestureNameProperty, value);
    }

    /// <summary>0..1 playback progress along the stroke path (default 1.0 renders the complete gesture).</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty) is double p ? p : 1.0;
        set => SetValue(ProgressProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsNaN(Width) ? (double.IsInfinity(availableSize.Width) ? 48 : availableSize.Width) : Width;
        var h = double.IsNaN(Height) ? (double.IsInfinity(availableSize.Height) ? 48 : availableSize.Height) : Height;
        return new Size(w, h);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var minDim = Math.Min(ActualWidth, ActualHeight);
        if (minDim < 12) return;

        if (Kind == GestureKind.Rocker)
        {
            var rocker = BuiltInGestures.TryParseRocker(GestureName, out var rk) ? rk : RockerKind.Left;
            DrawRockerIcon(drawingContext, ActualWidth, ActualHeight, minDim, rocker);
            return;
        }

        if (Sample is not double[] s || s.Length < 4) return;

        var pad = Math.Clamp(minDim * 0.15, 4.0, 14.0);
        var w = ActualWidth - (2 * pad);
        var h = ActualHeight - (2 * pad);
        if (w <= 1 || h <= 1) return;

        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        for (var i = 0; i + 1 < s.Length; i += 2)
        {
            minX = Math.Min(minX, s[i]); maxX = Math.Max(maxX, s[i]);
            minY = Math.Min(minY, s[i + 1]); maxY = Math.Max(maxY, s[i + 1]);
        }

        var spanX = maxX - minX;
        var spanY = maxY - minY;
        var primarySpan = Math.Max(spanX, spanY);
        var minorSpan = Math.Min(spanX, spanY);
        var k = primarySpan > double.Epsilon ? Math.Min(w, h) / primarySpan : 1.0;
        var ox = pad + ((w - (spanX * k)) / 2);
        var oy = pad + ((h - (spanY * k)) / 2);

        var count = s.Length / 2;
        var pts = new Point[count];
        for (var i = 0; i < count; i++)
            pts[i] = new Point(ox + ((s[2 * i] - minX) * k), oy + ((s[(2 * i) + 1] - minY) * k));

        var rawLen = PathLength(pts);
        var isHairpin = primarySpan > 1e-3 && minorSpan < primarySpan * 0.16 && rawLen > (primarySpan * k * 1.45);
        var turnIndex = -1;
        if (isHairpin)
            pts = SeparateHairpin(pts, Math.Clamp(minDim * 0.12, 2.8, 7.0), out turnIndex);

        var strokeThickness = Math.Clamp(minDim * 0.048, 1.8, 3.2);
        var accentBrush = GetAccentBrush();
        var accentPen = GetAccentPen(strokeThickness);
        var arrowLen = Math.Clamp(minDim * 0.21, 5.5, 11.5);
        var dotR = Math.Clamp(minDim * 0.07, 2.3, 4.4);

        var cum = CumulativeLengths(pts);
        var totalLen = cum[^1];
        var progress = Math.Clamp(Progress, 0.0, 1.0);

        if (progress < 0.999 && totalLen > 1e-3)
        {
            var sliced = SliceByLength(pts, cum, totalLen * progress);
            if (sliced.Length >= 2)
            {
                var animGeo = new StreamGeometry();
                using (var ctx = animGeo.Open())
                {
                    ctx.BeginFigure(sliced[0], false, false);
                    for (var i = 1; i < sliced.Length; i++) ctx.LineTo(sliced[i], true, true);
                }

                animGeo.Freeze();
                drawingContext.DrawGeometry(null, accentPen, animGeo);
            }

            // Moving tip dot + start dot
            var tip = sliced[^1];
            var tipR = Math.Clamp(minDim * 0.06, 2.5, 5.0);
            drawingContext.DrawEllipse(accentBrush, s_startHaloPen, tip, tipR, tipR);
            drawingContext.DrawEllipse(s_startBrush, s_startHaloPen, pts[0], dotR, dotR);
            return;
        }

        // Draw main path
        var pathGeo = new StreamGeometry();
        using (var ctx = pathGeo.Open())
        {
            ctx.BeginFigure(pts[0], false, false);
            for (var i = 1; i < pts.Length; i++) ctx.LineTo(pts[i], true, true);
        }

        pathGeo.Freeze();
        drawingContext.DrawGeometry(null, accentPen, pathGeo);

        // Draw mid-path directional chevrons
        if (minDim >= 34 && totalLen > 1e-3)
        {
            var chevLen = arrowLen * 0.62;
            var chevPen = GetAccentPen(Math.Max(1.5, strokeThickness * 0.85));
            if (isHairpin && turnIndex > 0 && turnIndex + 1 < pts.Length)
            {
                var leg1Mid = cum[turnIndex] * 0.52;
                var leg2Mid = cum[turnIndex + 1] + ((totalLen - cum[turnIndex + 1]) * 0.45);
                DrawChevronAt(drawingContext, pts, cum, leg1Mid, chevLen, chevPen);
                DrawChevronAt(drawingContext, pts, cum, leg2Mid, chevLen, chevPen);
            }
            else if (totalLen >= arrowLen * 5.2)
            {
                DrawChevronAt(drawingContext, pts, cum, totalLen * 0.35, chevLen, chevPen, skipSharpCorners: true);
                DrawChevronAt(drawingContext, pts, cum, totalLen * 0.68, chevLen, chevPen, skipSharpCorners: true);
            }
            else if (totalLen >= arrowLen * 2.8)
            {
                DrawChevronAt(drawingContext, pts, cum, totalLen * 0.5, chevLen, chevPen, skipSharpCorners: true);
            }
        }

        // Draw filled end arrowhead
        if (TryEndDirection(pts, Math.Max(2.5, arrowLen * 0.45), out var ux, out var uy))
        {
            var tip = pts[^1];
            var halfW = arrowLen * 0.52;
            var bx = tip.X - (ux * arrowLen);
            var by = tip.Y - (uy * arrowLen);
            var px = -uy * halfW;
            var py = ux * halfW;
            var head = new StreamGeometry();
            using (var ctx = head.Open())
            {
                ctx.BeginFigure(tip, true, true);
                ctx.LineTo(new Point(bx + px, by + py), false, false);
                ctx.LineTo(new Point(bx - px, by - py), false, false);
            }

            head.Freeze();
            drawingContext.DrawGeometry(accentBrush, null, head);
        }

        // Draw start dot on top
        drawingContext.DrawEllipse(s_startBrush, s_startHaloPen, pts[0], dotR, dotR);
    }

    private static Point[] SliceByLength(Point[] pts, double[] cum, double targetLen)
    {
        if (targetLen <= 0 || pts.Length < 2) return [pts[0]];
        var list = new List<Point> { pts[0] };
        for (var i = 1; i < pts.Length; i++)
        {
            if (cum[i] < targetLen)
            {
                list.Add(pts[i]);
            }
            else
            {
                var seg = cum[i] - cum[i - 1];
                var t = seg > 1e-6 ? Math.Clamp((targetLen - cum[i - 1]) / seg, 0.0, 1.0) : 1.0;
                list.Add(new Point(
                    pts[i - 1].X + ((pts[i].X - pts[i - 1].X) * t),
                    pts[i - 1].Y + ((pts[i].Y - pts[i - 1].Y) * t)));
                break;
            }
        }

        return list.ToArray();
    }

    private static Point[] SeparateHairpin(Point[] pts, double offset, out int turnIndex)
    {
        turnIndex = 0;
        var maxDistSq = -1.0;
        for (var i = 1; i < pts.Length; i++)
        {
            var dx = pts[i].X - pts[0].X;
            var dy = pts[i].Y - pts[0].Y;
            var d = (dx * dx) + (dy * dy);
            if (d > maxDistSq)
            {
                maxDistSq = d;
                turnIndex = i;
            }
        }

        if (turnIndex <= 0 || turnIndex >= pts.Length - 1 || maxDistSq < 1e-6)
            return pts;

        var dist = Math.Sqrt(maxDistSq);
        var dx1 = (pts[turnIndex].X - pts[0].X) / dist;
        var dy1 = (pts[turnIndex].Y - pts[0].Y) / dist;
        var px = -dy1 * offset;
        var py = dx1 * offset;

        var separated = new Point[pts.Length + 1];
        for (var i = 0; i <= turnIndex; i++)
            separated[i] = new Point(pts[i].X - px, pts[i].Y - py);
        for (var i = turnIndex; i < pts.Length; i++)
            separated[i + 1] = new Point(pts[i].X + px, pts[i].Y + py);
        return separated;
    }

    private static double PathLength(Point[] pts)
    {
        var total = 0.0;
        for (var i = 1; i < pts.Length; i++) total += Dist(pts[i - 1], pts[i]);
        return total;
    }

    private static double[] CumulativeLengths(Point[] pts)
    {
        var cum = new double[pts.Length];
        for (var i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + Dist(pts[i - 1], pts[i]);
        return cum;
    }

    private static double Dist(Point a, Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static bool TryEndDirection(Point[] pts, double lookback, out double ux, out double uy)
    {
        var end = pts[^1];
        for (var i = pts.Length - 2; i >= 0; i--)
        {
            var dx = end.X - pts[i].X;
            var dy = end.Y - pts[i].Y;
            var d = Math.Sqrt((dx * dx) + (dy * dy));
            if (d >= lookback || i == 0)
            {
                if (d < 1e-6)
                {
                    ux = uy = 0;
                    return false;
                }

                ux = dx / d;
                uy = dy / d;
                return true;
            }
        }

        ux = uy = 0;
        return false;
    }

    private static void DrawChevronAt(DrawingContext dc, Point[] pts, double[] cum, double targetDist, double chevLen, Pen pen, bool skipSharpCorners = false)
    {
        var total = cum[^1];
        if (targetDist <= 1.0 || targetDist >= total - 1.0) return;
        var pos = SampleAt(pts, cum, targetDist);
        var before = SampleAt(pts, cum, Math.Max(0, targetDist - 2.5));
        var after = SampleAt(pts, cum, Math.Min(total, targetDist + 2.5));

        if (skipSharpCorners)
        {
            var dx1 = pos.X - before.X;
            var dy1 = pos.Y - before.Y;
            var dx2 = after.X - pos.X;
            var dy2 = after.Y - pos.Y;
            var d1 = Math.Sqrt((dx1 * dx1) + (dy1 * dy1));
            var d2 = Math.Sqrt((dx2 * dx2) + (dy2 * dy2));
            if (d1 < 1e-3 || d2 < 1e-3) return;
            var cos = ((dx1 * dx2) + (dy1 * dy2)) / (d1 * d2);
            if (cos < 0.78) return; // avoid cluttering sharp corners
        }

        var dx = after.X - before.X;
        var dy = after.Y - before.Y;
        var d = Math.Sqrt((dx * dx) + (dy * dy));
        if (d < 1e-4) return;
        var ux = dx / d;
        var uy = dy / d;
        var halfW = chevLen * 0.58;
        var bx = pos.X - (ux * chevLen);
        var by = pos.Y - (uy * chevLen);
        var px = -uy * halfW;
        var py = ux * halfW;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(bx + px, by + py), false, false);
            ctx.LineTo(pos, true, true);
            ctx.LineTo(new Point(bx - px, by - py), true, true);
        }

        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private static Point SampleAt(Point[] pts, double[] cum, double dist)
    {
        for (var i = 1; i < pts.Length; i++)
        {
            if (cum[i] >= dist)
            {
                var seg = cum[i] - cum[i - 1];
                if (seg < 1e-6) return pts[i];
                var t = (dist - cum[i - 1]) / seg;
                return new Point(pts[i - 1].X + ((pts[i].X - pts[i - 1].X) * t), pts[i - 1].Y + ((pts[i].Y - pts[i - 1].Y) * t));
            }
        }

        return pts[^1];
    }

    private static Color ResolveAccentColor() =>
        (Application.Current?.TryFindResource("GestrelAccentBrush") as SolidColorBrush)?.Color
        ?? SystemColors.AccentColor;

    private static SolidColorBrush GetAccentBrush()
    {
        var color = ResolveAccentColor();
        if (s_accentBrush is not null && s_accentBrushColor == color) return s_accentBrush;
        s_accentBrush = CreateFrozenBrush(color);
        s_accentBrushColor = color;
        return s_accentBrush;
    }

    private static Pen GetAccentPen(double thickness)
    {
        var color = ResolveAccentColor();
        var bucket = (int)Math.Round(thickness * 4);
        var key = (color, bucket);
        if (s_penCache.TryGetValue(key, out var pen)) return pen;
        if (s_penCache.Count > 16) s_penCache.Clear();
        pen = CreateFrozenPen(color, bucket / 4.0);
        s_penCache[key] = pen;
        return pen;
    }

    private static void DrawRockerIcon(DrawingContext dc, double width, double height, double minDim, RockerKind rocker)
    {
        var pad = Math.Clamp(minDim * 0.12, 3.0, 12.0);
        var mh = height - (2 * pad);
        var mw = mh * 0.68;
        if (mw > width - (2 * pad))
        {
            mw = width - (2 * pad);
            mh = mw / 0.68;
        }

        var left = (width - mw) / 2;
        var top = (height - mh) / 2;
        var rx = mw * 0.44;
        var splitY = top + (mh * 0.44);
        var midX = left + (mw / 2);

        // Clip button fills to the rounded mouse body silhouette.
        var bodyClip = new RectangleGeometry(new Rect(left, top, mw, mh), rx, rx);
        bodyClip.Freeze();
        dc.PushClip(bodyClip);
        try
        {
            // Right mouse button (held): accent fill.
            dc.DrawRectangle(GetAccentBrush(), null, new Rect(midX, top, mw / 2, splitY - top));
            if (rocker == RockerKind.Left)
            {
                // Left mouse button (click): warm orange-red fill.
                dc.DrawRectangle(s_startBrush, null, new Rect(left, top, mw / 2, splitY - top));
            }
        }
        finally
        {
            dc.Pop();
        }

        // Mouse outline and button dividers.
        dc.DrawRoundedRectangle(null, s_mouseOutlinePen, new Rect(left, top, mw, mh), rx, rx);
        dc.DrawLine(s_mouseOutlinePen, new Point(left + 1, splitY), new Point(left + mw - 1, splitY));
        dc.DrawLine(s_mouseOutlinePen, new Point(midX, top + 1), new Point(midX, splitY));

        switch (rocker)
        {
            case RockerKind.Left:
                if (minDim >= 36)
                {
                    var r = Math.Clamp(minDim * 0.045, 2.0, 4.0);
                    dc.DrawEllipse(Brushes.White, null, new Point(left + (mw * 0.27), top + ((splitY - top) * 0.56)), r, r);
                }

                break;

            case RockerKind.Middle:
                {
                    var ww = Math.Max(3.2, mw * 0.22);
                    var wh = Math.Max(5.5, (splitY - top) * 0.62);
                    var wy = top + ((splitY - top - wh) * 0.55);
                    dc.DrawRoundedRectangle(s_startBrush, s_startHaloPen, new Rect(midX - (ww / 2), wy, ww, wh), ww / 2, ww / 2);
                    break;
                }

            case RockerKind.X1:
            case RockerKind.X2:
                {
                    var sw = Math.Max(3.0, mw * 0.18);
                    var sh = Math.Max(3.6, mh * 0.14);
                    var sx = left - (sw * 0.45);
                    var x2Rect = new Rect(sx, top + (mh * 0.49), sw, sh);
                    var x1Rect = new Rect(sx, top + (mh * 0.67), sw, sh);
                    dc.DrawRoundedRectangle(rocker == RockerKind.X2 ? s_startBrush : null, rocker == RockerKind.X2 ? s_startHaloPen : s_mouseOutlinePen, x2Rect, 1.5, 1.5);
                    dc.DrawRoundedRectangle(rocker == RockerKind.X1 ? s_startBrush : null, rocker == RockerKind.X1 ? s_startHaloPen : s_mouseOutlinePen, x1Rect, 1.5, 1.5);
                    break;
                }

            case RockerKind.WheelUp:
            case RockerKind.WheelDown:
                {
                    var ww = Math.Max(2.8, mw * 0.20);
                    var wh = Math.Max(5.0, (splitY - top) * 0.56);
                    var wy = top + ((splitY - top - wh) * 0.55);
                    dc.DrawRoundedRectangle(s_startBrush, s_startHaloPen, new Rect(midX - (ww / 2), wy, ww, wh), ww / 2, ww / 2);

                    var lowerH = (top + mh) - splitY;
                    var cy = splitY + (lowerH * 0.50);
                    var halfSpan = Math.Max(3.2, lowerH * 0.30);
                    var headHalfW = Math.Max(2.8, mw * 0.21);
                    var headH = Math.Max(3.2, halfSpan * 0.95);
                    var up = rocker == RockerKind.WheelUp;
                    var tipY = up ? cy - halfSpan : cy + halfSpan;
                    var tailY = up ? cy + halfSpan : cy - halfSpan;
                    var baseY = up ? tipY + headH : tipY - headH;

                    dc.DrawLine(s_startStemPen, new Point(midX, tailY), new Point(midX, baseY));
                    var arrow = new StreamGeometry();
                    using (var ctx = arrow.Open())
                    {
                        ctx.BeginFigure(new Point(midX, tipY), true, true);
                        ctx.LineTo(new Point(midX - headHalfW, baseY), false, false);
                        ctx.LineTo(new Point(midX + headHalfW, baseY), false, false);
                    }

                    arrow.Freeze();
                    dc.DrawGeometry(s_startBrush, null, arrow);
                    break;
                }
        }
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private static Pen CreateFrozenPen(Color color, double thickness)
    {
        var p = new Pen(CreateFrozenBrush(color), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        p.Freeze();
        return p;
    }
}
