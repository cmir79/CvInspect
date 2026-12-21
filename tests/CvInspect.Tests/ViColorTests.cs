// ViColor — 오버레이 색 값. 문자열 형식·직렬화 왕복·이전 enum 이름 호환·이름 표와 플랫폼 표의 대조·기본색 보존을 못 박는다.
// WPF·Avalonia 의 Colors 표 대조는 그 플랫폼을 무는 시험 프로젝트(CvDrawColorWpfTests·CvDrawColorAvaTests)에 있다.

using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using CvInspect.Vision.Edit;
using CvInspect.Vision.Overlay;
using Xunit;

namespace CvInspect.Tests;

public class ViColorTests
{
    /// <summary>이전 enum ViOverlayColor 의 일곱 이름과, 그때 두 화면 어댑터가 그 이름에 그리던 값(플랫폼 표준 이름 색).</summary>
    public static TheoryData<string, uint> LegacySeven() => new()
    {
        { "Green", 0xFF008000 }, { "Red", 0xFFFF0000 }, { "Cyan", 0xFF00FFFF }, { "Orange", 0xFFFFA500 },
        { "Yellow", 0xFFFFFF00 }, { "White", 0xFFFFFFFF }, { "Teal", 0xFF008080 },
    };

    private static uint Packed(ViColor c) => ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

    // ───────────── 정적 속성·이전 이름 ─────────────

    [Theory]
    [MemberData(nameof(LegacySeven))]
    public void LegacyName_StaticPropertyAndParse_GiveThePlatformValue(string name, uint argb)
    {
        var prop = typeof(ViColor).GetProperty(name, BindingFlags.Public | BindingFlags.Static);
        Assert.True(prop is not null, $"ViColor.{name} exists — code that wrote ViOverlayColor.{name} only renames the type");
        Assert.Equal(argb, Packed((ViColor)prop!.GetValue(null)!));
        Assert.Equal(argb, Packed(ViColor.Parse(name)));
        Assert.Equal(argb, Packed(ViColor.Parse(name.ToLowerInvariant())));
    }

    [Theory]
    [MemberData(nameof(LegacySeven))]
    public void LegacyEnumName_ReadsFromJson_WithBothSerializers(string name, uint argb)
    {
        // 이전 enum 이 이름 문자열로 저장됐다면(JsonStringEnumConverter·Json.NET StringEnumConverter) 그 파일이 그대로 읽혀야 한다.
        var json = $"{{\"Color\":\"{name}\"}}";
        Assert.Equal(argb, Packed(JsonSerializer.Deserialize<Holder>(json)!.Color));
        Assert.Equal(argb, Packed(Newtonsoft.Json.JsonConvert.DeserializeObject<Holder>(json)!.Color));
    }

    // ───────────── 문자열 형식 ─────────────

    [Theory]
    [InlineData("#FF8000", 0xFFFF8000u)]
    [InlineData("#ff8000", 0xFFFF8000u)]
    [InlineData("  #80FF0000 ", 0x80FF0000u)]
    [InlineData("#00000000", 0x00000000u)]
    [InlineData("Gold", 0xFFFFD700u)]
    [InlineData("  lightyellow  ", 0xFFFFFFE0u)]
    [InlineData("Transparent", 0x00FFFFFFu)]
    [InlineData("Aqua", 0xFF00FFFFu)]
    public void Parse_AcceptsNamesAndHex(string s, uint argb)
    {
        Assert.True(ViColor.TryParse(s, out var c), s);
        Assert.Equal(argb, Packed(c));
        Assert.Equal(argb, Packed(ViColor.Parse(s)));
    }

    [Fact]
    public void EightDigitHex_IsAlphaFirst_NotCssOrder()
    {
        // #AARRGGBB — CSS 의 #RRGGBBAA 로 읽으면 이 값은 (A=0x00, R=0x80, G=0xFF, B=0x00) 이 된다.
        var c = ViColor.Parse("#80FF0000");
        Assert.True(c == new ViColor(0x80, 0xFF, 0x00, 0x00), $"alpha first: got {c}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#")]
    [InlineData("#F00")]
    [InlineData("#FF000")]
    [InlineData("#FF00000")]
    [InlineData("#FF0000000")]
    [InlineData("#GG0000")]
    [InlineData("#+F0000")]
    [InlineData("FF0000")]
    [InlineData("NotAColor")]
    [InlineData("RebeccaPurple")]
    [InlineData("Grey")]
    [InlineData("Green Yellow")]
    public void Parse_RejectsWhatItDoesNotKnow(string? s)
    {
        Assert.False(ViColor.TryParse(s, out var c), $"\"{s}\" is not a color");
        Assert.True(c == default, "a failed parse leaves default");
        Assert.True(ViColor.ParseOr(s, ViColor.Teal) == ViColor.Teal, "ParseOr falls back without throwing");
        if (s is not null) Assert.Throws<FormatException>(() => ViColor.Parse(s));
    }

