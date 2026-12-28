using System.Windows;
using System.Windows.Media;

namespace DayNew.Core;

/// <summary>
/// Apple 连续曲率（Squircle / Figma cornerSmoothing）矢量几何生成器。
/// 默认 smoothing = 0.6（iOS / macOS 常用平滑度）；smoothing &lt;= 0.005 时退化为标准圆弧。
/// </summary>
public static class SquircleGeometry
{
    private const double Sqrt2 = 1.4142135623730951;

    private readonly record struct CornerParams(double R, double P, double A, double B, double C, double D);

    private static CornerParams ComputeCorner(double radius, double smoothing, double maxLen)
    {
        var r = Math.Clamp(radius, 0, maxLen * 0.5);
        if (r <= 0.01) return default;

        var s = Math.Clamp(smoothing, 0, 1);
        var p = Math.Min(maxLen * 0.5, (1.0 + s) * r);
        var effS = r > 0 ? Math.Max(0, (p / r) - 1.0) : 0;

        var arcDeg = 90.0 * (1.0 - effS);
        var arcRad = arcDeg * Math.PI / 180.0;
        var bezDeg = (90.0 - arcDeg) * 0.5;
        var bezRad = bezDeg * Math.PI / 180.0;

        var p3p4 = r * Math.Tan(bezRad * 0.5);
        var arcSec = Math.Sin(arcRad * 0.5) * r * Sqrt2;
        var c = p3p4 * Math.Cos(bezRad);
        var d = c * Math.Tan(bezRad);
        var b = (p - arcSec - c - d) / 3.0;
        if (b < 0) b = 0;
        var a = 2.0 * b;

        return new CornerParams(r, p, a, b, c, d);
    }

