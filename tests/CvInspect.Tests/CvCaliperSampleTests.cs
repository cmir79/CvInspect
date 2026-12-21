// 캘리퍼 표본 회귀 — 크기·주소를 루프 밖에서 한 번 읽는 표본 함수(CvCaliper.PixelView)가 고치기 전 구현
// (표본마다 Mat.Cols·Rows·At<byte>)과 비트까지 같은 값을 내는지. 옛 구현을 이 파일에 참조 구현으로 두고
// 무작위·경계·특수 좌표와 연속·부분(ROI)·다채널·16비트·작은 Mat 에서 대조한다.
using CvInspect.Vision;
using OpenCvSharp;
using Xunit;

namespace CvInspect.Tests;

public class CvCaliperSampleTests
{
    // ---------- 참조 구현: 고치기 전 CvCaliper 그대로(글자 그대로 옮긴다 — 고치지 않는다) ----------
    // 화소 읽기 한 곳만 다르다: 옛 구현의 At<byte>(y, x) 는 원소 형식을 보지 않고 그 원소 주소(Ptr(y, x))의 첫 바이트를
    // 읽었는데, OpenCvSharp5 5.1.0.20261220 의 At<T> 는 원소 형식이 T 와 다르면 던진다(이 시험의 8UC3·16UC1 입력에서 실측).
    // 그래서 옛 At<byte> 가 읽던 주소를 Ptr 로 그대로 읽는다 — 표본마다 네이티브를 부르는 것도 옛 구현과 같다.

    private static byte OldAtByte(Mat img, int y, int x) => System.Runtime.InteropServices.Marshal.ReadByte(img.Ptr(y, x));

    private static double? RefSampleBilinear(Mat img, double x, double y)
    {
        if (!(x >= 0 && y >= 0 && x <= img.Cols - 1.001 && y <= img.Rows - 1.001)) return null;
        var x0 = (int)x;
        var y0 = (int)y;
        var fx = x - x0;
        var fy = y - y0;
        double v00 = OldAtByte(img, y0, x0);
        double v01 = OldAtByte(img, y0, x0 + 1);
        double v10 = OldAtByte(img, y0 + 1, x0);
        double v11 = OldAtByte(img, y0 + 1, x0 + 1);
        return v00 * (1 - fx) * (1 - fy) + v01 * fx * (1 - fy) + v10 * (1 - fx) * fy + v11 * fx * fy;
    }

    private static double[]? RefSampleProfile(
        Mat img, double cx, double cy, double nX, double nY, double dirX, double dirY, int half, int proj)
    {
        var profLen = 2 * half + 1;
        var prof = new double[profLen];
        var valid = new bool[profLen];
        var anyValid = false;
        for (var k = -half; k <= half; k++)
        {
            double sum = 0;
            var cnt = 0;
            for (var p = 0; p < proj; p++)
            {
                var off = p - (proj - 1) / 2.0;
                var v = RefSampleBilinear(img, cx + nX * k + dirX * off, cy + nY * k + dirY * off);
                if (v is null) continue;
                sum += v.Value;
                cnt++;
            }
            if (cnt > 0)
            {
                prof[k + half] = sum / cnt;
                valid[k + half] = true;
                anyValid = true;
            }
        }
        if (!anyValid) return null;

        var firstValid = 0;
        while (!valid[firstValid]) firstValid++;
        for (var k = 0; k < firstValid; k++) prof[k] = prof[firstValid];
        for (var k = firstValid + 1; k < profLen; k++)
            if (!valid[k]) prof[k] = prof[k - 1];

        return prof;
    }

    // ---------- 입력 ----------

    private static Mat Noise(int rows, int cols, MatType type, int seed)
    {
        // 화소는 seed 로만 정한다(OpenCV 의 RNG 를 쓰지 않는다) — 실패 메시지의 좌표로 같은 입력을 다시 만들 수 있게.
        var m = new Mat(rows, cols, type);
        var rnd = new Random(seed);
        var px = new byte[rows * cols * m.ElemSize()];
        rnd.NextBytes(px);
        System.Runtime.InteropServices.Marshal.Copy(px, 0, m.Data, px.Length);
        for (var i = 0; i < 64; i++)
            Cv2.Circle(m, new Point(rnd.Next(cols), rnd.Next(rows)), rnd.Next(1, 6), Scalar.All(rnd.Next(256)), -1);
        return m;
    }

