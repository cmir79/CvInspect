// UI 중립 그리기 목록(ViPrim)을 WPF DrawingContext 로 그리고, 글자 크기를 FormattedText 로 잰다.
// 무엇을 어디에 그릴지는 ViDrawBldr 가 정했다 — 여기는 프리미티브마다 WPF 호출 하나로 옮길 뿐이다.

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CvInspect.Display;

namespace CvInspect.Controls;

/// <summary>WPF 글자 측정 — 한 번 그리는 동안만 쓴다(DPI 가 바뀌면 새로 만든다).</summary>
internal sealed class CvDispTextPort(double pixelsPerDip) : ITextMetricPort
{
    public ViTextMetric Measure(string text, double sizeDip, ViFontRole role, ViPaint paint)
    {
        // 색은 재는 데 쓰이지 않는다 — 그릴 때 Draw 가 프리미티브의 색을 다시 입힌다(SetForegroundBrush). 그래서 고정 브러시로 재고
        // 라벨마다 브러시를 만들지 않는다.
        var ft = CvDispDrawAdp.Format(text, sizeDip, role, Brushes.White, pixelsPerDip);
        return new ViTextMetric(ft.Width, ft.Height, ft);
    }

    public ViBox? MeasureInk(in ViTextMetric metric, string text, double sizeDip, ViFontRole role, double x, double y)
    {
        var ft = metric.Tag as FormattedText ?? CvDispDrawAdp.Format(text, sizeDip, role, Brushes.White, pixelsPerDip);
        var ink = ft.BuildGeometry(new System.Windows.Point(x, y)).Bounds;
        return ink.IsEmpty ? null : new ViBox(ink.X, ink.Y, ink.Width, ink.Height);
    }
}

