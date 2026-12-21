using System.Runtime.InteropServices;
using CvInspect.Vision;
using CvInspect.Vision.Opts;
using OpenCvSharp;
using Xunit;

namespace CvInspect.Tests;

/// <summary>
/// 원형(마스크) 패턴 매칭의 분산 0 창 — 마스크 아래가 한 값뿐인 창은 정규화 상관이 정의되지 않아 결과 맵에 NaN 이나 ±∞ 가 든다
/// (어느 쪽인지는 OpenCV 판마다 다르다). 에너지 게이트는 밝은 평탄 자리를 통과시키므로 그 자리를 거르는 것은 InRange 소독뿐이다.
/// 그것이 빠지면 +∞ 자리가 스코어 1 로 잘려 "완전 일치" 검출이 된다.
/// </summary>
public class CvPatternFlatWindowTests
{
    private const int Size = 41;
    private const int FlatRight = 200;   // 장면 왼쪽 0..199 열은 밝고 평탄하다

    [Fact]
    public void MaskedMatch_BrightFlatRegion_YieldsNoDetection()
    {
        using var templ = MakeTemplate();
        using var scene = Noise(240, 400, seed: 18);   // 어두운 잡음 배경(평탄하지 않다)
        using (var flat = scene[new Rect(0, 0, FlatRight, scene.Rows)]) flat.SetTo(Scalar.All(220));
        const int tx = 300, ty = 120;   // 대상 중심 — 잡음 쪽
        using (var dst = scene[new Rect(tx - Size / 2, ty - Size / 2, Size, Size)]) templ.CopyTo(dst);

        var opt = new CvPatternOpt
        {
            TrainShape = CvTrainShape.Circle,
            TrainedShape = CvTrainShape.Circle,
            UseAngleSearch = false,
            MaxCount = 3,
        };

        // 스코어로 거르지 않고 본다 — 평탄 자리로 끌려간 검출은 낮은 스코어를 달고 나올 수 있다.
        var all = CvPatternFinder.MatchAll(scene, templ, opt);

        var flatHits = all.Where(p => p.FoundX < FlatRight).ToList();
        Assert.True(flatHits.Count == 0,
            "a window whose masked pixels are all one value has no defined correlation and must not become a detection"
            + (flatHits.Count == 0 ? "" : $" (got {flatHits[0].FoundX:F1},{flatHits[0].FoundY:F1} score {flatHits[0].Score:F3})"));
        Assert.True(all.Count > 0, "control: the target on the noisy side of the same scene is detected");
        Assert.True(Math.Abs(all[0].FoundX - tx) <= 1.5 && Math.Abs(all[0].FoundY - ty) <= 1.5 && all[0].Score >= 0.99,
            $"control: the best detection is the target on the noisy side of the same scene (got {all[0].FoundX:F1},{all[0].FoundY:F1} score {all[0].Score:F3})");
    }

    /// <summary>씨앗 고정 잡음 10..59 — OpenCV 전역 난수(Randu)는 다른 시험과 상태를 나눠 쓰므로 쓰지 않는다.</summary>
    private static Mat Noise(int rows, int cols, int seed)
    {
        var rnd = new Random(seed);
        var px = new byte[rows * cols];
        for (var i = 0; i < px.Length; i++) px[i] = (byte)rnd.Next(10, 60);
        var m = new Mat(rows, cols, MatType.CV_8UC1);
        Marshal.Copy(px, 0, m.Data, px.Length);   // 새 Mat 은 연속이라 행 간격 = cols
        return m;
    }

    /// <summary>원 안에 고리와 치우친 막대 — 무특징 가드(분산 ≥ 1)를 넘고 회전 대칭이 아니다.</summary>
    private static Mat MakeTemplate()
    {
        var t = new Mat(Size, Size, MatType.CV_8UC1, Scalar.All(40));
        Cv2.Circle(t, new Point(Size / 2, Size / 2), 14, Scalar.All(200), 3);
        Cv2.Rectangle(t, new Rect(Size / 2 - 2, 8, 5, 16), Scalar.All(250), -1);
        return t;
    }
}
