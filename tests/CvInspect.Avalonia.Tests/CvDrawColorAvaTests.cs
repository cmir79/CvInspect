// Avalonia 어댑터의 색 — 색이 ARGB 로 오게 된 뒤에도 이전 일곱 이름 색이 Avalonia Brushes.* 와 같은 화소로 그려지는지,
// 색의 알파가 선·채움에 반영되는지, 한 그리기 안에서 같은 색 브러시를 하나만 만드는지, 글자가 라벨 색·줄별 색으로 칠해지는지.
// 헤드리스 Skia 로 실제로 그린다. ViColor 이름 표가 Avalonia Colors 표와 이름·값이 같은지도 여기서 본다.

using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CvInspect.Avalonia.Controls;
using CvInspect.Display;
using CvInspect.Vision.Overlay;
using Xunit;

namespace CvInspect.Avalonia.Tests;

public class CvDrawColorAvaTests
{
    private static readonly string[] LegacySeven = ["Green", "Red", "Cyan", "Orange", "Yellow", "White", "Teal"];

    /// <summary>검은 바탕 위에 목록을 그린 화소 — (R,G,B) 를 돌려주는 읽개. 바탕이 불투명이라 미리 곱한 알파여도 결과는 불투명이다.</summary>
    private static Func<int, int, (byte R, byte G, byte B)> Render(IReadOnlyList<ViPrim> prims, int w, int h)
    {
        using var rtb = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
        using (var dc = rtb.CreateDrawingContext())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h));
            CvDispDrawAdp.Draw(dc, prims);
        }
        var px = new byte[w * h * 4];
        var handle = GCHandle.Alloc(px, GCHandleType.Pinned);
        try { rtb.CopyPixels(new PixelRect(0, 0, w, h), handle.AddrOfPinnedObject(), px.Length, w * 4); }
        finally { handle.Free(); }
        var rgba = rtb.Format == PixelFormat.Rgba8888;
        return (x, y) =>
        {
            var i = (y * w + x) * 4;
            return rgba ? (px[i], px[i + 1], px[i + 2]) : (px[i + 2], px[i + 1], px[i]);
        };
    }

    private static List<GeometryDrawing> Drawings(IReadOnlyList<ViPrim> prims)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open()) CvDispDrawAdp.Draw(dc, prims);
        return Flatten(g).OfType<GeometryDrawing>().ToList();
    }

    private static IEnumerable<Drawing> Flatten(Drawing d)
    {
        yield return d;
        if (d is DrawingGroup g)
            foreach (var c in g.Children)
                foreach (var x in Flatten(c)) yield return x;
    }

    [AvaloniaFact]
    public void LegacySevenColors_DrawTheSamePixelsAsTheAvaloniaBrushes()
    {
        // 이름 색이던 때 어댑터는 Avalonia Brushes.* 로 그렸다. 지금은 ViColor 의 ARGB 로 새 브러시를 만든다 — 값과 화소가 같아야 한다.
        foreach (var name in LegacySeven)
        {
            var old = ((ISolidColorBrush)typeof(Brushes).GetProperty(name, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!).Color;
            var c = (ViColor)typeof(ViColor).GetProperty(name, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
            Assert.True((c.A, c.R, c.G, c.B) == (old.A, old.R, old.G, old.B), $"{name}: ViColor {c} vs Avalonia Brushes.{name} {old}");

            var paint = ViPaint.Of(c);
            var at = Render(
            [
                new ViPrimBox(paint, new ViBox(0, 0, 10, 10)),
                new ViPrimLine(new ViStroke(paint, 6, IsDashed: false), (12, 5), (30, 5)),
            ], 32, 12);
            Assert.True(at(5, 5) == (old.R, old.G, old.B), $"{name}: a filled box draws the brush colour (got {at(5, 5)})");
            Assert.True(at(20, 5) == (old.R, old.G, old.B), $"{name}: a line draws the brush colour (got {at(20, 5)})");
        }
    }

    /// <summary>라벨 하나를 빌더로 목록에 넣고(측정 포함 — 화면과 같은 경로) 그린다. 둘째 글자 줄의 시작 y 도 돌려준다(줄별 색일 때만).</summary>
    private static (Func<int, int, (byte R, byte G, byte B)> At, double SecondLineY) RenderLabel(ViOverlayLabel label, int w, int h)
    {
        var overlay = new ViOverlay();
        overlay.Add(label);
        var prims = new List<ViPrim>();
        ViDrawBldr.Overlay(prims, overlay, CvViewXform.Identity, CvDispTextPort.Instance, 1.0, clipToImage: false, w, h);
        var texts = prims.OfType<ViPrimText>().ToList();
        return (Render(prims, w, h), texts.Count > 1 ? texts[1].Origin.Y : double.NaN);
    }

    private static List<(byte R, byte G, byte B)> Pixels(Func<int, int, (byte R, byte G, byte B)> at, int w, int y0, int y1)
    {
        var list = new List<(byte R, byte G, byte B)>();
        for (var y = y0; y < y1; y++)
            for (var x = 0; x < w; x++)
                list.Add(at(x, y));
        return list;
    }

    [AvaloniaFact]
    public void LabelText_TakesTheLabelColorAndPerLineColors()
    {
        // 글자는 고정 흰 브러시로 재고 그릴 때 색을 다시 입힌다(측정 객체를 그대로 그림) — 그 다시 입히기가 빠지면 라벨이 흰색으로 나온다.
        const int w = 120, h = 90;
        var (gold, _) = RenderLabel(new ViOverlayLabel
        {
            Text = "MMM", X = 4, Y = 4, Align = ViOverlayAlign.TopLeft, HasBackground = false, Color = ViColor.Parse("Gold"),
        }, w, h);
        var all = Pixels(gold, w, 0, h);
        Assert.True(all.Any(p => p is { R: > 200, G: > 150, B: < 60 }), "control: the gold label draws gold glyph pixels");
        Assert.True(all.All(p => p.B <= 40), $"a gold label (B = 0) has no blue anywhere — white text would (max B {all.Max(p => p.B)})");

        // 줄별 색 — 첫 줄 Cyan, 둘째 줄은 색이 없으니 라벨 색(Red).
        var (lines, splitY) = RenderLabel(new ViOverlayLabel
        {
            Text = "MMM\nMMM", X = 4, Y = 4, Align = ViOverlayAlign.TopLeft, HasBackground = false, Color = ViColor.Red,
            LineColors = [ViColor.Cyan, null],
        }, w, h);
        Assert.False(double.IsNaN(splitY), "a label with line colours is drawn line by line");
        var top = Pixels(lines, w, 0, (int)splitY);
        var bottom = Pixels(lines, w, (int)Math.Ceiling(splitY), h);
        Assert.True(top.Any(p => p is { R: < 40, G: > 200, B: > 200 }), "the first line is cyan");
        Assert.True(top.All(p => p.R <= 40), $"no red in the cyan line (max R {top.Max(p => p.R)})");
        Assert.True(bottom.Any(p => p is { R: > 200, G: < 40, B: < 40 }), "the second line falls back to the label colour, red");
        Assert.True(bottom.All(p => p.G <= 40 && p.B <= 40), $"no cyan in the red line (max G {bottom.Max(p => p.G)}, max B {bottom.Max(p => p.B)})");
    }

    [AvaloniaFact]
    public void TranslucentColor_DrawsTranslucentLinesAndBoxes()
    {
        var half = ViPaint.Of(ViColor.Red.WithAlpha(128));
        var full = ViPaint.Of(ViColor.Red);
        var at = Render(
        [
            new ViPrimLine(new ViStroke(half, 8, IsDashed: false), (0, 5), (20, 5)),
            new ViPrimLine(new ViStroke(full, 8, IsDashed: false), (0, 20), (20, 20)),
            new ViPrimBox(half, new ViBox(30, 0, 10, 10)),
        ], 44, 30);
        var line = at(10, 5);
        Assert.True(line.R is >= 126 and <= 130 && line.G == 0 && line.B == 0, $"red at alpha 128 over black is half red (got {line})");
        Assert.True(at(10, 20) == (255, 0, 0), "control: the opaque line in the same draw is full red");
        Assert.True(at(35, 5).R is >= 126 and <= 130, $"a box takes the colour alpha too (got {at(35, 5)})");
    }

    [AvaloniaFact]
    public void TintMultipliesTheColorAlpha()
    {
        // 채움 알파 = (색.A × 채움 알파 + 127) / 255 — 불투명 색이면 채움 알파 그대로(이름 색이던 때의 그림과 같다).
        (double X, double Y)[] Sq(double x) => [(x, 0), (x + 20, 0), (x + 20, 20), (x, 20)];
        var prims = new List<ViPrim>
        {
            new ViPrimTint(ViPaint.Of(ViColor.Red), 128, Sq(0), 4),
            new ViPrimTint(ViPaint.Of(ViColor.Red.WithAlpha(128)), 128, Sq(30), 4),
        };
        var geos = Drawings(prims);
        Assert.True(geos[0].Brush is ISolidColorBrush { Color: { A: 128, R: 255 } }, "an opaque colour keeps the tint alpha");
        Assert.True(geos[1].Brush is ISolidColorBrush { Color: { A: 64, R: 255 } }, $"(128 x 128 + 127) / 255 = 64 (got {(geos[1].Brush as ISolidColorBrush)?.Color})");
        var at = Render(prims, 52, 22);
        Assert.True(at(10, 10).R is >= 126 and <= 130, $"opaque colour tint 128 (got {at(10, 10)})");
        Assert.True(at(40, 10).R is >= 62 and <= 66, $"half-alpha colour tint 128 is a quarter (got {at(40, 10)})");
    }

    [AvaloniaFact]
    public void OneBrushPerColorWithinADraw()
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
        Assert.True(goldBrushes.All(b => b is not null && ReferenceEquals(b, goldBrushes[0])),
            "boxes, dots and pens of one colour share one brush within a draw call");
        Assert.False(ReferenceEquals(geos[4].Brush, goldBrushes[0]), "control: another colour gets its own brush");
        Assert.True(geos[4].Brush is ISolidColorBrush { Color: { R: 0, G: 0x80, B: 0x80 } });
    }

    [Fact]
    public void KnownNames_AreTheAvaloniaColorsTable()
    {
        // 이름 표는 internal 이라 반사로 읽는다 — 이 시험 프로젝트에는 코어 내부 공개가 없다.
        var known = (IReadOnlyDictionary<string, uint>)typeof(ViColor).GetField("KnownNames", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var table = typeof(Colors).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(Color))
            .ToDictionary(p => p.Name, p => ((Color)p.GetValue(null)!).ToUInt32());
        Assert.True(table.Count >= 141, $"premise: the Avalonia table is found by reflection (got {table.Count})");
        var diffs = new List<string>();
        foreach (var (name, argb) in table)
        {
            if (!known.TryGetValue(name, out var ours)) diffs.Add($"{name} missing");
            else if (ours != argb) diffs.Add($"{name} {ours:X8} vs Avalonia {argb:X8}");
        }
        foreach (var name in known.Keys)
            if (!table.ContainsKey(name)) diffs.Add($"{name} is not an Avalonia color");
        Assert.True(diffs.Count == 0, $"ViColor names must be the Avalonia table, name for name and value for value: {string.Join("; ", diffs)}");
    }
}
