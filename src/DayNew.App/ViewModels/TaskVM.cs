using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Media;
using DayNew.Core;

namespace DayNew.ViewModels;

public sealed class TaskVM : ObservableObject
{
    /// <summary>稳定标识。现在只用来落盘，以后同步/合并靠它认“同一条”。</summary>
    public string Id
    {
        get => _id;
        set { if (!string.IsNullOrWhiteSpace(value)) _id = value; }
    }

    private string _id = Guid.NewGuid().ToString("N")[..10];

    /// <summary>混合逻辑时钟与字段级时间戳（仅同步使用，UI 不展示）。</summary>
    public string Hlc { get; set; } = "";
    public Dictionary<string, string> FieldHlcs { get; set; } = new(StringComparer.Ordinal);

    private string _title = "";
    private string _note = "";
    private bool _done;
    private bool _failed;
    private bool _isExpanded;
    private DateTime? _due;
    private TimeSpan? _dueTime;
    private string _remind = "";
    private string _repeat = "";
    private bool _isUrgent;
    private bool _isImportant;
    private TimeSpan? _startTime;
    private TimeSpan? _endTime;
    private bool _suppressBindingEvents;

    public TaskVM()
    {
        Tags.CollectionChanged += OnTagsChanged;
        Persons.CollectionChanged += OnPersonsChanged;
        Locations.CollectionChanged += OnLocationsChanged;
        GoalBindings.CollectionChanged += OnGoalBindingsChanged;
    }

    public string Title
    {
        get => _title;
        set { if (Set(ref _title, value)) RaiseMeta(); }
    }

    public string Note
    {
        get => _note;
        set
        {
            if (Set(ref _note, value))
                OnPropertyChanged(nameof(HasNote));
        }
    }

    public bool HasNote => !string.IsNullOrWhiteSpace(_note);

    public bool Done
    {
        get => _done;
        set
        {
            if (Set(ref _done, value))
            {
                if (value && _failed)
                {
                    _failed = false;
                    OnPropertyChanged(nameof(Failed));
                }
                OnPropertyChanged(nameof(IsEnded));
                RaiseMeta();
                RaiseTagThemeChanged();
            }
        }
    }

    public bool Failed
    {
        get => _failed;
        set
        {
            if (Set(ref _failed, value))
            {
                if (value && _done)
                {
                    _done = false;
                    OnPropertyChanged(nameof(Done));
                }
                OnPropertyChanged(nameof(IsEnded));
                RaiseMeta();
                RaiseTagThemeChanged();
            }
        }
    }

    /// <summary>已完成或已失败，均视为不再待办。</summary>
    public bool IsEnded => _done || _failed;

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>为空 = 「某天」档。档位本身不存字段，由它和今天的关系算出来。</summary>
    public DateTime? Due
    {
        get => _due;
        set
        {
            var normalized = value?.Date;
            var changed = Set(ref _due, normalized);
            if (normalized is null && _dueTime is not null)
            {
                _dueTime = null;
                OnPropertyChanged(nameof(DueTime));
                OnPropertyChanged(nameof(HasDueTime));
                OnPropertyChanged(nameof(DueTimeLabel));
                changed = true;
            }
            if (changed) RaiseMeta();
        }
    }

    /// <summary>可选截止具体时间点（HH:mm）；清除日期时自动置空。</summary>
    public TimeSpan? DueTime
    {
        get => _dueTime;
        set
        {
            if (!Set(ref _dueTime, value)) return;
            OnPropertyChanged(nameof(HasDueTime));
            OnPropertyChanged(nameof(DueTimeLabel));
            RaiseMeta();
        }
    }

    public bool HasDueTime => Due.HasValue && DueTime.HasValue;

    public string DueTimeLabel => HasDueTime ? $"{DeadlineRules.FormatClock(DueTime!.Value)} 截止" : "";

    public bool IsOverdue => !IsEnded && DeadlineRules.IsOverdue(Due, DueTime);

    /// <summary>相对起止时刻的提醒节点组合（逗号分隔），空 = 不提醒。</summary>
    public string Remind
    {
        get => _remind;
        set
        {
            var normalized = RemindRules.Normalize(value);
            if (Set(ref _remind, normalized)) RaiseMeta();
        }
    }

    /// <summary>基础重复规则：每天 / 每周 / 每月（空字符串 = 不重复）。</summary>
    public string Repeat
    {
        get => _repeat;
        set { if (Set(ref _repeat, value)) { RaiseMeta(); OnPropertyChanged(nameof(RepeatLabel)); } }
    }

