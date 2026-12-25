using System.Collections.ObjectModel;
using System.Windows.Media;
using DayNew.Core;

namespace DayNew.ViewModels;

/// <summary>视图页的一列 = 一天。</summary>
public sealed class TimelineDayVM : ObservableObject
{
    private Brush _gridBrush;

    public TimelineDayVM(DateTime date, Brush gridBrush)
    {
        Date = date;
        _gridBrush = gridBrush;
    }

    public DateTime Date { get; }

    /// <summary>周几，比如「周一」。</summary>
    public string DayName => Date.DayOfWeek switch
    {
        DayOfWeek.Monday => "周一",
        DayOfWeek.Tuesday => "周二",
        DayOfWeek.Wednesday => "周三",
        DayOfWeek.Thursday => "周四",
        DayOfWeek.Friday => "周五",
        DayOfWeek.Saturday => "周六",
        _ => "周日"
    };

    public string DayNumber => $"{Date.Month}/{Date.Day}";

    public bool IsToday => Date.Date == DateTime.Today;

    public Brush GridBrush
    {
        get => _gridBrush;
        set => Set(ref _gridBrush, value);
    }

    public ObservableCollection<TimelineBlockVM> Blocks { get; } = new();

    public ObservableCollection<TimelineBlockVM> VisibleBlocks { get; } = new();

    public ObservableCollection<TimelineDeadlineMarkerVM> Deadlines { get; } = new();

    public override string ToString() => $"{DayName} {DayNumber}";
}

/// <summary>时间轴背景上的工作时间段高亮条（O(1) 跟随缩放更新）。</summary>
public sealed class TimelineWorkBandVM : ObservableObject
{
    private double _top;
    private double _height;

    public TimelineWorkBandVM(int startMinutes, int endMinutes, double top, double height)
    {
        StartMinutes = startMinutes;
        EndMinutes = endMinutes;
        _top = top;
        _height = height;
    }

    public int StartMinutes { get; }
    public int EndMinutes { get; }

    public double Top
    {
        get => _top;
        set => Set(ref _top, value);
    }

    public double Height
    {
        get => _height;
        set => Set(ref _height, value);
    }
}

public enum TimelineDeadlineSourceKind
{
    Schedule,
    Goal,
    GoalNode
}

/// <summary>单条截止日期（DDL）明细，挂在某天的 TimelineDeadlineMarkerVM 下。</summary>
public sealed class TimelineDeadlineItemVM
{
    public string Title { get; init; } = "";
    public TimelineDeadlineSourceKind SourceKind { get; init; }
    public string? ScheduleId { get; init; }
    public string? GoalId { get; init; }
    public string? NodeId { get; init; }
    public DateTime DueDate { get; init; }
    public TimeSpan? DueTime { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsOverdue { get; init; }
    public Brush AccentBrush { get; init; } = Brushes.Transparent;

    public string TimeLabel => DueTime is { } t ? $"{t.Hours:00}:{t.Minutes:00}" : "全天 00:01";

    public string KindLabel => SourceKind switch
    {
        TimelineDeadlineSourceKind.Goal => "目标",
        TimelineDeadlineSourceKind.GoalNode => "子目标",
        _ => "日程"
    };

    public string DisplayLine => IsCompleted
        ? $"[已完成] {TimeLabel} · {KindLabel}：{Title}"
        : $"{TimeLabel} · {KindLabel}：{Title}";
}

/// <summary>时间轴上同一日同一位置（10 分钟窗口聚合）的 DDL 红线条目。</summary>
public sealed class TimelineDeadlineMarkerVM : ObservableObject
{
    private double _top;

    public TimelineDeadlineMarkerVM(double minutesFromMidnight, double top, IReadOnlyList<TimelineDeadlineItemVM> items)
    {
        MinutesFromMidnight = minutesFromMidnight;
        _top = top;
        Items = items;
        AllCompleted = items.All(i => i.IsCompleted);
    }

    public double MinutesFromMidnight { get; }
    public IReadOnlyList<TimelineDeadlineItemVM> Items { get; }
    public bool AllCompleted { get; }
    public int Count => Items.Count;
    public bool HasMultiple => Items.Count > 1;
    public double LineOpacity => AllCompleted ? 0.28 : 0.86;
    public double LineHeight => AllCompleted ? 1.0 : 1.5;
    public double BadgeOpacity => AllCompleted ? 0.45 : 0.96;

    public double Top
    {
        get => _top;
        set => Set(ref _top, value);
    }

    public double LabelTop => Math.Max(0, _top - 10);

