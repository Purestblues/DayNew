using System.Windows.Threading;
using DayNew.Core;
using DayNew.Services;

namespace DayNew.ViewModels;

public enum FocusMode
{
    None,
    AutoSchedule,
    ManualCountdown,
    ManualStopwatch,
    FreeStopwatch,
    AutoInterval
}

public sealed record AutoIntervalSegmentRecord(
    string Id,
    bool IsBreak,
    int Round,
    DateTime StartedAt,
    DateTime EndedAt,
    bool Persisted = false);

public sealed record AutoIntervalSessionSummary(
    int CompletedRounds,
    TimeSpan TotalFocusDuration,
    TimeSpan TotalBreakDuration,
    int PersistedBreakCount,
    IReadOnlyList<AutoIntervalSegmentRecord> FocusSegments,
    TaskVM? SwitchToConflictTask = null);

/// <summary>
/// 专注计时状态机（纯内存态，不落盘历史）：
/// 1. 空闲时自动跟随当前时间所在的今日时段日程（StartTime <= now < EndTime）；
/// 2. 支持任意日程手动倒计时 / 正计时，以及无绑定的自由专注正计时；
/// 3. 自由专注结束时抛出事件，由主窗口拉起日程编辑窗并在保存后标为已完成；
/// 4. 支持自动间歇模式（课程表模式）：专注 ↔ 休息自动循环、仅暂停/结束（无跳过）、休息自动落表、日程冲突二选一。
/// </summary>
public sealed class FocusTimerVM : ObservableObject, IDisposable
{
    private readonly Func<IReadOnlyList<TaskVM>> _getSchedules;
    private readonly Func<bool> _isSoundEnabled;
    private readonly Action<TaskVM> _onCompleteTask;
    private readonly Action<string, bool> _onNotify;
    private readonly DispatcherTimer _timer;

    private FocusMode _mode = FocusMode.None;
    private TaskVM? _currentTask;
    private bool _isPaused;
    private bool _isOvertime;
    private string _freeDraftTitle = "";
    private DateTime _sessionStartedAt;
    private DateTime _lastTickAt;
    private DateTime _lastIdleCheck;
    private DateTime _nextAutoStart;
    private TimeSpan _plannedDuration;
    private TimeSpan _remaining;
    private TimeSpan _elapsed;
    private TimeSpan _overtime;
    private TimeSpan _longFocusElapsed;
    private bool _longFocusPromptVisible;
    private bool _overtimeNotified;
    private (string TaskId, DateTime Date, TimeSpan Start, TimeSpan End)? _dismissedAutoKey;

    // 自动间歇模式状态
    private int _intervalWorkMinutes = 45;
    private int _intervalBreakMinutes = 15;
    private int _intervalRound = 1;
    private bool _isIntervalBreak;
    private DateTime _intervalPhaseStartedAt;
    private readonly List<AutoIntervalSegmentRecord> _intervalSegments = new();
    private readonly HashSet<string> _persistedBreakIds = new(StringComparer.Ordinal);
    private TaskVM? _conflictTask;
    private readonly HashSet<(string TaskId, DateTime Date, TimeSpan Start, TimeSpan End)> _dismissedIntervalConflicts = new();

    private bool _disposed;

    /// <summary>连续专注超长提醒阈值（默认 5 小时；测试可覆盖）。</summary>
    public TimeSpan LongFocusRemindThreshold { get; set; } = TimeSpan.FromHours(5);

    /// <summary>时钟提供器（测试可注入虚拟时间）。</summary>
    public Func<DateTime> NowProvider { get; set; } = () => DateTime.Now;

    public FocusTimerVM(
        Func<IReadOnlyList<TaskVM>> getSchedules,
        Func<bool> isSoundEnabled,
        Action<TaskVM> onCompleteTask,
        Action<string, bool> onNotify,
        bool startTimer = true)
    {
        _getSchedules = getSchedules;
        _isSoundEnabled = isSoundEnabled;
        _onCompleteTask = onCompleteTask;
        _onNotify = onNotify;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += OnTimerTick;

        if (startTimer)
        {
            _timer.Start();
            TryAutoFollow(NowProvider(), playSound: false);
        }
    }

    public event Action? SessionStarted;
    public event Action? SessionEnded;
    public event Action<string, string?>? CountdownFinished;
    public event Action<string, DateTime, DateTime>? FreeFocusCompleted;
    public event Action<string, int>? LongFocusAlertTriggered;
    public event Action<AutoIntervalSegmentRecord>? IntervalBreakCompleted;
    public event Action<int, bool, int>? IntervalPhaseSwitched;
    public event Action<TaskVM>? IntervalScheduleConflictDetected;
    public event Action<AutoIntervalSessionSummary>? AutoIntervalEnded;
    public event Action? Ticked;

