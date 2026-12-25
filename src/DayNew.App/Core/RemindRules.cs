namespace DayNew.Core;

public readonly record struct RemindTrigger(
    string Node,
    TimeSpan TargetTime,
    string ToastTitle,
    bool IsEnd);

public readonly record struct ScheduledRemindTrigger(
    string Node,
    DateTime TriggerAt,
    string ToastTitle,
    bool IsEnd);

/// <summary>
/// 全 App 唯一的相对提醒规则层：
///   1. 节点：pre7d / pre3d / pre1d / pre15 / pre5 / start / end，按固定顺序逗号拼接落盘（空字符串 = 不提醒）；
///   2. 兼容迁移：旧版 "HH:mm" 字符串自动迁移为默认提醒节点组合；
///   3. 精确触发：支持时段日程、截止时间点日程、以及仅设日期的 DDL 日程（默认按当日 09:00 触发）；
///   4. 预留扩展位：「多次提醒」（如 repeatEveryMinutes / repeatCount）后续可作为独立配置项叠加，本期不启用。
/// </summary>
public static class RemindRules
{
    public const string Pre7d = "pre7d";
    public const string Pre3d = "pre3d";
    public const string Pre1d = "pre1d";
    public const string Pre15 = "pre15";
    public const string Pre5 = "pre5";
    public const string Start = "start";
    public const string End = "end";
    public const string None = "none";
    public const string Default = "pre5,start";

    /// <summary>仅设日期、无具体时刻的 DDL 日程默认提醒基准时刻。</summary>
    public static readonly TimeSpan DefaultDateOnlyAnchorTime = TimeSpan.FromHours(9);

    private static readonly string[] OrderedNodes = { Pre7d, Pre3d, Pre1d, Pre15, Pre5, Start, End };
    private static readonly string[] DateOnlyNodes = { Pre7d, Pre3d, Pre1d, End };

    public static string Normalize(string? raw, string legacyFallback = Default)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";

        var trimmed = raw.Trim();
        if (string.Equals(trimmed, None, StringComparison.OrdinalIgnoreCase)) return "";

        var active = ParseValidSet(trimmed);
        if (active.Count > 0)
            return JoinOrdered(active);

        if (IsLegacyClock(trimmed))
            return string.IsNullOrWhiteSpace(legacyFallback) ? "" : JoinOrdered(ParseValidSet(legacyFallback));