    /// <summary>支持跨总目标、多子目标绑定。</summary>
    public ObservableCollection<GoalBindingVM> GoalBindings { get; } = new();

    /// <summary>兼容旧单目标访问：读写第一条关联的总目标。</summary>
    public GoalVM? Goal
    {
        get => GoalBindings.FirstOrDefault()?.Goal;
        set
        {
            if (value is null)
            {
                if (GoalBindings.Count == 0) return;
                SetGoalBindings(Array.Empty<GoalBindingVM>());
                return;
            }

            if (GoalBindings.Count == 1 && ReferenceEquals(GoalBindings[0].Goal, value) && GoalBindings[0].Node is null)
                return;

            SetGoalBindings(new[] { new GoalBindingVM(value, null) });
        }
    }

    public bool HasGoal => GoalBindings.Count > 0;

    public Brush PrimaryGoalColor => GoalBindings.FirstOrDefault()?.Goal.Color ?? Brushes.Transparent;

    public IReadOnlyList<GoalVM> DistinctGoals => GoalBindings.Select(b => b.Goal).Distinct().ToList();

    public string GoalLabel
    {
        get
        {
            if (GoalBindings.Count == 0) return "无目标";
            return string.Join(" · ", FullGoalChips.Select(c => c.FullText));
        }
    }

    public IReadOnlyList<GoalChipVM> CompactGoalChips => BuildGoalChips(GoalBindings, compact: true);

    public IReadOnlyList<GoalChipVM> FullGoalChips => BuildGoalChips(GoalBindings, compact: false);

    public void SetGoalBindings(IEnumerable<GoalBindingVM> bindings)
    {
        _suppressBindingEvents = true;
        try
        {
            GoalBindings.Clear();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var b in bindings)
            {
                if (seen.Add(b.TargetKey))
                    GoalBindings.Add(b);
            }
        }
        finally
        {
            _suppressBindingEvents = false;
        }

