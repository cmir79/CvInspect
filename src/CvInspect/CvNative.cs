using System.Diagnostics;
using System.Reflection;
using OpenCvSharp;

namespace CvInspect;

/// <summary><see cref="CvNative.Probe()"/> 의 결과 — 관리 바인딩과 실제로 실린 네이티브 OpenCV 의 판.</summary>
/// <param name="ManagedVersion">관리 바인딩(OpenCvSharp.dll)의 제품 판에서 '+' 앞(예: <c>5.1.0.20261220</c>). 읽지 못하면 빈 문자열.</param>
/// <param name="ExpectedOpenCv">관리 바인딩이 기대하는 OpenCV 판 — <paramref name="ManagedVersion"/> 의 앞 세 자리(예: <c>5.1.0</c>). 읽지 못하면 빈 문자열.</param>
/// <param name="NativeOpenCv">네이티브가 답한 OpenCV 판(<c>Cv2.GetVersionString()</c>). 부르지 못했으면 null.</param>
/// <param name="IsPaired">두 판의 앞 세 자리가 같다.</param>
/// <param name="LoadedPath">프로세스에 실린 네이티브 바인딩 파일(OpenCvSharpExtern)의 경로. 못 찾으면 null.</param>
/// <param name="Error">네이티브를 부르다 난 예외(<see cref="DllNotFoundException"/>·<see cref="TypeInitializationException"/>·
/// <see cref="EntryPointNotFoundException"/> 등). 없으면 null.</param>
public sealed record CvNativeInfo(
    string ManagedVersion,
    string ExpectedOpenCv,
    string? NativeOpenCv,
    bool IsPaired,
    string? LoadedPath,
    Exception? Error);

/// <summary>
/// 관리 바인딩과 네이티브 OpenCV(OpenCvSharpExtern)의 판 짝 판별. 관리 판은 이 라이브러리가 고정하고 네이티브 런타임 패키지는
/// 앱이 고르므로 둘이 어긋날 수 있다 — 어긋난 짝은 판 조회처럼 가벼운 호출은 통과해도 그 뒤 연산에서 예외를 내거나
/// 잡을 수 없는 접근 위반으로 프로세스를 죽일 수 있다고 보고 이렇게 설계했다(이 저장소에서 어긋난 짝을 실어 재지는 않았다 —
/// 시험 프로세스에는 짝이 맞는 네이티브만 실리므로, 시험은 판 읽기를 주입해 판정만 본다).
/// 그래서 앱은 기동 때 OpenCV 의 <b>다른 어떤 호출보다 먼저</b> <see cref="Probe()"/> 를 부르고 <see cref="CvNativeInfo.IsPaired"/> 가
/// 아니면 OpenCV 를 더 쓰지 않는다. 멈출지·무엇을 보일지는 앱이 정한다 — 여기는 판별만 한다.
/// <para>한계: 같은 OpenCV 판(앞 세 자리)의 다른 OpenCvSharp 빌드끼리 섞인 것은 가리지 못한다. 그 경우는 배포 쪽에서
/// 네이티브 파일을 관리 dll 과 함께 묶거나 파일 해시로 가린다. 옛 판 관리 바인딩(이 어셈블리가 실리지 않는 쪽)은 이 API 의 대상이 아니다.</para>
/// </summary>
public static class CvNative
{
    /// <summary>
    /// 판을 대조한다. 던지지 않는다. 네이티브 호출은 <c>Cv2.GetVersionString()</c> <b>하나뿐</b>이다 — 판이 달라도 그 뒤 OpenCV 를
    /// 더 부르지 않는다(어긋난 짝에서도 판 조회는 정상으로 돌아올 수 있고, 깨지는 것은 그 다음 호출부터일 수 있다고 본다 — 형 설명의 범위 참조).
    /// </summary>
    public static CvNativeInfo Probe() => Probe(ManagedVersionOf(typeof(Cv2).Assembly), Cv2.GetVersionString);

    /// <summary>
    /// <see cref="Probe()"/> 의 판정 — 네이티브 판 읽기를 주입받는다. 시험 프로세스에는 짝이 맞는 네이티브만 실을 수 있어서
    /// 판이 다르거나 네이티브가 없을 때의 조립(<see cref="CvNativeInfo.IsPaired"/>·<see cref="CvNativeInfo.Error"/>·
    /// <see cref="CvNativeInfo.NativeOpenCv"/>)은 이 길로 시험한다. <paramref name="readNative"/> 는 한 번만 부르고, 던지면 그 예외를 담아
    /// 짝이 아니라고 답한다.
    /// </summary>
    internal static CvNativeInfo Probe(string managed, Func<string?> readNative)
    {
        var expected = TripletOf(managed) ?? string.Empty;
        string? native = null;
        Exception? error = null;
        try
        {
            native = readNative();
        }
        catch (Exception ex)
        {
            error = ex;
        }
        var paired = error is null && IsSameRelease(managed, native);
        return new CvNativeInfo(managed, expected, native, paired, LoadedNativePath(), error);
    }

    /// <summary>관리 제품 판과 네이티브 판의 앞 세 자리(주.부.수)가 같은가. 어느 쪽이든 비었거나 세 자리를 못 읽으면 false.</summary>
    internal static bool IsSameRelease(string? managedProductVersion, string? nativeVersion)
    {
        var m = TripletOf(managedProductVersion);
        var n = TripletOf(nativeVersion);
        return m is not null && n is not null && string.Equals(m, n, StringComparison.Ordinal);
    }

    /// <summary>앞에서부터 점으로 나뉜 숫자 셋(예: "5.1.0.20261220-beta+12ae7d3" → "5.1.0"). 셋을 못 채우면 null.</summary>
    private static string? TripletOf(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return null;
        var parts = version.Trim().Split('.');
        if (parts.Length < 3) return null;
        var nums = new int[3];
        for (var i = 0; i < 3; i++)
        {
            var digits = new string(parts[i].TakeWhile(char.IsDigit).ToArray());
            // 세 번째 칸만 숫자 뒤 꼬리(예: "0-dev")를 허용한다 — 앞 두 칸은 숫자만이어야 한다.
            if (digits.Length == 0 || (i < 2 && digits.Length != parts[i].Length)) return null;
            if (!int.TryParse(digits, out nums[i])) return null;
        }
        return $"{nums[0]}.{nums[1]}.{nums[2]}";
    }

    private static string ManagedVersionOf(Assembly asm)
    {
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(info)) return string.Empty;
        var plus = info.IndexOf('+');
        return plus >= 0 ? info.Substring(0, plus) : info;
    }

    /// <summary>프로세스 모듈 목록에서 네이티브 바인딩(OpenCvSharpExtern — 플랫폼마다 접두·확장자가 다르다)을 찾는다.</summary>
    private static string? LoadedNativePath()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            foreach (ProcessModule mod in self.Modules)
            {
                var name = mod.ModuleName ?? string.Empty;
                if (name.StartsWith("OpenCvSharpExtern", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("libOpenCvSharpExtern", StringComparison.OrdinalIgnoreCase))
                    return mod.FileName;
            }
        }
        catch (Exception)
        {
            // 모듈 목록을 못 읽는 환경(권한 등) — 경로는 진단용이라 판별을 막지 않는다.
        }
        return null;
    }
}
