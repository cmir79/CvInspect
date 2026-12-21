// 병렬 상한(CvParallel) 회귀 — 캘리퍼를 나눠 돌려도 라인·서클 파인더 결과가 직렬과 비트까지 같은지,
// 나눌지 말지의 판정(설정 안 함·1·N, 표본 임계 바로 위아래), 번호순 모으기와 예외 형, 패턴 파인더의 기본(상한 없음) 유지.
// MaxThreads 는 프로세스 전역이라 시험마다 늘 0 으로 되돌린다(이 어셈블리는 병렬 실행을 껐다 — AssemblyInfo).
using System.Collections.Concurrent;
using CvInspect.Vision;
using CvInspect.Vision.Opts;
using OpenCvSharp;
using Xunit;

namespace CvInspect.Tests;

public class CvParallelTests
{
    // ---------- 판정 ----------

    [Fact]
    public void MaxThreads_DefaultsToUnset_AndRejectsNegative()
    {
        Assert.Equal(0, CvParallel.MaxThreads);
        Assert.Throws<ArgumentOutOfRangeException>(() => CvParallel.MaxThreads = -1);
        Assert.Equal(0, CvParallel.MaxThreads);
        try
        {
            CvParallel.MaxThreads = 3;
            Assert.Equal(3, CvParallel.MaxThreads);
        }
        finally { CvParallel.MaxThreads = 0; }
    }

    [Theory]
    // 설정 안 함·1 은 표본이 아무리 커도 직렬(종전).
    [InlineData(0, 90, 400, 45, 1)]
    [InlineData(1, 90, 400, 45, 1)]
    // 임계 정확히: 160 × (2·62+1=125) × 1 = 20000 → 나눈다 / 7 × (2·1428+1=2857) × 1 = 19999 → 직렬.
    [InlineData(4, 160, 124, 1, 4)]
    [InlineData(4, 160, 125, 1, 4)]
    [InlineData(4, 7, 2856, 1, 1)]
    // 31 × 61 × 11 = 20801 → 나눈다 / 31 × 61 × 10 = 18910 → 직렬(아래 파인더 대조가 쓰는 두 크기).
    [InlineData(6, 31, 60, 11, 6)]
    [InlineData(6, 31, 60, 10, 1)]
    // 기본 캘리퍼 크기(40×5)는 캘리퍼가 많아도 직렬로 남는다: 90 × 41 × 5 = 18450.
    [InlineData(6, 90, 40, 5, 1)]
    // 상한은 캘리퍼 수를 넘지 않는다. half·proj 의 하한(2·1)은 검출 코어와 같다.
    [InlineData(64, 10, 2000, 1, 10)]
    [InlineData(4, 10, 0, 0, 1)]
    public void CaliperDegree_FollowsTheSettingAndTheSampleThreshold(int max, int count, int searchLength, int proj, int expected)
        => Assert.Equal(expected, CvParallel.CaliperDegree(max, count, searchLength, proj));

    [Fact]
    public void CaliperDegree_ThresholdIsExactlyTwentyThousandSamples()
    {
        Assert.Equal(20_000, CvParallel.CaliperMinSamples);
        // 바로 아래·정확히 임계 — 반전·하나 밀린 비교(< 대신 <=)를 가른다.
        Assert.Equal(1, CvParallel.CaliperDegree(4, 3_999, 2, 1));                  // 3999 × 5 = 19995 → 직렬
        Assert.Equal(4, CvParallel.CaliperDegree(4, 4_000, 2, 1));                  // 4000 × 5 = 20000 → 나눈다
    }

    [Fact]
    public void PatternDegree_UnsetMeansUnbounded_ElseTheCap()
    {
        Assert.Equal(-1, CvParallel.PatternDegree(0));
        Assert.Equal(1, CvParallel.PatternDegree(1));
        Assert.Equal(6, CvParallel.PatternDegree(6));
    }

