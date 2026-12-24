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
    private const string DarkUri = "pack://application:,,,/DayNew;component/Themes/Dark.xaml";
    private const string LightUri = "pack://application:,,,/DayNew;component/Themes/Light.xaml";

    private static bool _listeningSystemEvents;

    public static ThemeModeKind Mode { get; private set; } = ThemeModeKind.System;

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
        ApplyMode(ParseMode(settings.ThemeMode), settings, save: false);
    }

    public static void ApplyInitial()
    {
        EnsureSystemListener();
        ApplyMode(ThemeModeKind.System, settings: null, save: false);
    }

    public static void ApplyMode(ThemeModeKind mode, AppSettings? settings = null, bool save = true)
    {
        Mode = mode;
        if (settings is not null)
        {
            var formatted = FormatMode(mode);
            if (!string.Equals(settings.ThemeMode, formatted, StringComparison.OrdinalIgnoreCase))
            {
                settings.ThemeMode = formatted;
                if (save) settings.Save();
            }
            else if (save)
            {
                settings.Save();
            }
        }

        var targetDark = mode switch
        {
            ThemeModeKind.Light => false,
            ThemeModeKind.Dark => true,
            _ => ReadSystemPrefersDark()
        };

        Apply(targetDark);
        ThemeChanged?.Invoke(IsDark);
    }

    public static void Toggle() => ApplyMode(IsDark ? ThemeModeKind.Light : ThemeModeKind.Dark);

    public static void ToggleManual(AppSettings settings)
        => ApplyMode(IsDark ? ThemeModeKind.Light : ThemeModeKind.Dark, settings, save: true);

    public static void HandleSystemThemeChanged()
    {
        if (Mode != ThemeModeKind.System) return;

        void ApplyIfChanged()
        {
            if (Mode != ThemeModeKind.System) return;
            var nextDark = ReadSystemPrefersDark();
            if (nextDark == IsDark) return;
            Apply(nextDark);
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

    public static void Apply(bool dark)
    {
        IsDark = dark;
        var app = Application.Current;
        if (app is null) return;

        var dict = new ResourceDictionary
        {
            Source = new Uri(dark ? DarkUri : LightUri, UriKind.Absolute)
        };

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
