using System.Runtime.ExceptionServices;

namespace CvInspect.Vision;

/// <summary>
/// 검사 도구의 병렬 실행 상한 — 프로세스 전역 설정 하나.
/// <para><b>기본 0 = 설정 안 함 = 종전 동작</b>: 라인·서클 파인더의 캘리퍼는 직렬, 패턴 파인더의 각도 스윕은
/// 상한 없는 <c>Parallel.For</c> 그대로다.</para>
/// <para><b>1 이상 = 두 곳 모두 그 스레드 수까지</b>: 캘리퍼는 작업이 충분히 클 때(<see cref="CaliperMinSamples"/>)만
/// 캘리퍼 단위로 나눠 돌리고, 패턴 파인더는 <c>MaxDegreeOfParallelism</c> 을 이 값으로 둔다(1 이면 패턴도 직렬).
/// 상한은 <b>루프마다</b> 걸린다 — 패턴 파인더에서 루프가 겹치는 곳은 스케일 루프 안 각도 스윕 하나뿐이고 그 안쪽은
/// 각도가 하나라 일꾼 스레드에서 그대로 돈다(동시 스레드도 이 값 이내 — 소스 독해).</para>
/// <para>결과는 스레드 수와 무관하게 비트까지 같다 — 캘리퍼 결과는 캘리퍼 번호 자리에 쓰고 번호순으로 모으며
/// (피팅이 점 순서에 의존한다), 재피팅 패스끼리는 직렬이다. 예외는 직렬과 같은 것 — 번호가 가장 앞선 캘리퍼의
/// 예외를 원래 형으로 다시 던진다(<see cref="AggregateException"/> 로 감싸지 않는다).</para>
/// <para>⚠ 앱이 이미 파인더 호출 여러 개를 병렬로 돌리고 있으면 1 보다 크게 두지 않는다 — 안팎 병렬이 겹쳐
/// 스레드 풀이 넘친다. 값은 루프(캘리퍼 패스·패턴 스윕)마다 한 번 읽으므로 실행 중에 바꾸면 이미 도는 루프에는
/// 닿지 않고 다음 루프부터 따른다.</para>
/// </summary>
public static class CvParallel
{
    /// <summary>
    /// 캘리퍼를 나눠 돌리는 최소 표본 수 — 캘리퍼 수 × 프로파일 길이(2·half+1) × 투영 폭.
    /// 나눠 돌리는 데는 고정 비용(스레드 풀 일꾼 깨우기·결과 모으기)이 붙어, 표본이 적은 작업을 검사 주기마다 한 번씩
    /// 부르는 쓰임(차가운 단발 호출)에서는 직렬보다 거꾸로 느려질 수 있다. 이 값은 그 경우를 피하는 <b>보수적인 여유</b>다 —
    /// 같은 호출을 연달아 부르는 뜨거운 경우는 이 아래에서도 이득이 날 수 있지만 단발 쓰임을 기준으로 잡았다.
    /// 기본 캘리퍼(탐색 40 × 투영 5)는 캘리퍼 90개여도 90 × 41 × 5 = 18450 표본이라 직렬로 남는다.
    /// </summary>
    internal const long CaliperMinSamples = 20_000;

    private static int _maxThreads;

    /// <summary>시험용 계수 — 캘리퍼가 실제로 나눠 돈 호출 수(같은 런의 양성 대조).</summary>
    private static long _caliperParallelRuns;

    /// <summary>
    /// 병렬 상한. 0(기본) = 설정 안 함(캘리퍼 직렬·패턴 상한 없음 — 종전), 1 이상 = 그 스레드 수까지.
    /// 음수는 <see cref="ArgumentOutOfRangeException"/>.
    /// </summary>
    public static int MaxThreads
    {
        get => Volatile.Read(ref _maxThreads);
        set
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "MaxThreads must be 0 (unset) or positive.");
            Volatile.Write(ref _maxThreads, value);
        }
    }

    internal static long CaliperParallelRuns => Interlocked.Read(ref _caliperParallelRuns);

    /// <summary>
    /// 캘리퍼 루프의 병렬 정도 — 1 이면 직렬(종전 루프). 상한이 1 이하이거나 표본이 <see cref="CaliperMinSamples"/>
    /// 미만이면 1, 아니면 min(상한, 캘리퍼 수). half·proj 는 <see cref="CvCaliper"/> 의 검출 코어와 같은 산식.
    /// </summary>
    internal static int CaliperDegree(int maxThreads, int count, int searchLength, int projectionLength)
    {
        if (maxThreads <= 1 || count <= 1) return 1;
        var half = Math.Max(2, searchLength / 2);
        var proj = Math.Max(1, projectionLength);
        var samples = (long)count * (2L * half + 1) * proj;
        if (samples < CaliperMinSamples) return 1;
        return Math.Min(maxThreads, count);
    }

    /// <summary>패턴 파인더의 병렬 정도 — 설정 안 함(0)이면 -1(상한 없음 = 종전 <c>Parallel.For</c> 기본값).</summary>
    internal static int PatternDegree(int maxThreads) => maxThreads > 0 ? maxThreads : -1;

    /// <summary>패턴 파인더의 각도·배율 스윕 — 모든 <c>Parallel.For</c> 가 여기를 지난다.</summary>
    internal static void PatternFor(int toExclusive, Action<int> body)
        => Parallel.For(0, toExclusive, new ParallelOptions { MaxDegreeOfParallelism = PatternDegree(MaxThreads) }, body);

    /// <summary>
    /// 번호별 작업을 <paramref name="degree"/> 스레드까지 나눠 돌려 번호 자리에 담는다 — 끝나는 순서와 무관하게
    /// 결과 배열은 번호순이다. 모든 번호를 끝까지 돌린 뒤 실패한 번호가 있으면 <b>가장 앞선 번호</b>의 예외를
    /// 원래 형·스택 그대로 다시 던진다(직렬 루프가 처음 만났을 예외와 같다).
    /// </summary>
    internal static T[] MapIndexed<T>(int count, int degree, Func<int, T> item)
    {
        var results = new T[count];
        var errors = new Exception?[count];
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = degree }, i =>
        {
            try { results[i] = item(i); }
            catch (Exception ex) { errors[i] = ex; }
        });
        foreach (var e in errors)
            if (e is not null) ExceptionDispatchInfo.Capture(e).Throw();
        return results;
    }

    /// <summary>캘리퍼 루프의 병렬 판 — 번호순으로 모은 검출점(빠진 캘리퍼는 건너뜀).</summary>
    internal static List<(double X, double Y)> CollectCaliperPoints(int count, int degree, Func<int, (double X, double Y)?> caliper)
    {
        Interlocked.Increment(ref _caliperParallelRuns);
        var hits = MapIndexed(count, degree, caliper);
        var pts = new List<(double X, double Y)>(count);
        foreach (var h in hits)
            if (h is { } p) pts.Add(p);
        return pts;
    }
}