    /// <summary>대조할 Mat 들 — 부분 Mat 은 x·y 오프셋이 모두 있고 부모가 비균일해 step 을 틀리게 쓰면 다른 화소를 읽는다.</summary>
    private static List<(string Name, Mat Img, IDisposable[] Keep)> Inputs()
    {
        var list = new List<(string, Mat, IDisposable[])>();
        list.Add(("cont_64x48", Noise(48, 64, MatType.CV_8UC1, 1), []));
        var parent = Noise(150, 200, MatType.CV_8UC1, 2);
        var roi = new Mat(parent, new Rect(37, 23, 61, 43));
        list.Add(("roi_61x43_in_200x150", roi, [parent]));
        list.Add(("roi_clone", roi.Clone(), []));
        var parent3 = Noise(40, 50, MatType.CV_8UC3, 3);
        list.Add(("roi_8uc3", new Mat(parent3, new Rect(5, 7, 30, 20)), [parent3]));
        list.Add(("u16_20x30", Noise(20, 30, MatType.CV_16UC1, 4), []));
        list.Add(("tiny_2x2", Noise(2, 2, MatType.CV_8UC1, 5), []));
        list.Add(("row_1x40", Noise(1, 40, MatType.CV_8UC1, 6), []));
        list.Add(("col_40x1", Noise(40, 1, MatType.CV_8UC1, 7), []));
        list.Add(("empty", new Mat(), []));
        return list;
    }

    private static void DisposeAll(List<(string Name, Mat Img, IDisposable[] Keep)> inputs)
    {
        foreach (var (_, img, keep) in inputs)
        {
            img.Dispose();
            foreach (var k in keep) k.Dispose();
        }
    }

    /// <summary>좌표 한 축 — 범위 안 무작위·정수·경계(n−1.001) 바로 앞뒤·0 근처 음수·특수값을 섞는다.</summary>
    private static double Coord(Random rnd, int n)
    {
        var edge = n - 1.001;
        return rnd.Next(10) switch
        {
            0 => rnd.Next(-1, n + 1),
            1 => Math.BitDecrement(edge),
            2 => Math.BitIncrement(edge),
            3 => edge,
            4 => -rnd.NextDouble() * 1e-9,
            5 => rnd.Next(6) switch
            {
                0 => double.NaN,
                1 => double.PositiveInfinity,
                2 => double.NegativeInfinity,
                3 => 1e300,
                4 => -1e300,
                _ => n - 1 - 1e-12,
            },
            _ => rnd.NextDouble() * (n + 2) - 1,
        };
    }

    private static bool SameBits(double? a, double? b)
        => a.HasValue == b.HasValue
           && (!a.HasValue || BitConverter.DoubleToInt64Bits(a.Value) == BitConverter.DoubleToInt64Bits(b!.Value));

    // ---------- 시험 ----------

    [Fact]
    public void SampleBilinear_MatchesThePerSampleImplementation_BitForBit()
    {
        var inputs = Inputs();
        try
        {
            var rnd = new Random(20261217);
            var inside = 0;
            foreach (var (name, img, _) in inputs)
            {
                int cols = img.Cols, rows = img.Rows;
                for (var i = 0; i < 100_000; i++)
                {
                    var x = Coord(rnd, cols);
                    var y = Coord(rnd, rows);
                    var want = RefSampleBilinear(img, x, y);
                    var got = CvCaliper.SampleBilinear(img, x, y);
                    if (want.HasValue) inside++;
                    Assert.True(SameBits(want, got), $"{name} ({x:R}, {y:R}): want {want:R}, got {got:R}");
                }
            }
            // 양성 대조 — 범위 안 표본이 실제로 많이 비교됐다(전부 null 끼리 같아서 통과한 것이 아니다).
            Assert.True(inside > 200_000, $"inside samples {inside}");
        }
        finally { DisposeAll(inputs); }
    }

    [Fact]
    public void SampleProfile_MatchesThePerSampleImplementation_BitForBit()
    {
        var inputs = Inputs();
        try
        {
            var rnd = new Random(17);
            var compared = 0;
            foreach (var (name, img, _) in inputs)
            {
                int cols = Math.Max(1, img.Cols), rows = Math.Max(1, img.Rows);
                for (var i = 0; i < 3000; i++)
                {
                    var cx = rnd.NextDouble() * (cols + 20) - 10;
                    var cy = rnd.NextDouble() * (rows + 20) - 10;
                    var rad = rnd.NextDouble() * 2 * Math.PI;
                    double nX = Math.Cos(rad), nY = Math.Sin(rad);
                    var half = rnd.Next(2, 30);
                    var proj = rnd.Next(1, 8);
                    var want = RefSampleProfile(img, cx, cy, nX, nY, -nY, nX, half, proj);
                    var got = CvCaliper.SampleProfile(img, cx, cy, nX, nY, -nY, nX, half, proj);
                    Assert.Equal(want is null, got is null);
                    if (want is null) continue;
                    compared++;
                    Assert.Equal(want.Length, got!.Length);
                    for (var k = 0; k < want.Length; k++)
                        Assert.True(BitConverter.DoubleToInt64Bits(want[k]) == BitConverter.DoubleToInt64Bits(got[k]),
                            $"{name} c=({cx:R},{cy:R}) n=({nX:R},{nY:R}) half={half} proj={proj} k={k}: want {want[k]:R}, got {got[k]:R}");
                }
            }
            Assert.True(compared > 10_000, $"compared profiles {compared}");
        }
        finally { DisposeAll(inputs); }
    }

