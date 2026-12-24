using DayNew.Core;

namespace DayNew.ViewModels;

public enum PageKind
{
    Overview,
    Timeline,
    Tags,
    Goals,
    Eisenhower,
    Focus,
    Deadlines,
    Future,
    Overdue
}

public sealed class NavItemVM(PageKind kind, string title, string icon, bool hasTopDivider = false) : ObservableObject
{
    private int _badgeCount;

    public PageKind Kind { get; } = kind;

    public string Title { get; } = title;

    /// <summary>Segoe MDL2 Assets 字形码。</summary>
    public string Icon { get; } = icon;

    public bool HasTopDivider { get; } = hasTopDivider;

    public int BadgeCount
    {
        get => _badgeCount;
        set
        {
            if (!Set(ref _badgeCount, value)) return;
            OnPropertyChanged(nameof(HasBadge));
        }
    }

    public bool HasBadge => _badgeCount > 0;

    public override string ToString() => HasBadge ? $"{Title} ({BadgeCount})" : Title;
}