    public void UpdateScale(double pxPerHour)
    {
        Top = MinutesFromMidnight / 60.0 * pxPerHour;
        OnPropertyChanged(nameof(LabelTop));
    }

    public string BadgeText
    {
        get
        {
            if (Items.Count > 1) return $"DDL ×{Items.Count}";
            var title = Items[0].Title.Trim();
            if (title.Length > 7) title = title[..7] + "…";
            return $"DDL {title}";
        }
    }

    public string TooltipText => string.Join("\n", Items.Select(i => i.DisplayLine));
}

/// <summary>时间轴上的一个块。支持连续缩放与边缘调时原地刷新。</summary>
public sealed class TimelineBlockVM : ObservableObject
{
    private double _top;
    private double _height;
    private double _left = 5;
    private double _width = 150;
    private string? _previewTimeText;

    private readonly IReadOnlyList<GoalChipVM> _compactGoalChips;
    private readonly IReadOnlyList<GoalChipVM> _fullGoalChips;
    private readonly bool _hasDistinctFullGoalChips;
    private readonly string _notePreview;
    private readonly double _titleWidth12;
    private readonly double _compactChipsWidth;
    private readonly double _fullChipsWidth;
    private readonly double _peopleLocWidth;

    private bool _isSingleLine;
    private bool _isCompact;
    private bool _isSmallBlock;
    private bool _hasInlineDots;
    private bool _canWrapTitle;
    private bool _useFullGoalChips;
    private double _chipTextMaxWidth;
    private bool _showTagsAndGoals;
    private bool _showPeopleOrLocations;
    private bool _showNote;
    private double _noteMaxHeight;
    private bool _layoutDirty;

    public TimelineBlockVM(TaskVM task, double top, double height)
    {
        Task = task;
        _top = top;
        _height = height;

        _compactGoalChips = task.CompactGoalChips;
        _fullGoalChips = task.FullGoalChips;
        _hasDistinctFullGoalChips = AreGoalChipListsDifferent(_compactGoalChips, _fullGoalChips);
        _notePreview = BuildNotePreview(task);
        _titleWidth12 = EstimateTextWidth(Title, 12);
        _compactChipsWidth = ComputeChipsWidth(task, _compactGoalChips);
        _fullChipsWidth = ComputeChipsWidth(task, _fullGoalChips);
        _peopleLocWidth = (task.HasPersons && task.HasLocations)
            ? EstimateTextWidth(task.PersonsText, 10) + 18 + EstimateTextWidth(task.LocationsText, 10) + 18
            : 0;

        UpdateLayoutState(notify: false);
    }

    public TaskVM Task { get; }

    public double Top
    {
        get => _top;
        set => Set(ref _top, value);
    }

    public double Height
    {
        get => _height;
        set
        {
            if (!Set(ref _height, value)) return;
            _layoutDirty = false;
            UpdateLayoutState(notify: true);
        }
    }

    public void SetGeometry(double top, double height, bool deferLayout = false)
    {
        Set(ref _top, top, nameof(Top));
        if (!Set(ref _height, height, nameof(Height))) return;
        if (deferLayout)
            _layoutDirty = true;
        else
            UpdateLayoutState(notify: true);
    }

    public void CommitDeferredLayout()
    {
        if (!_layoutDirty) return;
        _layoutDirty = false;
        UpdateLayoutState(notify: true);
    }

    /// <summary>重叠避让后的横坐标与宽度（同一时段多条就并排分宽度）。</summary>
    public double Left
    {
        get => _left;
        set => Set(ref _left, value);
    }

    public double Width
    {
        get => _width;
        set
        {
            if (!Set(ref _width, value)) return;
            if (!_layoutDirty) UpdateLayoutState(notify: true);
        }
    }

    public string? PreviewTimeText
    {
        get => _previewTimeText;
        set
        {
            if (Set(ref _previewTimeText, value))
                OnPropertyChanged(nameof(TimeText));
        }
    }

    public string Title => string.IsNullOrWhiteSpace(Task.Title) ? "未命名" : Task.Title;

    public string BlockToolTip
    {
        get
        {
            var lines = new List<string>(6);
            if (Task.Failed) lines.Add("状态：已失败");
            else if (Task.Done) lines.Add("状态：已完成");
            if (Task.HasGoal) lines.Add($"目标：{Task.GoalLabel}");
            if (Task.HasPersons) lines.Add($"人物：{Task.PersonsText}");
            if (Task.HasLocations) lines.Add($"地点：{Task.LocationsText}");
            if (HasNote)
            {
                var preview = NotePreview.Replace('\n', ' ');
                if (preview.Length > 120) preview = preview[..120] + "…";
                lines.Add($"备注：{preview}");
            }
            lines.Add("双击编辑");
            return string.Join("\n", lines);
        }
    }