    public static StreamGeometry Build(double width, double height, CornerRadius radius, double smoothing = 0.6, double inset = 0)
    {
        var geom = new StreamGeometry();
        var iw = width - inset * 2.0;
        var ih = height - inset * 2.0;
        if (iw <= 0.01 || ih <= 0.01)
        {
            geom.Freeze();
            return geom;
        }

        var x0 = inset;
        var y0 = inset;
        var minSide = Math.Min(iw, ih);
        var s = Math.Clamp(smoothing, 0, 1);

        var pTL = ComputeCorner(Math.Max(0, radius.TopLeft - inset), s, minSide);
        var pTR = ComputeCorner(Math.Max(0, radius.TopRight - inset), s, minSide);
        var pBR = ComputeCorner(Math.Max(0, radius.BottomRight - inset), s, minSide);
        var pBL = ComputeCorner(Math.Max(0, radius.BottomLeft - inset), s, minSide);

        using var ctx = geom.Open();
        ctx.BeginFigure(new Point(x0 + pTL.P, y0), isFilled: true, isClosed: true);

        // 顶边 -> 右上角
        ctx.LineTo(new Point(x0 + iw - pTR.P, y0), isStroked: true, isSmoothJoin: true);
        if (pTR.R > 0.01)
        {
            if (s <= 0.005)
            {
                ctx.ArcTo(new Point(x0 + iw, y0 + pTR.R), new Size(pTR.R, pTR.R), 0, false, SweepDirection.Clockwise, true, true);
            }
            else
            {
                ctx.BezierTo(
                    new Point(x0 + iw - (pTR.P - pTR.A), y0),
                    new Point(x0 + iw - (pTR.P - pTR.A - pTR.B), y0),
                    new Point(x0 + iw - (pTR.P - pTR.A - pTR.B - pTR.C), y0 + pTR.D),
                    isStroked: true, isSmoothJoin: true);
                ctx.ArcTo(
                    new Point(x0 + iw - pTR.D, y0 + (pTR.P - pTR.A - pTR.B - pTR.C)),
                    new Size(pTR.R, pTR.R), 0, false, SweepDirection.Clockwise, true, true);
                ctx.BezierTo(
                    new Point(x0 + iw, y0 + (pTR.P - pTR.A - pTR.B)),
                    new Point(x0 + iw, y0 + (pTR.P - pTR.A)),
                    new Point(x0 + iw, y0 + pTR.P),
                    isStroked: true, isSmoothJoin: true);
            }
        }

        // 右边 -> 右下角
        ctx.LineTo(new Point(x0 + iw, y0 + ih - pBR.P), isStroked: true, isSmoothJoin: true);
        if (pBR.R > 0.01)
        {
            if (s <= 0.005)
            {
                ctx.ArcTo(new Point(x0 + iw - pBR.R, y0 + ih), new Size(pBR.R, pBR.R), 0, false, SweepDirection.Clockwise, true, true);
            }
            else
            {
                ctx.BezierTo(
                    new Point(x0 + iw, y0 + ih - (pBR.P - pBR.A)),
                    new Point(x0 + iw, y0 + ih - (pBR.P - pBR.A - pBR.B)),
                    new Point(x0 + iw - pBR.D, y0 + ih - (pBR.P - pBR.A - pBR.B - pBR.C)),
                    isStroked: true, isSmoothJoin: true);
                ctx.ArcTo(
                    new Point(x0 + iw - (pBR.P - pBR.A - pBR.B - pBR.C), y0 + ih - pBR.D),
                    new Size(pBR.R, pBR.R), 0, false, SweepDirection.Clockwise, true, true);
                ctx.BezierTo(
                    new Point(x0 + iw - (pBR.P - pBR.A - pBR.B), y0 + ih),
                    new Point(x0 + iw - (pBR.P - pBR.A), y0 + ih),
                    new Point(x0 + iw - pBR.P, y0 + ih),
                    isStroked: true, isSmoothJoin: true);
            }
        }

        // 底边 -> 左下角
        ctx.LineTo(new Point(x0 + pBL.P, y0 + ih), isStroked: true, isSmoothJoin: true);
        if (pBL.R > 0.01)
        {
            if (s <= 0.005)
            {
                ctx.ArcTo(new Point(x0, y0 + ih - pBL.R), new Size(pBL.R, pBL.R), 0, false, SweepDirection.Clockwise, true, true);
            }
            else
            {
                ctx.BezierTo(
                    new Point(x0 + (pBL.P - pBL.A), y0 + ih),
                    new Point(x0 + (pBL.P - pBL.A - pBL.B), y0 + ih),
                    new Point(x0 + (pBL.P - pBL.A - pBL.B - pBL.C), y0 + ih - pBL.D),
                    isStroked: true, isSmoothJoin: true);
                ctx.ArcTo(
                    new Point(x0 + pBL.D, y0 + ih - (pBL.P - pBL.A - pBL.B - pBL.C)),
                    new Size(pBL.R, pBL.R), 0, false, SweepDirection.Clockwise, true, true);
                ctx.BezierTo(
                    new Point(x0, y0 + ih - (pBL.P - pBL.A - pBL.B)),
                    new Point(x0, y0 + ih - (pBL.P - pBL.A)),
                    new Point(x0, y0 + ih - pBL.P),
                    isStroked: true, isSmoothJoin: true);
            }
        }

        // 左边 -> 左上角
        ctx.LineTo(new Point(x0, y0 + pTL.P), isStroked: true, isSmoothJoin: true);
        if (pTL.R > 0.01)
        {
            if (s <= 0.005)
            {
                ctx.ArcTo(new Point(x0 + pTL.R, y0), new Size(pTL.R, pTL.R), 0, false, SweepDirection.Clockwise, true, true);
            }
            else
            {
                ctx.BezierTo(
                    new Point(x0, y0 + (pTL.P - pTL.A)),
                    new Point(x0, y0 + (pTL.P - pTL.A - pTL.B)),
                    new Point(x0 + pTL.D, y0 + (pTL.P - pTL.A - pTL.B - pTL.C)),
                    isStroked: true, isSmoothJoin: true);
                ctx.ArcTo(
                    new Point(x0 + (pTL.P - pTL.A - pTL.B - pTL.C), y0 + pTL.D),
                    new Size(pTL.R, pTL.R), 0, false, SweepDirection.Clockwise, true, true);
                ctx.BezierTo(
                    new Point(x0 + (pTL.P - pTL.A - pTL.B), y0),
                    new Point(x0 + (pTL.P - pTL.A), y0),
                    new Point(x0 + pTL.P, y0),
                    isStroked: true, isSmoothJoin: true);
            }
        }

        geom.Freeze();
        return geom;
    }

    public static CornerRadius ResolveAdaptive(CornerRadius baseRadius, double height, bool adaptive)
    {
        if (!adaptive) return baseRadius;
        double cap = height switch
        {
            < 34 => 6,
            < 52 => 10,
            _ => double.PositiveInfinity
        };
        if (double.IsPositiveInfinity(cap)) return baseRadius;
        return new CornerRadius(
            Math.Min(baseRadius.TopLeft, cap),
            Math.Min(baseRadius.TopRight, cap),
            Math.Min(baseRadius.BottomRight, cap),
            Math.Min(baseRadius.BottomLeft, cap));
    }
}
