using System.Diagnostics;

namespace DayNew.Core;

/// <summary>
/// 精密触控板滚轮会话检测器。
/// Windows 精密触控板在快速双指滑动时常会混入恰好 ±120 / ±240 的整数帧；
/// 单靠单帧 delta % 120 != 0 会在滑动途中抖动回退成鼠标滚轮。
/// 本类维护短时间窗口（默认 350ms）：窗口内只要收到过细粒度垂直滚轮或任意水平滚轮，
/// 即把整段手势视为触控板会话。
/// </summary>
public sealed class TouchpadWheelDetector
{
    public const long DefaultSessionWindowMs = 350;

    private readonly long _sessionWindowMs;
    private long _lastTouchpadSignalMs = long.MinValue / 2;

    public TouchpadWheelDetector(long sessionWindowMs = DefaultSessionWindowMs)
    {
        _sessionWindowMs = Math.Max(50, sessionWindowMs);
    }

    public static long NowMs() => Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;

    public static bool IsFineDelta(int delta) => delta != 0 && (Math.Abs(delta) < 120 || delta % 120 != 0);

    public bool ObserveVerticalWheel(int delta, long? timestampMs = null)
    {
        var now = timestampMs ?? NowMs();
        if (IsFineDelta(delta))
        {
            _lastTouchpadSignalMs = now;
            return true;
        }
        return IsActiveSession(now);
    }

    public bool ObserveHorizontalWheel(int delta, long? timestampMs = null)
    {
        var now = timestampMs ?? NowMs();
        if (delta != 0)
            _lastTouchpadSignalMs = now;
        return IsActiveSession(now);
    }

    public bool IsActiveSession(long? timestampMs = null)
    {
        var now = timestampMs ?? NowMs();
        return now - _lastTouchpadSignalMs <= _sessionWindowMs;
    }

    public void Reset() => _lastTouchpadSignalMs = long.MinValue / 2;
}
