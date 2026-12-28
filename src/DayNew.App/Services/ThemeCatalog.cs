using System.Windows;
using System.Windows.Media;

namespace DayNew.Services;

public enum ThemeModeSupport
{
    Dual,
    LightOnly,
    DarkOnly
}

public sealed record ThemePalette(
    string Surface0,
    string Surface1,
    string SurfaceLane,
    string Surface2,
    string Surface3,
    string Surface4,
    string BorderSubtle,
    string BorderStrong,
    string TextPrimary,
    string TextSecondary,
    string TextTertiary,
    string TextDisabled,
    string Accent,
    string AccentHover,
    string AccentTint,
    string OnAccent,
    string SelectionPill,
    string Success,
    string SuccessTint,
    string Warning,
    string WarningTint,
    string Danger,
    string DangerTint,
    string HoverOverlay,
    string PressedOverlay,
    string WorkHoursBg,
    string WorkHoursBorder,
    string Scrim,
    string CardBorderSubtle,
    string CardTopHighlight,
    string CardShadowBase)
{
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        "Surface0",
        "Surface1",
        "SurfaceLane",
        "Surface2",
        "Surface3",
        "Surface4",
        "BorderSubtle",
        "BorderStrong",
        "TextPrimary",
        "TextSecondary",
        "TextTertiary",
        "TextDisabled",
        "Accent",
        "AccentHover",
        "AccentTint",
        "OnAccent",
        "SelectionPill",
        "Success",
        "SuccessTint",
        "Warning",
        "WarningTint",
        "Danger",
        "DangerTint",
        "HoverOverlay",
        "PressedOverlay",
        "WorkHoursBg",
        "WorkHoursBorder",
        "Scrim",
        "CardBorderSubtle",
        "CardTopHighlight",
        "CardShadowBase"
    ];

    public static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public ResourceDictionary ToResourceDictionary()
    {
        var dict = new ResourceDictionary
        {
            ["Surface0"] = CreateFrozenBrush(Surface0),
            ["Surface1"] = CreateFrozenBrush(Surface1),
            ["SurfaceLane"] = CreateFrozenBrush(SurfaceLane),
            ["Surface2"] = CreateFrozenBrush(Surface2),
            ["Surface3"] = CreateFrozenBrush(Surface3),
            ["Surface4"] = CreateFrozenBrush(Surface4),
            ["BorderSubtle"] = CreateFrozenBrush(BorderSubtle),
            ["BorderStrong"] = CreateFrozenBrush(BorderStrong),
            ["TextPrimary"] = CreateFrozenBrush(TextPrimary),
            ["TextSecondary"] = CreateFrozenBrush(TextSecondary),
            ["TextTertiary"] = CreateFrozenBrush(TextTertiary),
            ["TextDisabled"] = CreateFrozenBrush(TextDisabled),
            ["Accent"] = CreateFrozenBrush(Accent),
            ["AccentHover"] = CreateFrozenBrush(AccentHover),
            ["AccentTint"] = CreateFrozenBrush(AccentTint),
            ["OnAccent"] = CreateFrozenBrush(OnAccent),
            ["SelectionPill"] = CreateFrozenBrush(SelectionPill),
            ["Success"] = CreateFrozenBrush(Success),
            ["SuccessTint"] = CreateFrozenBrush(SuccessTint),
            ["Warning"] = CreateFrozenBrush(Warning),
            ["WarningTint"] = CreateFrozenBrush(WarningTint),
            ["Danger"] = CreateFrozenBrush(Danger),
            ["DangerTint"] = CreateFrozenBrush(DangerTint),
            ["HoverOverlay"] = CreateFrozenBrush(HoverOverlay),
            ["PressedOverlay"] = CreateFrozenBrush(PressedOverlay),
            ["WorkHoursBg"] = CreateFrozenBrush(WorkHoursBg),
            ["WorkHoursBorder"] = CreateFrozenBrush(WorkHoursBorder),
            ["Scrim"] = CreateFrozenBrush(Scrim),
            ["CardBorderSubtle"] = CreateFrozenBrush(CardBorderSubtle),
            ["CardTopHighlight"] = CreateFrozenBrush(CardTopHighlight),
            ["CardShadowBase"] = CreateFrozenBrush(CardShadowBase)
        };
        return dict;
    }
}