    /// <summary>패턴 파인더의 모든 병렬 루프가 상한을 지나가는지 — 맨 Parallel.For 가 남으면 설정이 닿지 않는다.</summary>
    [Fact]
    public void CoreLibrary_HasNoBareParallelForOutsideCvParallel()
    {
        var dir = Path.Combine(FindRepoRoot(), "src", "CvInspect");
        var hits = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                        && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)
                        && Path.GetFileName(f) != "CvParallel.cs")
            .SelectMany(f => File.ReadAllLines(f).Select((l, i) => (f, i, l)))
            .Where(x => x.l.Contains("Parallel.For") && !x.l.TrimStart().StartsWith("///", StringComparison.Ordinal))
            .Select(x => $"{Path.GetFileName(x.f)}:{x.i + 1}")
            .ToList();
        Assert.Empty(hits);
        // 양성 대조 — 패턴 파인더가 실제로 상한을 지나 부른다(치환이 빠져 줄이 사라진 것이 아니다).
        var pf = File.ReadAllText(Path.Combine(dir, "Vision", "CvPatternFinder.cs"));
        Assert.Equal(10, CountOf(pf, "CvParallel.PatternFor("));
    }

    // ---------- 번호순 모으기·예외 ----------

    [Fact]
    public void MapIndexed_ReturnsIndexOrder_EvenWhenALowIndexFinishesLast()
    {
        const int n = 8;
        var done = new ConcurrentQueue<int>();
        using var othersDone = new CountdownEvent(n - 1);
        var res = CvParallel.MapIndexed(n, 4, i =>
        {
            if (i == 0) othersDone.Wait(TimeSpan.FromSeconds(30));   // 0번은 나머지가 다 끝난 뒤에 끝난다
            done.Enqueue(i);
            if (i != 0) othersDone.Signal();
            return i * 10;
        });
        Assert.Equal(Enumerable.Range(0, n).Select(i => i * 10), res);
        // 양성 대조 — 실제로 0번이 마지막에 끝났다(끝난 순으로 모으면 이 런에서 틀린다).
        Assert.Equal(0, done.Last());
    }

    [Fact]
    public void MapIndexed_RethrowsTheLowestIndexException_InItsOriginalType()
    {
        using var laterThrew = new ManualResetEventSlim();
        var e = Assert.Throws<InvalidOperationException>(() => CvParallel.MapIndexed<int>(8, 4, i =>
        {
            if (i == 7) { laterThrew.Set(); throw new ArgumentException("index 7"); }
            if (i == 3)
            {
                laterThrew.Wait(TimeSpan.FromSeconds(30));   // 7번이 먼저 던진 뒤에 던진다
                throw new InvalidOperationException("index 3");
            }
            return i;
        }));
        Assert.Equal("index 3", e.Message);
        Assert.True(laterThrew.IsSet, "control: index 7 threw before index 3");
        // 원래 스택이 살아 있다(ExceptionDispatchInfo) — 던진 람다가 스택에 남는다.
        Assert.Contains(nameof(MapIndexed_RethrowsTheLowestIndexException_InItsOriginalType), e.StackTrace);
    }

    [Fact]
    public void Finders_OnADisposedMat_ThrowTheSameTypeSerialAndParallel()
    {
        var img = LineImage();
        img.Dispose();
        var lo = new CvFindLineOpt { NumCalipers = 31, SearchLength = 60, ProjectionLength = 11 };
        var co = new CvFindCircleOpt { CenterX = 300, CenterY = 250, Radius = 150, NumCalipers = 31, SearchLength = 60, ProjectionLength = 11 };
        var serialL = Record.Exception(() => CvLineFinder.Find(img, 100, 200, 500, 260, lo));
        var serialC = Record.Exception(() => CvCircleFinder.Find(img, co));
        Assert.NotNull(serialL);
        Assert.NotNull(serialC);
        // 루트 README 가 소비자에게 약속한 형 — 형이 바뀌면(바인딩 판이 다른 예외를 내거나 PixelView 의 해제 검사가 빠지면) 문서도 같이 고친다.
        Assert.IsType<ObjectDisposedException>(serialL);
        Assert.IsType<ObjectDisposedException>(serialC);
        try
        {
            CvParallel.MaxThreads = 4;
            var runs = CvParallel.CaliperParallelRuns;
            var parL = Record.Exception(() => CvLineFinder.Find(img, 100, 200, 500, 260, lo));
            var parC = Record.Exception(() => CvCircleFinder.Find(img, co));
            Assert.Equal(serialL!.GetType(), parL?.GetType());
            Assert.Equal(serialC!.GetType(), parC?.GetType());
            Assert.IsNotType<AggregateException>(parL);
            Assert.Equal(runs + 2, CvParallel.CaliperParallelRuns);   // 양성 대조 — 병렬 판을 실제로 탔다
        }
        finally { CvParallel.MaxThreads = 0; }
    }

    // ---------- 파인더 결과 비트 대조 ----------

    [Fact]
    public void LineAndCircleFinders_GiveBitIdenticalResults_ForAnyThreadCount()
    {
        using var line = LineImage();
        using var circ = CircleImage(1234, 260, 180);
        using var circOff = CircleImage(40, 260, 180);   // 원의 절반 넘게 이미지 밖
        var cases = Cases(line, circ, circOff);

        var serial = new string[cases.Count];
        var nulls = 0;
        var partial = 0;
        for (var c = 0; c < cases.Count; c++)
        {
            serial[c] = cases[c].Run();
            if (serial[c] == "null") nulls++;
            else if (!serial[c].EndsWith(",31", StringComparison.Ordinal)) partial++;
        }
        // 양성 대조 — 결과 없음·일부 캘리퍼만 맞은 경우·전부 맞은 경우가 모두 들었다(빠진 자리 모으기를 실제로 본다).
        Assert.InRange(nulls, 20, cases.Count - 20);
        Assert.True(partial >= 20, $"cases with some calipers missing: {partial}");

        var mismatches = new List<string>();
        try
        {
            foreach (var t in new[] { 1, 2, 4, 6 })
            {
                CvParallel.MaxThreads = t;
                var runs0 = CvParallel.CaliperParallelRuns;
                var expectedRuns = 0L;
                for (var rep = 0; rep < 3; rep++)
                    for (var c = 0; c < cases.Count; c++)
                    {
                        var got = cases[c].Run();
                        expectedRuns += cases[c].Passes;
                        if (got != serial[c]) mismatches.Add($"threads={t} rep={rep} {cases[c].Name}: want {serial[c]} got {got}");
                    }
                // 양성 대조 — 2 이상이면 큰 캘리퍼 경우가 실제로 나눠 돌았다. 1 이면 한 번도 안 나눈다.
                var ran = CvParallel.CaliperParallelRuns - runs0;
                if (t == 1) Assert.Equal(0, ran);
                else Assert.True(ran >= expectedRuns / 2 && ran > 100, $"threads={t}: parallel runs {ran}");
            }
        }
        finally { CvParallel.MaxThreads = 0; }
        Assert.True(mismatches.Count == 0, string.Join("\n", mismatches.Take(10)));
    }

    [Fact]
    public void BelowTheSampleThreshold_FindersStaySerial()
    {
        using var line = LineImage();
        var lo = new CvFindLineOpt { NumCalipers = 31, SearchLength = 60, ProjectionLength = 10 };   // 18910 표본
        var big = new CvFindLineOpt { NumCalipers = 31, SearchLength = 60, ProjectionLength = 11 };  // 20801 표본
        try
        {
            CvParallel.MaxThreads = 4;
            var r0 = CvParallel.CaliperParallelRuns;
            Assert.NotNull(CvLineFinder.Find(line, 100, 200, 500, 260, lo));
            Assert.Equal(r0, CvParallel.CaliperParallelRuns);
            Assert.NotNull(CvLineFinder.Find(line, 100, 200, 500, 260, big));
            Assert.Equal(r0 + 1, CvParallel.CaliperParallelRuns);   // 양성 대조 — 한 표본 위 크기는 나눈다
        }
        finally { CvParallel.MaxThreads = 0; }
    }

    // ---------- 패턴 파인더 ----------

    [Fact]
    public void PatternFinder_GivesBitIdenticalPoses_UnsetSerialAndCapped()
    {
        using var scene = PatternScene(out var templ);
        using (templ)
        {
            foreach (var shape in new[] { CvTrainShape.Rect, CvTrainShape.Circle })
            {
                var opt = new CvPatternOpt { TrainShape = shape, TrainedShape = shape, MaxCount = 2 };
                var want = Key(CvPatternFinder.MatchAll(scene, templ, opt));
                Assert.NotEqual("", want);
                try
                {
                    foreach (var t in new[] { 1, 2, 4 })
                    {
                        CvParallel.MaxThreads = t;
                        Assert.Equal(want, Key(CvPatternFinder.MatchAll(scene, templ, opt)));
                    }
                }
                finally { CvParallel.MaxThreads = 0; }
            }
        }

        static string Key(IReadOnlyList<CvPose> ps) => string.Join(";", ps.Select(p =>
            string.Join(",", new[] { p.ThetaDeg, p.OriginX, p.OriginY, p.FoundX, p.FoundY, p.Score, p.Scale }.Select(B))));
    }

    // ---------- 입력 ----------

    private sealed record Case(string Name, Func<string> Run, int Passes);

    private static List<Case> Cases(Mat line, Mat circ, Mat circOff)
    {
        var list = new List<Case>();
        foreach (var (tag, ox) in new[] { ("in", 0.0), ("offimg", -700.0) })
        foreach (var thr in new[] { 10.0, 30.0, 34.0, 38.0 })
        foreach (var sel in new[] { CvEdgeSelect.Best, CvEdgeSelect.First, CvEdgeSelect.Last })
        foreach (var pol in new[] { CvEdgePolarity.Either, CvEdgePolarity.DarkToLight, CvEdgePolarity.LightToDark })
        foreach (var ign in new[] { 0, 3 })
        {
            var refit = ign == 3;
            var lo = new CvFindLineOpt
            {
                NumCalipers = 31, SearchLength = 60, ProjectionLength = 11, ContrastThreshold = thr,
                EdgeSelect = sel, Polarity = pol, NumToIgnore = ign, UseRefit = refit,
            };
            double sx = 100 + ox, sy = 200, ex = 1100, ey = 330;
            list.Add(new($"line {tag} thr={thr} {sel} {pol} ign={ign}",
                () => LK(CvLineFinder.Find(line, sx, sy, ex, ey, lo)), refit ? 2 : 1));

            var img = tag == "in" ? circ : circOff;
            double cx = tag == "in" ? 1234 : 40;
            var co = new CvFindCircleOpt
            {
                CenterX = cx + 3, CenterY = 262, Radius = 180, NumCalipers = 31, SearchLength = 60, ProjectionLength = 11,
                ContrastThreshold = thr, EdgeSelect = sel, Polarity = pol, NumToIgnore = ign, UseRefit = refit,
            };
            list.Add(new($"circle {tag} thr={thr} {sel} {pol} ign={ign}",
                () => CK(refit ? CvCircleFinder.FindWithRefit(img, co) : CvCircleFinder.Find(img, co)), refit ? 2 : 1));
        }
        return list;
    }

    private static long B(double d) => BitConverter.DoubleToInt64Bits(d);

    private static string LK(CvLineFit? f) => f is { } x
        ? $"{B(x.AngleDeg)},{B(x.StartX)},{B(x.StartY)},{B(x.EndX)},{B(x.EndY)},{B(x.RmsPx)},{B(x.AngleDevDeg)},{x.PointCount}"
        : "null";

    private static string CK(CvCircleFit? f) => f is { } x
        ? $"{B(x.CenterX)},{B(x.CenterY)},{B(x.Radius)},{B(x.RmsPx)},{x.PointCount}"
        : "null";

    /// <summary>위가 어둡고(60) 아래가 밝은(190) 기운 경계 + 씨앗 고정 잡음 — 대비가 자리마다 흔들려 높은 문턱에서 일부 캘리퍼만 맞는다.</summary>
    private static Mat LineImage()
    {
        const int rows = 520, cols = 1300;
        var m = new Mat(rows, cols, MatType.CV_8UC1, Scalar.All(60));
        Cv2.FillPoly(m, new[] { new[] { new Point(0, 200 - 13), new Point(cols, 200 + 117), new Point(cols, rows), new Point(0, rows) } },
            Scalar.All(190), LineTypes.AntiAlias);
        Cv2.GaussianBlur(m, m, new Size(5, 5), 1.2);
        AddNoise(m, 11, 18);
        return m;
    }

    private static Mat CircleImage(int cx, int cy, int r)
    {
        var m = new Mat(520, 1300, MatType.CV_8UC1, Scalar.All(60));
        Cv2.Circle(m, new Point(cx, cy), r, Scalar.All(190), -1, LineTypes.AntiAlias);
        Cv2.GaussianBlur(m, m, new Size(5, 5), 1.2);
        AddNoise(m, 13, 18);
        return m;
    }

    /// <summary>씨앗 고정 잡음 — OpenCV 전역 난수는 다른 시험과 상태를 나눠 쓰므로 쓰지 않는다.</summary>
    private static void AddNoise(Mat m, int seed, int amp)
    {
        var rnd = new Random(seed);
        var px = new byte[m.Rows * m.Cols];
        System.Runtime.InteropServices.Marshal.Copy(m.Data, px, 0, px.Length);
        for (var i = 0; i < px.Length; i++)
            px[i] = (byte)Math.Clamp(px[i] + rnd.Next(-amp, amp + 1), 0, 255);
        System.Runtime.InteropServices.Marshal.Copy(px, 0, m.Data, px.Length);
    }

    private static Mat PatternScene(out Mat templ)
    {
        const int size = 41;
        templ = new Mat(size, size, MatType.CV_8UC1, Scalar.All(40));
        Cv2.Circle(templ, new Point(size / 2, size / 2), 14, Scalar.All(200), 3);
        Cv2.Rectangle(templ, new Rect(size / 2 - 2, 8, 5, 16), Scalar.All(250), -1);
        var scene = new Mat(240, 400, MatType.CV_8UC1);
        var rnd = new Random(21);
        var px = new byte[240 * 400];
        for (var i = 0; i < px.Length; i++) px[i] = (byte)rnd.Next(10, 60);
        System.Runtime.InteropServices.Marshal.Copy(px, 0, scene.Data, px.Length);
        using var rot = Cv2.GetRotationMatrix2D(new Point2f(size / 2f, size / 2f), 17, 1.0);
        using var turned = new Mat();
        Cv2.WarpAffine(templ, turned, rot, new Size(size, size), InterpolationFlags.Linear, BorderTypes.Replicate);
        using (var dst = scene[new Rect(280, 100, size, size)]) turned.CopyTo(dst);
        using (var dst = scene[new Rect(90, 60, size, size)]) templ.CopyTo(dst);
        return scene;
    }

    private static int CountOf(string s, string sub)
    {
        var n = 0;
        for (var i = s.IndexOf(sub, StringComparison.Ordinal); i >= 0; i = s.IndexOf(sub, i + sub.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CvInspect.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("CvInspect.sln not found above " + AppContext.BaseDirectory);
    }
}
