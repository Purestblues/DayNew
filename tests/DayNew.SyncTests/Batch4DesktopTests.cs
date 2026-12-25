using DayNew.Core;
using DayNew.Services;
using DayNew.ViewModels;
using Xunit;

namespace DayNew.SyncTests;

public sealed class Batch4DesktopTests
{
    // ==================== DY-13 提醒规则与防幽灵 ====================

    [Fact]
    public void RemindRules_LongLeadTimes_OrderedAndNormalized()
    {
        var normalized = RemindRules.Normalize("end, pre5, pre1d, pre7d, unknown_token, pre3d");
        Assert.Equal("pre7d,pre3d,pre1d,pre5,end", normalized);

        var toggled = RemindRules.ToggleNode("pre1d,end", RemindRules.Pre7d);
        Assert.Equal("pre7d,pre1d,end", toggled);
        Assert.Equal("pre1d,end", RemindRules.ToggleNode(toggled, RemindRules.Pre7d));
    }

    [Fact]
    public void RemindRules_DateOnlyDeadline_AnchorsAt0900AndFiltersShortNodes()
    {
        var due = new DateTime(2026, 12, 30);
        var triggers = RemindRules.GetScheduledTriggers(
            "pre7d,pre3d,pre1d,pre15,pre5,start,end",
            due,
            startTime: null,
            endTime: null,
            dueTime: null,
            taskTitle: "年终汇报");

        Assert.Equal(4, triggers.Count);
        Assert.Equal(new DateTime(2026, 12, 23, 9, 0, 0), triggers[0].TriggerAt);
        Assert.Equal(new DateTime(2026, 12, 27, 9, 0, 0), triggers[1].TriggerAt);
        Assert.Equal(new DateTime(2026, 12, 29, 9, 0, 0), triggers[2].TriggerAt);
        Assert.Equal(new DateTime(2026, 12, 30, 9, 0, 0), triggers[3].TriggerAt);
        Assert.True(triggers[3].IsEnd);

        Assert.Equal("提前1周 · 提前3天 · 提前1天 · 截止日09:00", RemindRules.FormatLabel("pre7d,pre3d,pre1d,pre15,end", isDateOnly: true));
        Assert.Contains("09:00", RemindRules.FormatTooltip("pre1d,end", hasTime: false, hasDueTime: false, hasDue: true));
        Assert.Equal("未设日期，提醒不触发", RemindRules.FormatTooltip("pre1d,end", hasTime: false, hasDueTime: false, hasDue: false));
    }

    [Fact]
    public void RemindRules_Pre15AcrossMidnight_LandsOnPreviousDay()
    {
        var due = new DateTime(2026, 12, 25);
        var triggers = RemindRules.GetScheduledTriggers(
            "pre15,pre5,start",
            due,
            startTime: TimeSpan.FromMinutes(5),
            endTime: TimeSpan.FromMinutes(35),
            dueTime: null,
            taskTitle: "凌晨部署");

        Assert.Equal(3, triggers.Count);
        Assert.Equal(new DateTime(2026, 12, 24, 23, 50, 0), triggers[0].TriggerAt);
        Assert.Equal(new DateTime(2026, 12, 25, 0, 0, 0), triggers[1].TriggerAt);
        Assert.Equal(new DateTime(2026, 12, 25, 0, 5, 0), triggers[2].TriggerAt);
    }

    [Fact]
    public void NotificationService_LongLeadAndGhostPrevention()
    {
        var now = new DateTime(2026, 12, 25, 9, 0, 0);
        var task = new TaskVM
        {
            Title = "提交发票",
            Due = new DateTime(2027, 1, 1), // 7 days later
            Remind = "pre7d,pre1d,end"
        };
        var list = new List<TaskVM> { task };
        var settings = new AppSettings { NotifyEnabled = true, DailyDigestEnabled = false };

        using var svc = new NotificationService(
            settings,
            () => list,
            onOpenWindow: () => { },
            onCompleteTask: _ => { },
            nowProvider: () => now,
            startTimer: false);

        var fired = new List<string>();
        svc.ScanOnceForTesting((title, _, id) => fired.Add($"{id}:{title}"));
        Assert.Single(fired);
        Assert.Contains("7 天后截止", fired[0]);

        // Same window should not double-fire
        fired.Clear();
        svc.ScanOnceForTesting((title, _, id) => fired.Add($"{id}:{title}"));
        Assert.Empty(fired);

        // Moving task to 2027-01-02 and resetting fires allows firing again on the new date
        task.Due = new DateTime(2027, 1, 2);
        svc.ResetTaskFires(task);
        now = new DateTime(2026, 12, 26, 9, 0, 0);
        svc.ScanOnceForTesting((title, _, id) => fired.Add($"{id}:{title}"));
        Assert.Single(fired);

        // Completing task prevents further notifications
        task.Done = true;
        svc.ResetTaskFires(task);
        fired.Clear();
        now = new DateTime(2027, 1, 1, 9, 0, 0);
        svc.ScanOnceForTesting((title, _, id) => fired.Add($"{id}:{title}"));
        Assert.Empty(fired);

        // Removing task clears all records cleanly
        task.Done = false;
        svc.RemoveTaskFires(task.Id);
        list.Clear();
        fired.Clear();
        now = new DateTime(2027, 1, 2, 9, 0, 0);
        svc.ScanOnceForTesting((title, _, id) => fired.Add($"{id}:{title}"));
        Assert.Empty(fired);
    }

