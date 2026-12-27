using System.Windows.Media;
using DayNew.Core;
using DayNew.Services;

namespace DayNew.ViewModels;

public sealed class ThemePackItemVM : ObservableObject
{
    private bool _isSelected;

    public ThemePackItemVM(ThemePackDefinition def)
    {
        Id = def.Id;
        DisplayName = def.DisplayName;
        Subtitle = def.Subtitle;
        ModeBadge = def.ModeBadge;
        IsDual = def.IsDual;
        AutomationId = $"ThemePack_{def.Id}";

        var light = def.Light ?? def.Dark!;
        var dark = def.Dark ?? def.Light!;

        LightBg = ThemePalette.CreateFrozenBrush(light.Surface0);
        LightCard = ThemePalette.CreateFrozenBrush(light.Surface2);
        LightBorder = ThemePalette.CreateFrozenBrush(light.BorderSubtle);
        LightAccent = ThemePalette.CreateFrozenBrush(light.Accent);
        LightText = ThemePalette.CreateFrozenBrush(light.TextTertiary);

        DarkBg = ThemePalette.CreateFrozenBrush(dark.Surface0);
        DarkCard = ThemePalette.CreateFrozenBrush(dark.Surface2);
        DarkBorder = ThemePalette.CreateFrozenBrush(dark.BorderSubtle);
        DarkAccent = ThemePalette.CreateFrozenBrush(dark.Accent);
        DarkText = ThemePalette.CreateFrozenBrush(dark.TextTertiary);
    }

    public string Id { get; }

    public string DisplayName { get; }

    public string Subtitle { get; }

    public string ModeBadge { get; }

    public bool IsDual { get; }

    public string AutomationId { get; }

    public Brush LightBg { get; }

    public Brush LightCard { get; }

    public Brush LightBorder { get; }

    public Brush LightAccent { get; }

    public Brush LightText { get; }

    public Brush DarkBg { get; }

    public Brush DarkCard { get; }

    public Brush DarkBorder { get; }

    public Brush DarkAccent { get; }

    public Brush DarkText { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
