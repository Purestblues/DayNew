using System.Collections.ObjectModel;
using DayNew.Core;

namespace DayNew.ViewModels;

/// <summary>自动间歇模式结束后的一段专注记录草稿（支持统一填表或分段单独设置）。</summary>
public sealed class IntervalFocusItemVM : ObservableObject
{
    private string _title = "";
    private string _note = "";
    private bool _isUrgent;
    private bool _isImportant;
    private readonly List<TagPickVM> _tagPicks = new();
    private readonly GoalBindingDraft _goalDraft = new();

    public IntervalFocusItemVM(
        int index,
        AutoIntervalSegmentRecord? segment,
        IEnumerable<TagVM> allTags,
        IEnumerable<GoalVM> allGoals,
        bool canReusePrevious)
    {
        Index = index;
        Segment = segment;
        CanReusePrevious = canReusePrevious;

        foreach (var tag in allTags)
            _tagPicks.Add(new TagPickVM(tag, selected: false));

        _goalDraft.Reset(Array.Empty<GoalBindingVM>(), allGoals, GoalPicks);
    }

    public int Index { get; }

    public AutoIntervalSegmentRecord? Segment { get; }

    public bool CanReusePrevious { get; }

    public string SegmentLabel => Segment is null
        ? "全部专注段"
        : $"第 {Index + 1} 段 · 第 {Segment.Round} 轮";

    public string TimeRangeLabel => Segment is null
        ? ""
        : $"{Segment.StartedAt:MM-dd HH:mm} – {Segment.EndedAt:HH:mm}";

    public string DurationLabel
    {
        get
        {
            if (Segment is null) return "";
            var mins = Math.Max(1, (int)Math.Round((Segment.EndedAt - Segment.StartedAt).TotalMinutes));
            return $"{mins} 分钟";
        }
    }

    public string Title
    {
        get => _title;
        set => Set(ref _title, value ?? "");
    }

    public string Note
    {
        get => _note;
        set => Set(ref _note, value ?? "");
    }

    public bool IsUrgent
    {
        get => _isUrgent;
        set => Set(ref _isUrgent, value);
    }

    public bool IsImportant
    {
        get => _isImportant;
        set => Set(ref _isImportant, value);
    }

    public IReadOnlyList<TagPickVM> TagPicks => _tagPicks;

    public ObservableCollection<GoalPickVM> GoalPicks { get; } = new();

    public IReadOnlyList<GoalBindingVM> SelectedGoalBindings => _goalDraft.Bindings;

    public IEnumerable<TagVM> SelectedTags => _tagPicks.Where(p => p.IsSelected).Select(p => p.Tag);

    public bool HasSelectedGoals => _goalDraft.Bindings.Count > 0;

    public IReadOnlyList<GoalChipVM> SelectedGoalChips => _goalDraft.BuildPreviewChips();

    public void ToggleGoal(GoalPickVM pick)
    {
        if (pick.Goal is null)
            _goalDraft.ClearAll(GoalPicks);
        else
            _goalDraft.ToggleDirectGoal(pick.Goal, GoalPicks);

        OnPropertyChanged(nameof(HasSelectedGoals));
        OnPropertyChanged(nameof(SelectedGoalChips));
    }

    public void CopyFrom(IntervalFocusItemVM source)
    {
        Title = source.Title;
        Note = source.Note;
        IsUrgent = source.IsUrgent;
        IsImportant = source.IsImportant;

        var selectedTagIds = source._tagPicks
            .Where(p => p.IsSelected)
            .Select(p => p.Tag.Id)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var pick in _tagPicks)
            pick.IsSelected = selectedTagIds.Contains(pick.Tag.Id);

        _goalDraft.Bindings.Clear();
        foreach (var binding in source._goalDraft.Bindings)
            _goalDraft.Bindings.Add(new GoalBindingVM(binding.Goal, binding.Node));
        _goalDraft.SyncPickStates(GoalPicks);
        OnPropertyChanged(nameof(HasSelectedGoals));
        OnPropertyChanged(nameof(SelectedGoalChips));
    }
}