    // ==================== DY-04 自动间歇模式状态机与结算 ====================

    [Fact]
    public void FocusTimer_AutoInterval_LoopsAndEmitsBreaks_WithoutSkip()
    {
        var clock = new DateTime(2026, 12, 25, 10, 0, 0);
        var tasks = new List<TaskVM>();
        var breaks = new List<AutoIntervalSegmentRecord>();
        var phases = new List<(int Round, bool IsBreak)>();
        AutoIntervalSessionSummary? summary = null;

        using var focus = new FocusTimerVM(
            () => tasks,
            () => false,
            _ => { },
            (_, _) => { },
            startTimer: false)
        {
            NowProvider = () => clock
        };
        focus.IntervalBreakCompleted += b => breaks.Add(b);
        focus.IntervalPhaseSwitched += (r, isBreak, _) => phases.Add((r, isBreak));
        focus.AutoIntervalEnded += s => summary = s;

        Assert.True(focus.StartAutoInterval(workMinutes: 45, breakMinutes: 15));
        Assert.True(focus.IsAutoInterval);
        Assert.False(focus.CanComplete);
        Assert.False(focus.CanExtend);
        Assert.Equal("结束模式", focus.StopButtonText);

        // Mutual exclusivity: cannot start free focus while in auto-interval
        focus.StartFreeFocus("不应启动");
        Assert.True(focus.IsAutoInterval);

        // Advance 45m -> enters round 1 break
        clock = clock.AddMinutes(45);
        focus.AdvanceForTesting(TimeSpan.FromMinutes(45));
        Assert.True(focus.IsIntervalBreak);
        Assert.Equal("break", focus.StatusKind);
        Assert.Single(phases);
        Assert.True(phases[0].IsBreak);
        Assert.Empty(breaks);

        // Advance 15m -> persists round 1 break and starts round 2 focus
        clock = clock.AddMinutes(15);
        focus.AdvanceForTesting(TimeSpan.FromMinutes(15));
        Assert.False(focus.IsIntervalBreak);
        Assert.Equal(2, focus.IntervalRound);
        Assert.Single(breaks);
        Assert.Equal(1, breaks[0].Round);
        Assert.Equal(TimeSpan.FromMinutes(15), breaks[0].EndedAt - breaks[0].StartedAt);

        // Advance 10m in round 2 focus and end mode
        clock = clock.AddMinutes(10);
        focus.AdvanceForTesting(TimeSpan.FromMinutes(10));
        focus.EndAutoInterval();

        Assert.True(focus.IsIdle);
        Assert.NotNull(summary);
        Assert.Equal(2, summary!.FocusSegments.Count);
        Assert.Equal(1, summary.PersistedBreakCount);
        Assert.Equal(TimeSpan.FromMinutes(55), summary.TotalFocusDuration);
        Assert.Equal(TimeSpan.FromMinutes(15), summary.TotalBreakDuration);
    }

    [Fact]
    public void FocusTimer_AutoInterval_FiveHourAlertCountsFocusOnly()
    {
        var clock = new DateTime(2026, 12, 25, 8, 0, 0);
        var alerts = 0;

        using var focus = new FocusTimerVM(
            () => Array.Empty<TaskVM>(),
            () => false,
            _ => { },
            (_, _) => { },
            startTimer: false)
        {
            NowProvider = () => clock,
            LongFocusRemindThreshold = TimeSpan.FromMinutes(60)
        };
        focus.LongFocusAlertTriggered += (_, _) => alerts++;

        focus.StartAutoInterval(workMinutes: 45, breakMinutes: 30);

        // 45m focus + 30m break = 75m wall clock, only 45m focus -> NO alert
        clock = clock.AddMinutes(75);
        focus.AdvanceForTesting(TimeSpan.FromMinutes(75));
        Assert.Equal(0, alerts);

        // Next 15m focus reaches 60m focus -> fires alert
        clock = clock.AddMinutes(15);
        focus.AdvanceForTesting(TimeSpan.FromMinutes(15));
        Assert.Equal(1, alerts);
        Assert.True(focus.IsLongFocusPromptVisible);

        focus.ConfirmStillFocusing();
        Assert.False(focus.IsLongFocusPromptVisible);
    }