    public FocusMode Mode => _mode;

    public bool IsActive => _mode != FocusMode.None;

    public bool IsIdle => _mode == FocusMode.None;

    public bool IsPaused => _isPaused;

    public bool IsOvertime => _isOvertime;

    public bool IsLongFocusPromptVisible => _longFocusPromptVisible;

    public int LongFocusHours => Math.Max(1, (int)Math.Floor(LongFocusRemindThreshold.TotalHours));

    public string LongFocusPromptText
    {
        get
        {
            var spanText = LongFocusRemindThreshold.TotalHours >= 1
                ? $"{Math.Max(1, (int)Math.Round(LongFocusRemindThreshold.TotalHours))} 小时"
                : $"{Math.Max(1, (int)Math.Round(LongFocusRemindThreshold.TotalMinutes))} 分钟";
            return $"已连续专注超过 {spanText}，还在继续专注吗？";
        }
    }

    public bool IsAutoFollow => _mode == FocusMode.AutoSchedule;

    public bool IsFreeMode => _mode == FocusMode.FreeStopwatch;

    public bool IsAutoInterval => _mode == FocusMode.AutoInterval;

    public bool IsIntervalBreak => _mode == FocusMode.AutoInterval && _isIntervalBreak;

    public int IntervalRound => _intervalRound;

    public int IntervalWorkMinutes => _intervalWorkMinutes;

    public int IntervalBreakMinutes => _intervalBreakMinutes;

    public int IntervalCompletedFocusCount => _intervalSegments.Count(s => !s.IsBreak);

    public int IntervalPersistedBreakCount => _persistedBreakIds.Count;

    public TaskVM? ConflictTask => _conflictTask;

    public bool HasIntervalConflict => IsAutoInterval && _conflictTask is not null;

    public string IntervalConflictText => _conflictTask is null
        ? ""
        : $"检测到日程冲突：「{(string.IsNullOrWhiteSpace(_conflictTask.Title) ? "未命名日程" : _conflictTask.Title.Trim())}」（{_conflictTask.TimeLabel}）正在进行中";

    public bool IsCountdown => _mode is FocusMode.AutoSchedule or FocusMode.ManualCountdown or FocusMode.AutoInterval;

    public bool IsStopwatch => _mode is FocusMode.ManualStopwatch or FocusMode.FreeStopwatch;

    public TaskVM? CurrentTask => _currentTask;

    public string FreeDraftTitle
    {
        get => _freeDraftTitle;
        set
        {
            var next = value ?? "";
            if (!Set(ref _freeDraftTitle, next)) return;
            if (_mode == FocusMode.FreeStopwatch)
            {
                OnPropertyChanged(nameof(DisplayTitle));
                OnPropertyChanged(nameof(TrayStatusText));
            }
        }
    }

    public string DisplayTitle
    {
        get
        {
            if (_mode == FocusMode.None) return "当前无进行中专注";
            if (_mode == FocusMode.AutoInterval)
                return _isIntervalBreak ? $"休息 · 第 {_intervalRound} 轮" : $"自动间歇专注 · 第 {_intervalRound} 轮";
            if (_mode == FocusMode.FreeStopwatch)
                return string.IsNullOrWhiteSpace(_freeDraftTitle) ? "自由专注" : _freeDraftTitle.Trim();
            if (_currentTask is not null)
                return string.IsNullOrWhiteSpace(_currentTask.Title) ? "未命名日程" : _currentTask.Title.Trim();
            return "专注中";
        }
    }

    public string ModeLabel => _mode switch
    {
        FocusMode.AutoSchedule => _isOvertime ? "日程已到时" : "自动跟随日程",
        FocusMode.ManualCountdown => _isOvertime ? "倒计时已结束" : "倒计时专注",
        FocusMode.ManualStopwatch => "正计时专注",
        FocusMode.FreeStopwatch => "自由专注 · 正计时",
        FocusMode.AutoInterval => _isIntervalBreak ? $"自动间歇 · 第 {_intervalRound} 轮休息" : $"自动间歇 · 第 {_intervalRound} 轮专注",
        _ => "空闲"
    };

