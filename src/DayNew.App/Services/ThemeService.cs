using System.Windows;
using Microsoft.Win32;

namespace DayNew.Services;

public enum ThemeModeKind
{
    System,
    Light,
    Dark
}

public static class ThemeService
{
    private static bool _listeningSystemEvents;

    public static ThemeModeKind Mode { get; private set; } = ThemeModeKind.System;

    public static ThemePackDefinition CurrentPack { get; private set; } = ThemeCatalog.Default;

    public static string LastDualPackId { get; private set; } = ThemeCatalog.DefaultId;

    public static bool CanChangeLightDark => CurrentPack.IsDual;

    public static bool IsDark { get; private set; } = true;

    public static event Action<bool>? ThemeChanged;

    public static ThemeModeKind ParseMode(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        "light" => ThemeModeKind.Light,
        "dark" => ThemeModeKind.Dark,
        _ => ThemeModeKind.System
    };

    public static string FormatMode(ThemeModeKind mode) => mode switch
    {
        ThemeModeKind.Light => "light",
        ThemeModeKind.Dark => "dark",
        _ => "system"
    };

    public static void Initialize(AppSettings settings)
    {
        EnsureSystemListener();
        LastDualPackId = ThemeCatalog.NormalizeDualId(settings.LastDualThemePack);
        var pack = ThemeCatalog.FindById(settings.ThemePack);
        if (pack.IsDual) LastDualPackId = pack.Id;
        ApplyTheme(pack.Id, ParseMode(settings.ThemeMode), settings, save: false);
    }

    public static void ApplyInitial()
    {
        EnsureSystemListener();
        ApplyTheme(ThemeCatalog.DefaultId, ThemeModeKind.System, settings: null, save: false);
    }

    public static void ApplyTheme(string packId, ThemeModeKind mode, AppSettings? settings = null, bool save = true)
    {
        var pack = ThemeCatalog.FindById(packId);
        CurrentPack = pack;
        Mode = mode;
        if (pack.IsDual)
            LastDualPackId = pack.Id;

        if (settings is not null)
        {
            var dirty = false;
            var formattedMode = FormatMode(mode);
            if (!string.Equals(settings.ThemeMode, formattedMode, StringComparison.OrdinalIgnoreCase))
            {
                settings.ThemeMode = formattedMode;
                dirty = true;
            }
            if (!string.Equals(settings.ThemePack, pack.Id, StringComparison.OrdinalIgnoreCase))
            {
                settings.ThemePack = pack.Id;
                dirty = true;
            }
            if (!string.Equals(settings.LastDualThemePack, LastDualPackId, StringComparison.OrdinalIgnoreCase))
            {
                settings.LastDualThemePack = LastDualPackId;
                dirty = true;
            }
            if (save && dirty)
                settings.Save();
            else if (save)
                settings.Save();
        }

        var targetDark = pack.ResolveDark(mode, ReadSystemPrefersDark());
        Apply(pack, targetDark);
        ThemeChanged?.Invoke(IsDark);
    }

    public static void ApplyPack(string packId, AppSettings? settings = null, bool save = true)
        => ApplyTheme(packId, Mode, settings, save);

    public static void ApplyMode(ThemeModeKind mode, AppSettings? settings = null, bool save = true)
        => ApplyTheme(CurrentPack.Id, mode, settings, save);

    public static void Toggle() => ToggleManualWithNotice(settings: null, save: false);

    public static void ToggleManual(AppSettings settings) => ToggleManualWithNotice(settings, save: true);

    /// <summary>
    /// 切换明暗；若当前处于单态主题，则自动切回最近使用的双态主题并翻转其明暗状态。
    /// 返回 true 表示触发了回退至双态主题。
    /// </summary>
    public static bool ToggleManualWithNotice(AppSettings? settings = null, bool save = true)
    {
        var targetDark = !IsDark;
        var targetMode = targetDark ? ThemeModeKind.Dark : ThemeModeKind.Light;
        if (!CurrentPack.IsDual)
        {
            var fallbackId = ThemeCatalog.NormalizeDualId(settings?.LastDualThemePack ?? LastDualPackId);
            ApplyTheme(fallbackId, targetMode, settings, save);
            return true;
        }

        ApplyTheme(CurrentPack.Id, targetMode, settings, save);
        return false;
    }

    public static void HandleSystemThemeChanged()
    {
        if (Mode != ThemeModeKind.System || !CurrentPack.IsDual) return;

        void ApplyIfChanged()
        {
            if (Mode != ThemeModeKind.System || !CurrentPack.IsDual) return;
            var nextDark = ReadSystemPrefersDark();
            if (nextDark == IsDark) return;
            Apply(CurrentPack, nextDark);
            ThemeChanged?.Invoke(IsDark);
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(ApplyIfChanged);
        else
            ApplyIfChanged();
    }

    public static void Shutdown()
    {
        if (!_listeningSystemEvents) return;
        _listeningSystemEvents = false;
        try
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }
        catch
        {
            // 退出阶段忽略系统事件退订异常
        }
    }

    public static bool ReadSystemPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            // AppsUseLightTheme: 1 = 浅色, 0 = 深色
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return true;
        }
    }

    public static void Apply(bool dark) => Apply(CurrentPack, dark);

    public static void Apply(ThemePackDefinition pack, bool dark)
    {
        CurrentPack = pack;
        IsDark = dark;
        var app = Application.Current;
        if (app is null) return;

        var dict = pack.GetPalette(dark).ToResourceDictionary();
        var merged = app.Resources.MergedDictionaries;
        if (merged.Count > 0) merged[0] = dict;
        else merged.Add(dict);
    }

    private static void EnsureSystemListener()
    {
        if (_listeningSystemEvents) return;
        _listeningSystemEvents = true;
        try
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }
        catch
        {
            _listeningSystemEvents = false;
        }
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
            HandleSystemThemeChanged();
    }
}