/// <summary>自动间歇模式结束时的结算弹窗状态。</summary>
public sealed class IntervalSummaryVM : ObservableObject
{
    private bool _isOpen;
    private bool _useUnifiedMode = true;
    private AutoIntervalSessionSummary? _summary;
    private IntervalFocusItemVM? _unifiedItem;

    public ObservableCollection<IntervalFocusItemVM> PerSegmentItems { get; } = new();

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    public AutoIntervalSessionSummary? Summary => _summary;

    public IntervalFocusItemVM? UnifiedItem
    {
        get => _unifiedItem;
        private set => Set(ref _unifiedItem, value);
    }

    public bool UseUnifiedMode
    {
        get => _useUnifiedMode;
        set
        {
            if (!Set(ref _useUnifiedMode, value)) return;
            OnPropertyChanged(nameof(IsPerSegmentMode));
        }
    }

    public bool IsPerSegmentMode => !_useUnifiedMode;

    public bool HasMultipleSegments => PerSegmentItems.Count >= 2;

    public bool HasFocusSegments => PerSegmentItems.Count > 0;

    public string SummaryTitle => _summary is null
        ? "自动间歇模式汇总"
        : $"已完成 {_summary.CompletedRounds} 轮自动间歇";

    public string TotalFocusText => _summary is null ? "0 分钟" : FormatSpan(_summary.TotalFocusDuration);

    public string TotalBreakText => _summary is null ? "0 分钟" : FormatSpan(_summary.TotalBreakDuration);

    public int PersistedBreakCount => _summary?.PersistedBreakCount ?? 0;

    public int FocusSegmentCount => PerSegmentItems.Count;

    public TaskVM? SwitchToConflictTask => _summary?.SwitchToConflictTask;

    public bool HasSwitchTarget => _summary?.SwitchToConflictTask is not null;

    public string SwitchTargetHint => _summary?.SwitchToConflictTask is { } t
        ? $"保存或关闭后，将自动开始专注「{t.Title}」"
        : "";

    public void Open(AutoIntervalSessionSummary summary, IReadOnlyList<TagVM> allTags, IReadOnlyList<GoalVM> allGoals)
    {
        _summary = summary;
        _useUnifiedMode = true;
        UnifiedItem = new IntervalFocusItemVM(0, segment: null, allTags, allGoals, canReusePrevious: false);
        PerSegmentItems.Clear();

        for (var i = 0; i < summary.FocusSegments.Count; i++)
        {
            var seg = summary.FocusSegments[i];
            PerSegmentItems.Add(new IntervalFocusItemVM(i, seg, allTags, allGoals, canReusePrevious: i >= 1));
        }

        IsOpen = true;
        RaiseAll();
    }

    public void Close()
    {
        IsOpen = false;
        _summary = null;
        UnifiedItem = null;
        PerSegmentItems.Clear();
        RaiseAll();
    }

    public void ReusePreviousSegment(int index)
    {
        if (index <= 0 || index >= PerSegmentItems.Count) return;
        PerSegmentItems[index].CopyFrom(PerSegmentItems[index - 1]);
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(UseUnifiedMode));
        OnPropertyChanged(nameof(IsPerSegmentMode));
        OnPropertyChanged(nameof(HasMultipleSegments));
        OnPropertyChanged(nameof(HasFocusSegments));
        OnPropertyChanged(nameof(SummaryTitle));
        OnPropertyChanged(nameof(TotalFocusText));
        OnPropertyChanged(nameof(TotalBreakText));
        OnPropertyChanged(nameof(PersistedBreakCount));
        OnPropertyChanged(nameof(FocusSegmentCount));
        OnPropertyChanged(nameof(SwitchToConflictTask));
        OnPropertyChanged(nameof(HasSwitchTarget));
        OnPropertyChanged(nameof(SwitchTargetHint));
    }

    private static string FormatSpan(TimeSpan span)
    {
        var totalMinutes = Math.Max(0, (int)Math.Round(span.TotalMinutes));
        if (totalMinutes < 60) return $"{totalMinutes} 分钟";
        var h = totalMinutes / 60;
        var m = totalMinutes % 60;
        return m == 0 ? $"{h} 小时" : $"{h} 小时 {m} 分钟";
    }
}