    // ---------- 참조 구현 2: 같은 창에서 Marshal.ReadByte 로 읽는다 — 포인터 산식이 관리 읽기와 같은 주소를 짚는지 ----------

    private static double? RefSampleBilinearReadByte(in CvCaliper.PixelView img, double x, double y)
    {
        if (!(x >= 0 && y >= 0 && x <= img.Cols - 1.001 && y <= img.Rows - 1.001)) return null;
        var x0 = (int)x;
        var y0 = (int)y;
        var fx = x - x0;
        var fy = y - y0;
        double v00 = ReadByteAt(img, y0, x0);
        double v01 = ReadByteAt(img, y0, x0 + 1);
        double v10 = ReadByteAt(img, y0 + 1, x0);
        double v11 = ReadByteAt(img, y0 + 1, x0 + 1);
        return v00 * (1 - fx) * (1 - fy) + v01 * fx * (1 - fy) + v10 * (1 - fx) * fy + v11 * fx * fy;
    }

    private static byte ReadByteAt(in CvCaliper.PixelView v, int y, int x)
        => System.Runtime.InteropServices.Marshal.ReadByte(v.Data + y * v.Step + x * v.Elem);

    /// <summary>포인터 읽기가 ReadByte 읽기와 비트까지 같은지 — 같은 창·같은 좌표(경계 바로 안쪽·NaN·±∞ 포함).</summary>
    [Fact]
    public void SampleBilinear_PointerRead_MatchesTheReadByteView_BitForBit()
    {
        var inputs = Inputs();
        try
        {
            var rnd = new Random(20261221);
            var inside = 0;
            foreach (var (name, img, _) in inputs)
            {
                var view = new CvCaliper.PixelView(img);
                int cols = img.Cols, rows = img.Rows;
                for (var i = 0; i < 100_000; i++)
                {
                    var x = Coord(rnd, cols);
                    var y = Coord(rnd, rows);
                    var want = RefSampleBilinearReadByte(view, x, y);
                    var got = CvCaliper.SampleBilinear(view, x, y);
                    if (want.HasValue) inside++;
                    Assert.True(SameBits(want, got), $"{name} ({x:R}, {y:R}): want {want:R}, got {got:R}");
                }
                // 경계 바로 안쪽 네 모서리 — 마지막 행·열 화소(x0+1·y0+1)를 실제로 읽는 자리.
                foreach (var x in new[] { 0.0, Math.BitDecrement(cols - 1.001), cols - 1.001 })
                    foreach (var y in new[] { 0.0, Math.BitDecrement(rows - 1.001), rows - 1.001 })
                        Assert.True(SameBits(RefSampleBilinearReadByte(view, x, y), CvCaliper.SampleBilinear(view, x, y)),
                            $"{name} corner ({x:R}, {y:R})");
                GC.KeepAlive(img);
            }
            Assert.True(inside > 200_000, $"inside samples {inside}");
        }
        finally { DisposeAll(inputs); }
    }

    [Fact]
    public void SampleProfile_OnARoi_EqualsTheSameProfileOnItsContinuousCopy()
    {
        using var parent = Noise(150, 200, MatType.CV_8UC1, 9);
        using var roi = new Mat(parent, new Rect(37, 23, 61, 43));
        using var copy = roi.Clone();
        Assert.False(roi.IsContinuous());
        Assert.True(copy.IsContinuous());
        var rnd = new Random(3);
        var differs = 0;
        for (var i = 0; i < 2000; i++)
        {
            var cx = rnd.NextDouble() * 61;
            var cy = rnd.NextDouble() * 43;
            var rad = rnd.NextDouble() * 2 * Math.PI;
            double nX = Math.Cos(rad), nY = Math.Sin(rad);
            var a = CvCaliper.SampleProfile(roi, cx, cy, nX, nY, -nY, nX, 10, 5);
            var b = CvCaliper.SampleProfile(copy, cx, cy, nX, nY, -nY, nX, 10, 5);
            Assert.Equal(a, b);
            // 양성 대조 — 같은 자리를 부모(오프셋 없는 원본)에서 뜨면 대개 다르다: 오프셋을 무시하면 이 시험이 잡는다.
            var c = CvCaliper.SampleProfile(parent, cx, cy, nX, nY, -nY, nX, 10, 5);
            if (a is not null && (c is null || !a.SequenceEqual(c))) differs++;
        }
        Assert.True(differs > 1500, $"roi vs parent differing profiles {differs}");
    }

    [Fact]
    public void SampleProfile_OnAnEmptyMat_ReturnsNullWithoutTouchingPixels()
    {
        using var empty = new Mat();
        Assert.Null(CvCaliper.SampleProfile(empty, 0, 0, 1, 0, 0, 1, 5, 3));
        Assert.Null(CvCaliper.SampleBilinear(empty, 0, 0));
    }
}