    [Fact]
    public void FocusTimer_AutoInterval_ConflictKeepAndSwitch()
    {
        var clock = new DateTime(2026, 12, 25, 10, 0, 0);
        var conflict = new TaskVM
        {
            Title = "团队站会",
            Due = clock.Date,
            StartTime = TimeSpan.FromHours(10),
            EndTime = TimeSpan.FromHours(10.5)
        };
        var tasks = new List<TaskVM> { conflict };
        TaskVM? detected = null;
        AutoIntervalSessionSummary? ended = null;

        using var focus = new FocusTimerVM(
            () => tasks,
            () => false,
            _ => { },
            (_, _) => { },
            startTimer: false)
        {
            NowProvider = () => clock
        };
        focus.IntervalScheduleConflictDetected += t => detected = t;
        focus.AutoIntervalEnded += s => ended = s;

        focus.StartAutoInterval(workMinutes: 45, breakMinutes: 15);
        Assert.Same(conflict, detected);
        Assert.True(focus.HasIntervalConflict);

        // User chooses to keep current focus
        focus.KeepAutoIntervalOnConflict();
        Assert.False(focus.HasIntervalConflict);
        focus.SyncWithSchedules();
        Assert.False(focus.HasIntervalConflict);

        // A second conflict appears
        var conflict2 = new TaskVM
        {
            Title = "代码评审",
            Due = clock.Date,
            StartTime = TimeSpan.FromHours(10),
            EndTime = TimeSpan.FromHours(11)
        };
        tasks.Add(conflict2);
        focus.SyncWithSchedules();
        Assert.True(focus.HasIntervalConflict);
        Assert.Same(conflict2, focus.ConflictTask);

        // Switch immediately when no focus segment >= 5s has elapsed
        focus.SwitchToConflictSchedule();
        Assert.Equal(FocusMode.ManualCountdown, focus.Mode);
        Assert.Same(conflict2, focus.CurrentTask);
        Assert.Null(ended);
    }

    [Fact]
    public void IntervalSummaryVM_PerSegmentReusePreviousCopiesAllFields()
    {
        var tag = new TagVM("深度工作");
        var goal = new GoalVM { Title = "上线 v1.4" };
        var seg1 = new AutoIntervalSegmentRecord("seg1", false, 1, new DateTime(2026, 12, 25, 9, 0, 0), new DateTime(2026, 12, 25, 9, 45, 0));
        var seg2 = new AutoIntervalSegmentRecord("seg2", false, 2, new DateTime(2026, 12, 25, 10, 0, 0), new DateTime(2026, 12, 25, 10, 45, 0));
        var summary = new AutoIntervalSessionSummary(2, TimeSpan.FromMinutes(90), TimeSpan.FromMinutes(15), 1, [seg1, seg2]);

        var vm = new IntervalSummaryVM();
        vm.Open(summary, [tag], [goal]);

        Assert.True(vm.IsOpen);
        Assert.True(vm.HasMultipleSegments);
        Assert.False(vm.PerSegmentItems[0].CanReusePrevious);
        Assert.True(vm.PerSegmentItems[1].CanReusePrevious);

        vm.UseUnifiedMode = false;
        var first = vm.PerSegmentItems[0];
        first.Title = "重构模块";
        first.Note = "清理冗余状态";
        first.IsUrgent = true;
        first.IsImportant = true;
        first.TagPicks[0].IsSelected = true;
        first.ToggleGoal(first.GoalPicks.First(p => ReferenceEquals(p.Goal, goal)));

        vm.ReusePreviousSegment(1);
        var second = vm.PerSegmentItems[1];
        Assert.Equal("重构模块", second.Title);
        Assert.Equal("清理冗余状态", second.Note);
        Assert.True(second.IsUrgent);
        Assert.True(second.IsImportant);
        Assert.True(second.TagPicks[0].IsSelected);
        Assert.Single(second.SelectedGoalBindings);
        Assert.Same(goal, second.SelectedGoalBindings[0].Goal);
    }
}
