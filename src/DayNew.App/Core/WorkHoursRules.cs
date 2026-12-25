namespace DayNew.Core;

/// <summary>工作时间段持久化/跨端交换 DTO（HH:mm，禁止跨零点）。</summary>
public sealed class WorkHourSegment
{
    public string Start { get; set; } = "";
    public string End { get; set; } = "";

    public WorkHourSegment() { }

    public WorkHourSegment(string start, string end)
    {
        Start = start;
        End = end;
    }
}

/// <summary>规范化后的工作时间分钟区间（0..1440，EndMinutes &gt; StartMinutes）。</summary>
public readonly record struct WorkHourRange(int StartMinutes, int EndMinutes)
{
    public string StartText => WorkHoursRules.FormatMinutes(StartMinutes);
    public string EndText => WorkHoursRules.FormatMinutes(EndMinutes);
    public WorkHourSegment ToSegment() => new(StartText, EndText);
}

/// <summary>
/// 跨端一致的工作时间段解析、校验与合并规则（与 Android :core-sync WorkHoursRules.kt 逐字对齐）。
/// 默认三段：08:00–12:00、14:00–18:00、20:00–22:00。
/// </summary>
public static class WorkHoursRules
{
    public static List<WorkHourSegment> CreateDefaultSegments() =>
    [
        new("08:00", "12:00"),
        new("14:00", "18:00"),
        new("20:00", "22:00")
    ];

    public static bool TryParseMinutes(string? text, bool allow2400, out int minutes)
    {
        minutes = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var normalized = text.Trim().Replace('：', ':');
        var colon = normalized.IndexOf(':');
        if (colon <= 0 || colon != normalized.LastIndexOf(':') || colon >= normalized.Length - 1)
            return false;

        var hPart = normalized[..colon].Trim();
        var mPart = normalized[(colon + 1)..].Trim();
        if (!int.TryParse(hPart, out var h) || !int.TryParse(mPart, out var m))
            return false;

        if (m is < 0 or > 59) return false;
        if (h == 24 && m == 0 && allow2400)
        {
            minutes = 1440;
            return true;
        }
        if (h is < 0 or > 23) return false;

        minutes = h * 60 + m;
        return true;
    }

    public static string FormatMinutes(int minutes)
    {
        var clamped = Math.Clamp(minutes, 0, 1440);
        return $"{clamped / 60:00}:{clamped % 60:00}";
    }

    public static bool TryParseSegment(string? startText, string? endText, out WorkHourRange range, out string? error)
    {
        range = default;
        if (!TryParseMinutes(startText, allow2400: false, out var startMin))
        {
            error = "开始时间格式应为 HH:mm（00:00–23:59）";
            return false;
        }
        if (!TryParseMinutes(endText, allow2400: true, out var endMin))
        {
            error = "结束时间格式应为 HH:mm（00:00–24:00）";
            return false;
        }
        if (endMin <= startMin)
        {
            error = "结束时间必须晚于开始时间（不支持跨零点）";
            return false;
        }

        range = new WorkHourRange(startMin, endMin);
        error = null;
        return true;
    }

    public static List<WorkHourRange> ToMinuteRanges(IEnumerable<WorkHourSegment>? segments)
    {
        if (segments is null) return [];

        var valid = new List<WorkHourRange>();
        foreach (var seg in segments)
        {
            if (seg is null) continue;
            if (TryParseSegment(seg.Start, seg.End, out var range, out _))
                valid.Add(range);
        }

        if (valid.Count <= 1) return valid;

        valid.Sort((a, b) =>
        {
            var cmp = a.StartMinutes.CompareTo(b.StartMinutes);
            return cmp != 0 ? cmp : a.EndMinutes.CompareTo(b.EndMinutes);
        });

        var merged = new List<WorkHourRange> { valid[0] };
        for (var i = 1; i < valid.Count; i++)
        {
            var cur = valid[i];
            var last = merged[^1];
            if (cur.StartMinutes <= last.EndMinutes)
                merged[^1] = new WorkHourRange(last.StartMinutes, Math.Max(last.EndMinutes, cur.EndMinutes));
            else
                merged.Add(cur);
        }
        return merged;
    }

    public static List<WorkHourSegment> NormalizeSegments(IEnumerable<WorkHourSegment>? segments)
    {
        if (segments is null) return CreateDefaultSegments();
        return ToMinuteRanges(segments).Select(r => r.ToSegment()).ToList();
    }
}