    public bool HasMeta => Task.Tags.Count > 0 || Task.HasGoal || Task.HasPeopleOrLocations;

    public bool HasTagsOrGoals => Task.Tags.Count > 0 || Task.HasGoal;

    public bool HasNote => Task.HasNote;

    public string NotePreview => _notePreview;

    public bool CanWrapTitle => _canWrapTitle;

    public double ChipTextMaxWidth => _chipTextMaxWidth;

    public IReadOnlyList<GoalChipVM> GoalChips => _useFullGoalChips ? _fullGoalChips : _compactGoalChips;

    public bool ShowTagsAndGoals => _showTagsAndGoals;

    public bool ShowPeopleOrLocations => _showPeopleOrLocations;

    public bool ShowNote => _showNote;

    public double NoteMaxHeight => _noteMaxHeight;

    private void UpdateLayoutState(bool notify)
    {
        var isSingleLine = _height < 38;
        var isCompact = _height >= 38 && _height < 50;
        var isSmallBlock = _height < 26;
        var hasInlineDots = isSingleLine && _width >= 110 && HasMeta;
        var canWrapTitle = _height >= 72;
        var useFullGoalChips = _height >= 92;
        var chipTextMaxWidth = Math.Max(40, _width - 30);

        var showTagsGoals = false;
        var showPeopleLoc = false;
        var showNote = false;
        var noteMaxHeight = 0.0;

        if (!isSingleLine && !isCompact)
        {
            var usableWidth = Math.Max(48, _width - 18);
            var remaining = _height - 10;
            var titleHeight = (canWrapTitle && _titleWidth12 > usableWidth) ? 32.0 : 16.0;
            remaining -= titleHeight + 16;

            if (HasTagsOrGoals && remaining >= 15)
            {
                showTagsGoals = true;
                var chipsWidth = useFullGoalChips ? _fullChipsWidth : _compactChipsWidth;
                var wraps = Task.Tags.Count > 0 && Task.HasGoal && chipsWidth > usableWidth;
                remaining -= wraps ? 32 : 17;
            }

            if (Task.HasPeopleOrLocations && remaining >= 15)
            {
                showPeopleLoc = true;
                var wraps = Task.HasPersons && Task.HasLocations && _peopleLocWidth > usableWidth;
                remaining -= wraps ? 30 : 16;
            }

            if (HasNote && remaining >= 17)
            {
                showNote = true;
                var lines = Math.Max(1, (int)Math.Floor((remaining - 3) / 14.0));
                noteMaxHeight = lines * 14.0 + 1.0;
            }
        }

        SetAndNotify(ref _isSingleLine, isSingleLine, nameof(IsSingleLine), notify);
        SetAndNotify(ref _isCompact, isCompact, nameof(IsCompact), notify);
        SetAndNotify(ref _isSmallBlock, isSmallBlock, nameof(IsSmallBlock), notify);
        SetAndNotify(ref _hasInlineDots, hasInlineDots, nameof(HasInlineDots), notify);
        SetAndNotify(ref _canWrapTitle, canWrapTitle, nameof(CanWrapTitle), notify);

        if (_useFullGoalChips != useFullGoalChips)
        {
            _useFullGoalChips = useFullGoalChips;
            if (notify && _hasDistinctFullGoalChips)
                OnPropertyChanged(nameof(GoalChips));
        }

        if (Math.Abs(_chipTextMaxWidth - chipTextMaxWidth) > 0.001)
        {
            _chipTextMaxWidth = chipTextMaxWidth;
            if (notify) OnPropertyChanged(nameof(ChipTextMaxWidth));
        }

        SetAndNotify(ref _showTagsAndGoals, showTagsGoals, nameof(ShowTagsAndGoals), notify);
        SetAndNotify(ref _showPeopleOrLocations, showPeopleLoc, nameof(ShowPeopleOrLocations), notify);
        SetAndNotify(ref _showNote, showNote, nameof(ShowNote), notify);

        if (Math.Abs(_noteMaxHeight - noteMaxHeight) > 0.001)
        {
            _noteMaxHeight = noteMaxHeight;
            if (notify) OnPropertyChanged(nameof(NoteMaxHeight));
        }
    }

    private void SetAndNotify(ref bool field, bool value, string propertyName, bool notify)
    {
        if (field == value) return;
        field = value;
        if (notify) OnPropertyChanged(propertyName);
    }