    public string TimeText
    {
        get
        {
            if (_mode == FocusMode.None) return "00:00";
            if (IsCountdown)
                return _isOvertime ? "+" + FormatDuration(_overtime) : FormatDuration(_remaining);
            return FormatDuration(_elapsed);
        }
    }

    public string SubStatusText
    {
        get
        {
            if (_mode == FocusMode.None) return "时段日程到点自动计时，或随时开启自由专注 / 自动间歇";
            if (_isPaused) return "已暂停";
            if (_mode == FocusMode.AutoInterval)
                return $"{_intervalWorkMinutes} 分专注 / {_intervalBreakMinutes} 分休息 · 已完成 {IntervalCompletedFocusCount} 段专注";
            if (_isOvertime) return $"已超时 {FormatDuration(_overtime)}";
            if (_mode == FocusMode.AutoSchedule && _currentTask is { StartTime: { } s, EndTime: { } e })
                return $"{FmtClock(s)} – {FmtClock(e)}";
            if (_mode == FocusMode.ManualCountdown && _currentTask is not null)
                return $"目标 {Math.Max(1, (int)Math.Round(_plannedDuration.TotalMinutes))} 分钟";
            return $"开始于 {_sessionStartedAt:HH:mm}";
        }
    }

    public double Progress
    {
        get
        {
            if (!IsCountdown || _plannedDuration.TotalSeconds <= 0) return 0;
            if (_isOvertime) return 1;
            var done = 1.0 - (_remaining.TotalSeconds / _plannedDuration.TotalSeconds);
            return Math.Clamp(done, 0, 1);
        }
    }

    public bool ShowProgress => IsCountdown;

    public bool CanExtend => IsCountdown && !IsAutoInterval;

    public bool CanComplete => IsActive && !IsAutoInterval;

    public string PauseButtonText => _isPaused ? "继续" : "暂停";

    public string PauseButtonIcon => _isPaused ? "\uE768" : "\uE769";

    public string CompleteButtonText => IsFreeMode ? "结束并存为日程" : "标为完成";

    public string StopButtonText => IsAutoInterval ? "结束模式" : (IsAutoFollow ? "跳过" : "结束");

    public string StatusKind => !IsActive
        ? "idle"
        : _isOvertime
            ? "overtime"
            : _isPaused
                ? "paused"
                : IsIntervalBreak
                    ? "break"
                    : "active";

    public string? TrayStatusText
    {
        get
        {
            if (!IsActive) return null;
            var title = DisplayTitle;
            if (title.Length > 18) title = title[..18] + "…";
            var prefix = _isPaused ? "专注已暂停" : _isOvertime ? "专注超时" : (IsIntervalBreak ? "休息中" : "专注中");
            return $"{prefix} · {title} · {TimeText}";
        }
    }

    public void StartTaskFocus(TaskVM task, int? customMinutes = null, bool stopwatch = false)
    {
        if (_disposed) return;
        if (_mode == FocusMode.AutoInterval)
        {
            _onNotify("请先结束当前自动间歇模式，再开启日程专注", true);
            return;
        }

        var now = NowProvider();
        _currentTask = task;
        _isPaused = false;
        _isOvertime = false;
        _overtimeNotified = false;
        _overtime = TimeSpan.Zero;
        _longFocusElapsed = TimeSpan.Zero;
        _longFocusPromptVisible = false;
        _elapsed = TimeSpan.Zero;
        _sessionStartedAt = now;
        _lastTickAt = now;
        _dismissedAutoKey = null;

        if (stopwatch)
        {
            _mode = FocusMode.ManualStopwatch;
            _plannedDuration = TimeSpan.Zero;
            _remaining = TimeSpan.Zero;
        }
        else
        {
            _mode = FocusMode.ManualCountdown;
            var duration = ResolveCountdownDuration(task, customMinutes, now);
            _plannedDuration = duration;
            _remaining = duration;
        }

        if (_isSoundEnabled()) FocusSoundService.PlayStart();
        RaiseAll();
        SessionStarted?.Invoke();
    }

    public void StartFreeFocus(string? title = null)
    {
        if (_disposed) return;
        if (_mode == FocusMode.AutoInterval)
        {
            _onNotify("请先结束当前自动间歇模式，再开启自由专注", true);
            return;
        }

        var now = NowProvider();
        _mode = FocusMode.FreeStopwatch;
        _currentTask = null;
        if (title is not null) _freeDraftTitle = title.Trim();
        _isPaused = false;
        _isOvertime = false;
        _overtimeNotified = false;
        _overtime = TimeSpan.Zero;
        _longFocusElapsed = TimeSpan.Zero;
        _longFocusPromptVisible = false;
        _elapsed = TimeSpan.Zero;
        _plannedDuration = TimeSpan.Zero;
        _remaining = TimeSpan.Zero;
        _sessionStartedAt = now;
        _lastTickAt = now;

        if (_isSoundEnabled()) FocusSoundService.PlayStart();
        RaiseAll();
        SessionStarted?.Invoke();
    }

