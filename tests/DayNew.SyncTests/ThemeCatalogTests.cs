using System.Windows.Media;
using DayNew.Services;
using Xunit;

namespace DayNew.SyncTests;

public class ThemeCatalogTests
{
    [Fact]
    public void AllThemesHaveUniqueIdsAndExpectedPolarityCounts()
    {
        var all = ThemeCatalog.All;
        Assert.Equal(7, all.Count);
        Assert.Equal(7, all.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(4, all.Count(p => p.ModeSupport == ThemeModeSupport.Dual));
        Assert.Equal(2, all.Count(p => p.ModeSupport == ThemeModeSupport.LightOnly));
        Assert.Equal(1, all.Count(p => p.ModeSupport == ThemeModeSupport.DarkOnly));
    }

    [Fact]
    public void EveryThemePaletteProducesAll28FrozenBrushes()
    {
        foreach (var pack in ThemeCatalog.All)
        {
            if (pack.Light is not null)
                AssertPaletteComplete(pack.Id + " (Light)", pack.Light);
            if (pack.Dark is not null)
                AssertPaletteComplete(pack.Id + " (Dark)", pack.Dark);
        }
    }

    [Fact]
    public void SingleModeThemesLockPolarityRegardlessOfModeOrSystem()
    {
        var warmPaper = ThemeCatalog.FindById("warm-paper");
        var terracotta = ThemeCatalog.FindById("terracotta");
        var obsidian = ThemeCatalog.FindById("obsidian-graphite");

        Assert.False(warmPaper.ResolveDark(ThemeModeKind.Dark, systemPrefersDark: true));
        Assert.False(warmPaper.ResolveDark(ThemeModeKind.System, systemPrefersDark: true));
        Assert.False(terracotta.ResolveDark(ThemeModeKind.Dark, systemPrefersDark: true));
        Assert.False(terracotta.ResolveDark(ThemeModeKind.System, systemPrefersDark: true));

        Assert.True(obsidian.ResolveDark(ThemeModeKind.Light, systemPrefersDark: false));
        Assert.True(obsidian.ResolveDark(ThemeModeKind.System, systemPrefersDark: false));
    }

    [Fact]
    public void ToggleManualOnSingleModeThemeReturnsToLastDualThemeWithFlippedPolarity()
    {
        var prevPack = ThemeService.CurrentPack.Id;
        var prevMode = ThemeService.Mode;
        var prevDual = ThemeService.LastDualPackId;

        try
        {
            ThemeService.ApplyTheme("sage-mist", ThemeModeKind.Dark, settings: null, save: false);
            Assert.Equal("sage-mist", ThemeService.LastDualPackId);
            Assert.True(ThemeService.IsDark);

            ThemeService.ApplyPack("obsidian-graphite", settings: null, save: false);
            Assert.False(ThemeService.CanChangeLightDark);
            Assert.True(ThemeService.IsDark);
            Assert.Equal("sage-mist", ThemeService.LastDualPackId);

            var switchedFromDark = ThemeService.ToggleManualWithNotice(settings: null, save: false);
            Assert.True(switchedFromDark);
            Assert.Equal("sage-mist", ThemeService.CurrentPack.Id);
            Assert.Equal(ThemeModeKind.Light, ThemeService.Mode);
            Assert.False(ThemeService.IsDark);

            ThemeService.ApplyPack("wisteria", settings: null, save: false);
            ThemeService.ApplyPack("warm-paper", settings: null, save: false);
            Assert.False(ThemeService.CanChangeLightDark);
            Assert.False(ThemeService.IsDark);
            Assert.Equal("wisteria", ThemeService.LastDualPackId);

            var switchedFromLight = ThemeService.ToggleManualWithNotice(settings: null, save: false);
            Assert.True(switchedFromLight);
            Assert.Equal("wisteria", ThemeService.CurrentPack.Id);
            Assert.Equal(ThemeModeKind.Dark, ThemeService.Mode);
            Assert.True(ThemeService.IsDark);
        }
        finally
        {
            ThemeService.ApplyTheme(prevDual, prevMode, settings: null, save: false);
            ThemeService.ApplyPack(prevPack, settings: null, save: false);
        }
    }

    [Fact]
    public void ThemeChangedFiresEvenOnSamePolarityPackSwitch()
    {
        var prevPack = ThemeService.CurrentPack.Id;
        var prevMode = ThemeService.Mode;
        var events = 0;
        void Handler(bool _) => events++;

        ThemeService.ThemeChanged += Handler;
        try
        {
            ThemeService.ApplyTheme("nord-frost", ThemeModeKind.Light, settings: null, save: false);
            Assert.Equal(1, events);
            Assert.False(ThemeService.IsDark);

            ThemeService.ApplyPack("warm-paper", settings: null, save: false);
            Assert.Equal(2, events);
            Assert.False(ThemeService.IsDark);
        }
        finally
        {
            ThemeService.ThemeChanged -= Handler;
            ThemeService.ApplyTheme(prevPack, prevMode, settings: null, save: false);
        }
    }

    private static void AssertPaletteComplete(string label, ThemePalette palette)
    {
        var dict = palette.ToResourceDictionary();
        Assert.Equal(ThemePalette.RequiredKeys.Count, dict.Count);
        foreach (var key in ThemePalette.RequiredKeys)
        {
            Assert.True(dict.Contains(key), $"{label} 缺少资源键 {key}");
            var brush = Assert.IsType<SolidColorBrush>(dict[key]);
            Assert.True(brush.IsFrozen, $"{label} 的 {key} 画刷未冻结");
        }
    }
}
