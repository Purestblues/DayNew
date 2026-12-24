using DayNew.Core;
using DayNew.Services;
using DayNew.ViewModels;
using Xunit;

namespace DayNew.SyncTests;

public sealed class Batch1Tests
{
    [Fact]
    public void FocusSpanSplitter_SameDay_ReturnsSingleSegment()
    {
        var start = new DateTime(2026, 12, 23, 14, 10, 0);
        var end = new DateTime(2026, 12, 23, 15, 30, 15);

        var segments = FocusSpanSplitter.Split(start, end);

        Assert.Single(segments);
        Assert.Equal(new DateTime(2026, 12, 23), segments[0].Date);
        Assert.Equal(14 * 60 + 10, segments[0].StartMinutes);
        Assert.Equal(15 * 60 + 31, segments[0].EndMinutes);
    }

    [Fact]
    public void FocusSpanSplitter_CrossesMidnight_SplitsIntoTwoContinuousDays()
    {
        var start = new DateTime(2026, 12, 23, 23, 50, 0);
        var end = new DateTime(2026, 12, 24, 0, 20, 0);

        var segments = FocusSpanSplitter.Split(start, end);

        Assert.Equal(2, segments.Count);
        Assert.Equal(new DateTime(2026, 12, 23), segments[0].Date);
        Assert.Equal("23:50", segments[0].StartText);
        Assert.Equal("23:59", segments[0].EndText);
        Assert.Equal(new DateTime(2026, 12, 24), segments[1].Date);
        Assert.Equal("00:00", segments[1].StartText);
        Assert.Equal("00:20", segments[1].EndText);
    }

    [Fact]
    public void FocusSpanSplitter_EndsExactlyAtMidnight_DoesNotEmitEmptyNextDay()
    {
        var start = new DateTime(2026, 12, 23, 23, 30, 0);
        var end = new DateTime(2026, 12, 24, 0, 0, 0);

        var segments = FocusSpanSplitter.Split(start, end);

        Assert.Single(segments);
        Assert.Equal(new DateTime(2026, 12, 23), segments[0].Date);
        Assert.Equal("23:30", segments[0].StartText);
        Assert.Equal("23:59", segments[0].EndText);
    }

    [Fact]
    public void FocusSpanSplitter_CrossesTwoMidnights_IncludesMiddleFullDay()
    {
        var start = new DateTime(2026, 12, 22, 23, 0, 0);
        var end = new DateTime(2026, 12, 24, 1, 15, 0);

        var segments = FocusSpanSplitter.Split(start, end);

        Assert.Equal(3, segments.Count);
        Assert.Equal(new DateTime(2026, 12, 22), segments[0].Date);
        Assert.Equal("23:00", segments[0].StartText);
        Assert.Equal("23:59", segments[0].EndText);
        Assert.Equal(new DateTime(2026, 12, 23), segments[1].Date);
        Assert.Equal("00:00", segments[1].StartText);
        Assert.Equal("23:59", segments[1].EndText);
        Assert.Equal(new DateTime(2026, 12, 24), segments[2].Date);
        Assert.Equal("00:00", segments[2].StartText);
        Assert.Equal("01:15", segments[2].EndText);
    }

    [Fact]
    public void FocusSpanSplitter_InvertedTime_ProducesOneMinuteFallback()
    {
        var start = new DateTime(2026, 12, 23, 10, 0, 0);
        var end = new DateTime(2026, 12, 23, 9, 0, 0);

        var segments = FocusSpanSplitter.Split(start, end);

        Assert.Single(segments);
        Assert.Equal("10:00", segments[0].StartText);
        Assert.Equal("10:01", segments[0].EndText);
    }

    [Fact]
    public void ThemeService_ParseAndFormatMode_HandlesAllAndUnknownValues()
    {
        Assert.Equal(ThemeModeKind.System, ThemeService.ParseMode(null));
        Assert.Equal(ThemeModeKind.System, ThemeService.ParseMode(""));
        Assert.Equal(ThemeModeKind.System, ThemeService.ParseMode("invalid"));
        Assert.Equal(ThemeModeKind.Light, ThemeService.ParseMode("light"));
        Assert.Equal(ThemeModeKind.Light, ThemeService.ParseMode("LIGHT"));
        Assert.Equal(ThemeModeKind.Dark, ThemeService.ParseMode("dark"));

        Assert.Equal("system", ThemeService.FormatMode(ThemeModeKind.System));
        Assert.Equal("light", ThemeService.FormatMode(ThemeModeKind.Light));
        Assert.Equal("dark", ThemeService.FormatMode(ThemeModeKind.Dark));
    }

    [Fact]
    public void FocusTimer_LongFocusAlert_TriggersAndResetsOnConfirm()
    {
        var alertCount = 0;
        var notified = new List<string>();
        using var timer = new FocusTimerVM(
            getSchedules: () => Array.Empty<TaskVM>(),
            isSoundEnabled: () => false,
            onCompleteTask: _ => { },
            onNotify: (msg, _) => notified.Add(msg))
        {
            LongFocusRemindThreshold = TimeSpan.FromHours(5)
        };
        timer.LongFocusAlertTriggered += (_, _) => alertCount++;

        timer.StartFreeFocus("写论文");
        timer.AdvanceForTesting(TimeSpan.FromHours(4.5));
        Assert.Equal(0, alertCount);
        Assert.False(timer.IsLongFocusPromptVisible);

        timer.AdvanceForTesting(TimeSpan.FromMinutes(30));
        Assert.Equal(1, alertCount);
        Assert.True(timer.IsLongFocusPromptVisible);

        timer.AdvanceForTesting(TimeSpan.FromMinutes(10));
        Assert.Equal(1, alertCount); // 未确认前不重复刷屏

        timer.ConfirmStillFocusing();
        Assert.False(timer.IsLongFocusPromptVisible);
        Assert.Contains(notified, m => m.Contains("休息"));

        timer.AdvanceForTesting(TimeSpan.FromHours(4.9));
        Assert.Equal(1, alertCount);

        timer.AdvanceForTesting(TimeSpan.FromMinutes(10));
        Assert.Equal(2, alertCount);
        Assert.True(timer.IsLongFocusPromptVisible);
    }
}