    public bool StartAutoInterval(int workMinutes = 45, int breakMinutes = 15)
    {
        if (_disposed) return false;
        if (_mode != FocusMode.None)
        {
            _onNotify("请先结束当前专注，再开启自动间歇模式", true);
            return false;
        }

        var now = NowProvider();
        _intervalWorkMinutes = Math.Clamp(workMinutes, 1, 240);
        _intervalBreakMinutes = Math.Clamp(breakMinutes, 1, 240);
        _intervalRound = 1;
        _isIntervalBreak = false;
        _intervalPhaseStartedAt = now;
        _intervalSegments.Clear();
        _persistedBreakIds.Clear();
        _conflictTask = null;
        _dismissedIntervalConflicts.Clear();

        _mode = FocusMode.AutoInterval;
        _currentTask = null;
        _isPaused = false;
        _isOvertime = false;
        _overtimeNotified = false;
        _overtime = TimeSpan.Zero;
        _longFocusElapsed = TimeSpan.Zero;
        _longFocusPromptVisible = false;
        _elapsed = TimeSpan.Zero;
        _plannedDuration = TimeSpan.FromMinutes(_intervalWorkMinutes);
        _remaining = _plannedDuration;
        _sessionStartedAt = now;
        _lastTickAt = now;

        if (_isSoundEnabled()) FocusSoundService.PlayStart();
        DetectIntervalConflict(now);
        RaiseAll();
        SessionStarted?.Invoke();
        return true;
    }

    public void TogglePause()
    {
        if (!IsActive) return;

        _isPaused = !_isPaused;
        _lastTickAt = NowProvider();
        RaiseAll();
        Ticked?.Invoke();
    }

    public void ExtendMinutes(int minutes = 5)
    {
        if (!IsActive || !IsCountdown || IsAutoInterval || minutes <= 0) return;

        var delta = TimeSpan.FromMinutes(minutes);
        if (_isOvertime)
        {
            _isOvertime = false;
            _overtime = TimeSpan.Zero;
            _overtimeNotified = false;
            _remaining = delta;
            _plannedDuration += delta;
        }
        else
        {
            _remaining += delta;
            _plannedDuration += delta;
        }

        _isPaused = false;
        _lastTickAt = NowProvider();
        RaiseAll();
        Ticked?.Invoke();
        _onNotify($"专注已延长 {minutes} 分钟", false);
    }

    public void ConfirmStillFocusing()
    {
        if (!IsActive) return;

        _longFocusElapsed = TimeSpan.Zero;
        _longFocusPromptVisible = false;
        _lastTickAt = NowProvider();
        OnPropertyChanged(nameof(IsLongFocusPromptVisible));
        _onNotify("已重新开始 5 小时计时，请注意适时休息", false);
    }

    public void KeepAutoIntervalOnConflict()
    {
        if (!IsAutoInterval || _conflictTask is null) return;

        if (_conflictTask.Due is { } due && _conflictTask.StartTime is { } st && _conflictTask.EndTime is { } et)
            _dismissedIntervalConflicts.Add((_conflictTask.Id, due.Date, st, et));

        _conflictTask = null;
        OnPropertyChanged(nameof(ConflictTask));
        OnPropertyChanged(nameof(HasIntervalConflict));
        OnPropertyChanged(nameof(IntervalConflictText));
        _onNotify("已忽略该日程冲突，继续当前自动间歇专注", false);
    }

    public void SwitchToConflictSchedule()
    {
        if (!IsAutoInterval) return;
        var target = _conflictTask;
        EndAutoInterval(switchToConflictTask: target);
    }

