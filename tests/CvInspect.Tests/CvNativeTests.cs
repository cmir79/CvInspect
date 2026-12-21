// 관리 바인딩과 네이티브 OpenCV 의 판 짝 판별(CvNative) 회귀. 판이 어긋난 네이티브를 이 시험 프로세스에 실을 수는 없으므로
// 짝이 틀린 쪽은 순수 함수(IsSameRelease)와 네이티브 판 읽기를 주입한 판정(Probe(managed, readNative))으로 보고,
// 공개 Probe() 는 짝이 맞은 이 프로세스에서 맞다고 답하는지 본다.
using Xunit;

namespace CvInspect.Tests;

public class CvNativeTests
{
    [Theory]
    [InlineData("5.1.0.20261220", "5.1.0", true)]
    [InlineData("5.1.0.20261220-beta", "5.1.0-dev", true)]
    [InlineData("5.1.0.20261220", "4.13.0", false)]
    [InlineData("5.1.0.20261220", "5.1.1", false)]
    [InlineData("4.13.0.20260627", "4.13.0", true)]
    [InlineData("", "5.1.0", false)]
    [InlineData("5.1.0.20261220", "", false)]
    [InlineData(null, "5.1.0", false)]
    [InlineData("5.1.0.20261220", null, false)]
    [InlineData("5.1", "5.1", false)]
    // 앞 두 칸은 숫자만 — 꼬리를 떼어 읽으면 둘 다 5.1.0 으로 맞는다고 답한다.
    [InlineData("5.1.0.20261220", "5a.1.0", false)]
    [InlineData("5.1.0.20261220", "5.1b.0", false)]
    public void IsSameRelease_ComparesTheOpenCvTriplet(string? managed, string? native, bool expected)
    {
        Assert.True(CvNative.IsSameRelease(managed, native) == expected,
            $"IsSameRelease(\"{managed}\", \"{native}\") should be {expected}");
    }

    // ── Probe 의 판정 조립 — 네이티브 판 읽기를 주입해 짝이 틀린 경우·네이티브가 없는 경우를 본다 ──

    [Fact]
    public void Probe_NativeOfAnotherRelease_IsNotPaired()
    {
        var info = CvNative.Probe("5.1.0.20261220", () => "4.13.0");

        Assert.False(info.IsPaired, "the native answered 4.13.0 for a 5.1.0 binding");
        Assert.Equal("4.13.0", info.NativeOpenCv);
        Assert.Equal("5.1.0", info.ExpectedOpenCv);
        Assert.Null(info.Error);
    }

    [Fact]
    public void Probe_NativeThatThrows_IsNotPaired_AndCarriesTheError()
    {
        var missing = new DllNotFoundException("OpenCvSharpExtern");

        var info = CvNative.Probe("5.1.0.20261220", () => throw missing);

        Assert.False(info.IsPaired, "a native that cannot be called is never a pair");
        Assert.Same(missing, info.Error);
        Assert.Null(info.NativeOpenCv);
        Assert.Equal("5.1.0", info.ExpectedOpenCv);
    }

    [Fact]
    public void Probe_NativeOfTheSameRelease_IsPaired()
    {
        var calls = 0;

        var info = CvNative.Probe("5.1.0.20261220", () => { calls++; return "5.1.0"; });

        Assert.True(info.IsPaired, "control for the two cases above");
        Assert.Equal("5.1.0", info.NativeOpenCv);
        Assert.Null(info.Error);
        Assert.True(calls == 1, $"the native is asked once and nothing else is called (asked {calls} times)");
    }

    [Fact]
    public void Probe_ReportsAPairedNative()
    {
        var info = CvNative.Probe();

        Assert.Null(info.Error);
        Assert.True(info.IsPaired,
            $"the test process carries the native that matches the binding (managed {info.ManagedVersion}, native {info.NativeOpenCv})");
        Assert.Equal("5.1.0", info.ExpectedOpenCv);
        Assert.Equal("5.1.0", info.NativeOpenCv);
        Assert.True(info.ManagedVersion.StartsWith("5.1.0.", StringComparison.Ordinal) && !info.ManagedVersion.Contains('+'),
            $"the managed product version keeps its release digits and drops the build hash after '+' (got {info.ManagedVersion})");
        Assert.NotNull(info.LoadedPath);
        var file = Path.GetFileName(info.LoadedPath!);
        Assert.True(file.Equals("OpenCvSharpExtern.dll", StringComparison.OrdinalIgnoreCase)
                    || file.StartsWith("libOpenCvSharpExtern", StringComparison.Ordinal),
            $"the loaded native binding is OpenCvSharpExtern (got {file})");
        Assert.True(Path.GetFullPath(info.LoadedPath!).StartsWith(Path.GetFullPath(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase),
            $"the native comes from the test output (the runtime package), not from somewhere else on the search path (got {info.LoadedPath})");
    }
}
