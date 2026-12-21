// WPF 어댑터의 색 — 색이 ARGB 로 오게 된 뒤에도 이전 일곱 이름 색이 WPF Brushes.* 와 같은 화소로 그려지는지,
// 색의 알파가 선·채움에 반영되는지, 한 그리기 안에서 같은 색 브러시를 하나만 만드는지, 글자가 라벨 색·줄별 색으로 칠해지는지.
// ViColor 이름 표가 WPF Colors 표와 이름·값이 같은지도 여기서 본다(코어 시험은 WPF 를 물지 않는다).

using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CvInspect.Controls;
using CvInspect.Display;
using CvInspect.Vision.Overlay;
using Xunit;

namespace CvInspect.Wpf.Tests;

public class CvDrawColorWpfTests
{
    private static readonly string[] LegacySeven = ["Green", "Red", "Cyan", "Orange", "Yellow", "White", "Teal"];

    private static void RunSta(Action body)
    {
        Exception? error = null;
        var t = new Thread(() => { try { body(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    /// <summary>검은 바탕 위에 목록을 그린 화소(B,G,R,A, 미리 곱한 알파 — 바탕이 불투명이라 결과도 불투명).</summary>
    private static byte[] Render(IReadOnlyList<ViPrim> prims, int w, int h)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h));
            CvDispDrawAdp.Draw(dc, prims, 1.0);
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var px = new byte[w * h * 4];
        bmp.CopyPixels(px, w * 4, 0);
        return px;
    }

    private static (byte R, byte G, byte B) At(byte[] px, int w, int x, int y)
    {
        var i = (y * w + x) * 4;
        return (px[i + 2], px[i + 1], px[i]);
    }

    private static IEnumerable<Drawing> Flatten(Drawing d)
    {
        yield return d;
        if (d is DrawingGroup g)
            foreach (var c in g.Children)
                foreach (var x in Flatten(c)) yield return x;
    }

    private static List<GeometryDrawing> Drawings(IReadOnlyList<ViPrim> prims)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) CvDispDrawAdp.Draw(dc, prims, 1.0);
        return Flatten(dv.Drawing).OfType<GeometryDrawing>().ToList();
    }