    private static bool AreGoalChipListsDifferent(IReadOnlyList<GoalChipVM> a, IReadOnlyList<GoalChipVM> b)
    {
        if (a.Count != b.Count) return true;
        for (var i = 0; i < a.Count; i++)
        {
            if (a[i].IsRoot != b[i].IsRoot || !string.Equals(a[i].DisplayText, b[i].DisplayText, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static string BuildNotePreview(TaskVM task)
    {
        if (!task.HasNote) return "";
        const int previewLimit = 4096;
        var text = task.Note.Trim();
        if (text.Length > previewLimit)
        {
            var end = char.IsHighSurrogate(text[previewLimit - 1]) ? previewLimit - 1 : previewLimit;
            text = text[..end] + "…";
        }
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        while (normalized.Contains("\n\n", StringComparison.Ordinal))
            normalized = normalized.Replace("\n\n", "\n", StringComparison.Ordinal);
        return normalized;
    }

    private static double ComputeChipsWidth(TaskVM task, IReadOnlyList<GoalChipVM> goalChips)
    {
        if (task.Tags.Count == 0 || !task.HasGoal) return 0;

        double width = 0;
        for (var i = 0; i < task.Tags.Count; i++)
            width += EstimateTextWidth(task.Tags[i].Name, 10) + 14;
        for (var i = 0; i < goalChips.Count; i++)
            width += EstimateTextWidth(goalChips[i].DisplayText, 10) + (goalChips[i].IsRoot ? 14 : 8);
        return width;
    }

    private static double EstimateTextWidth(string text, double fontSize)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        double width = 0;
        foreach (var ch in text)
            width += ch <= 0x7F ? fontSize * 0.55 : fontSize;
        return width;
    }

    /// <summary>单行矮块且宽度够时，仅展示小色点，避免裁切文字。</summary>
    public bool HasInlineDots => _hasInlineDots;

    /// <summary>太矮放不下两行时（如 1 时缩放下的 15–45 分钟）改成单行并排，绝不纵向裁切。</summary>
    public bool IsSingleLine => _isSingleLine;

    /// <summary>略紧凑的两行块（38–50px）收紧上下边距与字号。</summary>
    public bool IsCompact => _isCompact;

    /// <summary>极矮块收窄上下边缘拖拽热区，给中间留出移动/双击区域。</summary>
    public bool IsSmallBlock => _isSmallBlock;

    public bool Done => Task.Done;

    public bool Failed => Task.Failed;

    public bool IsEnded => Task.IsEnded;

    public string TimeText => _previewTimeText ?? Task.TimeLabel;

    public override string ToString() => $"{Title} {TimeText}".Trim();
}

/// <summary>左侧刻度（整点或细分刻度）。</summary>
public sealed class TimelineHourVM : ObservableObject
{
    private double _top;
    private bool _isCoveredByNow;

    public int Minutes { get; private set; } = -1;

    public string Text { get; private set; } = "";

    public bool IsHour => Minutes % 60 == 0;

    internal void Position(int minutes, double top)
    {
        Top = top;
        if (minutes == Minutes) return;
        var wasHour = IsHour;
        Minutes = minutes;
        Text = $"{minutes / 60:00}:{minutes % 60:00}";
        OnPropertyChanged(nameof(Text));
        if (wasHour != IsHour) OnPropertyChanged(nameof(IsHour));
    }

    public double Top
    {
        get => _top;
        set => Set(ref _top, value);
    }

    public bool IsCoveredByNow
    {
        get => _isCoveredByNow;
        set => Set(ref _isCoveredByNow, value);
    }

    public override string ToString() => Text;
}

/// <summary>设置页中编辑单段工作时间的轻量行 VM。</summary>
public sealed class WorkHourSegmentEditVM : ObservableObject
{
    private string _start;
    private string _end;
    private bool _hasError;

    public WorkHourSegmentEditVM(string start, string end)
    {
        _start = start;
        _end = end;
    }

    public string Start
    {
        get => _start;
        set => Set(ref _start, value);
    }

    public string End
    {
        get => _end;
        set => Set(ref _end, value);
    }

    public bool HasError
    {
        get => _hasError;
        set => Set(ref _hasError, value);
    }
}

/// <summary>缩放档位按钮。</summary>
public sealed class ZoomOptionVM : ObservableObject
{
    private bool _isCurrent;

    public ZoomOptionVM(int index, string label)
    {
        Index = index;
        Label = label;
    }

    public int Index { get; }

    public string Label { get; }

    public bool IsCurrent
    {
        get => _isCurrent;
        set => Set(ref _isCurrent, value);
    }

    public override string ToString() => Label;
}
