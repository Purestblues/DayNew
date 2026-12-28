using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DayNew.Core;

/// <summary>
/// 继承自 Border 的 Apple 连续曲率容器，保持所有 as Border / 拖拽命中 / 布局逻辑 100% 兼容。
/// 浅色模式通过多层矢量影呈现柔和浮感（不使用 DropShadowEffect，避免 ClearType 文字发虚）；
/// 深色模式通过顶部 1px 极淡高光边立出层次。
/// </summary>
public class SquircleBorder : Border
{
    public static readonly DependencyProperty SmoothingProperty =
        DependencyProperty.Register(
            nameof(Smoothing),
            typeof(double),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(0.6, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ElevationProperty =
        DependencyProperty.Register(
            nameof(Elevation),
            typeof(int),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ClipToCornerProperty =
        DependencyProperty.Register(
            nameof(ClipToCorner),
            typeof(bool),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AdaptiveShortRadiusProperty =
        DependencyProperty.Register(
            nameof(AdaptiveShortRadius),
            typeof(bool),
            typeof(SquircleBorder),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Smoothing
    {
        get => (double)GetValue(SmoothingProperty);
        set => SetValue(SmoothingProperty, value);
    }

    public int Elevation
    {
        get => (int)GetValue(ElevationProperty);
        set => SetValue(ElevationProperty, value);
    }

    public bool ClipToCorner
    {
        get => (bool)GetValue(ClipToCornerProperty);
        set => SetValue(ClipToCornerProperty, value);
    }

    public bool AdaptiveShortRadius
    {
        get => (bool)GetValue(AdaptiveShortRadiusProperty);
        set => SetValue(AdaptiveShortRadiusProperty, value);
    }

    private Size _cachedSize;
    private CornerRadius _cachedRadius;
    private double _cachedSmoothing = -1;
    private double _cachedInset = -1;
    private StreamGeometry? _cachedFillGeom;
    private StreamGeometry? _cachedStrokeGeom;

    private static readonly (double Dy, double Spread, double Alpha)[] Elevation1Layers =
    [
        (1.0, 0.0, 0.042),
        (2.0, 1.2, 0.028),
        (3.5, 2.6, 0.016),
        (5.0, 4.0, 0.008)
    ];

    private static readonly (double Dy, double Spread, double Alpha)[] Elevation2Layers =
    [
        (2.0, 0.5, 0.055),
        (5.0, 3.0, 0.040),
        (9.0, 6.0, 0.024),
        (14.0, 10.0, 0.012)
    ];

    private CornerRadius EffectiveCornerRadius(double height)
        => SquircleGeometry.ResolveAdaptive(CornerRadius, height, AdaptiveShortRadius);

    private StreamGeometry GetFillGeometry(double w, double h, CornerRadius r, double s)
    {
        var size = new Size(w, h);
        if (_cachedFillGeom is null || _cachedSize != size || _cachedRadius != r || Math.Abs(_cachedSmoothing - s) > 0.0001)
        {
            _cachedSize = size;
            _cachedRadius = r;
            _cachedSmoothing = s;
            _cachedInset = -1;
            _cachedFillGeom = SquircleGeometry.Build(w, h, r, s, 0);
            _cachedStrokeGeom = null;
        }
        return _cachedFillGeom;
    }

    private StreamGeometry GetStrokeGeometry(double w, double h, CornerRadius r, double s, double inset)
    {
        var _ = GetFillGeometry(w, h, r, s);
        if (_cachedStrokeGeom is null || Math.Abs(_cachedInset - inset) > 0.0001)
        {
            _cachedInset = inset;
            _cachedStrokeGeom = SquircleGeometry.Build(w, h, r, s, inset);
        }
        return _cachedStrokeGeom;
    }

    protected override Geometry? GetLayoutClip(Size layoutSlotSize)
    {
        if (!ClipToCorner) return base.GetLayoutClip(layoutSlotSize);
        var w = ActualWidth > 0 ? ActualWidth : layoutSlotSize.Width;
        var h = ActualHeight > 0 ? ActualHeight : layoutSlotSize.Height;
        if (w <= 0.1 || h <= 0.1) return null;
        var r = EffectiveCornerRadius(h);
        return SquircleGeometry.Build(w, h, r, Smoothing, 0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0.1 || h <= 0.1) return;

        var r = EffectiveCornerRadius(h);
        var s = Math.Clamp(Smoothing, 0, 1);
        var bt = BorderThickness;
        var isUniform = Math.Abs(bt.Left - bt.Top) < 0.01
                        && Math.Abs(bt.Left - bt.Right) < 0.01
                        && Math.Abs(bt.Left - bt.Bottom) < 0.01;

        var hasZeroRadius = r.TopLeft <= 0.01 && r.TopRight <= 0.01 && r.BottomRight <= 0.01 && r.BottomLeft <= 0.01;
        if (hasZeroRadius)
        {
            base.OnRender(dc);
            return;
        }

        // 浅色模式多层柔和矢量影（零 BlurEffect，文字保持锐利 ClearType）
        if (Elevation > 0 && Background is not null && Background != Brushes.Transparent)
        {
            if (TryFindResource("CardShadowBase") is SolidColorBrush shadowBrush && shadowBrush.Color.A > 0)
            {
                var baseColor = shadowBrush.Color;
                var layers = Elevation >= 2 ? Elevation2Layers : Elevation1Layers;
                foreach (var (dy, spread, alpha) in layers)
                {
                    var sw = w + spread * 2.0;
                    var sh = h + spread * 2.0;
                    var sr = new CornerRadius(
                        r.TopLeft + spread,
                        r.TopRight + spread,
                        r.BottomRight + spread,
                        r.BottomLeft + spread);
                    var sg = SquircleGeometry.Build(sw, sh, sr, s, 0);
                    var sb = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * alpha), baseColor.R, baseColor.G, baseColor.B));
                    sb.Freeze();
                    dc.PushTransform(new TranslateTransform(-spread, dy - spread));
                    dc.DrawGeometry(sb, null, sg);
                    dc.Pop();
                }
            }
        }

        // 填充主体
        var fillGeom = GetFillGeometry(w, h, r, s);
        if (Background is not null && Background != Brushes.Transparent)
        {
            dc.DrawGeometry(Background, null, fillGeom);
        }

        // 描边
        if (BorderBrush is not null && BorderBrush != Brushes.Transparent)
        {
            if (isUniform && bt.Left > 0.01)
            {
                var t = bt.Left;
                var strokeGeom = GetStrokeGeometry(w, h, r, s, t * 0.5);
                var pen = new Pen(BorderBrush, t);
                pen.Freeze();
                dc.DrawGeometry(null, pen, strokeGeom);
            }
            else if (!isUniform)
            {
                if (bt.Left > 0.01)
                {
                    var pen = new Pen(BorderBrush, bt.Left); pen.Freeze();
                    dc.DrawLine(pen, new Point(bt.Left * 0.5, r.TopLeft), new Point(bt.Left * 0.5, Math.Max(r.TopLeft, h - r.BottomLeft)));
                }
                if (bt.Top > 0.01)
                {
                    var pen = new Pen(BorderBrush, bt.Top); pen.Freeze();
                    dc.DrawLine(pen, new Point(r.TopLeft, bt.Top * 0.5), new Point(Math.Max(r.TopLeft, w - r.TopRight), bt.Top * 0.5));
                }
                if (bt.Right > 0.01)
                {
                    var pen = new Pen(BorderBrush, bt.Right); pen.Freeze();
                    dc.DrawLine(pen, new Point(w - bt.Right * 0.5, r.TopRight), new Point(w - bt.Right * 0.5, Math.Max(r.TopRight, h - r.BottomRight)));
                }
                if (bt.Bottom > 0.01)
                {
                    var pen = new Pen(BorderBrush, bt.Bottom); pen.Freeze();
                    dc.DrawLine(pen, new Point(r.BottomLeft, h - bt.Bottom * 0.5), new Point(Math.Max(r.BottomLeft, w - r.BottomRight), h - bt.Bottom * 0.5));
                }
            }
        }

        // 深色模式顶部 1px 微高光线
        if (Elevation > 0 && Background is not null && Background != Brushes.Transparent)
        {
            if (TryFindResource("CardTopHighlight") is SolidColorBrush hiBrush && hiBrush.Color.A > 0)
            {
                var xPad = Math.Min(w * 0.5, Math.Max(r.TopLeft, r.TopRight) * (1.0 + s * 0.65));
                if (w - xPad * 2.0 > 6.0)
                {
                    var hiPen = new Pen(hiBrush, 1.0)
                    {
                        StartLineCap = PenLineCap.Round,
                        EndLineCap = PenLineCap.Round
                    };
                    hiPen.Freeze();
                    dc.DrawLine(hiPen, new Point(xPad, 1.0), new Point(w - xPad, 1.0));
                }
            }
        }
    }
}