        return "";
    }

    public static bool HasAny(string? remind) => !string.IsNullOrEmpty(Normalize(remind));

    public static bool HasEffectiveNode(string? remind, bool hasDue, bool hasTime, bool hasDueTime)
    {
        if (!hasDue) return false;
        var normalized = Normalize(remind);
        if (normalized.Length == 0) return false;

        var isDateOnly = !hasTime && !hasDueTime;
        var isDeadlineOnly = !hasTime && hasDueTime;
        foreach (var node in normalized.Split(','))
        {
            if (isDateOnly && Array.IndexOf(DateOnlyNodes, node) >= 0) return true;
            if (isDeadlineOnly && node != Start) return true;
            if (hasTime) return true;
        }

        return false;
    }

    public static bool HasNode(string? remind, string node)
    {
        var normalized = Normalize(remind);
        if (normalized.Length == 0 || string.IsNullOrWhiteSpace(node)) return false;

        var target = node.Trim().ToLowerInvariant();
        foreach (var part in normalized.Split(','))
            if (part == target) return true;

        return false;
    }

    public static string ToggleNode(string? current, string node)
    {
        if (string.IsNullOrWhiteSpace(node)) return "";

        var target = node.Trim().ToLowerInvariant();
        if (target == None) return "";

        var active = ParseValidSet(Normalize(current));
        if (Array.IndexOf(OrderedNodes, target) < 0)
            return JoinOrdered(active);

        if (!active.Add(target))
            active.Remove(target);

        return JoinOrdered(active);
    }

    public static string NormalizeForDeadlineDefault(string? current)
    {
        var normalized = Normalize(current);
        if (normalized.Length == 0) return "";

        var active = ParseValidSet(normalized);
        if (active.Remove(Start))
            active.Add(End);

        return JoinOrdered(active);
    }

    public static string FormatLabel(string? remind, bool isDeadlineOnly = false, bool isDateOnly = false)
    {
        var normalized = Normalize(remind);
        if (normalized.Length == 0) return "不提醒";

        var parts = new List<string>(7);
        foreach (var node in normalized.Split(','))
        {
            if (isDateOnly && Array.IndexOf(DateOnlyNodes, node) < 0) continue;
            if (isDeadlineOnly && node == Start) continue;
            parts.Add(node switch
            {
                Pre7d => "提前1周",
                Pre3d => "提前3天",
                Pre1d => "提前1天",
                Pre15 => "提前15分",
                Pre5 => "提前5分",
                Start => "开始时",
                End => isDateOnly ? "截止日09:00" : (isDeadlineOnly ? "截止时" : "结束时"),
                _ => node
            });
        }

        return parts.Count == 0 ? "不提醒" : string.Join(" · ", parts);
    }

    public static string FormatTooltip(string? remind, bool hasTime = true, bool hasDueTime = false, bool hasDue = true)
    {
        if (!hasDue) return "未设日期，提醒不触发";

        var isDateOnly = !hasTime && !hasDueTime;
        var isDeadlineOnly = !hasTime && hasDueTime;
        var normalized = Normalize(remind);
        if (normalized.Length == 0) return "不提醒";

        var parts = new List<string>(7);
        foreach (var node in normalized.Split(','))
        {
            if (isDateOnly && Array.IndexOf(DateOnlyNodes, node) < 0) continue;
            if (isDeadlineOnly && node == Start) continue;
            parts.Add(node switch
            {
                Pre7d => "提前 1 周",
                Pre3d => "提前 3 天",
                Pre1d => "提前 1 天",
                Pre15 => "提前 15 分钟",
                Pre5 => "提前 5 分钟",
                Start => "开始时",
                End => isDateOnly ? "截止日 09:00" : (isDeadlineOnly ? "截止时" : "结束时"),
                _ => node
            });
        }

        if (parts.Count == 0)
            return isDateOnly ? "未设具体时刻，仅支持提前 1 周/3 天/1 天与截止日 09:00" : "不提醒";

        return isDateOnly
            ? "提醒（未设具体时刻，按 09:00 触发）：" + string.Join(" · ", parts)
            : "提醒：" + string.Join(" · ", parts);
    }

    public static IReadOnlyList<RemindTrigger> GetTriggers(
        string? remind,
        TimeSpan startTime,
        TimeSpan endTime,
        string taskTitle)
    {
        var normalized = Normalize(remind);
        if (normalized.Length == 0) return Array.Empty<RemindTrigger>();

        var result = new List<RemindTrigger>(4);
        foreach (var node in normalized.Split(','))
        {
            switch (node)
            {
                case Pre15 when startTime >= TimeSpan.FromMinutes(15):
                    result.Add(new RemindTrigger(Pre15, startTime - TimeSpan.FromMinutes(15), $"15 分钟后开始 · {taskTitle}", false));
                    break;
                case Pre5 when startTime >= TimeSpan.FromMinutes(5):
                    result.Add(new RemindTrigger(Pre5, startTime - TimeSpan.FromMinutes(5), $"5 分钟后开始 · {taskTitle}", false));
                    break;
                case Start:
                    result.Add(new RemindTrigger(Start, startTime, $"现在开始 · {taskTitle}", false));
                    break;
                case End:
                    result.Add(new RemindTrigger(End, endTime, $"日程已结束 · {taskTitle}", true));
                    break;
            }
        }

        return result;
    }

    public static IReadOnlyList<RemindTrigger> GetDeadlineTriggers(
        string? remind,
        TimeSpan dueTime,
        string taskTitle)
    {
        var normalized = Normalize(remind);
        if (normalized.Length == 0) return Array.Empty<RemindTrigger>();

        var result = new List<RemindTrigger>(3);
        foreach (var node in normalized.Split(','))
        {
            switch (node)
            {
                case Pre15 when dueTime >= TimeSpan.FromMinutes(15):
                    result.Add(new RemindTrigger(Pre15, dueTime - TimeSpan.FromMinutes(15), $"15 分钟后截止 · {taskTitle}", false));
                    break;
                case Pre5 when dueTime >= TimeSpan.FromMinutes(5):
                    result.Add(new RemindTrigger(Pre5, dueTime - TimeSpan.FromMinutes(5), $"5 分钟后截止 · {taskTitle}", false));
                    break;
                case End:
                    result.Add(new RemindTrigger(End, dueTime, $"已到截止时间 · {taskTitle}", true));
                    break;
            }
        }

        return result;
    }

    /// <summary>
    /// 按精确本地日期时间计算全部提醒触发点（支持长提前量、跨零点 pre15/pre5 与无时刻 DDL 默认 09:00）。
    /// </summary>
    public static IReadOnlyList<ScheduledRemindTrigger> GetScheduledTriggers(
        string? remind,
        DateTime? dueDate,
        TimeSpan? startTime,
        TimeSpan? endTime,
        TimeSpan? dueTime,
        string taskTitle)
    {
        if (dueDate is null) return Array.Empty<ScheduledRemindTrigger>();

        var normalized = Normalize(remind);
        if (normalized.Length == 0) return Array.Empty<ScheduledRemindTrigger>();

        var day = dueDate.Value.Date;
        var hasRange = startTime.HasValue && endTime.HasValue;
        var hasDueClock = !hasRange && dueTime.HasValue;
        var result = new List<ScheduledRemindTrigger>(7);

        if (hasRange)
        {
            var startAt = day + startTime!.Value;
            var endAt = day + endTime!.Value;
            foreach (var node in normalized.Split(','))
            {
                switch (node)
                {
                    case Pre7d:
                        result.Add(new ScheduledRemindTrigger(Pre7d, startAt.AddDays(-7), $"7 天后开始 · {taskTitle}", false));
                        break;
                    case Pre3d:
                        result.Add(new ScheduledRemindTrigger(Pre3d, startAt.AddDays(-3), $"3 天后开始 · {taskTitle}", false));
                        break;
                    case Pre1d:
                        result.Add(new ScheduledRemindTrigger(Pre1d, startAt.AddDays(-1), $"1 天后开始 · {taskTitle}", false));
                        break;
                    case Pre15:
                        result.Add(new ScheduledRemindTrigger(Pre15, startAt.AddMinutes(-15), $"15 分钟后开始 · {taskTitle}", false));
                        break;
                    case Pre5:
                        result.Add(new ScheduledRemindTrigger(Pre5, startAt.AddMinutes(-5), $"5 分钟后开始 · {taskTitle}", false));
                        break;
                    case Start:
                        result.Add(new ScheduledRemindTrigger(Start, startAt, $"现在开始 · {taskTitle}", false));
                        break;
                    case End:
                        result.Add(new ScheduledRemindTrigger(End, endAt, $"日程已结束 · {taskTitle}", true));
                        break;
                }
            }
        }
        else if (hasDueClock)
        {
            var dueAt = day + dueTime!.Value;
            foreach (var node in normalized.Split(','))
            {
                switch (node)
                {
                    case Pre7d:
                        result.Add(new ScheduledRemindTrigger(Pre7d, dueAt.AddDays(-7), $"7 天后截止 · {taskTitle}", false));
                        break;
                    case Pre3d:
                        result.Add(new ScheduledRemindTrigger(Pre3d, dueAt.AddDays(-3), $"3 天后截止 · {taskTitle}", false));
                        break;
                    case Pre1d:
                        result.Add(new ScheduledRemindTrigger(Pre1d, dueAt.AddDays(-1), $"1 天后截止 · {taskTitle}", false));
                        break;
                    case Pre15:
                        result.Add(new ScheduledRemindTrigger(Pre15, dueAt.AddMinutes(-15), $"15 分钟后截止 · {taskTitle}", false));
                        break;
                    case Pre5:
                        result.Add(new ScheduledRemindTrigger(Pre5, dueAt.AddMinutes(-5), $"5 分钟后截止 · {taskTitle}", false));
                        break;
                    case End:
                        result.Add(new ScheduledRemindTrigger(End, dueAt, $"已到截止时间 · {taskTitle}", true));
                        break;
                }
            }
        }
        else
        {
            var anchor = day + DefaultDateOnlyAnchorTime;
            foreach (var node in normalized.Split(','))
            {
                switch (node)
                {
                    case Pre7d:
                        result.Add(new ScheduledRemindTrigger(Pre7d, anchor.AddDays(-7), $"7 天后截止 · {taskTitle}", false));
                        break;
                    case Pre3d:
                        result.Add(new ScheduledRemindTrigger(Pre3d, anchor.AddDays(-3), $"3 天后截止 · {taskTitle}", false));
                        break;
                    case Pre1d:
                        result.Add(new ScheduledRemindTrigger(Pre1d, anchor.AddDays(-1), $"1 天后截止 · {taskTitle}", false));
                        break;
                    case End:
                        result.Add(new ScheduledRemindTrigger(End, anchor, $"今日截止 · {taskTitle}", true));
                        break;
                }
            }
        }

        return result;
    }

    private static HashSet<string> ParseValidSet(string raw)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var lower = token.ToLowerInvariant();
            if (Array.IndexOf(OrderedNodes, lower) >= 0)
                set.Add(lower);
        }

        return set;
    }

    private static string JoinOrdered(HashSet<string> active)
    {
        if (active.Count == 0) return "";

        var ordered = new List<string>(OrderedNodes.Length);
        foreach (var node in OrderedNodes)
            if (active.Contains(node)) ordered.Add(node);

        return string.Join(",", ordered);
    }

    private static bool IsLegacyClock(string text)
        => text.Contains(':') || TimeSpan.TryParse(text, out _);
}