public sealed record ThemePackDefinition(
    string Id,
    string DisplayName,
    string Subtitle,
    ThemeModeSupport ModeSupport,
    ThemePalette? Light,
    ThemePalette? Dark)
{
    public bool IsDual => ModeSupport == ThemeModeSupport.Dual;

    public string ModeBadge => ModeSupport switch
    {
        ThemeModeSupport.Dual => "双态",
        ThemeModeSupport.LightOnly => "仅浅色",
        _ => "仅深色"
    };

    public bool ResolveDark(ThemeModeKind mode, bool systemPrefersDark) => ModeSupport switch
    {
        ThemeModeSupport.LightOnly => false,
        ThemeModeSupport.DarkOnly => true,
        _ => mode switch
        {
            ThemeModeKind.Light => false,
            ThemeModeKind.Dark => true,
            _ => systemPrefersDark
        }
    };

    public ThemePalette GetPalette(bool dark) => dark ? (Dark ?? Light!) : (Light ?? Dark!);
}

public static class ThemeCatalog
{
    public const string DefaultId = "nord-frost";

    public static IReadOnlyList<ThemePackDefinition> All { get; } =
    [
        new(
            Id: "nord-frost",
            DisplayName: "极地霜蓝",
            Subtitle: "冷霜蓝灰，清透克制",
            ModeSupport: ThemeModeSupport.Dual,
            Light: new ThemePalette(
                Surface0: "#EEF2F7", Surface1: "#E6ECF3", SurfaceLane: "#75FFFFFF", Surface2: "#FFFFFF", Surface3: "#F3F6FA", Surface4: "#FFFFFF",
                BorderSubtle: "#DCE3EE", BorderStrong: "#C3CEDF",
                TextPrimary: "#1E2633", TextSecondary: "#525F75", TextTertiary: "#738096", TextDisabled: "#9AA6B8",
                Accent: "#4A77E5", AccentHover: "#3B66D4", AccentTint: "#1C4A77E5", OnAccent: "#FFFFFF", SelectionPill: "#D9E5FA",
                Success: "#4E9460", SuccessTint: "#1F4E9460", Warning: "#C58335", WarningTint: "#21C58335", Danger: "#C75863", DangerTint: "#1FC75863",
                HoverOverlay: "#0C1E2633", PressedOverlay: "#161E2633", WorkHoursBg: "#0E4A77E5", WorkHoursBorder: "#244A77E5", Scrim: "#61161C28",
                CardBorderSubtle: "#141E2633", CardTopHighlight: "#00FFFFFF", CardShadowBase: "#FF0F172A"),
            Dark: new ThemePalette(
                Surface0: "#161921", Surface1: "#11141B", SurfaceLane: "#7A1E232E", Surface2: "#1E232E", Surface3: "#262C39", Surface4: "#2A3140",
                BorderSubtle: "#2A3140", BorderStrong: "#3B4457",
                TextPrimary: "#EEF2F7", TextSecondary: "#A3AFC4", TextTertiary: "#7C889E", TextDisabled: "#566073",
                Accent: "#749EF2", AccentHover: "#8BB0F7", AccentTint: "#26749EF2", OnAccent: "#0E131C", SelectionPill: "#243452",
                Success: "#93BA82", SuccessTint: "#2493BA82", Warning: "#E5C07B", WarningTint: "#24E5C07B", Danger: "#DF6E79", DangerTint: "#24DF6E79",
                HoverOverlay: "#11EEF2F7", PressedOverlay: "#1DEEF2F7", WorkHoursBg: "#11749EF2", WorkHoursBorder: "#29749EF2", Scrim: "#9E06080D",
                CardBorderSubtle: "#17FFFFFF", CardTopHighlight: "#18FFFFFF", CardShadowBase: "#00000000")),
        new(
            Id: "sage-mist",
            DisplayName: "晨雾松青",
            Subtitle: "雾灰松石，沉静舒缓",
            ModeSupport: ThemeModeSupport.Dual,
            Light: new ThemePalette(
                Surface0: "#EDF3F1", Surface1: "#E3ECE9", SurfaceLane: "#78FFFFFF", Surface2: "#FFFFFF", Surface3: "#F2F7F5", Surface4: "#FFFFFF",
                BorderSubtle: "#D4E1DC", BorderStrong: "#B8CCC5",
                TextPrimary: "#1A2A26", TextSecondary: "#4B615B", TextTertiary: "#6D827C", TextDisabled: "#95A8A2",
                Accent: "#2F7D6E", AccentHover: "#25695C", AccentTint: "#1C2F7D6E", OnAccent: "#FFFFFF", SelectionPill: "#D4ECE6",
                Success: "#3D8B5B", SuccessTint: "#1F3D8B5B", Warning: "#B97D2E", WarningTint: "#21B97D2E", Danger: "#C2555E", DangerTint: "#1FC2555E",
                HoverOverlay: "#0C1A2A26", PressedOverlay: "#161A2A26", WorkHoursBg: "#0E2F7D6E", WorkHoursBorder: "#242F7D6E", Scrim: "#61111C19",
                CardBorderSubtle: "#141A2A26", CardTopHighlight: "#00FFFFFF", CardShadowBase: "#FF111C19"),
            Dark: new ThemePalette(
                Surface0: "#131B1A", Surface1: "#0E1514", SurfaceLane: "#7A1A2524", Surface2: "#1B2624", Surface3: "#22302D", Surface4: "#263532",
                BorderSubtle: "#263633", BorderStrong: "#374C48",
                TextPrimary: "#EBF3F1", TextSecondary: "#9DB4AE", TextTertiary: "#758E88", TextDisabled: "#506661",
                Accent: "#64BFA9", AccentHover: "#7BCEBA", AccentTint: "#2664BFA9", OnAccent: "#0C1714", SelectionPill: "#1D3833",
                Success: "#7EC48E", SuccessTint: "#247EC48E", Warning: "#E0BA72", WarningTint: "#24E0BA72", Danger: "#DF717A", DangerTint: "#24DF717A",
                HoverOverlay: "#11EBF3F1", PressedOverlay: "#1DEBF3F1", WorkHoursBg: "#1164BFA9", WorkHoursBorder: "#2964BFA9", Scrim: "#9E050A09",
                CardBorderSubtle: "#17FFFFFF", CardTopHighlight: "#18FFFFFF", CardShadowBase: "#00000000")),
        new(
            Id: "wisteria",
            DisplayName: "柔雾紫藤",
            Subtitle: "淡紫云雾，温和优雅",
            ModeSupport: ThemeModeSupport.Dual,
            Light: new ThemePalette(
                Surface0: "#F2F0F7", Surface1: "#E9E6F2", SurfaceLane: "#78FFFFFF", Surface2: "#FFFFFF", Surface3: "#F6F4FA", Surface4: "#FFFFFF",
                BorderSubtle: "#DFDAE9", BorderStrong: "#C7BFD9",
                TextPrimary: "#241E33", TextSecondary: "#5B5270", TextTertiary: "#7B7291", TextDisabled: "#A39BB5",
                Accent: "#6F5CC3", AccentHover: "#5E4BB3", AccentTint: "#1C6F5CC3", OnAccent: "#FFFFFF", SelectionPill: "#E4DDF7",
                Success: "#4A8E62", SuccessTint: "#1F4A8E62", Warning: "#C48238", WarningTint: "#21C48238", Danger: "#C6566B", DangerTint: "#1FC6566B",
                HoverOverlay: "#0C241E33", PressedOverlay: "#16241E33", WorkHoursBg: "#0E6F5CC3", WorkHoursBorder: "#246F5CC3", Scrim: "#61171324",
                CardBorderSubtle: "#14241E33", CardTopHighlight: "#00FFFFFF", CardShadowBase: "#FF171324"),
            Dark: new ThemePalette(
                Surface0: "#171520", Surface1: "#12101A", SurfaceLane: "#7A211E2E", Surface2: "#201D2C", Surface3: "#282436", Surface4: "#2E293E",
                BorderSubtle: "#2F2A3F", BorderStrong: "#423C57",
                TextPrimary: "#F1EEF7", TextSecondary: "#ABA3C2", TextTertiary: "#837B9B", TextDisabled: "#5B5470",
                Accent: "#A593F2", AccentHover: "#B7A8F7", AccentTint: "#26A593F2", OnAccent: "#130F21", SelectionPill: "#2F274A",
                Success: "#8BC28B", SuccessTint: "#248BC28B", Warning: "#E5BF7A", WarningTint: "#24E5BF7A", Danger: "#E37487", DangerTint: "#24E37487",
                HoverOverlay: "#11F1EEF7", PressedOverlay: "#1DF1EEF7", WorkHoursBg: "#11A593F2", WorkHoursBorder: "#29A593F2", Scrim: "#9E07060D",
                CardBorderSubtle: "#17FFFFFF", CardTopHighlight: "#18FFFFFF", CardShadowBase: "#00000000")),
        new(
            Id: "monochrome-ink",
            DisplayName: "纯墨极简",
            Subtitle: "纯黑白灰，高对比专注",
            ModeSupport: ThemeModeSupport.Dual,
            Light: new ThemePalette(
                Surface0: "#F4F4F5", Surface1: "#EBEBED", SurfaceLane: "#7AFFFFFF", Surface2: "#FFFFFF", Surface3: "#F8F8F9", Surface4: "#FFFFFF",
                BorderSubtle: "#E2E2E6", BorderStrong: "#C8C8CE",
                TextPrimary: "#141518", TextSecondary: "#52545C", TextTertiary: "#757882", TextDisabled: "#A0A3AD",
                Accent: "#1D1F24", AccentHover: "#32353D", AccentTint: "#141D1F24", OnAccent: "#FFFFFF", SelectionPill: "#E3E4E8",
                Success: "#3E8555", SuccessTint: "#1F3E8555", Warning: "#B57828", WarningTint: "#21B57828", Danger: "#BF4B55", DangerTint: "#1FBF4B55",
                HoverOverlay: "#0B141518", PressedOverlay: "#14141518", WorkHoursBg: "#0A1D1F24", WorkHoursBorder: "#1E1D1F24", Scrim: "#61111214",
                CardBorderSubtle: "#14141518", CardTopHighlight: "#00FFFFFF", CardShadowBase: "#FF111214"),
            Dark: new ThemePalette(
                Surface0: "#111214", Surface1: "#0C0D0F", SurfaceLane: "#7A1A1B1E", Surface2: "#191A1D", Surface3: "#222428", Surface4: "#27292E",
                BorderSubtle: "#292B30", BorderStrong: "#3D4047",
                TextPrimary: "#F3F4F6", TextSecondary: "#A1A4AE", TextTertiary: "#787B85", TextDisabled: "#52555E",
                Accent: "#ECEDF0", AccentHover: "#FFFFFF", AccentTint: "#1FECEDF0", OnAccent: "#111214", SelectionPill: "#2C2E34",
                Success: "#7BB984", SuccessTint: "#247BB984", Warning: "#DFB96E", WarningTint: "#24DFB96E", Danger: "#DC6E77", DangerTint: "#24DC6E77",
                HoverOverlay: "#10F3F4F6", PressedOverlay: "#1CF3F4F6", WorkHoursBg: "#0EECEDF0", WorkHoursBorder: "#24ECEDF0", Scrim: "#9E040506",
                CardBorderSubtle: "#16FFFFFF", CardTopHighlight: "#18FFFFFF", CardShadowBase: "#00000000")),
        new(
            Id: "warm-paper",
            DisplayName: "暖纸苔绿",
            Subtitle: "宣纸米白，护眼柔和",
            ModeSupport: ThemeModeSupport.LightOnly,
            Light: new ThemePalette(
                Surface0: "#F5F1E8", Surface1: "#EDE7DB", SurfaceLane: "#7AFDFBF7", Surface2: "#FDFBF7", Surface3: "#F1ECE1", Surface4: "#FEFDF9",
                BorderSubtle: "#E2DACB", BorderStrong: "#CCC1AD",
                TextPrimary: "#2A2721", TextSecondary: "#625B4F", TextTertiary: "#847C6E", TextDisabled: "#AEA698",
                Accent: "#467353", AccentHover: "#396045", AccentTint: "#1C467353", OnAccent: "#FFFFFF", SelectionPill: "#DCE8DE",
                Success: "#467D56", SuccessTint: "#1F467D56", Warning: "#B87A2B", WarningTint: "#21B87A2B", Danger: "#BD5350", DangerTint: "#1FBD5350",
                HoverOverlay: "#0C2A2721", PressedOverlay: "#162A2721", WorkHoursBg: "#0E467353", WorkHoursBorder: "#24467353", Scrim: "#61211D16",
                CardBorderSubtle: "#142A2721", CardTopHighlight: "#00FFFFFF", CardShadowBase: "#FF211D16"),
            Dark: null),
        new(
            Id: "terracotta",
            DisplayName: "晚霞陶土",
            Subtitle: "暖杏陶红，温润轻盈",
            ModeSupport: ThemeModeSupport.LightOnly,
            Light: new ThemePalette(
                Surface0: "#F7F1EB", Surface1: "#EFE6DD", SurfaceLane: "#7AFFFCFA", Surface2: "#FFFCFA", Surface3: "#F3EAE2", Surface4: "#FFFDFA",
                BorderSubtle: "#E6D9CE", BorderStrong: "#D1BFB0",
                TextPrimary: "#2C211C", TextSecondary: "#6B584E", TextTertiary: "#8C776C", TextDisabled: "#B5A399",
                Accent: "#B85337", AccentHover: "#A1452C", AccentTint: "#1CB85337", OnAccent: "#FFFFFF", SelectionPill: "#F3DFD7",
                Success: "#4A855C", SuccessTint: "#1F4A855C", Warning: "#BA7B2A", WarningTint: "#21BA7B2A", Danger: "#C04854", DangerTint: "#1FC04854",
                HoverOverlay: "#0C2C211C", PressedOverlay: "#162C211C", WorkHoursBg: "#0EB85337", WorkHoursBorder: "#24B85337", Scrim: "#61241A15",
                CardBorderSubtle: "#142C211C", CardTopHighlight: "#00FFFFFF", CardShadowBase: "#FF241A15"),
            Dark: null),
        new(
            Id: "obsidian-graphite",
            DisplayName: "曜石石墨",
            Subtitle: "深邃曜黑，精密靛蓝",
            ModeSupport: ThemeModeSupport.DarkOnly,
            Light: null,
            Dark: new ThemePalette(
                Surface0: "#0D0E11", Surface1: "#0A0B0E", SurfaceLane: "#7A16181E", Surface2: "#16181E", Surface3: "#1E2129", Surface4: "#232731",
                BorderSubtle: "#252933", BorderStrong: "#363C4A",
                TextPrimary: "#F0F2F7", TextSecondary: "#9BA2B2", TextTertiary: "#727989", TextDisabled: "#4E5462",
                Accent: "#7E8AF0", AccentHover: "#929DF5", AccentTint: "#267E8AF0", OnAccent: "#0C0E1A", SelectionPill: "#22274A",
                Success: "#7AC493", SuccessTint: "#247AC493", Warning: "#E6BE73", WarningTint: "#24E6BE73", Danger: "#E36C7B", DangerTint: "#24E36C7B",
                HoverOverlay: "#11F0F2F7", PressedOverlay: "#1DF0F2F7", WorkHoursBg: "#117E8AF0", WorkHoursBorder: "#297E8AF0", Scrim: "#A6040507",
                CardBorderSubtle: "#17FFFFFF", CardTopHighlight: "#18FFFFFF", CardShadowBase: "#00000000"))
    ];

    public static ThemePackDefinition Default => All[0];

    public static ThemePackDefinition FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return Default;
        var trimmed = id.Trim();
        return All.FirstOrDefault(p => string.Equals(p.Id, trimmed, StringComparison.OrdinalIgnoreCase)) ?? Default;
    }

    public static string NormalizeId(string? id) => FindById(id).Id;

    public static string NormalizeDualId(string? id)
    {
        var pack = FindById(id);
        return pack.IsDual ? pack.Id : DefaultId;
    }
}
