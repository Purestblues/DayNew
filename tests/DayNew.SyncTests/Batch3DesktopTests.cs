using DayNew.Core;
using DayNew.ViewModels;
using Xunit;

namespace DayNew.SyncTests;

public sealed class Batch3DesktopTests
{
    [Fact]
    public void WorkHoursRules_DefaultsAndValidation()
    {
        var defaults = WorkHoursRules.CreateDefaultSegments();
        Assert.Equal(3, defaults.Count);
        Assert.Equal("08:00", defaults[0].Start);
        Assert.Equal("12:00", defaults[0].End);
        Assert.Equal("14:00", defaults[1].Start);
        Assert.Equal("18:00", defaults[1].End);
        Assert.Equal("20:00", defaults[2].Start);
        Assert.Equal("22:00", defaults[2].End);

        Assert.True(WorkHoursRules.TryParseMinutes("9：05", allow2400: false, out var m));
        Assert.Equal(545, m);
        Assert.False(WorkHoursRules.TryParseMinutes("24:00", allow2400: false, out _));
        Assert.True(WorkHoursRules.TryParseMinutes("24:00", allow2400: true, out var endDay));
        Assert.Equal(1440, endDay);

        Assert.False(WorkHoursRules.TryParseSegment("22:00", "06:00", out _, out _));
        Assert.False(WorkHoursRules.TryParseSegment("10:00", "10:00", out _, out _));

        var normalized = WorkHoursRules.NormalizeSegments(
        [
            new WorkHourSegment("14:00", "18:00"),
            new WorkHourSegment("08:00", "12:00"),
            new WorkHourSegment("11:30", "13:00"),
            new WorkHourSegment("18:00", "19:30"),
            new WorkHourSegment("22:00", "05:00")
        ]);
        Assert.Equal(2, normalized.Count);
        Assert.Equal("08:00", normalized[0].Start);
        Assert.Equal("13:00", normalized[0].End);
        Assert.Equal("14:00", normalized[1].Start);
        Assert.Equal("19:30", normalized[1].End);
        Assert.Empty(WorkHoursRules.NormalizeSegments([]));
        Assert.Equal(3, WorkHoursRules.NormalizeSegments(null).Count);
    }

    [Fact]
    public void TouchpadWheelDetector_KeepsSessionAcrossExact120Frames()
    {
        var detector = new TouchpadWheelDetector(sessionWindowMs: 350);

        // 初始纯鼠标 120 倍数
        Assert.False(detector.ObserveVerticalWheel(120, timestampMs: 1000));
        Assert.False(detector.ObserveVerticalWheel(-240, timestampMs: 1050));

        // 出现细粒度帧 → 进入触控板会话
        Assert.True(detector.ObserveVerticalWheel(36, timestampMs: 2000));
        // 350ms 窗口内混入 ±120 快滑帧仍判定为触控板，不误判成鼠标
        Assert.True(detector.ObserveVerticalWheel(120, timestampMs: 2150));
        Assert.True(detector.ObserveVerticalWheel(-120, timestampMs: 2300));
        // 超时后恢复为鼠标
        Assert.False(detector.ObserveVerticalWheel(120, timestampMs: 2400));

        // 任意水平滚轮也会进入触控板会话
        Assert.True(detector.ObserveHorizontalWheel(120, timestampMs: 3000));
        Assert.True(detector.ObserveVerticalWheel(120, timestampMs: 3200));
        Assert.False(detector.ObserveVerticalWheel(120, timestampMs: 3500));
    }

    [Fact]
    public void DeadlineMarker_FormatsSingleAndMultipleCorrectly()
    {
        var single = new TimelineDeadlineMarkerVM(1.0, 2.0,
        [
            new TimelineDeadlineItemVM
            {
                Title = "交季度总结报告",
                SourceKind = TimelineDeadlineSourceKind.Schedule,
                DueDate = new DateTime(2026, 12, 25),
                DueTime = null,
                IsCompleted = false
            }
        ]);
        Assert.False(single.AllCompleted);
        Assert.False(single.HasMultiple);
        Assert.Equal("DDL 交季度总结报告", single.BadgeText);
        Assert.Contains("全天 00:01", single.TooltipText);

        var doneOnly = new TimelineDeadlineMarkerVM(600, 880,
        [
            new TimelineDeadlineItemVM
            {
                Title = "已完成目标",
                SourceKind = TimelineDeadlineSourceKind.Goal,
                DueDate = new DateTime(2026, 12, 25),
                DueTime = TimeSpan.FromHours(10),
                IsCompleted = true
            }
        ]);
        Assert.True(doneOnly.AllCompleted);
        Assert.True(doneOnly.LineOpacity < 0.4);

        var multi = new TimelineDeadlineMarkerVM(1080, 1584,
        [
            new TimelineDeadlineItemVM { Title = "事项A", DueDate = new DateTime(2026, 12, 25), DueTime = TimeSpan.FromHours(18) },
            new TimelineDeadlineItemVM { Title = "事项B", DueDate = new DateTime(2026, 12, 25), DueTime = TimeSpan.FromMinutes(18 * 60 + 5) }
        ]);
        Assert.True(multi.HasMultiple);
        Assert.Equal("DDL ×2", multi.BadgeText);
    }
}