    [Fact]
    public void ParseOr_ReturnsTheParsedValueWhenValid()
        => Assert.True(ViColor.ParseOr("Gold", ViColor.Teal) == ViColor.FromRgb(0xFF, 0xD7, 0x00));

    [Fact]
    public void Factories_AndWithAlpha()
    {
        Assert.True(ViColor.FromRgb(1, 2, 3) == new ViColor(255, 1, 2, 3));
        Assert.True(ViColor.FromArgb(4, 1, 2, 3) == new ViColor(4, 1, 2, 3));
        Assert.True(ViColor.Red.WithAlpha(128) == new ViColor(128, 255, 0, 0));
        Assert.True(ViColor.Red == new ViColor(255, 255, 0, 0), "WithAlpha does not change the source");
        Assert.True(default(ViColor) == new ViColor(0, 0, 0, 0), "default is transparent — fields holding a color must be initialized");
    }

    [Fact]
    public void ToString_IsAarrggbb_AndRoundTrips()
    {
        Assert.Equal("#80FFD700", ViColor.Parse("Gold").WithAlpha(0x80).ToString());
        Assert.Equal("#FF008000", ViColor.Green.ToString());
        var rnd = new Random(20261221);
        for (var i = 0; i < 500; i++)
        {
            var b = new byte[4];
            rnd.NextBytes(b);
            var c = new ViColor(b[0], b[1], b[2], b[3]);
            Assert.True(ViColor.Parse(c.ToString()) == c, $"round trip {c}");
        }
    }

    // ───────────── 직렬화 ─────────────

    private sealed class Holder
    {
        public ViColor Color { get; set; }
        public ViColor? Maybe { get; set; }
        public List<ViColor?>? Lines { get; set; }
    }

    [Fact]
    public void SystemTextJson_WritesAarrggbbString_AndRoundTrips()
    {
        var h = new Holder { Color = ViColor.Parse("Gold").WithAlpha(0x40), Maybe = ViColor.Teal, Lines = [ViColor.Red, null] };
        var json = JsonSerializer.Serialize(h);
        Assert.Contains("\"Color\":\"#40FFD700\"", json);
        Assert.Contains("\"Maybe\":\"#FF008080\"", json);
        Assert.Contains("\"Lines\":[\"#FFFF0000\",null]", json);
        var back = JsonSerializer.Deserialize<Holder>(json)!;
        Assert.True(back.Color == h.Color && back.Maybe == h.Maybe && back.Lines!.SequenceEqual(h.Lines!));
        Assert.Null(JsonSerializer.Deserialize<Holder>("{\"Maybe\":null}")!.Maybe);
    }

    [Theory]
    [InlineData("{\"Color\":\"NotAColor\"}")]
    [InlineData("{\"Color\":\"#F00\"}")]
    [InlineData("{\"Color\":3}")]
    [InlineData("{\"Color\":{\"A\":255,\"R\":0,\"G\":0,\"B\":0}}")]
    public void SystemTextJson_RejectsNonColors(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Holder>(json));

    [Fact]
    public void NewtonsoftJson_UsesTheTypeConverter_AndRoundTrips()
    {
        // 설정을 Json.NET 으로 저장하는 소비자 — STJ 어트리뷰트만 있으면 {A,R,G,B} 객체로 써진다. 문자열 TypeConverter 가 그것을 막는다.
        var h = new Holder { Color = ViColor.Parse("Gold").WithAlpha(0x40), Maybe = ViColor.Teal, Lines = [ViColor.Red, null] };
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(h);
        Assert.Contains("\"Color\":\"#40FFD700\"", json);
        Assert.Contains("\"Maybe\":\"#FF008080\"", json);
        Assert.Contains("\"Lines\":[\"#FFFF0000\",null]", json);
        var back = Newtonsoft.Json.JsonConvert.DeserializeObject<Holder>(json)!;
        Assert.True(back.Color == h.Color && back.Maybe == h.Maybe && back.Lines!.SequenceEqual(h.Lines!));
        Assert.Null(Newtonsoft.Json.JsonConvert.DeserializeObject<Holder>("{\"Maybe\":null}")!.Maybe);
        Assert.ThrowsAny<Exception>(() => Newtonsoft.Json.JsonConvert.DeserializeObject<Holder>("{\"Color\":\"NotAColor\"}"));
    }

