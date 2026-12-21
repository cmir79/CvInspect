// 오버레이·편집 도형의 색 값 — 사용처가 ARGB·#hex·표준 이름으로 직접 넘긴다. UI 무관 코어 형이다.

using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CvInspect.Vision.Overlay;

/// <summary>
/// 칠할 색 — 알파·빨강·초록·파랑 바이트. 오버레이 항목(<see cref="ViOverlayItem.Color"/>)·줄별 색·HUD 줄 색·편집 도형 색이 이 형을 받는다.
/// 렌더러(화면 어댑터·호스트의 비트맵 렌더러)는 A·R·G·B 를 그대로 그린다 — 이름→값 표를 따로 두지 않는다.
///
/// 만드는 법: 정적 속성 일곱 색(이전 enum <c>ViOverlayColor</c> 의 이름 그대로 — 값은 WPF·Avalonia·System.Drawing 표준 이름 색과 같다),
/// <see cref="FromRgb"/>·<see cref="FromArgb"/>, 이름 색에 알파만 바꾸는 <see cref="WithAlpha"/>, 문자열에서 <see cref="Parse"/>·<see cref="TryParse"/>·<see cref="ParseOr"/>.
///
/// 문자열 형식(앞뒤 공백 무시):
/// <list type="bullet">
/// <item>표준 색 이름 141개(대소문자 무시) — WPF <c>Colors</c>·Avalonia <c>Colors</c>·System.Drawing 이 같은 이름·같은 값으로 갖는 표
/// (<c>Transparent</c>, 별칭 <c>Aqua</c>=<c>Cyan</c>·<c>Fuchsia</c>=<c>Magenta</c> 포함). WPF·Avalonia 에 없는 이름(CSS·System.Drawing 에 있는 <c>RebeccaPurple</c>, CSS 의 <c>Grey</c> 철자)은 받지 않는다.</item>
/// <item><c>#RRGGBB</c> — 불투명.</item>
/// <item><c>#AARRGGBB</c> — <b>알파가 먼저</b>다(WPF·Avalonia·GDI 순서). CSS 의 <c>#RRGGBBAA</c> 와 반대라 그대로 옮겨 적으면 색이 틀린다.</item>
/// </list>
/// <see cref="ToString"/> 은 늘 <c>#AARRGGBB</c> 이고 <see cref="Parse"/> 로 같은 값이 돌아온다. JSON(System.Text.Json·Json.NET)과
/// <see cref="TypeConverter"/> 는 이 문자열로 읽고 쓴다 — 이전 enum 이름 일곱 개(<c>"Green"</c> 등)도 표준 이름이라 그대로 읽힌다.
/// 단 이전 enum 을 숫자로 저장한 JSON(문자열 enum 변환기 없이 System.Text.Json 기본값 — 0=Green … 6=Teal)은 읽지 못하고
/// <see cref="JsonException"/> 을 낸다(문자열이 아닌 토큰은 받지 않는다) — 저장본을 이름이나 <c>#AARRGGBB</c> 로 바꿔 두거나 읽는 쪽에서 숫자를 옮긴다.
///
/// <c>default(ViColor)</c> 는 (0,0,0,0) = <b>투명</b>이다(이전 enum 의 기본값은 Green 이었다). 색을 담는 필드는 명시적으로 초기화한다 —
/// <see cref="ViOverlayItem.Color"/> 는 Green, 편집 도형은 Yellow 로 초기화돼 있다.
/// 문자열에서 바로 바뀌는 암시 변환은 두지 않는다 — 검사 실행 중 오버레이를 만드는 자리에서 던지면 판정이 죽으므로 그 자리는 <see cref="ParseOr"/> 를 쓴다.
/// </summary>
[JsonConverter(typeof(ViColorJsonConverter))]
[TypeConverter(typeof(ViColorTypeConverter))]
public readonly record struct ViColor(byte A, byte R, byte G, byte B)
{
    /// <summary>#FF008000 — 어두운 녹색(조명으로 하얗게 뜨는 제품 위에서 순색이 씻겨서). 오버레이 항목의 기본색, HUD OK 판정색.</summary>
    public static ViColor Green => new(255, 0x00, 0x80, 0x00);

    /// <summary>#FFFF0000 — HUD NG 판정색.</summary>
    public static ViColor Red => new(255, 0xFF, 0x00, 0x00);

    /// <summary>#FF00FFFF — 검사 결과 측정 기하용.</summary>
    public static ViColor Cyan => new(255, 0x00, 0xFF, 0xFF);

    /// <summary>#FFFFA500 — 자르기 편집 도형.</summary>
    public static ViColor Orange => new(255, 0xFF, 0xA5, 0x00);

    /// <summary>#FFFFFF00 — 편집 도형의 기본색(학습·영역·선·원).</summary>
    public static ViColor Yellow => new(255, 0xFF, 0xFF, 0x00);

    /// <summary>#FFFFFFFF.</summary>
    public static ViColor White => new(255, 0xFF, 0xFF, 0xFF);

    /// <summary>#FF008080 — 어두운 청록, 티칭 편집 도형(탐색·띠·링)용.</summary>
    public static ViColor Teal => new(255, 0x00, 0x80, 0x80);

    /// <summary>불투명(A = 255) 색.</summary>
    public static ViColor FromRgb(byte r, byte g, byte b) => new(255, r, g, b);

    public static ViColor FromArgb(byte a, byte r, byte g, byte b) => new(a, r, g, b);

    /// <summary>같은 색에 알파만 바꾼 값 — 반투명 선·글자(<c>ViColor.Red.WithAlpha(128)</c>).</summary>
    public ViColor WithAlpha(byte a) => this with { A = a };

    /// <summary>문자열을 읽는다(형식은 형 설명). 실패하면 false 와 <c>default</c>(투명) — 던지지 않는다.</summary>
    public static bool TryParse(string? s, out ViColor color)
    {
        color = default;
        if (s is null) return false;
        var t = s.Trim();
        if (t.Length > 0 && t[0] == '#')
        {
            var hex = t.AsSpan(1);
            if ((hex.Length != 6 && hex.Length != 8)
                || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v)) return false;
            color = FromPacked(hex.Length == 6 ? 0xFF000000u | v : v);
            return true;
        }
        if (!KnownNames.TryGetValue(t, out var packed)) return false;
        color = FromPacked(packed);
        return true;
    }

    /// <summary>문자열을 읽는다 — 실패하면 <see cref="FormatException"/>. 설정을 읽는 자리(기동 때 오설정을 알리고 싶은 곳)용이다.</summary>
    public static ViColor Parse(string s)
        => TryParse(s, out var c)
            ? c
            : throw new FormatException($"Not a color: \"{s}\". Use a standard color name (e.g. \"Gold\"), \"#RRGGBB\" or \"#AARRGGBB\" (alpha first).");

    /// <summary>문자열을 읽고, 실패하면 <paramref name="fallback"/> — 검사 실행 중 오버레이를 만드는 자리용(던지지 않는다).</summary>
    public static ViColor ParseOr(string? s, ViColor fallback) => TryParse(s, out var c) ? c : fallback;

    /// <summary><c>#AARRGGBB</c>(대문자 16진) — <see cref="Parse"/> 로 같은 값이 돌아온다.</summary>
    public override string ToString()
        => string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", A, R, G, B);

    private static ViColor FromPacked(uint v) => new((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);

    /// <summary>표준 색 이름 → 0xAARRGGBB. WPF <c>System.Windows.Media.Colors</c> 의 공개 정적 속성 141개와 같은 표다
    /// (Avalonia <c>Colors</c> 와, <c>System.Drawing.Color</c> 와도 <c>RebeccaPurple</c> 하나를 빼면 이름·값이 같다 — 시험이 세 플랫폼 표와 양방향으로 대조한다).</summary>
    internal static readonly IReadOnlyDictionary<string, uint> KnownNames = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
    {
        ["AliceBlue"] = 0xFFF0F8FF,
        ["AntiqueWhite"] = 0xFFFAEBD7,
        ["Aqua"] = 0xFF00FFFF,
        ["Aquamarine"] = 0xFF7FFFD4,
        ["Azure"] = 0xFFF0FFFF,
        ["Beige"] = 0xFFF5F5DC,
        ["Bisque"] = 0xFFFFE4C4,
        ["Black"] = 0xFF000000,
        ["BlanchedAlmond"] = 0xFFFFEBCD,
        ["Blue"] = 0xFF0000FF,
        ["BlueViolet"] = 0xFF8A2BE2,
        ["Brown"] = 0xFFA52A2A,
        ["BurlyWood"] = 0xFFDEB887,
        ["CadetBlue"] = 0xFF5F9EA0,
        ["Chartreuse"] = 0xFF7FFF00,
        ["Chocolate"] = 0xFFD2691E,
        ["Coral"] = 0xFFFF7F50,
        ["CornflowerBlue"] = 0xFF6495ED,
        ["Cornsilk"] = 0xFFFFF8DC,
        ["Crimson"] = 0xFFDC143C,
        ["Cyan"] = 0xFF00FFFF,
        ["DarkBlue"] = 0xFF00008B,
        ["DarkCyan"] = 0xFF008B8B,
        ["DarkGoldenrod"] = 0xFFB8860B,
        ["DarkGray"] = 0xFFA9A9A9,
        ["DarkGreen"] = 0xFF006400,
        ["DarkKhaki"] = 0xFFBDB76B,
        ["DarkMagenta"] = 0xFF8B008B,
        ["DarkOliveGreen"] = 0xFF556B2F,
        ["DarkOrange"] = 0xFFFF8C00,
        ["DarkOrchid"] = 0xFF9932CC,
        ["DarkRed"] = 0xFF8B0000,
        ["DarkSalmon"] = 0xFFE9967A,
        ["DarkSeaGreen"] = 0xFF8FBC8F,
        ["DarkSlateBlue"] = 0xFF483D8B,
        ["DarkSlateGray"] = 0xFF2F4F4F,
        ["DarkTurquoise"] = 0xFF00CED1,
        ["DarkViolet"] = 0xFF9400D3,
        ["DeepPink"] = 0xFFFF1493,
        ["DeepSkyBlue"] = 0xFF00BFFF,
        ["DimGray"] = 0xFF696969,
        ["DodgerBlue"] = 0xFF1E90FF,
        ["Firebrick"] = 0xFFB22222,
        ["FloralWhite"] = 0xFFFFFAF0,
        ["ForestGreen"] = 0xFF228B22,
        ["Fuchsia"] = 0xFFFF00FF,
        ["Gainsboro"] = 0xFFDCDCDC,
        ["GhostWhite"] = 0xFFF8F8FF,
        ["Gold"] = 0xFFFFD700,
        ["Goldenrod"] = 0xFFDAA520,
        ["Gray"] = 0xFF808080,
        ["Green"] = 0xFF008000,
        ["GreenYellow"] = 0xFFADFF2F,
        ["Honeydew"] = 0xFFF0FFF0,
        ["HotPink"] = 0xFFFF69B4,
        ["IndianRed"] = 0xFFCD5C5C,
        ["Indigo"] = 0xFF4B0082,
        ["Ivory"] = 0xFFFFFFF0,
        ["Khaki"] = 0xFFF0E68C,
        ["Lavender"] = 0xFFE6E6FA,
        ["LavenderBlush"] = 0xFFFFF0F5,
        ["LawnGreen"] = 0xFF7CFC00,
        ["LemonChiffon"] = 0xFFFFFACD,
        ["LightBlue"] = 0xFFADD8E6,
        ["LightCoral"] = 0xFFF08080,
        ["LightCyan"] = 0xFFE0FFFF,
        ["LightGoldenrodYellow"] = 0xFFFAFAD2,
        ["LightGray"] = 0xFFD3D3D3,
        ["LightGreen"] = 0xFF90EE90,
        ["LightPink"] = 0xFFFFB6C1,
        ["LightSalmon"] = 0xFFFFA07A,
        ["LightSeaGreen"] = 0xFF20B2AA,
        ["LightSkyBlue"] = 0xFF87CEFA,
        ["LightSlateGray"] = 0xFF778899,
        ["LightSteelBlue"] = 0xFFB0C4DE,
        ["LightYellow"] = 0xFFFFFFE0,
        ["Lime"] = 0xFF00FF00,
        ["LimeGreen"] = 0xFF32CD32,
        ["Linen"] = 0xFFFAF0E6,
        ["Magenta"] = 0xFFFF00FF,
        ["Maroon"] = 0xFF800000,
        ["MediumAquamarine"] = 0xFF66CDAA,
        ["MediumBlue"] = 0xFF0000CD,
        ["MediumOrchid"] = 0xFFBA55D3,
        ["MediumPurple"] = 0xFF9370DB,
        ["MediumSeaGreen"] = 0xFF3CB371,
        ["MediumSlateBlue"] = 0xFF7B68EE,
        ["MediumSpringGreen"] = 0xFF00FA9A,
        ["MediumTurquoise"] = 0xFF48D1CC,
        ["MediumVioletRed"] = 0xFFC71585,
        ["MidnightBlue"] = 0xFF191970,
        ["MintCream"] = 0xFFF5FFFA,
        ["MistyRose"] = 0xFFFFE4E1,
        ["Moccasin"] = 0xFFFFE4B5,
        ["NavajoWhite"] = 0xFFFFDEAD,
        ["Navy"] = 0xFF000080,
        ["OldLace"] = 0xFFFDF5E6,
        ["Olive"] = 0xFF808000,
        ["OliveDrab"] = 0xFF6B8E23,
        ["Orange"] = 0xFFFFA500,
        ["OrangeRed"] = 0xFFFF4500,
        ["Orchid"] = 0xFFDA70D6,
        ["PaleGoldenrod"] = 0xFFEEE8AA,
        ["PaleGreen"] = 0xFF98FB98,
        ["PaleTurquoise"] = 0xFFAFEEEE,
        ["PaleVioletRed"] = 0xFFDB7093,
        ["PapayaWhip"] = 0xFFFFEFD5,
        ["PeachPuff"] = 0xFFFFDAB9,
        ["Peru"] = 0xFFCD853F,
        ["Pink"] = 0xFFFFC0CB,
        ["Plum"] = 0xFFDDA0DD,
        ["PowderBlue"] = 0xFFB0E0E6,
        ["Purple"] = 0xFF800080,
        ["Red"] = 0xFFFF0000,
        ["RosyBrown"] = 0xFFBC8F8F,
        ["RoyalBlue"] = 0xFF4169E1,
        ["SaddleBrown"] = 0xFF8B4513,
        ["Salmon"] = 0xFFFA8072,
        ["SandyBrown"] = 0xFFF4A460,
        ["SeaGreen"] = 0xFF2E8B57,
        ["SeaShell"] = 0xFFFFF5EE,
        ["Sienna"] = 0xFFA0522D,
        ["Silver"] = 0xFFC0C0C0,
        ["SkyBlue"] = 0xFF87CEEB,
        ["SlateBlue"] = 0xFF6A5ACD,
        ["SlateGray"] = 0xFF708090,
        ["Snow"] = 0xFFFFFAFA,
        ["SpringGreen"] = 0xFF00FF7F,
        ["SteelBlue"] = 0xFF4682B4,
        ["Tan"] = 0xFFD2B48C,
        ["Teal"] = 0xFF008080,
        ["Thistle"] = 0xFFD8BFD8,
        ["Tomato"] = 0xFFFF6347,
        ["Transparent"] = 0x00FFFFFF,
        ["Turquoise"] = 0xFF40E0D0,
        ["Violet"] = 0xFFEE82EE,
        ["Wheat"] = 0xFFF5DEB3,
        ["White"] = 0xFFFFFFFF,
        ["WhiteSmoke"] = 0xFFF5F5F5,
        ["Yellow"] = 0xFFFFFF00,
        ["YellowGreen"] = 0xFF9ACD32,
    };
}