        NotifyGoalDisplayChanged();
    }

    public bool HasGoalRef(GoalVM goal) => GoalBindings.Any(b => ReferenceEquals(b.Goal, goal));

    public bool HasGoalSubtreeRef(GoalVM goal, HashSet<string> subtreeIds)
    {
        foreach (var b in GoalBindings)
        {
            if (!ReferenceEquals(b.Goal, goal)) continue;
            var id = b.Node?.Id ?? GoalNodeVM.RootId;
            if (subtreeIds.Contains(id)) return true;
        }

        return false;
    }

    public void NotifyGoalDisplayChanged()
    {
        OnPropertyChanged(nameof(Goal));
        OnPropertyChanged(nameof(HasGoal));
        OnPropertyChanged(nameof(PrimaryGoalColor));
        OnPropertyChanged(nameof(DistinctGoals));
        OnPropertyChanged(nameof(GoalLabel));
        OnPropertyChanged(nameof(CompactGoalChips));
        OnPropertyChanged(nameof(FullGoalChips));
        RaiseMeta();
    }

    /// <summary>
    /// 按两层（总目标 + 直属子目标）构造显示胶囊：
    /// 空间受限（compact=true）时：直属子目标最多 2 个；整体目标块 >= 3 个时最多 3 个且超 6 字头尾保留中间省略；
    /// 空间充足（compact=false）时：全部完整展示。
    /// </summary>
    public static IReadOnlyList<GoalChipVM> BuildGoalChips(IEnumerable<GoalBindingVM> rawBindings, bool compact)
    {
        var bindings = rawBindings.ToList();
        if (bindings.Count == 0) return Array.Empty<GoalChipVM>();

        var distinctRoots = new List<GoalVM>();
        var seenRoots = new HashSet<GoalVM>();
        var distinctDirects = new List<GoalBindingVM>();
        var seenDirectNodes = new HashSet<GoalNodeVM>();

        foreach (var b in bindings)
        {
            if (seenRoots.Add(b.Goal)) distinctRoots.Add(b.Goal);
            if (b.Node is not null && seenDirectNodes.Add(b.Node)) distinctDirects.Add(b);
        }

        if (!compact)
        {
            var full = new List<GoalChipVM>(distinctRoots.Count + distinctDirects.Count);
            foreach (var root in distinctRoots)
            {
                full.Add(new GoalChipVM
                {
                    Color = root.Color,
                    FullText = root.Title,
                    DisplayText = root.Title,
                    IsRoot = true,
                    ToolTipText = $"总目标：{root.Title}"
                });

                foreach (var d in distinctDirects)
                {
                    if (!ReferenceEquals(d.Goal, root)) continue;
                    full.Add(new GoalChipVM
                    {
                        Color = root.Color,
                        FullText = d.Node!.DisplayTitle,
                        DisplayText = d.Node!.DisplayTitle,
                        IsRoot = false,
                        ToolTipText = $"{root.Title} › {d.Node.DisplayTitle}"
                    });
                }
            }
            return full;
        }

        var totalUncapped = distinctRoots.Count + distinctDirects.Count;
        var pickedDirects = distinctDirects.Count > 1
            ? distinctDirects.Take(2).ToList()
            : distinctDirects;

        var maxRoots = Math.Max(0, 3 - pickedDirects.Count);
        var orderedRoots = pickedDirects
            .Select(d => d.Goal)
            .Concat(distinctRoots)
            .Distinct()
            .Take(maxRoots)
            .ToList();

        var isCrowded = totalUncapped >= 3 || (orderedRoots.Count + pickedDirects.Count) >= 3;
        string Format(string title) => isCrowded ? GoalChipVM.TruncateMiddle(title, 6) : title;

        var result = new List<GoalChipVM>(3);
        var emittedDirects = new HashSet<GoalNodeVM>();

        foreach (var root in orderedRoots)
        {
            result.Add(new GoalChipVM
            {
                Color = root.Color,
                FullText = root.Title,
                DisplayText = Format(root.Title),
                IsRoot = true,
                ToolTipText = $"总目标：{root.Title}"
            });

            foreach (var d in pickedDirects)
            {
                if (!ReferenceEquals(d.Goal, root)) continue;
                emittedDirects.Add(d.Node!);
                result.Add(new GoalChipVM
                {
                    Color = root.Color,
                    FullText = d.Node!.DisplayTitle,
                    DisplayText = Format(d.Node!.DisplayTitle),
                    IsRoot = false,
                    ToolTipText = $"{root.Title} › {d.Node.DisplayTitle}"
                });
            }
        }

        foreach (var d in pickedDirects)
        {
            if (emittedDirects.Contains(d.Node!)) continue;
            result.Add(new GoalChipVM
            {
                Color = d.Goal.Color,
                FullText = d.Node!.DisplayTitle,
                DisplayText = Format(d.Node!.DisplayTitle),
                IsRoot = false,
                ToolTipText = $"{d.Goal.Title} › {d.Node.DisplayTitle}"
            });
        }

        return result;
    }

    /// <summary>可选。填了就能落到视图页的时间轴上；只用时刻，日期由 Due 决定。</summary>
    public TimeSpan? StartTime
    {
        get => _startTime;
        set
        {
            if (!Set(ref _startTime, value)) return;
            OnPropertyChanged(nameof(HasTime));
            OnPropertyChanged(nameof(TimeLabel));
            RaiseMeta();
        }
    }

    public TimeSpan? EndTime
    {
        get => _endTime;
        set
        {
            if (!Set(ref _endTime, value)) return;
            OnPropertyChanged(nameof(HasTime));
            OnPropertyChanged(nameof(TimeLabel));
            RaiseMeta();
        }
    }

    public bool HasTime => StartTime is not null && EndTime is not null;

    public string TimeLabel => HasTime
        ? $"{Fmt(StartTime!.Value)}–{Fmt(EndTime!.Value)}"
        : "";

    private static string Fmt(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}";

    /// <summary>艾森豪威尔的两个轴——手动标，不从日期/目标推导。</summary>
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

    public int Order { get; set; }

    public ObservableCollection<TagVM> Tags { get; } = new();

    public ObservableCollection<PersonVM> Persons { get; } = new();

    public ObservableCollection<LocationVM> Locations { get; } = new();

    public bool HasPersons => Persons.Count > 0;

    public bool HasLocations => Locations.Count > 0;

    public bool HasTagThemeColor => TryGetPrimaryTagColor(out _);

    public bool HasActiveTagTheme => !IsEnded && HasTagThemeColor;

    public Brush ThemeAccentBrush => CreateFrozenTagBrush(255);

    /// <summary>约 16% 透明度的标签主题底色，与安卓端时间轴卡片保持一致。</summary>
    public Brush ThemeBackgroundBrush => CreateFrozenTagBrush(41);

    /// <summary>约 72% 透明度的标签主题边框色，与安卓端时间轴卡片保持一致。</summary>
    public Brush ThemeBorderBrush => CreateFrozenTagBrush(184);

    private bool TryGetPrimaryTagColor(out Color color)
    {
        if (Tags.FirstOrDefault()?.Color is SolidColorBrush sb && sb.Color.A > 0)
        {
            color = sb.Color;
            return true;
        }

        color = default;
        return false;
    }

    private Brush CreateFrozenTagBrush(byte alpha)
    {
        if (!TryGetPrimaryTagColor(out var c)) return Brushes.Transparent;
        var brush = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }

    private void RaiseTagThemeChanged()
    {
        OnPropertyChanged(nameof(HasTagThemeColor));
        OnPropertyChanged(nameof(HasActiveTagTheme));
        OnPropertyChanged(nameof(ThemeAccentBrush));
        OnPropertyChanged(nameof(ThemeBackgroundBrush));
        OnPropertyChanged(nameof(ThemeBorderBrush));
    }

    public bool HasPeopleOrLocations => Persons.Count > 0 || Locations.Count > 0;

    public string PersonsText => Persons.Count == 0 ? "" : string.Join(" · ", Persons.Select(p => p.Name));

    public string LocationsText => Locations.Count == 0 ? "" : string.Join(" · ", Locations.Select(l => l.Name));

    public string RepeatLabel => Repeat switch
    {
        "" => "不重复",
        _ => Repeat
    };

    public bool HasRemind => RemindRules.HasAny(_remind);

    public bool CanRemind => Due.HasValue;

    public bool CanShortRemind => HasTime || HasDueTime;

    public bool IsDateOnlyRemind => Due.HasValue && !HasTime && !HasDueTime;

    public bool IsDeadlineOnlyRemind => !HasTime && HasDueTime;

    public bool ShowRemindBell => RemindRules.HasEffectiveNode(_remind, Due.HasValue, HasTime, HasDueTime);

    public string RemindEndChipText => IsDateOnlyRemind ? "截止日09:00" : (IsDeadlineOnlyRemind ? "截止时" : "结束时");

    public string RemindEndShortText => IsDateOnlyRemind ? "09:00" : (IsDeadlineOnlyRemind ? "截止" : "结束");

    public bool IsRemindNone => !HasRemind;

    public bool IsRemindPre7d => RemindRules.HasNode(_remind, RemindRules.Pre7d);

    public bool IsRemindPre3d => RemindRules.HasNode(_remind, RemindRules.Pre3d);

    public bool IsRemindPre1d => RemindRules.HasNode(_remind, RemindRules.Pre1d);

    public bool IsRemindPre15 => RemindRules.HasNode(_remind, RemindRules.Pre15);

    public bool IsRemindPre5 => RemindRules.HasNode(_remind, RemindRules.Pre5);

    public bool IsRemindStart => RemindRules.HasNode(_remind, RemindRules.Start);

    public bool IsRemindEnd => RemindRules.HasNode(_remind, RemindRules.End);

    public string RemindLabel => RemindRules.FormatLabel(_remind, IsDeadlineOnlyRemind, IsDateOnlyRemind);

    public string RemindTooltip => RemindRules.FormatTooltip(_remind, HasTime, HasDueTime, Due.HasValue);

    public bool HasTimeHighlight => HasTime || HasDueTime;

    public string TimeHighlightText
    {
        get
        {
            if (HasTime && HasDueTime) return $"{TimeLabel} · {DueTimeLabel}";
            if (HasTime) return TimeLabel;
            if (HasDueTime) return DueTimeLabel;
            return "";
        }
    }

    public string SecondaryMetaText
    {
        get
        {
            var parts = new List<string>(3);
            var date = DateLabel();
            if (date.Length > 0) parts.Add(date);
            if (!string.IsNullOrEmpty(Repeat)) parts.Add(Repeat);
            if (Tags.Count > 0) parts.Add(string.Join(" · ", Tags.Select(t => t.Name)));
            return string.Join(" · ", parts);
        }
    }

    public bool HasSecondaryMeta => !string.IsNullOrEmpty(SecondaryMetaText);

    public string MetaText
    {
        get
        {
            var parts = new List<string>(5);
            if (HasTime) parts.Add(TimeLabel);
            if (HasDueTime) parts.Add(DueTimeLabel);
            var date = DateLabel();
            if (date.Length > 0) parts.Add(date);
            if (!string.IsNullOrEmpty(Repeat)) parts.Add(Repeat);
            if (Tags.Count > 0) parts.Add(string.Join(" · ", Tags.Select(t => t.Name)));
            return string.Join("  ·  ", parts);
        }
    }

    /// <summary>日期尽量用相对词，少占位置；今天/明天由档位本身表达，不再重复写。</summary>
    private string DateLabel()
    {
        if (Due is not { } due) return "不定日期";

        var today = DateTime.Today;
        var diff = (due.Date - today).Days;

        return diff switch
        {
            0 or 1 => "",
            -1 => "昨天",
            -2 => "前天",
            < -2 => due.ToString("M月d日"),
            <= 6 => "周" + "日一二三四五六"[(int)due.DayOfWeek],
            _ => due.ToString("M月d日")
        };
    }

    private void OnTagsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (TagVM tag in e.OldItems) tag.PropertyChanged -= OnTagPropertyChanged;

        if (e.NewItems is not null)
            foreach (TagVM tag in e.NewItems) tag.PropertyChanged += OnTagPropertyChanged;

        RaiseMeta();
        RaiseTagThemeChanged();
    }

    private void OnPersonsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (PersonVM person in e.OldItems) person.PropertyChanged -= OnPersonPropertyChanged;

        if (e.NewItems is not null)
            foreach (PersonVM person in e.NewItems) person.PropertyChanged += OnPersonPropertyChanged;

        RaiseMeta();
    }

    private void OnLocationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (LocationVM location in e.OldItems) location.PropertyChanged -= OnLocationPropertyChanged;

        if (e.NewItems is not null)
            foreach (LocationVM location in e.NewItems) location.PropertyChanged += OnLocationPropertyChanged;

        RaiseMeta();
    }

    private void OnGoalBindingsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_suppressBindingEvents) return;
        NotifyGoalDisplayChanged();
    }

    /// <summary>标签改名不需要遍历任务：日程里存的是引用，监听到就够了。</summary>
    private void OnTagPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TagVM.Name)) RaiseMeta();
        if (e.PropertyName is nameof(TagVM.Color) or nameof(TagVM.ColorHex)) RaiseTagThemeChanged();
    }

    private void OnPersonPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PersonVM.Name)) RaiseMeta();
    }

    private void OnLocationPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LocationVM.Name)) RaiseMeta();
    }

    private void RaiseMeta()
    {
        OnPropertyChanged(nameof(MetaText));
        OnPropertyChanged(nameof(HasTimeHighlight));
        OnPropertyChanged(nameof(TimeHighlightText));
        OnPropertyChanged(nameof(SecondaryMetaText));
        OnPropertyChanged(nameof(HasSecondaryMeta));
        OnPropertyChanged(nameof(HasDueTime));
        OnPropertyChanged(nameof(DueTimeLabel));
        OnPropertyChanged(nameof(IsOverdue));
        OnPropertyChanged(nameof(CanRemind));
        OnPropertyChanged(nameof(CanShortRemind));
        OnPropertyChanged(nameof(IsDateOnlyRemind));
        OnPropertyChanged(nameof(IsDeadlineOnlyRemind));
        OnPropertyChanged(nameof(RemindEndChipText));
        OnPropertyChanged(nameof(RemindEndShortText));
        OnPropertyChanged(nameof(HasPersons));
        OnPropertyChanged(nameof(HasLocations));
        OnPropertyChanged(nameof(HasPeopleOrLocations));
        OnPropertyChanged(nameof(PersonsText));
        OnPropertyChanged(nameof(LocationsText));
        OnPropertyChanged(nameof(RepeatLabel));
        RaiseRemindProperties();
    }

    private void RaiseRemindProperties()
    {
        OnPropertyChanged(nameof(HasRemind));
        OnPropertyChanged(nameof(ShowRemindBell));
        OnPropertyChanged(nameof(IsRemindNone));
        OnPropertyChanged(nameof(IsRemindPre7d));
        OnPropertyChanged(nameof(IsRemindPre3d));
        OnPropertyChanged(nameof(IsRemindPre1d));
        OnPropertyChanged(nameof(IsRemindPre15));
        OnPropertyChanged(nameof(IsRemindPre5));
        OnPropertyChanged(nameof(IsRemindStart));
        OnPropertyChanged(nameof(IsRemindEnd));
        OnPropertyChanged(nameof(RemindLabel));
        OnPropertyChanged(nameof(RemindTooltip));
    }

    public override string ToString() => string.IsNullOrWhiteSpace(Title) ? "未命名" : Title;
}
