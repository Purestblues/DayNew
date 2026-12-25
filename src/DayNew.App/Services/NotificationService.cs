using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DayNew.Core;
using DayNew.ViewModels;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Win32;

namespace DayNew.Services;

/// <summary>
/// Windows 系统通知推送服务（基于 ToastNotificationManagerCompat）：
///   1. 日程节点提醒：严格按日程勾选的 Remind 节点（pre15/pre5/start/end）推送，带「标为完成」「延后 5/10 分钟」快捷按钮。
///   2. 贪睡延后队列：仅推迟通知本身，不改动日程在时间轴上的起止时间。
///   3. 今日待办摘要：启动（自启或手动）或从睡眠/休眠唤醒时推送一次，受 DailyDigestEnabled 控制且当日不重复。
/// </summary>
public sealed class NotificationService : IDisposable
{
    private sealed record SnoozeEntry(string TaskId, DateTime FireAt, string Title, string Body);

    private readonly AppSettings _settings;
    private readonly Func<IReadOnlyList<TaskVM>> _getSchedules;
    private readonly Func<IReadOnlyList<GoalVM>>? _getGoals;
    private readonly Action _onOpenWindow;
    private readonly Action<string>? _onOpenTask;
    private readonly Action<string> _onCompleteTask;
    private readonly Action<int>? _onExtendFocus;
    private readonly Action? _onEndLongFocus;
    private readonly Action? _onContinueLongFocus;
    private readonly Action? _onKeepInterval;
    private readonly Action? _onSwitchIntervalToSchedule;
    private readonly Func<DateTime> _nowProvider;

    private readonly DispatcherTimer _timer;
    private readonly HashSet<string> _firedKeys = new();
    private readonly List<SnoozeEntry> _snoozes = new();
    private DateTime _lastScanDate = DateTime.Today;
    private string? _toastIconPath;
    private bool _digestScheduled;
    private bool _disposed;

    public NotificationService(
        AppSettings settings,
        Func<IReadOnlyList<TaskVM>> getSchedules,
        Action onOpenWindow,
        Action<string> onCompleteTask,
        Action<int>? onExtendFocus = null,
        Func<IReadOnlyList<GoalVM>>? getGoals = null,
        Action? onEndLongFocus = null,
        Action? onContinueLongFocus = null,
        Action<string>? onOpenTask = null,
        Action? onKeepInterval = null,
        Action? onSwitchIntervalToSchedule = null,
        Func<DateTime>? nowProvider = null,
        bool startTimer = true)
    {
        _settings = settings;
        _getSchedules = getSchedules;
        _getGoals = getGoals;
        _onOpenWindow = onOpenWindow;
        _onOpenTask = onOpenTask;
        _onCompleteTask = onCompleteTask;
        _onExtendFocus = onExtendFocus;
        _onEndLongFocus = onEndLongFocus;
        _onContinueLongFocus = onContinueLongFocus;
        _onKeepInterval = onKeepInterval;
        _onSwitchIntervalToSchedule = onSwitchIntervalToSchedule;
        _nowProvider = nowProvider ?? (() => DateTime.Now);
        _lastScanDate = _nowProvider().Date;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += (_, _) => CheckScheduledReminders();

        if (startTimer)
        {
            ToastNotificationManagerCompat.OnActivated += OnToastActivated;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            _timer.Start();
            // 启动时检查一次今日摘要（稍微延迟，等桌面 Shell 通知中心就绪）
            ScheduleDigestCheck();
        }
    }