    [Fact]
    public void LegacySevenColors_DrawTheSamePixelsAsTheWpfBrushes() => RunSta(() =>
    {
        // 이름 색이던 때 어댑터는 WPF Brushes.* 로 그렸다. 지금은 ViColor 의 ARGB 로 새 브러시를 만든다 — 값과 화소가 같아야 한다.
        foreach (var name in LegacySeven)
        {
            var old = ((SolidColorBrush)typeof(Brushes).GetProperty(name, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!).Color;
            var c = (ViColor)typeof(ViColor).GetProperty(name, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
            Assert.True((c.A, c.R, c.G, c.B) == (old.A, old.R, old.G, old.B), $"{name}: ViColor {c} vs WPF Brushes.{name} {old}");

            var paint = ViPaint.Of(c);
            var px = Render(
            [
                new ViPrimBox(paint, new ViBox(0, 0, 10, 10)),
                new ViPrimLine(new ViStroke(paint, 6, IsDashed: false), (12, 5), (30, 5)),
            ], 32, 12);
            Assert.True(At(px, 32, 5, 5) == (old.R, old.G, old.B), $"{name}: a filled box draws the brush colour (got {At(px, 32, 5, 5)})");
            Assert.True(At(px, 32, 20, 5) == (old.R, old.G, old.B), $"{name}: a line draws the brush colour (got {At(px, 32, 20, 5)})");
        }
    });

    [Fact]
    public void TranslucentColor_DrawsTranslucentLinesAndBoxes() => RunSta(() =>
    {
        var half = ViPaint.Of(ViColor.Red.WithAlpha(128));
        var full = ViPaint.Of(ViColor.Red);
        var px = Render(
        [
            new ViPrimLine(new ViStroke(half, 8, IsDashed: false), (0, 5), (20, 5)),
            new ViPrimLine(new ViStroke(full, 8, IsDashed: false), (0, 20), (20, 20)),
            new ViPrimBox(half, new ViBox(30, 0, 10, 10)),
        ], 44, 30);
        var line = At(px, 44, 10, 5);
        Assert.True(line.R is >= 126 and <= 130 && line.G == 0 && line.B == 0, $"red at alpha 128 over black is half red (got {line})");
        Assert.True(At(px, 44, 10, 20) == (255, 0, 0), "control: the opaque line in the same draw is full red");
        var box = At(px, 44, 35, 5);
        Assert.True(box.R is >= 126 and <= 130, $"a box takes the colour alpha too (got {box})");
    });

    [Fact]
    public void TintMultipliesTheColorAlpha() => RunSta(() =>
    {
        // 채움 알파 = (색.A × 채움 알파 + 127) / 255 — 불투명 색이면 채움 알파 그대로(이름 색이던 때의 그림과 같다).
        (double X, double Y)[] Sq(double x) => [(x, 0), (x + 20, 0), (x + 20, 20), (x, 20)];
        var prims = new List<ViPrim>
        {
            new ViPrimTint(ViPaint.Of(ViColor.Red), 128, Sq(0), 4),
            new ViPrimTint(ViPaint.Of(ViColor.Red.WithAlpha(128)), 128, Sq(30), 4),
        };
        var geos = Drawings(prims);
        Assert.True(geos[0].Brush is SolidColorBrush { Color: { A: 128, R: 255 } }, "an opaque colour keeps the tint alpha");
        Assert.True(geos[1].Brush is SolidColorBrush { Color: { A: 64, R: 255 } }, $"(128 x 128 + 127) / 255 = 64 (got {(geos[1].Brush as SolidColorBrush)?.Color})");
        var px = Render(prims, 52, 22);
        Assert.True(At(px, 52, 10, 10).R is >= 126 and <= 130, $"opaque colour tint 128 (got {At(px, 52, 10, 10)})");
        Assert.True(At(px, 52, 40, 10).R is >= 62 and <= 66, $"half-alpha colour tint 128 is a quarter (got {At(px, 52, 40, 10)})");
    });

    /// <summary>라벨 하나를 빌더로 목록에 넣고(측정 포함 — 화면과 같은 경로) 그린다. 둘째 글자 줄의 시작 y 도 돌려준다(줄별 색일 때만).</summary>
    private static (byte[] Px, double SecondLineY) RenderLabel(ViOverlayLabel label, int w, int h)
    {
        var overlay = new ViOverlay();
        overlay.Add(label);
        var prims = new List<ViPrim>();
        ViDrawBldr.Overlay(prims, overlay, CvViewXform.Identity, new CvDispTextPort(1.0), 1.0, clipToImage: false, w, h);
        var texts = prims.OfType<ViPrimText>().ToList();
        return (Render(prims, w, h), texts.Count > 1 ? texts[1].Origin.Y : double.NaN);
    }

    private static IEnumerable<(byte R, byte G, byte B)> Pixels(byte[] px, int w, int y0, int y1)
    {
        for (var y = y0; y < y1; y++)
            for (var x = 0; x < w; x++)
                yield return At(px, w, x, y);
    }

    [Fact]
    public void LabelText_TakesTheLabelColorAndPerLineColors() => RunSta(() =>
    {
        // 글자는 고정 흰 브러시로 재고 그릴 때 색을 다시 입힌다(측정 객체를 그대로 그림) — 그 다시 입히기가 빠지면 라벨이 흰색으로 나온다.
        const int w = 120, h = 90;
        var (gold, _) = RenderLabel(new ViOverlayLabel
        {
            Text = "MMM", X = 4, Y = 4, Align = ViOverlayAlign.TopLeft, HasBackground = false, Color = ViColor.Parse("Gold"),
        }, w, h);
        var all = Pixels(gold, w, 0, h).ToList();
        Assert.True(all.Any(p => p is { R: > 200, G: > 150, B: < 60 }), "control: the gold label draws gold glyph pixels");
        Assert.True(all.All(p => p.B <= 40), $"a gold label (B = 0) has no blue anywhere — white text would (max B {all.Max(p => p.B)})");

        // 줄별 색 — 첫 줄 Cyan, 둘째 줄은 색이 없으니 라벨 색(Red).
        var (lines, splitY) = RenderLabel(new ViOverlayLabel
        {
            Text = "MMM\nMMM", X = 4, Y = 4, Align = ViOverlayAlign.TopLeft, HasBackground = false, Color = ViColor.Red,
            LineColors = [ViColor.Cyan, null],
        }, w, h);
        Assert.False(double.IsNaN(splitY), "a label with line colours is drawn line by line");
        var top = Pixels(lines, w, 0, (int)splitY).ToList();
        var bottom = Pixels(lines, w, (int)Math.Ceiling(splitY), h).ToList();
        Assert.True(top.Any(p => p is { R: < 40, G: > 200, B: > 200 }), "the first line is cyan");
        Assert.True(top.All(p => p.R <= 40), $"no red in the cyan line (max R {top.Max(p => p.R)})");
        Assert.True(bottom.Any(p => p is { R: > 200, G: < 40, B: < 40 }), "the second line falls back to the label colour, red");
        Assert.True(bottom.All(p => p.G <= 40 && p.B <= 40), $"no cyan in the red line (max G {bottom.Max(p => p.G)}, max B {bottom.Max(p => p.B)})");
    });

    [Fact]
    public void OneBrushPerColorWithinADraw() => RunSta(() =>
    {
        var gold = ViPaint.Of(ViColor.Parse("Gold"));
        var teal = ViPaint.Of(ViColor.Teal);
        var geos = Drawings(
        [
            new ViPrimBox(gold, new ViBox(0, 0, 4, 4)),
            new ViPrimBox(gold, new ViBox(5, 0, 4, 4)),
            new ViPrimDot(gold, (20, 2), 2),
            new ViPrimLine(new ViStroke(gold, 2, IsDashed: false), (0, 9), (9, 9)),
            new ViPrimBox(teal, new ViBox(30, 0, 4, 4)),
        ]);
        Assert.Equal(5, geos.Count);
        var goldBrushes = new[] { geos[0].Brush, geos[1].Brush, geos[2].Brush, geos[3].Pen!.Brush };
        Assert.True(goldBrushes.All(b => ReferenceEquals(b, goldBrushes[0])), "boxes, dots and pens of one colour share one brush within a draw call");
        Assert.True(goldBrushes[0].IsFrozen, "the shared brush is frozen");
        Assert.False(ReferenceEquals(geos[4].Brush, goldBrushes[0]), "control: another colour gets its own brush");
        Assert.True(geos[4].Brush is SolidColorBrush { Color: { R: 0, G: 0x80, B: 0x80 } });
    });

    [Fact]
    public void KnownNames_AreTheWpfColorsTable()
    {
        // 이름 표는 internal 이라 반사로 읽는다 — 이 시험 프로젝트에는 코어 내부 공개가 없다.
        var known = (IReadOnlyDictionary<string, uint>)typeof(ViColor).GetField("KnownNames", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var table = typeof(Colors).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(Color))
            .ToDictionary(p => p.Name, p => { var c = (Color)p.GetValue(null)!; return ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B; });
        Assert.True(table.Count >= 141, $"premise: the WPF table is found by reflection (got {table.Count})");
        var diffs = new List<string>();
        foreach (var (name, argb) in table)
        {
            if (!known.TryGetValue(name, out var ours)) diffs.Add($"{name} missing");
            else if (ours != argb) diffs.Add($"{name} {ours:X8} vs WPF {argb:X8}");
            if (!ViColor.TryParse(name, out var parsed) || ((uint)parsed.A << 24 | (uint)parsed.R << 16 | (uint)parsed.G << 8 | parsed.B) != argb)
                diffs.Add($"{name} does not parse to the WPF value");
        }
        foreach (var name in known.Keys)
            if (!table.ContainsKey(name)) diffs.Add($"{name} is not a WPF color");
        Assert.True(diffs.Count == 0, $"ViColor names must be the WPF table, name for name and value for value: {string.Join("; ", diffs)}");
    }
}