/// <summary>System.Text.Json 변환 — 문자열 <c>"#AARRGGBB"</c> 로 쓰고, <see cref="ViColor.Parse"/> 가 받는 문자열(이름·#hex)을 읽는다.
/// 읽을 수 없는 문자열·문자열이 아닌 토큰은 <see cref="JsonException"/>.</summary>
public sealed class ViColorJsonConverter : JsonConverter<ViColor>
{
    public override ViColor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String) throw new JsonException($"A color must be a JSON string, got {reader.TokenType}.");
        var s = reader.GetString();
        return ViColor.TryParse(s, out var c)
            ? c
            : throw new JsonException($"Not a color: \"{s}\". Use a standard color name, \"#RRGGBB\" or \"#AARRGGBB\" (alpha first).");
    }

    public override void Write(Utf8JsonWriter writer, ViColor value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

/// <summary>문자열 변환 — Json.NET(형에 문자열 TypeConverter 가 있으면 문자열로 읽고 쓴다)·속성 편집기용. 읽기는 <see cref="ViColor.Parse"/>,
/// 쓰기는 <see cref="ViColor.ToString"/>.</summary>
public sealed class ViColorTypeConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        => value is string s ? ViColor.Parse(s) : base.ConvertFrom(context, culture, value);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
        => destinationType == typeof(string) && value is ViColor c ? c.ToString() : base.ConvertTo(context, culture, value, destinationType);
}
