namespace Commander.Core;

/// 서버 시계와 내 시계의 차이를 기억해서 "서버 시각 X까지 남은 시간"을 계산한다.
public sealed class ServerClock
{
    public long OffsetMs { get; private set; }
    public bool HasSample { get; private set; }

    public void Observe(long serverTime, long localNowMs) { OffsetMs = serverTime - localNowMs; HasSample = true; }
    public long ServerNow(long localNowMs) => localNowMs + OffsetMs;
    /// 서버 시각 target 까지 남은 ms. 이미 지났으면 0, target 이 null 이면 null.
    public long? RemainingMs(long? target, long localNowMs) => target is null ? null : Math.Max(0, target.Value - ServerNow(localNowMs));

    public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
