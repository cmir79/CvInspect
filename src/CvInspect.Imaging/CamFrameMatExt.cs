using OpenCvSharp;

namespace CvInspect.Imaging;

/// <summary>CamFrame → Mat 연결 — 취득 프레임을 검사·표시(Mat 세계)로 넘길 때 쓴다.</summary>
public static class CamFrameMatExt
{
    /// <summary>
    /// 무복사 래핑 — 반환 Mat 은 <see cref="CamFrame.Pixels"/> 버퍼를 그대로 본다.
    /// dispose 는 핀 해제일 뿐이며 픽셀은 CamFrame 이 계속 소유한다(프레임이 살아 있는 한 언제든 유효).
    /// 픽셀을 고치는 연산에 넘길 거면 원본 오염을 피하도록 Clone() 후 작업하라.
    /// 버퍼는 마지막 행까지 <see cref="CamFrame.Stride"/> 바이트를 채워야 한다(<c>Height × Stride</c>) — 모자라면 복사로 바꿔 주지 않고 던진다.
    /// 복사로 넘어가면 받은 쪽이 Mat 에 쓴 값이 프레임에 닿지 않는데, 그것이 버퍼 길이에 따라 말없이 갈리기 때문이다.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> 가 null.</exception>
    /// <exception cref="NotSupportedException">채널 수가 정해지지 않은 <see cref="CamPixelFormat"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="CamFrame.Stride"/> 가 한 행(<c>Width × 채널 수</c>)보다 좁거나
    /// <see cref="CamFrame.Pixels"/> 가 <c>Height × Stride</c> 바이트보다 짧다(param <c>frame</c>).</exception>
    public static Mat AsMat(this CamFrame frame)
    {
        if (frame is null) throw new ArgumentNullException(nameof(frame));
        var channels = frame.Channels;
        var type = channels switch
        {
            1 => MatType.CV_8UC1,
            3 => MatType.CV_8UC3,
            _ => MatType.CV_8UC4,
        };
        var rowBytes = (long)frame.Width * channels;
        if (frame.Stride < rowBytes)
            throw new ArgumentException(
                $"CamFrame.Stride is {frame.Stride} bytes but a row of Width x channels = {rowBytes} bytes does not fit in it.", nameof(frame));
        var need = (long)frame.Height * frame.Stride;
        if (frame.Pixels.LongLength < need)
            throw new ArgumentException(
                $"CamFrame.Pixels holds {frame.Pixels.LongLength} bytes but Height x Stride = {need} bytes are required to wrap it without copying.",
                nameof(frame));
        return Mat.WrapPixelData(frame.Height, frame.Width, type, frame.Pixels, frame.Stride);
    }
}