    public void EndAutoInterval(TaskVM? switchToConflictTask = null)
    {
        if (_mode != FocusMode.AutoInterval) return;

        var now = NowProvider();
        var phaseElapsed = _plannedDuration - _remaining;
        if (phaseElapsed < TimeSpan.Zero) phaseElapsed = TimeSpan.Zero;

        if (_isIntervalBreak)
        {
            if (phaseElapsed >= TimeSpan.FromMinutes(1))
            {
                var breakRec = new AutoIntervalSegmentRecord(
                    Id: Guid.NewGuid().ToString("N")[..10],
                    IsBreak: true,
                    Round: _intervalRound,
                    StartedAt: _intervalPhaseStartedAt,
                    EndedAt: _intervalPhaseStartedAt + phaseElapsed,
                    Persisted: false);
                EmitBreakCompleted(breakRec);
            }
        }
        else
        {
            var hasCompletedFocus = _intervalSegments.Any(s => !s.IsBreak);
            var minKeep = hasCompletedFocus ? TimeSpan.FromMinutes(1) : TimeSpan.FromSeconds(5);
            if (phaseElapsed >= minKeep)
            {
                var focusRec = new AutoIntervalSegmentRecord(
                    Id: Guid.NewGuid().ToString("N")[..10],
                    IsBreak: false,
                    Round: _intervalRound,
                    StartedAt: _intervalPhaseStartedAt,
                    EndedAt: _intervalPhaseStartedAt + phaseElapsed,
                    Persisted: false);
                _intervalSegments.Add(focusRec);
            }
        }

        var focusSegments = _intervalSegments.Where(s => !s.IsBreak).ToList();
        var breakSegments = _intervalSegments.Where(s => s.IsBreak).ToList();
        var totalFocus = TimeSpan.Zero;
        foreach (var s in focusSegments) totalFocus += s.EndedAt - s.StartedAt;
        var totalBreak = TimeSpan.Zero;
        foreach (var s in breakSegments) totalBreak += s.EndedAt - s.StartedAt;

        var completedRounds = Math.Max(focusSegments.Count, breakSegments.Count);
        var summary = new AutoIntervalSessionSummary(
            CompletedRounds: completedRounds,
            TotalFocusDuration: totalFocus,
            TotalBreakDuration: totalBreak,
            PersistedBreakCount: _persistedBreakIds.Count,
            FocusSegments: focusSegments,
            SwitchToConflictTask: switchToConflictTask);

        _intervalSegments.Clear();
        _persistedBreakIds.Clear();
        _conflictTask = null;
        _dismissedIntervalConflicts.Clear();
        ClearSessionState(checkAutoFollow: false);

        if (focusSegments.Count == 0 && switchToConflictTask is not null && !switchToConflictTask.IsEnded)
        {
            StartTaskFocus(switchToConflictTask);
            return;
        }

        AutoIntervalEnded?.Invoke(summary);
    }

    public void AdvanceForTesting(TimeSpan delta)
    {
        if (_disposed || !IsActive || _isPaused || delta <= TimeSpan.Zero) return;

        if (_mode == FocusMode.AutoInterval)
        {
            AdvanceIntervalBy(delta, _lastTickAt + delta);
            _lastTickAt += delta;
            RaiseAll();
            Ticked?.Invoke();
            return;
        }

        _elapsed += delta;
        AccumulateLongFocus(delta);
        RaiseTimeProperties();
        Ticked?.Invoke();
    }

    public void CompleteCurrent()
    {
        if (!IsActive) return;

        if (_mode == FocusMode.AutoInterval)
        {
            EndAutoInterval();
            return;
        }

        if (_mode == FocusMode.FreeStopwatch)
        {
            var endAt = NowProvider();
            var startAt = _sessionStartedAt;
            var title = string.IsNullOrWhiteSpace(_freeDraftTitle) ? "" : _freeDraftTitle.Trim();

            if (_isSoundEnabled()) FocusSoundService.PlayComplete();

            _freeDraftTitle = "";
            ClearSessionState(checkAutoFollow: false);
            FreeFocusCompleted?.Invoke(title, startAt, endAt);
            return;
        }

        var task = _currentTask;
        if (_isSoundEnabled()) FocusSoundService.PlayComplete();

        ClearSessionState(checkAutoFollow: false);
        if (task is not null && !task.IsEnded)
            _onCompleteTask(task);

        TryAutoFollow(NowProvider(), playSound: false);
    }

    public void StopOrSkip()
    {
        if (!IsActive) return;

        if (_mode == FocusMode.AutoInterval)
        {
            EndAutoInterval();
            return;
        }

        if (_mode == FocusMode.AutoSchedule && _currentTask is { Due: { } due, StartTime: { } s, EndTime: { } e } task)
        {
            var title = string.IsNullOrWhiteSpace(task.Title) ? "该日程" : task.Title.Trim();
            _dismissedAutoKey = (task.Id, due.Date, s, e);
            ClearSessionState(checkAutoFollow: false);
            _onNotify($"已跳过「{title}」本次自动专注", false);
            return;
        }

        ClearSessionState(checkAutoFollow: true);
    }