/// <summary>그리기 목록 → DrawingContext.</summary>
internal static class CvDispDrawAdp
{
    /// <summary>목록 순서대로 그린다. 펜은 이 호출 안에서 같은 값(색·굵기·점선)끼리 하나를 나눠 쓴다(얼려서 변경 추적 비용을 뺀다).
    /// 단색 브러시도 이 호출 안에서 같은 색(ViPaint)끼리 하나를 얼려 나눠 쓴다 — 색은 모두 ARGB 라 플랫폼 공용 브러시가 없다.
    /// 반투명 채움 브러시는 펜처럼 이 호출 안에서 (색, 알파) 끼리 하나를 나눠 쓴다 — 같은 색·불투명도의 영역이 많아도 브러시는 하나다.</summary>
    internal static void Draw(DrawingContext dc, IReadOnlyList<ViPrim> prims, double pixelsPerDip)
    {
        var brushes = new Dictionary<ViPaint, Brush>();
        var pens = new Dictionary<ViStroke, Pen>();
        var tints = new Dictionary<(ViPaint Paint, byte Alpha), Brush>();
        foreach (var prim in prims)
        {
            switch (prim)
            {
                case ViPrimLine line:
                    dc.DrawLine(PenOf(pens, brushes, line.Stroke), Pt(line.P1), Pt(line.P2));
                    break;
                case ViPrimPath path when path.Count >= 2:
                {
                    var geo = new StreamGeometry();
                    using (var ctx = geo.Open())
                    {
                        ctx.BeginFigure(Pt(path.Points[0]), isFilled: false, isClosed: path.IsClosed);
                        for (var i = 1; i < path.Count; i++) ctx.LineTo(Pt(path.Points[i]), isStroked: true, isSmoothJoin: false);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(null, PenOf(pens, brushes, path.Stroke), geo);
                    break;
                }
                case ViPrimFill fill when fill.Points.Length >= 3:
                {
                    var geo = new StreamGeometry();
                    using (var ctx = geo.Open())
                    {
                        ctx.BeginFigure(Pt(fill.Points[0]), isFilled: true, isClosed: true);
                        for (var i = 1; i < fill.Points.Length; i++) ctx.LineTo(Pt(fill.Points[i]), isStroked: false, isSmoothJoin: false);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(BrushOf(brushes, fill.Paint), null, geo);
                    break;
                }
                case ViPrimTint tint when tint.Count >= 3:
                {
                    // 채움 규칙을 짝홀로 못 박는다 — 렌더 규칙(ViOverlayRect·ViOverlayPoly.FillOpacity)이 그렇게 적혀 있고, 두 UI 가 같은 그림이어야 한다.
                    var geo = new StreamGeometry { FillRule = FillRule.EvenOdd };
                    using (var ctx = geo.Open())
                    {
                        ctx.BeginFigure(Pt(tint.Points[0]), isFilled: true, isClosed: true);
                        for (var i = 1; i < tint.Count; i++) ctx.LineTo(Pt(tint.Points[i]), isStroked: false, isSmoothJoin: false);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(TintOf(tints, tint.Paint, tint.Alpha), null, geo);
                    break;
                }
                case ViPrimBox box:
                    dc.DrawRectangle(BrushOf(brushes, box.Paint), null, new Rect(box.Box.X, box.Box.Y, box.Box.W, box.Box.H));
                    break;
                case ViPrimDot dot:
                    dc.DrawEllipse(BrushOf(brushes, dot.Paint), null, Pt(dot.Center), dot.Radius, dot.Radius);
                    break;
                case ViPrimText text:
                {
                    // 잰 객체를 다시 쓸 때도 색은 프리미티브가 정한다 — 잴 때 넘긴 색과 다르게 칠하는 목록이 생겨도 옛 색으로 그리지 않게.
                    var brush = BrushOf(brushes, text.Paint);
                    if (text.Metric?.Tag is FormattedText measured) measured.SetForegroundBrush(brush);
                    else measured = Format(text.Text, text.SizeDip, text.Role, brush, pixelsPerDip);
                    dc.DrawText(measured, Pt(text.Origin));
                    break;
                }
                case ViPrimClipPush clip:
                    dc.PushClip(new RectangleGeometry(new Rect(clip.Box.X, clip.Box.Y, clip.Box.W, clip.Box.H)));
                    break;
                case ViPrimClipPop:
                    dc.Pop();
                    break;
            }
        }
    }

    private static System.Windows.Point Pt((double X, double Y) p) => new(p.X, p.Y);

    private static Pen PenOf(Dictionary<ViStroke, Pen> pens, Dictionary<ViPaint, Brush> brushes, ViStroke stroke)
    {
        if (pens.TryGetValue(stroke, out var pen)) return pen;
        pen = new Pen(BrushOf(brushes, stroke.Paint), stroke.Thick);
        if (stroke.IsDashed) pen.DashStyle = DashStyles.Dash;
        pen.Freeze();
        pens[stroke] = pen;
        return pen;
    }

    /// <summary>단색 브러시 — <paramref name="brushes"/> 에 같은 색이 있으면 그것을, 없으면 얼려 넣는다(한 그리기 동안 색마다 하나).</summary>
    internal static Brush BrushOf(Dictionary<ViPaint, Brush> brushes, ViPaint paint)
    {
        if (brushes.TryGetValue(paint, out var brush)) return brush;
        brush = new SolidColorBrush(Color.FromArgb(paint.A, paint.R, paint.G, paint.B));
        brush.Freeze();
        brushes[paint] = brush;
        return brush;
    }

    private static Brush TintOf(Dictionary<(ViPaint Paint, byte Alpha), Brush> tints, ViPaint paint, byte alpha)
    {
        if (tints.TryGetValue((paint, alpha), out var brush)) return brush;
        brush = TintBrush(paint, alpha);
        tints[(paint, alpha)] = brush;
        return brush;
    }

    /// <summary>반투명 채움 브러시 — 색의 알파에 <paramref name="alpha"/>/255 를 곱한다. 불투명 색이면 알파가 그대로 이 값이 된다
    /// (불투명도로 미루지 않고 바이트로 정한다 — 호스트 렌더러가 같은 바이트로 옮겨 그릴 수 있게).</summary>
    private static Brush TintBrush(ViPaint paint, byte alpha)
    {
        var b = new SolidColorBrush(Color.FromArgb(TintAlpha(paint.A, alpha), paint.R, paint.G, paint.B));
        b.Freeze();
        return b;
    }

    /// <summary>채움 알파 — 색의 알파 × 채움 알파 / 255(반올림, 바이트). 호스트 렌더러가 같은 식으로 옮겨 그린다(ViOverlayRect.FillOpacity 문서).</summary>
    internal static byte TintAlpha(byte colorAlpha, byte alpha) => (byte)((colorAlpha * alpha + 127) / 255);

    /// <summary>글자 — 데이터 라벨은 Consolas Bold, 안내 문구는 Segoe UI. 크기는 코어가 이미 DIP 로 정해 자른 값이다.</summary>
    internal static FormattedText Format(string text, double sizeDip, ViFontRole role, Brush brush, double ppd)
        => new(text, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
            role == ViFontRole.Ui
                ? new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal)
                : new Typeface(new System.Windows.Media.FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            sizeDip, brush, ppd);
}
