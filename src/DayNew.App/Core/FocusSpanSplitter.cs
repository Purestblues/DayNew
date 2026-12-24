namespace DayNew.Core;

public readonly record struct FocusDaySegment(DateTime Date, int StartMinutes, int EndMinutes)
{
    public string StartText => $"{StartMinutes / 60:00}:{StartMinutes % 60:00}";

    public string EndText => $"{EndMinutes / 60:00}:{EndMinutes % 60:00}";

    public string RangeLabel => $"{Date:MM-dd} {StartText}–{EndText}";
}

/// <summary>
/// 将专注起止时间按本地自然日 00:00 切分为连续段，每段严格落在 00:00..23:59（0..1439）。
/// 安全封顶最多 7 天，避免极端异常数据生成海量记录。
/// </summary>
public static class FocusSpanSplitter
{
    public const int MaxDays = 7;
    public const int MaxMinuteOfDay = 24 * 60 - 1; // 1439 (23:59)

    public static IReadOnlyList<FocusDaySegment> Split(DateTime startedAt, DateTime endedAt)
    {
        if (endedAt <= startedAt)
            endedAt = startedAt.AddMinutes(1);

        var startDate = startedAt.Date;
        var endDate = endedAt.Date;
        if ((endDate - startDate).TotalDays >= MaxDays)
        {
            endDate = startDate.AddDays(MaxDays - 1);
            endedAt = endDate.AddMinutes(MaxMinuteOfDay);
        }

        if (startDate == endDate)
        {
            var startMin = Math.Clamp(startedAt.Hour * 60 + startedAt.Minute, 0, MaxMinuteOfDay - 1);
            var endMin = CeilingMinutes(endedAt);
            endMin = Math.Clamp(Math.Max(startMin + 1, endMin), startMin + 1, MaxMinuteOfDay);
            return [new FocusDaySegment(startDate, startMin, endMin)];
        }

        var result = new List<FocusDaySegment>(Math.Min(MaxDays, (endDate - startDate).Days + 1));

        // 首日：开始时刻到 23:59
        var firstStart = Math.Clamp(startedAt.Hour * 60 + startedAt.Minute, 0, MaxMinuteOfDay - 1);
        result.Add(new FocusDaySegment(startDate, firstStart, MaxMinuteOfDay));

        // 中间完整日：00:00 到 23:59
        for (var day = startDate.AddDays(1); day < endDate; day = day.AddDays(1))
            result.Add(new FocusDaySegment(day, 0, MaxMinuteOfDay));

        // 末日：00:00 到结束时刻（刚好 00:00:00 不生成零长度空段）
        var lastEnd = CeilingMinutes(endedAt);
        if (lastEnd > 0)
            result.Add(new FocusDaySegment(endDate, 0, Math.Clamp(lastEnd, 1, MaxMinuteOfDay)));

        return result;
    }

    private static int CeilingMinutes(DateTime dt)
    {
        var minutes = dt.Hour * 60 + dt.Minute;
        if (dt.Second > 0 || dt.Millisecond > 0) minutes++;
        return minutes;
    }
}