    public void SyncWithSchedules()
    {
        if (_disposed) return;

        var now = NowProvider();
        if (_mode == FocusMode.AutoInterval)
        {
            DetectIntervalConflict(now);
            return;
        }

        if (_currentTask is not null)
        {
            var stillExists = _getSchedules().Contains(_currentTask);
            if (!stillExists || _currentTask.IsEnded)
            {
                ClearSessionState(checkAutoFollow: true);
                return;
            }

            if (_mode == FocusMode.AutoSchedule)
            {
                if (_currentTask.Due?.Date != now.Date
                    || _currentTask.StartTime is not { } start
                    || _currentTask.EndTime is not { } end
                    || now.TimeOfDay < start)
                {
                    ClearSessionState(checkAutoFollow: true);
                    return;
                }

                _plannedDuration = end > start ? end - start : TimeSpan.FromMinutes(1);
                var left = end - now.TimeOfDay;
                if (left > TimeSpan.Zero)
                {
                    _isOvertime = false;
                    _overtime = TimeSpan.Zero;
                    _overtimeNotified = false;
                    _remaining = left;
                }
                else
                {
                    _isOvertime = true;
                    _remaining = TimeSpan.Zero;
                    _overtime = -left;
                }
                RaiseAll();
                Ticked?.Invoke();
                return;
            }
        }

        if (_mode == FocusMode.None)
            TryAutoFollow(now, playSound: false);
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_disposed) return;

        var now = NowProvider();
        if (_mode == FocusMode.None)
        {
            if (now < _lastIdleCheck || now >= _nextAutoStart)
                TryAutoFollow(now, playSound: true);
            _lastIdleCheck = now;
            return;
        }

        if (_isPaused)
        {
            _lastTickAt = now;
            return;
        }

        var dt = now - _lastTickAt;
        if (dt <= TimeSpan.Zero) dt = TimeSpan.FromSeconds(1);

        if (_mode == FocusMode.AutoInterval)
        {
            _lastTickAt = now;
            AdvanceIntervalBy(dt, now);
            DetectIntervalConflict(now);
            RaiseAll();
            Ticked?.Invoke();
            return;
        }

        if (dt > TimeSpan.FromSeconds(30)) dt = TimeSpan.FromSeconds(1);
        _lastTickAt = now;

        if (_mode == FocusMode.AutoSchedule && _currentTask is { StartTime: { } s, EndTime: { } end, Due: { } due } && due.Date == now.Date)
        {
            var left = end - now.TimeOfDay;
            if (left > TimeSpan.Zero)
            {
                _remaining = left;
            }
            else
            {
                _remaining = TimeSpan.Zero;
                if (!_isOvertime)
                {
                    _isOvertime = true;
                    _overtime = -left;
                    TriggerCountdownFinished();
                }
                else
                {
                    _overtime += dt;
                }
            }
        }
        else if (IsCountdown)
        {
            if (_isOvertime)
            {
                _overtime += dt;
            }
            else
            {
                _remaining -= dt;
                if (_remaining <= TimeSpan.Zero)
                {
                    _overtime = -_remaining;
                    _remaining = TimeSpan.Zero;
                    _isOvertime = true;
                    TriggerCountdownFinished();
                }
            }
        }
        else
        {
            _elapsed += dt;
        }

