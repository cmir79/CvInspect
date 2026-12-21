// OpenCV 판 표류 감지 — 판을 올리면 값이 조용히 바뀌는 warp 보간(WarpAffine·WarpPolar)의 출력 바이트를 고정해 둔다.
// 허용치 시험은 판 표류를 못 본다(표류는 허용치 안에서 일어난다). 이 시험이 실패하면 고장이 아니라 판이 바뀌었다는 알림이다:
// 옛 판과 새 판의 출력 차이를 다시 재고, 릴리스 노트에 적은 뒤 해시를 갱신한다.
//
// 실측(Windows x64 한 대, OpenCvSharp5 5.1.0.20261220): 기본 경로·OPENCV_IPP=sse42·OPENCV_IPP=avx2·OPENCV_CPU_DISABLE 로
// AVX-512 계열과 AVX·AVX2·FMA3 를 끈 실행에서 세 해시가 모두 같았다(끈 설정이 실제로 먹었는지는 따로 확인하지 않았다).
// OPENCV_IPP=disabled 에서는 warp_affine_linear 가 달라진다 — IPP 를 끈 환경에서는 이 시험이 실패한다.
// 같은 시험을 OpenCvSharp4 4.13.0.20260627 에 얹어 돌리면 세 해시가 모두 달라 실패한다 — 그 판 올림을 이 시험이 잡는다.
// 마스크 템플릿 매칭은 IPP 경로에 따라 값이 갈릴 수 있어 CPU 에 따른 거짓 실패를 피하려고 넣지 않았다.
// 입력과 회전 행렬은 관리 코드의 정수 산술·상수로 만든다 — OpenCV 그리기·난수나 런타임 삼각함수에 기대면 입력부터 흔들린다.
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using OpenCvSharp;
using Xunit;

namespace CvInspect.Tests;

public class OpenCvDriftCanaryTests
{
    // OpenCV 5.1.0 (OpenCvSharp5 5.1.0.20261220) 의 출력.
    private static readonly Dictionary<string, string> Pinned = new()
    {
        ["warp_affine_linear"] = "001adef6ddf611207b15b2f45f5e894623f0e97ad936b4bacb000885f8b7106d",
        ["warp_affine_nearest"] = "564139482ce70bb7ede09947fd9ca043c16b96cedc3049786bdff0a659670f5b",
        ["warp_polar_linear"] = "be98d33321effe63574b0f4796a0b52769de59e7984f2ef3662c7c24840282ab",
    };

    [Fact]
    public void KnownOps_ProduceThePinnedBytes()
    {
        var got = Run();
        var drifted = Pinned.Where(p => got[p.Key] != p.Value).Select(p => $"{p.Key}={got[p.Key]}").ToList();
        Assert.True(drifted.Count == 0,
            "the OpenCV build changed the output of these operations - re-measure the difference against the previous version, " +
            "note it in the release notes, then update the pinned hashes: " + string.Join(", ", drifted));
    }

    internal static Dictionary<string, string> Run()
    {
        using var src = Scene();
        var r = new Dictionary<string, string>();

        // 7.3° 회전(중심 127.5,127.5) — Cv2.GetRotationMatrix2D 와 같은 꼴을 상수로 적는다.
        const double c = 0.9918944425900297, s = 0.1270646086013505, cx = 127.5, cy = 127.5;
        using var rot = new Mat(2, 3, MatType.CV_64FC1);
        rot.Set(0, 0, c); rot.Set(0, 1, s); rot.Set(0, 2, (1 - c) * cx - s * cy);
        rot.Set(1, 0, -s); rot.Set(1, 1, c); rot.Set(1, 2, s * cx + (1 - c) * cy);

        using (var d = new Mat()) { Cv2.WarpAffine(src, d, rot, src.Size(), InterpolationFlags.Linear); r["warp_affine_linear"] = Sha(d); }
        using (var d = new Mat()) { Cv2.WarpAffine(src, d, rot, src.Size(), InterpolationFlags.Nearest); r["warp_affine_nearest"] = Sha(d); }
        using (var d = new Mat())
        {
            Cv2.WarpPolar(src, d, new Size(100, 400), new Point2f(127.5f, 127.5f), 100, InterpolationFlags.Linear, WarpPolarMode.Linear);
            r["warp_polar_linear"] = Sha(d);
        }
        return r;
    }

    /// <summary>256x256 — 둥근 등고선(정수 산술)과 씨앗 고정 잡음. 등고선이 256 에서 접혀 날카로운 에지도 생긴다.</summary>
    private static Mat Scene()
    {
        var rnd = new Random(31);
        var px = new byte[256 * 256];
        for (var y = 0; y < 256; y++)
            for (var x = 0; x < 256; x++)
                px[y * 256 + x] = (byte)(((x * x + 2 * y * y) / 37 + rnd.Next(0, 40)) & 0xFF);
        var m = new Mat(256, 256, MatType.CV_8UC1);
        Marshal.Copy(px, 0, m.Data, px.Length);
        return m;
    }

    private static string Sha(Mat m)
    {
        var n = (int)(m.Total() * m.ElemSize());
        var b = new byte[n];
        Marshal.Copy(m.Data, b, 0, n);
        return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    }
}