    [Fact]
    public void TypeConverter_ConvertsStrings()
    {
        var tc = TypeDescriptor.GetConverter(typeof(ViColor));
        Assert.IsType<ViColorTypeConverter>(tc);
        Assert.True(tc.CanConvertFrom(typeof(string)) && tc.CanConvertTo(typeof(string)));
        Assert.True((ViColor)tc.ConvertFromInvariantString("gold")! == ViColor.FromRgb(0xFF, 0xD7, 0x00));
        Assert.Equal("#FF00FFFF", tc.ConvertToInvariantString(ViColor.Cyan));
        Assert.ThrowsAny<Exception>(() => tc.ConvertFromInvariantString("nope"));
    }

    // ───────────── 이름 표 = 플랫폼 표 ─────────────

    [Fact]
    public void KnownNames_AreTheSystemDrawingTable_ButRebeccaPurple()
    {
        // GDI+ 렌더러(호스트의 비트맵 렌더러 등)가 쓰는 표. CSS 에서 온 RebeccaPurple 하나만 더 있다 — 두 화면 플랫폼에 없어 받지 않는다.
        var table = typeof(System.Drawing.Color).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(System.Drawing.Color))
            .ToDictionary(p => p.Name, p => (uint)((System.Drawing.Color)p.GetValue(null)!).ToArgb());
        Assert.True(table.Count >= 141, $"premise: the System.Drawing table is found by reflection (got {table.Count})");
        var diffs = new List<string>();
        foreach (var (name, argb) in table)
        {
            if (name == "RebeccaPurple") continue;
            if (!ViColor.KnownNames.TryGetValue(name, out var ours)) diffs.Add($"{name} missing");
            else if (ours != argb) diffs.Add($"{name} {ours:X8} vs System.Drawing {argb:X8}");
        }
        foreach (var name in ViColor.KnownNames.Keys)
            if (!table.ContainsKey(name)) diffs.Add($"{name} is not a System.Drawing color");
        Assert.True(diffs.Count == 0, $"ViColor names must be the System.Drawing table, name for name and value for value: {string.Join("; ", diffs)}");
    }

    [Fact]
    public void KnownNames_HasNoDuplicatesIgnoringCase()
        => Assert.Equal(141, ViColor.KnownNames.Count);

    // ───────────── 기본색 보존 ─────────────

    [Fact]
    public void OverlayItemsWithoutAColor_AreGreen()
    {
        // struct 기본값은 투명이다 — 초기화자가 빠지면 색을 안 적은 항목이 말없이 안 보이게 된다(이전 enum 의 기본값은 Green).
        var types = typeof(ViOverlayItem).Assembly.GetTypes()
            .Where(t => t.IsPublic && !t.IsAbstract && typeof(ViOverlayItem).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null).ToList();
        Assert.True(types.Count >= 4, $"premise: the item types are found (got {types.Count})");
        foreach (var t in types)
        {
            var item = (ViOverlayItem)Activator.CreateInstance(t)!;
            Assert.True(item.Color == ViColor.Green, $"{t.Name} without a color is Green #FF008000 (got {item.Color})");
        }
    }

    [Fact]
    public void EditShapesWithoutAColor_AreYellow()
    {
        var types = typeof(CvEditShape).Assembly.GetTypes()
            .Where(t => t.IsPublic && !t.IsAbstract && typeof(CvEditShape).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null).ToList();
        Assert.True(types.Count >= 4, $"premise: the edit shape types are found (got {types.Count})");
        foreach (var t in types)
        {
            var shape = (CvEditShape)Activator.CreateInstance(t)!;
            Assert.True(shape.Color == ViColor.Yellow, $"{t.Name} without a color is Yellow #FFFFFF00 (got {shape.Color})");
        }
    }

    [Fact]
    public void HudVerdictColors_AreGreenAndRed()
    {
        var o = new ViOverlay();
        o.AddSummary(true, "ok");
        o.AddSummary(ViHudPos.BottomRight, 100, 100, false, "ng", [("line", ViColor.Parse("Gold"))]);
        var labels = o.Items.OfType<ViOverlayLabel>().ToList();
        Assert.True(labels[0].Color == ViColor.Green && labels[1].Color == ViColor.Red);
        Assert.True(labels[1].LineColors!.SequenceEqual(new ViColor?[] { null, ViColor.FromRgb(0xFF, 0xD7, 0x00) }),
            "a HUD line keeps the color it was given, any color");
    }
}