    public void ScheduleDigestCheck()
    {
        if (_disposed || !_settings.NotifyEnabled || !_settings.DailyDigestEnabled) return;
        if (_settings.LastDigestDate == DateTime.Today.ToString("yyyy-MM-dd")) return;
        if (_digestScheduled) return;

        _digestScheduled = true;
        _ = Task.Delay(2500).ContinueWith(_ =>
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _digestScheduled = false;
                TryPushDailyDigest();
            });
        });
    }

    public void TryPushDailyDigest()
    {
        if (_disposed || !_settings.NotifyEnabled || !_settings.DailyDigestEnabled) return;

        var today = DateTime.Today;
        var todayStr = today.ToString("yyyy-MM-dd");

        // 当日推送过后，今日内便不再做今日待办通知推送的检测
        if (_settings.LastDigestDate == todayStr) return;

        _settings.LastDigestDate = todayStr;
        _settings.Save();

        var all = _getSchedules();
        var todayTasks = all
            .Where(t => !t.IsEnded && t.Due?.Date == today && !DeadlineRules.IsOverdue(t.Due, t.DueTime))
            .OrderBy(t => t.StartTime ?? t.DueTime ?? TimeSpan.MaxValue)
            .ThenBy(t => t.Order)
            .ToList();

        var overdueCount = all.Count(t => !t.IsEnded && DeadlineRules.IsOverdue(t.Due, t.DueTime));

        string title;
        string body;

        if (todayTasks.Count == 0)
        {
            title = "今日待办";
            body = overdueCount > 0
                ? $"今日无任务，享受生活吧！（另有 {overdueCount} 项逾期未完成）"
                : "今日无任务，享受生活吧！";
        }
        else
        {
            title = overdueCount > 0
                ? $"今日待办 {todayTasks.Count} 项 · {overdueCount} 项逾期"
                : $"今日待办 · {todayTasks.Count} 项";

            var preview = todayTasks
                .Take(4)
                .Select(t => t.StartTime is { } st
                    ? $"{Fmt(st)} {TitleOf(t)}"
                    : (t.DueTime is { } dt ? $"{Fmt(dt)}截止 {TitleOf(t)}" : TitleOf(t)));
            body = string.Join(" · ", preview);
            if (todayTasks.Count > 4) body += $" 等 {todayTasks.Count} 项";
        }

        ShowToast(
            title: title,
            body: body,
            tag: $"digest-{todayStr}",
            taskId: null,
            includeCompleteAction: false);
    }

    public void SendTestNotification()
    {
        ShowToast(
            title: "日新通知已就绪",
            body: "将按各日程配置的节点（提前 15/5 分钟、开始、结束）准时提醒，并支持标为完成或延后。",
            tag: "test",
            taskId: null,
            includeCompleteAction: false);
    }

    public void ShowFocusFinishedNotification(string title, string? taskId)
    {
        if (_disposed || !_settings.NotifyEnabled) return;

        try
        {
            var builder = new ToastContentBuilder()
                .AddArgument("action", "open")
                .AddText($"专注倒计时已结束 · {title}")
                .AddText("辛苦了！可以直接标为完成或再延长 5 分钟。");

            if (!string.IsNullOrEmpty(taskId))
                builder.AddArgument("taskId", taskId);

            var iconPath = EnsureToastIconPath();
            if (!string.IsNullOrEmpty(iconPath))
                builder.AddAppLogoOverride(new Uri(iconPath), ToastGenericAppLogoCrop.Default);

            if (!string.IsNullOrEmpty(taskId))
            {
                builder.AddButton(new ToastButton()
                    .SetContent("标为完成")
                    .AddArgument("action", "complete")
                    .AddArgument("taskId", taskId)
                    .SetBackgroundActivation());
            }

            builder.AddButton(new ToastButton()
                .SetContent("+5 分钟")
                .AddArgument("action", "focus_extend")
                .AddArgument("minutes", "5")
                .SetBackgroundActivation());

            builder.Show(toast =>
            {
                toast.Tag = "focus-finished";
                toast.Group = "daynew";
            });
        }
        catch
        {
            // 通知中心异常或系统关闭通知时静默降级
        }
    }

    public void ShowLongFocusAlert(string title, int hours)
    {
        if (_disposed || !_settings.NotifyEnabled) return;

        try
        {
            var builder = new ToastContentBuilder()
                .AddArgument("action", "open")
                .AddText($"已连续专注 {hours} 小时 · {title}")
                .AddText("专注时间已较长，请问还在继续专注吗？");

            var iconPath = EnsureToastIconPath();
            if (!string.IsNullOrEmpty(iconPath))
                builder.AddAppLogoOverride(new Uri(iconPath), ToastGenericAppLogoCrop.Default);

            builder.AddButton(new ToastButton()
                .SetContent("还在专注")
                .AddArgument("action", "focus_long_continue")
                .SetBackgroundActivation());

            builder.AddButton(new ToastButton()
                .SetContent("结束")
                .AddArgument("action", "focus_long_end")
                .SetBackgroundActivation());

            builder.Show(toast =>
            {
                toast.Tag = "focus-long-alert";
                toast.Group = "daynew";
            });
        }
        catch
        {
            // 通知中心异常或系统关闭通知时静默降级
        }
    }

    public void ShowFocusRestReminder()
    {
        if (_disposed || !_settings.NotifyEnabled) return;

        ShowToast(
            title: "收到，仍在专注中",
            body: "5 小时提醒计时已重新开始，记得适时起身活动、注意休息。",
            tag: "focus-rest-tip",
            taskId: null,
            includeCompleteAction: false);
    }

    public void ShowIntervalPhaseNotification(int round, bool enteringBreak, int nextMinutes)
    {
        if (_disposed || !_settings.NotifyEnabled) return;

        var title = enteringBreak
            ? $"第 {round} 轮专注完成 · 开始休息"
            : $"休息结束 · 开始第 {round} 轮专注";
        var body = enteringBreak
            ? $"已自动切换为 {nextMinutes} 分钟休息，结束后会自动写入「休息」日程。"
            : $"已自动写入上一轮「休息」日程，进入 {nextMinutes} 分钟专注。";

        ShowToast(
            title: title,
            body: body,
            tag: enteringBreak ? $"int-brk-{round}" : $"int-foc-{round}",
            taskId: null,
            includeCompleteAction: false);
    }

    public void ShowIntervalConflictNotification(TaskVM conflictTask)
    {
        if (_disposed || !_settings.NotifyEnabled) return;

        var title = TitleOf(conflictTask);
        var timeRange = conflictTask.HasTime ? conflictTask.TimeLabel : "当前时段";
        try
        {
            var builder = new ToastContentBuilder()
                .AddArgument("action", "open")
                .AddText($"日程时间冲突 · {title}")
                .AddText($"原定日程（{timeRange}）已开始，请选择继续当前间歇专注还是按原有日程开始。");

            var iconPath = EnsureToastIconPath();
            if (!string.IsNullOrEmpty(iconPath))
                builder.AddAppLogoOverride(new Uri(iconPath), ToastGenericAppLogoCrop.Default);

            builder.AddButton(new ToastButton()
                .SetContent("继续当前专注")
                .AddArgument("action", "interval_keep")
                .SetBackgroundActivation());

            builder.AddButton(new ToastButton()
                .SetContent("按原有日程开始专注")
                .AddArgument("action", "interval_switch")
                .SetBackgroundActivation());

            builder.Show(toast =>
            {
                toast.Tag = "int-conflict";
                toast.Group = "daynew";
            });
        }
        catch
        {
            // 通知中心异常或系统关闭通知时静默降级
        }
    }

    /// <summary>仅供测试注入或内部调试：立即执行一次提醒扫描并返回本次新触发的键。</summary>
    public IReadOnlyList<string> ScanOnceForTesting(Action<string, string, string?>? onFired = null)
    {
        var fired = new List<string>();
        CheckScheduledReminders(fired, onFired);
        return fired;
    }

    /// <summary>当日程时间、状态或提醒配置改变时，清理旧贪睡与失效/未来的已触发键，杜绝幽灵提醒。</summary>
    public void ResetTaskFires(TaskVM task)
    {
        if (_disposed) return;

        _snoozes.RemoveAll(s => s.TaskId == task.Id);

        if (task.IsEnded)
        {
            _firedKeys.RemoveWhere(key => key.StartsWith(task.Id + "|", StringComparison.Ordinal));
            TryRemoveHistoryForTask(task.Id);
            return;
        }

        var now = _nowProvider();
        var prefix = task.Id + "|";

        var currentKeys = new HashSet<string>(StringComparer.Ordinal);
        if (task.Due.HasValue && task.HasRemind)
        {
            foreach (var trigger in RemindRules.GetScheduledTriggers(
                         task.Remind,
                         task.Due.Value.Date,
                         task.StartTime,
                         task.EndTime,
                         task.DueTime,
                         TitleOf(task)))
            {
                if (trigger.TriggerAt <= now)
                    currentKeys.Add(BuildFireKey(task.Id, trigger.TriggerAt, trigger.Node));
            }
        }

        _firedKeys.RemoveWhere(key =>
        {
            if (!key.StartsWith(prefix, StringComparison.Ordinal)) return false;
            return !currentKeys.Contains(key);
        });
    }

    /// <summary>日程被删除时彻底清理其已触发记录、贪睡队列与通知中心历史。</summary>
    public void RemoveTaskFires(string taskId)
    {
        if (_disposed || string.IsNullOrEmpty(taskId)) return;
        _snoozes.RemoveAll(s => s.TaskId == taskId);
        _firedKeys.RemoveWhere(key => key.StartsWith(taskId + "|", StringComparison.Ordinal));
        TryRemoveHistoryForTask(taskId);
    }

    private static string BuildFireKey(string ownerId, DateTime triggerAt, string node)
        => $"{ownerId}|{triggerAt:yyyy-MM-dd HH:mm}|{node}";

    private static void TryRemoveHistoryForTask(string taskId)
    {
        try
        {
            var shortId = taskId.Length > 10 ? taskId[..10] : taskId;
            foreach (var stage in new[] { "pre7d", "pre3d", "pre1d", "pre15", "pre5", "start", "end" })
            {
                var tag = $"{taskId}-{stage}";
                if (tag.Length > 16) tag = tag[..16];
                ToastNotificationManagerCompat.History.Remove(tag, "daynew");
            }
            var snzTag = $"snz-{shortId}";
            if (snzTag.Length > 16) snzTag = snzTag[..16];
            ToastNotificationManagerCompat.History.Remove(snzTag, "daynew");
        }
        catch
        {
            // 非安装或通知中心不可用时静默忽略
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (_disposed || e.Mode != PowerModes.Resume) return;
        if (!_settings.NotifyEnabled || !_settings.DailyDigestEnabled) return;

        // 今日已推送过则不再做检测
        if (_settings.LastDigestDate == DateTime.Today.ToString("yyyy-MM-dd")) return;

        Application.Current?.Dispatcher.BeginInvoke(ScheduleDigestCheck);
    }

    private void CheckScheduledReminders(List<string>? firedOut = null, Action<string, string, string?>? onFired = null)
    {
        if (_disposed || !_settings.NotifyEnabled) return;

        var nowDateTime = _nowProvider();
        var today = nowDateTime.Date;
        if (today != _lastScanDate)
        {
            _lastScanDate = today;
            // 仅清理早于昨天的旧记录，避免跨零点瞬间把刚触发的 pre15/pre5 键误清导致重复提醒
            var cutoff = today.AddDays(-1);
            _firedKeys.RemoveWhere(key =>
            {
                var parts = key.Split('|');
                if (parts.Length < 2) return true;
                return DateTime.TryParseExact(
                    parts[1],
                    "yyyy-MM-dd HH:mm",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var firedAt) && firedAt.Date < cutoff;
            });
        }

        var all = _getSchedules();

        // 1. 处理到点的贪睡提醒
        for (var i = _snoozes.Count - 1; i >= 0; i--)
        {
            var entry = _snoozes[i];
            if (nowDateTime < entry.FireAt) continue;

            _snoozes.RemoveAt(i);
            var targetTask = all.FirstOrDefault(t => t.Id == entry.TaskId);
            if (targetTask is null || targetTask.IsEnded) continue;

            if (onFired is not null) onFired(entry.Title, entry.Body, targetTask.Id);
            else ShowToast(
                title: entry.Title,
                body: entry.Body,
                tag: $"snz-{targetTask.Id}",
                taskId: targetTask.Id,
                includeCompleteAction: true);
            firedOut?.Add($"snz|{targetTask.Id}");
        }

        // 2. 扫描近窗口日程的全部提醒节点（支持 pre7d/pre3d/pre1d/pre15/pre5/start/end 与无时刻 DDL 09:00）
        var minDue = today.AddDays(-1);
        var maxDue = today.AddDays(8);
        foreach (var task in all)
        {
            if (task.IsEnded || !task.Due.HasValue || !task.HasRemind) continue;
            var dueDate = task.Due.Value.Date;
            if (dueDate < minDue || dueDate > maxDue) continue;

            var primaryBase = task.HasTime
                ? $"{Fmt(task.StartTime!.Value)} – {Fmt(task.EndTime!.Value)}"
                : (task.HasDueTime
                    ? $"{dueDate:M月d日} 截止时间 {Fmt(task.DueTime!.Value)}"
                    : $"{dueDate:M月d日} 截止日期");

            foreach (var trigger in RemindRules.GetScheduledTriggers(
                         task.Remind,
                         dueDate,
                         task.StartTime,
                         task.EndTime,
                         task.DueTime,
                         TitleOf(task)))
            {
                var primary = trigger.IsEnd ? $"{primaryBase} · 记得确认完成" : primaryBase;
                TryFireScheduled(
                    task,
                    nowDateTime,
                    trigger.TriggerAt,
                    trigger.Node,
                    trigger.ToastTitle,
                    BuildBody(task, primary),
                    firedOut,
                    onFired);
            }
        }

        // 3. 扫描今日设了具体截止时间点的目标与子目标（提前 15 分钟与截止时）
        var now = nowDateTime.TimeOfDay;
        if (_getGoals is not null)
        {
            foreach (var goal in _getGoals())
            {
                if (goal.IsCompleted) continue;

                var goalTitle = string.IsNullOrWhiteSpace(goal.Title) ? "未命名目标" : goal.Title.Trim();
                if (goal.Due?.Date == today && goal.DueTime is { } gdt)
                    TryFireGoalDeadline("goal-" + goal.Id, today, now, gdt, goalTitle, $"目标截止时间 {Fmt(gdt)}", firedOut, onFired);

                foreach (var node in goal.Nodes)
                {
                    if (node.IsCompleted || node.Due?.Date != today || node.DueTime is not { } ndt) continue;
                    TryFireGoalDeadline(
                        $"goalnode-{goal.Id}-{node.Id}",
                        today,
                        now,
                        ndt,
                        node.DisplayTitle,
                        $"子目标截止时间 {Fmt(ndt)} · {goalTitle}",
                        firedOut,
                        onFired);
                }
            }
        }
    }

    private void TryFireGoalDeadline(
        string keyPrefix,
        DateTime today,
        TimeSpan now,
        TimeSpan dueTime,
        string title,
        string body,
        List<string>? firedOut,
        Action<string, string, string?>? onFired)
    {
        if (dueTime >= TimeSpan.FromMinutes(15))
            TryFireGoalStage(keyPrefix, today, now, dueTime - TimeSpan.FromMinutes(15), "pre15", $"15 分钟后截止 · {title}", body, firedOut, onFired);

        TryFireGoalStage(keyPrefix, today, now, dueTime, "end", $"已到截止时间 · {title}", body, firedOut, onFired);
    }

    private void TryFireGoalStage(
        string keyPrefix,
        DateTime today,
        TimeSpan now,
        TimeSpan target,
        string stage,
        string toastTitle,
        string body,
        List<string>? firedOut,
        Action<string, string, string?>? onFired)
    {
        if (now < target || now >= target + TimeSpan.FromMinutes(2)) return;

        var key = BuildFireKey(keyPrefix, today + target, stage);
        if (!_firedKeys.Add(key)) return;

        firedOut?.Add(key);
        if (onFired is not null) onFired(toastTitle, body, null);
        else ShowToast(
            title: toastTitle,
            body: body,
            tag: $"{keyPrefix}-{stage}",
            taskId: null,
            includeCompleteAction: false);
    }

    private void TryFireScheduled(
        TaskVM task,
        DateTime now,
        DateTime triggerAt,
        string stage,
        string title,
        string body,
        List<string>? firedOut,
        Action<string, string, string?>? onFired)
    {
        if (now < triggerAt || now >= triggerAt + TimeSpan.FromMinutes(2)) return;

        var key = BuildFireKey(task.Id, triggerAt, stage);
        if (!_firedKeys.Add(key)) return;

        firedOut?.Add(key);
        if (onFired is not null) onFired(title, body, task.Id);
        else ShowToast(
            title: title,
            body: body,
            tag: $"{task.Id}-{stage}",
            taskId: task.Id,
            includeCompleteAction: true);
    }

    private void ShowToast(string title, string body, string tag, string? taskId, bool includeCompleteAction)
    {
        try
        {
            var builder = new ToastContentBuilder()
                .AddArgument("action", "open")
                .AddText(title)
                .AddText(body);

            if (!string.IsNullOrEmpty(taskId))
                builder.AddArgument("taskId", taskId);

            var iconPath = EnsureToastIconPath();
            if (!string.IsNullOrEmpty(iconPath))
                builder.AddAppLogoOverride(new Uri(iconPath), ToastGenericAppLogoCrop.Default);

            if (includeCompleteAction && !string.IsNullOrEmpty(taskId))
            {
                builder.AddButton(new ToastButton()
                    .SetContent("标为完成")
                    .AddArgument("action", "complete")
                    .AddArgument("taskId", taskId)
                    .SetBackgroundActivation());

                builder.AddButton(new ToastButton()
                    .SetContent("延后 5 分钟")
                    .AddArgument("action", "snooze")
                    .AddArgument("minutes", "5")
                    .AddArgument("taskId", taskId)
                    .SetBackgroundActivation());

                builder.AddButton(new ToastButton()
                    .SetContent("延后 10 分钟")
                    .AddArgument("action", "snooze")
                    .AddArgument("minutes", "10")
                    .AddArgument("taskId", taskId)
                    .SetBackgroundActivation());
            }

            builder.Show(toast =>
            {
                toast.Tag = tag.Length > 16 ? tag[..16] : tag;
                toast.Group = "daynew";
            });
        }
        catch
        {
            // 通知中心异常或系统关闭通知时静默降级，不打崩主程序
        }
    }

    private void OnToastActivated(ToastNotificationActivatedEventArgsCompat e)
    {
        try
        {
            var args = ToastArguments.Parse(e.Argument);
            var action = args.TryGetValue("action", out var a) ? a : "open";

            if (action == "complete" && args.TryGetValue("taskId", out var taskId) && !string.IsNullOrEmpty(taskId))
            {
                Application.Current?.Dispatcher.BeginInvoke(() => _onCompleteTask(taskId));
                return;
            }

            if (action == "focus_long_end" && _onEndLongFocus is not null)
            {
                Application.Current?.Dispatcher.BeginInvoke(_onEndLongFocus);
                return;
            }

            if (action == "focus_long_continue" && _onContinueLongFocus is not null)
            {
                Application.Current?.Dispatcher.BeginInvoke(_onContinueLongFocus);
                return;
            }

            if (action == "focus_extend"
                && _onExtendFocus is not null
                && args.TryGetValue("minutes", out var extendMinsStr)
                && int.TryParse(extendMinsStr, out var extendMins)
                && extendMins > 0)
            {
                Application.Current?.Dispatcher.BeginInvoke(() => _onExtendFocus(extendMins));
                return;
            }

            if (action == "interval_keep" && _onKeepInterval is not null)
            {
                Application.Current?.Dispatcher.BeginInvoke(_onKeepInterval);
                return;
            }

            if (action == "interval_switch" && _onSwitchIntervalToSchedule is not null)
            {
                Application.Current?.Dispatcher.BeginInvoke(_onSwitchIntervalToSchedule);
                return;
            }

            if (action == "snooze"
                && args.TryGetValue("taskId", out var snoozeTaskId)
                && !string.IsNullOrEmpty(snoozeTaskId)
                && args.TryGetValue("minutes", out var minsStr)
                && int.TryParse(minsStr, out var mins)
                && mins > 0)
            {
                Application.Current?.Dispatcher.BeginInvoke(() => SnoozeTask(snoozeTaskId, mins));
                return;
            }

            if (args.TryGetValue("taskId", out var openTaskId) && !string.IsNullOrEmpty(openTaskId) && _onOpenTask is not null)
            {
                Application.Current?.Dispatcher.BeginInvoke(() => _onOpenTask(openTaskId));
                return;
            }

            Application.Current?.Dispatcher.BeginInvoke(_onOpenWindow);
        }
        catch
        {
            Application.Current?.Dispatcher.BeginInvoke(_onOpenWindow);
        }
    }

    private void SnoozeTask(string taskId, int minutes)
    {
        if (_disposed) return;

        var task = _getSchedules().FirstOrDefault(t => t.Id == taskId);
        if (task is null || task.IsEnded) return;

        var primary = task.HasTime
            ? $"{Fmt(task.StartTime!.Value)} – {Fmt(task.EndTime!.Value)} · 已延后 {minutes} 分钟"
            : $"已延后 {minutes} 分钟";

        _snoozes.RemoveAll(s => s.TaskId == taskId);
        _snoozes.Add(new SnoozeEntry(
            taskId,
            DateTime.Now.AddMinutes(minutes),
            $"延后提醒 · {TitleOf(task)}",
            BuildBody(task, primary)));
    }

    private string? EnsureToastIconPath()
    {
        if (_toastIconPath is not null && File.Exists(_toastIconPath)) return _toastIconPath;

        try
        {
            Directory.CreateDirectory(StoreFile.Folder);
            var path = Path.Combine(StoreFile.Folder, "toast-icon.png");
            if (!File.Exists(path))
            {
                var resourceStream = Application.GetResourceStream(
                    new Uri("pack://application:,,,/DayNew;component/Assets/DayNew.ico", UriKind.Absolute));
                if (resourceStream is not null)
                {
                    using var stream = resourceStream.Stream;
                    var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    var frame = decoder.Frames
                        .OrderByDescending(f => f.PixelWidth)
                        .FirstOrDefault();
                    if (frame is not null)
                    {
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(frame);
                        using var fs = File.Create(path);
                        encoder.Save(fs);
                    }
                }
            }

            if (File.Exists(path))
            {
                _toastIconPath = path;
                return path;
            }
        }
        catch
        {
            // 图标提取失败不影响纯文本通知
        }

        return null;
    }

    private static string TitleOf(TaskVM task)
        => string.IsNullOrWhiteSpace(task.Title) ? "未命名日程" : task.Title.Trim();

    private static string BuildBody(TaskVM task, string primary)
    {
        var parts = new List<string>(2) { primary };
        if (task.HasGoal)
            parts.Add(task.GoalLabel);
        else if (!string.IsNullOrWhiteSpace(task.Note))
            parts.Add(task.Note.Replace('\r', ' ').Replace('\n', ' ').Trim());
        return string.Join(" · ", parts);
    }

    private static string Fmt(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}";

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        ToastNotificationManagerCompat.OnActivated -= OnToastActivated;
    }
}