        AccumulateLongFocus(dt);
        RaiseTimeProperties();
        Ticked?.Invoke();
    }

    private void AdvanceIntervalBy(TimeSpan delta, DateTime now)
    {
        var left = delta;
        var guard = 0;
        var phaseCursor = _intervalPhaseStartedAt + (_plannedDuration - _remaining);

        while (left > TimeSpan.Zero && guard++ < 120)
        {
            if (left < _remaining)
            {
                _remaining -= left;
                if (!_isIntervalBreak)
                    AccumulateLongFocus(left);
                left = TimeSpan.Zero;
                break;
            }

            // 本阶段到期
            var consumed = _remaining;
            left -= consumed;
            phaseCursor += consumed;
            var phaseEnd = phaseCursor > now ? now : phaseCursor;

            if (!_isIntervalBreak)
            {
                AccumulateLongFocus(consumed);
                var focusRec = new AutoIntervalSegmentRecord(
                    Id: Guid.NewGuid().ToString("N")[..10],
                    IsBreak: false,
                    Round: _intervalRound,
                    StartedAt: _intervalPhaseStartedAt,
                    EndedAt: phaseEnd > _intervalPhaseStartedAt ? phaseEnd : _intervalPhaseStartedAt.AddMinutes(_intervalWorkMinutes),
                    Persisted: false);
                _intervalSegments.Add(focusRec);

                // 自动切换进入休息阶段
                _isIntervalBreak = true;
                _intervalPhaseStartedAt = focusRec.EndedAt;
                _plannedDuration = TimeSpan.FromMinutes(_intervalBreakMinutes);
                _remaining = _plannedDuration;
                if (_isSoundEnabled()) FocusSoundService.PlayComplete();
                IntervalPhaseSwitched?.Invoke(_intervalRound, true, _intervalBreakMinutes);
            }
            else
            {
                var breakRec = new AutoIntervalSegmentRecord(
                    Id: Guid.NewGuid().ToString("N")[..10],
                    IsBreak: true,
                    Round: _intervalRound,
                    StartedAt: _intervalPhaseStartedAt,
                    EndedAt: phaseEnd > _intervalPhaseStartedAt ? phaseEnd : _intervalPhaseStartedAt.AddMinutes(_intervalBreakMinutes),
                    Persisted: false);
                EmitBreakCompleted(breakRec);

                // 自动进入下一轮专注
                _intervalRound++;
                _isIntervalBreak = false;
                _intervalPhaseStartedAt = breakRec.EndedAt;
                _plannedDuration = TimeSpan.FromMinutes(_intervalWorkMinutes);
                _remaining = _plannedDuration;
                if (_isSoundEnabled()) FocusSoundService.PlayStart();
                IntervalPhaseSwitched?.Invoke(_intervalRound, false, _intervalWorkMinutes);
            }
        }
    }

    private void EmitBreakCompleted(AutoIntervalSegmentRecord breakRec)
    {
        if (!_persistedBreakIds.Add(breakRec.Id)) return;
        _intervalSegments.Add(breakRec with { Persisted = true });
        IntervalBreakCompleted?.Invoke(breakRec);
    }

    private void DetectIntervalConflict(DateTime now)
    {
        if (_mode != FocusMode.AutoInterval) return;

        var today = now.Date;
        var tod = now.TimeOfDay;
        TaskVM? found = null;
        foreach (var t in _getSchedules())
        {
            if (t.IsEnded || t.Due?.Date != today) continue;
            if (t.StartTime is not { } start || t.EndTime is not { } end || end <= start) continue;
            if (tod < start || tod >= end) continue;
            if (_dismissedIntervalConflicts.Contains((t.Id, today, start, end))) continue;
            found = t;
            break;
        }

        if (ReferenceEquals(_conflictTask, found)) return;
        _conflictTask = found;
        OnPropertyChanged(nameof(ConflictTask));
        OnPropertyChanged(nameof(HasIntervalConflict));
        OnPropertyChanged(nameof(IntervalConflictText));
        if (found is not null)
            IntervalScheduleConflictDetected?.Invoke(found);
    }

    private void AccumulateLongFocus(TimeSpan dt)
    {
        if (LongFocusRemindThreshold <= TimeSpan.Zero || _longFocusPromptVisible) return;

        _longFocusElapsed += dt;
        if (_longFocusElapsed >= LongFocusRemindThreshold)
        {
            _longFocusPromptVisible = true;
            OnPropertyChanged(nameof(IsLongFocusPromptVisible));
            OnPropertyChanged(nameof(LongFocusPromptText));
            LongFocusAlertTriggered?.Invoke(DisplayTitle, LongFocusHours);
        }
    }

    private void TriggerCountdownFinished()
    {
        if (_overtimeNotified) return;
        _overtimeNotified = true;

        if (_isSoundEnabled()) FocusSoundService.PlayComplete();
        CountdownFinished?.Invoke(DisplayTitle, _currentTask?.Id);
    }

    private void TryAutoFollow(DateTime now, bool playSound)
    {
        var today = now.Date;
        var tod = now.TimeOfDay;

        _nextAutoStart = today.AddDays(1);
        _lastIdleCheck = now;
        TaskVM? activeTask = null;
        foreach (var t in _getSchedules())
        {
            if (t.IsEnded || t.Due?.Date != today) continue;
            if (t.StartTime is not { } start || t.EndTime is not { } end || end <= start) continue;
            if (tod < start)
            {
                if (today + start < _nextAutoStart) _nextAutoStart = today + start;
                continue;
            }
            if (tod >= end) continue;

            if (_dismissedAutoKey is { } d
                && d.TaskId == t.Id
                && d.Date == today
                && d.Start == start
                && d.End == end)
                continue;

            activeTask = t;
            break;
        }

        if (activeTask is null) return;

        var s = activeTask.StartTime!.Value;
        var e = activeTask.EndTime!.Value;

        _mode = FocusMode.AutoSchedule;
        _currentTask = activeTask;
        _isPaused = false;
        _isOvertime = false;
        _overtimeNotified = false;
        _overtime = TimeSpan.Zero;
        _longFocusElapsed = TimeSpan.Zero;
        _longFocusPromptVisible = false;
        _elapsed = TimeSpan.Zero;
        _plannedDuration = e - s;
        _remaining = e - tod;
        _sessionStartedAt = today + s;
        _lastTickAt = now;

        if (playSound && _isSoundEnabled()) FocusSoundService.PlayStart();
        RaiseAll();
        SessionStarted?.Invoke();
    }

    private void ClearSessionState(bool checkAutoFollow)
    {
        _mode = FocusMode.None;
        _nextAutoStart = default;
        _currentTask = null;
        _isPaused = false;
        _isOvertime = false;
        _overtimeNotified = false;
        _overtime = TimeSpan.Zero;
        _longFocusElapsed = TimeSpan.Zero;
        _longFocusPromptVisible = false;
        _elapsed = TimeSpan.Zero;
        _plannedDuration = TimeSpan.Zero;
        _remaining = TimeSpan.Zero;
        _isIntervalBreak = false;
        _conflictTask = null;

        RaiseAll();
        SessionEnded?.Invoke();

        if (checkAutoFollow)
            TryAutoFollow(NowProvider(), playSound: false);
    }

    private static TimeSpan ResolveCountdownDuration(TaskVM task, int? customMinutes, DateTime now)
    {
        if (customMinutes is > 0)
            return TimeSpan.FromMinutes(customMinutes.Value);

        if (task.StartTime is { } start && task.EndTime is { } end && end > start)
        {
            if (task.Due?.Date == now.Date && now.TimeOfDay >= start && now.TimeOfDay < end)
                return end - now.TimeOfDay;
            return end - start;
        }

        return TimeSpan.FromMinutes(25);
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsPaused));
        OnPropertyChanged(nameof(IsOvertime));
        OnPropertyChanged(nameof(IsLongFocusPromptVisible));
        OnPropertyChanged(nameof(LongFocusPromptText));
        OnPropertyChanged(nameof(IsAutoFollow));
        OnPropertyChanged(nameof(IsFreeMode));
        OnPropertyChanged(nameof(IsAutoInterval));
        OnPropertyChanged(nameof(IsIntervalBreak));
        OnPropertyChanged(nameof(IntervalRound));
        OnPropertyChanged(nameof(IntervalWorkMinutes));
        OnPropertyChanged(nameof(IntervalBreakMinutes));
        OnPropertyChanged(nameof(IntervalCompletedFocusCount));
        OnPropertyChanged(nameof(IntervalPersistedBreakCount));
        OnPropertyChanged(nameof(ConflictTask));
        OnPropertyChanged(nameof(HasIntervalConflict));
        OnPropertyChanged(nameof(IntervalConflictText));
        OnPropertyChanged(nameof(IsCountdown));
        OnPropertyChanged(nameof(IsStopwatch));
        OnPropertyChanged(nameof(CurrentTask));
        OnPropertyChanged(nameof(FreeDraftTitle));
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(ModeLabel));
        OnPropertyChanged(nameof(ShowProgress));
        OnPropertyChanged(nameof(CanExtend));
        OnPropertyChanged(nameof(CanComplete));
        OnPropertyChanged(nameof(PauseButtonText));
        OnPropertyChanged(nameof(PauseButtonIcon));
        OnPropertyChanged(nameof(CompleteButtonText));
        OnPropertyChanged(nameof(StopButtonText));
        OnPropertyChanged(nameof(StatusKind));
        RaiseTimeProperties();
    }

    private void RaiseTimeProperties()
    {
        OnPropertyChanged(nameof(TimeText));
        OnPropertyChanged(nameof(SubStatusText));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(TrayStatusText));
    }

    private static string FormatDuration(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        var totalHours = (int)span.TotalHours;
        return totalHours > 0
            ? $"{totalHours:00}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes:00}:{span.Seconds:00}";
    }

    private static string FmtClock(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}";

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
    }
}
