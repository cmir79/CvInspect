// CamFrame ↔ Mat 무복사 다리의 버퍼 계약 회귀 — AsMat 은 마지막 행까지 Stride 바이트가 찬 버퍼(Height × Stride)만 감싸고,
// 모자라면 복사로 바꿔 주지 않고 프레임 말(param frame, 두 바이트 수)로 던진다. 그리고 그런 버퍼를 받는 유일한 생산자
// (GigE 화소 변환)는 발행 전에 버퍼를 늘려, 받아 놓고 아무도 못 감싸는 프레임을 내지 않는다.
using CvInspect.Imaging;
using CvInspect.Imaging.Gev;
using OpenCvSharp;
using Xunit;

namespace CvInspect.Tests;

public class CamFrameMatExtTests
{
    /// <summary>마지막 행 뒤 패딩이 빠진 버퍼(<c>(h−1)×stride + 행 바이트</c>)는 무복사로 감쌀 수 없다 — 복사로 넘어가지 않고 이 다리가 먼저
    /// 프레임 말로 던진다(param <c>frame</c>, 두 바이트 수). 바인딩도 같은 형식을 던지지만 param 이 다르다.
    /// 같은 시험의 양성 대조: 길이가 <c>h×stride</c> 면 감싸고, 쓴 값이 양쪽으로 보인다.</summary>
    [Fact]
    public void AsMat_PixelsShorterThanHeightTimesStride_Throws()
    {
        const int w = 5, h = 4, stride = w + 4;
        var shortFrame = new CamFrame(new byte[(h - 1) * stride + w], w, h, stride, CamPixelFormat.Mono8);

        var ex = Assert.Throws<ArgumentException>(() => shortFrame.AsMat());
        Assert.True(ex.ParamName == "frame", $"the bridge reports the frame, not the binding's internal argument (param {ex.ParamName})");
        Assert.True(ex.Message.Contains(((h - 1) * stride + w).ToString()) && ex.Message.Contains((h * stride).ToString()),
            $"the message carries the held and the required byte counts: {ex.Message}");

        var full = new CamFrame(new byte[h * stride], w, h, stride, CamPixelFormat.Mono8);
        using var mat = full.AsMat();
        mat.Set(h - 1, w - 1, (byte)42);
        Assert.True(full.Pixels[(h - 1) * stride + w - 1] == 42, "control: a full-length buffer is wrapped, and writes reach the frame");
        full.Pixels[0] = 7;
        Assert.True(mat.At<byte>(0, 0) == 7, "control: writes to the frame are seen through the Mat");
    }

    [Fact]
    public void AsMat_StrideNarrowerThanARow_Throws()
    {
        // Bgr24 폭 4 = 행 12바이트인데 stride 10 — 버퍼 길이는 h×stride 를 채워 길이 검사가 아니라 폭 검사에 걸리게 한다.
        var frame = new CamFrame(new byte[3 * 10], 4, 3, 10, CamPixelFormat.Bgr24);

        var ex = Assert.Throws<ArgumentException>(() => frame.AsMat());
        Assert.True(ex.ParamName == "frame", $"the bridge reports the frame (param {ex.ParamName})");
        Assert.True(ex.Message.Contains("10") && ex.Message.Contains("12"), $"the message carries the stride and the row width: {ex.Message}");
    }

    /// <summary>GigE 화소 변환은 마지막 행 패딩만 빠진 버퍼를 받는다(하한은 정확히 재어 멀쩡한 버퍼를 거절하지 않는다). 그 버퍼를 그대로
    /// 발행하면 그 프레임은 <see cref="CamFrameMatExt.AsMat"/> 에서 던지고 표시 계층도 버린다 — 그래서 발행 전에 Height × Stride 로 늘린다.
    /// 그대로 소유하는 배치(Mono8·Bgr24)와 감싸서 변환하는 배치(Bayer)를 함께 본다.</summary>
    [Fact]
    public void GevFrameConv_LastRowWithoutPadding_IsPaddedSoTheFrameWraps()
    {
        const int w = 3, h = 3, stride = 5;
        var px = new byte[(h - 1) * stride + w];
        for (var i = 0; i < px.Length; i++) px[i] = (byte)(i + 1);

        var mono = GevFrameConv.ToCamFrame(px, w, h, stride, GevPixelLayout.Mono, 8);
        Assert.True(mono.Pixels.Length == h * stride, $"the published Mono8 buffer holds Height x Stride bytes (got {mono.Pixels.Length})");
        using (var m = mono.AsMat())
        {
            Assert.True(m.At<byte>(h - 1, w - 1) == px[(h - 1) * stride + w - 1], "the last pixel survives the padding copy");
            Assert.True(m.At<byte>(1, 2) == px[stride + 2], "rows keep their stride after the padding copy");
        }

        var bgrPx = new byte[(h - 1) * 12 + w * 3];
        var bgr = GevFrameConv.ToCamFrame(bgrPx, w, h, 12, GevPixelLayout.Bgr, 8);
        using (var m = bgr.AsMat())
            Assert.True(m.Rows == h && m.Cols == w, "a Bgr24 frame from a last-row-short buffer wraps too");

        var bayer = GevFrameConv.ToCamFrame(px, w, h, stride, GevPixelLayout.Bayer, 8, CvBayerPattern.RG);
        Assert.True(bayer.Width == w && bayer.Height == h && bayer.Format == CamPixelFormat.Bgr24,
            "the Bayer path wraps the same short buffer for demosaicing without the binding rejecting it");

        var exact = new byte[h * stride];
        var adopted = GevFrameConv.ToCamFrame(exact, w, h, stride, GevPixelLayout.Mono, 8);
        Assert.True(ReferenceEquals(adopted.Pixels, exact), "control: a full-length buffer is still owned as is, not copied");
    }
}
