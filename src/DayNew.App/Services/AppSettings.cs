using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DayNew.Core;

namespace DayNew.Services;

/// <summary>
/// 应用级偏好与推送状态，单独存放在 %LOCALAPPDATA%\DayNew\settings.json，
/// 不污染业务数据 data.json 的文件契约。
/// </summary>
public sealed class AppSettings
{
    private static readonly object FileLock = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public bool CloseToTray { get; set; } = true;

    /// <summary>外观主题模式：system（跟随系统，默认）/ light / dark。</summary>
    public string ThemeMode { get; set; } = "system";

    /// <summary>当前主题包 ID（默认 nord-frost）。</summary>
    public string ThemePack { get; set; } = ThemeCatalog.DefaultId;

    /// <summary>最近使用的双态主题包 ID（在单态主题下点击顶栏明暗按钮时回退至此）。</summary>
    public string LastDualThemePack { get; set; } = ThemeCatalog.DefaultId;

    public bool NotifyEnabled { get; set; } = true;

    public bool AutoCheckUpdateEnabled { get; set; } = true;

    public string UpdateMirrorPrefix { get; set; } = "";

    public bool DailyDigestEnabled { get; set; } = true;

    /// <summary>开始专注时自动弹出桌面迷你悬浮胶囊。</summary>
    public bool FocusAutoOpenMini { get; set; }

    /// <summary>主窗口关闭缩到托盘时保持桌面迷你悬浮胶囊显示。</summary>
    public bool FocusKeepMiniOnCloseToTray { get; set; } = true;

    /// <summary>专注计时开始与倒计时结束时播放轻提示音。</summary>
    public bool FocusSoundEnabled { get; set; } = true;

    /// <summary>自动间歇模式（课程表模式）每轮专注分钟数（1–240，默认 45）。</summary>
    public int FocusIntervalWorkMinutes { get; set; } = 45;

    /// <summary>自动间歇模式（课程表模式）每轮休息分钟数（1–240，默认 15）。</summary>
    public int FocusIntervalBreakMinutes { get; set; } = 15;

    /// <summary>新建日程/快捷卡片时的默认提醒节点组合；空字符串 = 默认不提醒。</summary>
    public string DefaultRemind { get; set; } = RemindRules.Default;

    /// <summary>是否在时间轴略突出显示工作时间段。</summary>
    public bool WorkHoursEnabled { get; set; } = true;

    /// <summary>工作时间段列表（null = 缺省回落默认三段，空列表 = 用户主动清空）。</summary>
    public List<WorkHourSegment>? WorkHoursSegments { get; set; } = WorkHoursRules.CreateDefaultSegments();

    /// <summary>yyyy-MM-dd；记录「今日待办摘要」已推送的日期，当日不再重复检测。</summary>
    public string LastDigestDate { get; set; } = "";

    /// <summary>本机设备唯一标识（首次加载自动生成，供多设备同步区分来源，不外泄敏感信息）。</summary>
    public string DeviceId { get; set; } = "";

    public string WebDavUrl { get; set; } = "https://dav.jianguoyun.com/dav/DayNew/";

    public string WebDavUser { get; set; } = "";

    /// <summary>经 Windows DPAPI 当前用户加密后的 Base64 密码串，绝不明文落盘。</summary>
    public string WebDavPasswordProtected { get; set; } = "";

    public string SyncProvider { get; set; } = "webdav";

    public string S3Endpoint { get; set; } = "https://s3.oss-cn-hangzhou.aliyuncs.com";

    public string S3Bucket { get; set; } = "";

    public string S3Region { get; set; } = "";

    public string S3Prefix { get; set; } = "DayNew/";

    public string S3AccessKeyId { get; set; } = "";

    /// <summary>经 Windows DPAPI 当前用户加密后的 S3 AccessKey Secret，绝不明文落盘。</summary>
    public string S3AccessKeySecretProtected { get; set; } = "";

    public bool S3ForcePathStyle { get; set; }

    public string LastWebDavBackupAt { get; set; } = "";

    public bool AutoSyncEnabled { get; set; }

    public string LastWebDavSyncAt { get; set; } = "";

    /// <summary>上次已上传的本机状态指纹，用于避免空跑重复 PUT 上传。</summary>
    public string LastUploadedFingerprint { get; set; } = "";

    /// <summary>各远端设备快照文件（device-*.json.gz）上次拉取时的 ETag 缓存。</summary>
    public Dictionary<string, string> PeerEtags { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>各远端设备（DeviceId）上次成功合并时的最大 HLC 水位线，用于精确判定并发冲突。</summary>
    public Dictionary<string, string> PeerWatermarks { get; set; } = new(StringComparer.Ordinal);

    public const int DefaultMcpPort = 37092;

    public bool McpEnabled { get; set; }

    public int McpPort { get; set; } = DefaultMcpPort;

    /// <summary>经 Windows DPAPI 当前用户加密后的 MCP Bearer Token，绝不明文落盘。</summary>
    public string McpTokenProtected { get; set; } = "";

    /// <summary>快捷键映射（actionId -> 快捷键字符串；空字符串 = 已禁用，缺省 = 使用默认值）。</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = new(StringComparer.Ordinal);

    public double? WindowLeft { get; set; }

    public double? WindowTop { get; set; }

    public double? WindowWidth { get; set; }

    public double? WindowHeight { get; set; }

    public bool WindowMaximized { get; set; }

    public static string SettingsPath => Path.Combine(StoreFile.Folder, "settings.json");

    public string GetShortcut(string actionId)
    {
        if (Shortcuts.TryGetValue(actionId, out var saved))
            return string.IsNullOrWhiteSpace(saved) ? "" : ShortcutGesture.Normalize(saved);

        return ShortcutCatalog.Find(actionId)?.DefaultGesture ?? "";
    }

    public void SetShortcut(string actionId, string? gesture)
    {
        var def = ShortcutCatalog.Find(actionId);
        if (def is null) return;

        var normalized = string.IsNullOrWhiteSpace(gesture) ? "" : ShortcutGesture.Normalize(gesture);
        if (string.Equals(normalized, def.DefaultGesture, StringComparison.OrdinalIgnoreCase))
            Shortcuts.Remove(actionId);
        else
            Shortcuts[actionId] = normalized;
    }

    public void ResetAllShortcuts() => Shortcuts.Clear();

    public void ResetWorkHoursToDefault()
    {
        WorkHoursEnabled = true;
        WorkHoursSegments = WorkHoursRules.CreateDefaultSegments();
    }

    public string GetWebDavPassword() => UnprotectString(WebDavPasswordProtected);

    public void SetWebDavPassword(string? plain) => WebDavPasswordProtected = ProtectString(plain);

    public string GetS3AccessKeySecret() => UnprotectString(S3AccessKeySecretProtected);

    public void SetS3AccessKeySecret(string? plain) => S3AccessKeySecretProtected = ProtectString(plain);

    public string GetMcpToken()
    {
        var token = UnprotectString(McpTokenProtected);
        if (!string.IsNullOrWhiteSpace(token)) return token;
        return RegenerateMcpToken();
    }

    public string RegenerateMcpToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(18);
        var token = "dn_" + Convert.ToHexString(bytes).ToLowerInvariant();
        McpTokenProtected = ProtectString(token);
        Save();
        return token;
    }

    private static string ProtectString(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        var plainBytes = Encoding.UTF8.GetBytes(plain);
        var encrypted = ProtectedData.Protect(plainBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    private static string UnprotectString(string? protectedBase64)
    {
        if (string.IsNullOrWhiteSpace(protectedBase64)) return "";
        try
        {
            var encrypted = Convert.FromBase64String(protectedBase64);
            var plainBytes = ProtectedData.Unprotect(encrypted, optionalEntropy: null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch
        {
            return "";
        }
    }

    public static AppSettings Load()
    {
        lock (FileLock)
        {
            try
            {
                AppSettings loaded;
                var needSave = false;

                if (!File.Exists(SettingsPath))
                {
                    loaded = new AppSettings();
                    needSave = true;
                }
                else
                {
                    var json = File.ReadAllText(SettingsPath);
                    loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                }

                loaded.DefaultRemind = loaded.DefaultRemind is null
                    ? RemindRules.Default
                    : RemindRules.Normalize(loaded.DefaultRemind);

                loaded.WorkHoursSegments = loaded.WorkHoursSegments is null
                    ? WorkHoursRules.CreateDefaultSegments()
                    : WorkHoursRules.NormalizeSegments(loaded.WorkHoursSegments);

                loaded.FocusIntervalWorkMinutes = Math.Clamp(loaded.FocusIntervalWorkMinutes <= 0 ? 45 : loaded.FocusIntervalWorkMinutes, 1, 240);
                loaded.FocusIntervalBreakMinutes = Math.Clamp(loaded.FocusIntervalBreakMinutes <= 0 ? 15 : loaded.FocusIntervalBreakMinutes, 1, 240);

                loaded.ThemeMode = ThemeService.FormatMode(ThemeService.ParseMode(loaded.ThemeMode));
                loaded.ThemePack = ThemeCatalog.NormalizeId(loaded.ThemePack);
                var loadedPack = ThemeCatalog.FindById(loaded.ThemePack);
                loaded.LastDualThemePack = loadedPack.IsDual
                    ? loadedPack.Id
                    : ThemeCatalog.NormalizeDualId(loaded.LastDualThemePack);

                loaded.UpdateMirrorPrefix ??= "";

                if (string.IsNullOrWhiteSpace(loaded.WebDavUrl))
                    loaded.WebDavUrl = "https://dav.jianguoyun.com/dav/DayNew/";
                loaded.WebDavUser ??= "";
                loaded.WebDavPasswordProtected ??= "";
                loaded.SyncProvider = string.Equals(loaded.SyncProvider, "s3", StringComparison.OrdinalIgnoreCase)
                    ? "s3"
                    : "webdav";
                if (string.IsNullOrWhiteSpace(loaded.S3Endpoint))
                    loaded.S3Endpoint = "https://s3.oss-cn-hangzhou.aliyuncs.com";
                loaded.S3Bucket ??= "";
                loaded.S3Region ??= "";
                loaded.S3Prefix ??= "DayNew/";
                loaded.S3AccessKeyId ??= "";
                loaded.S3AccessKeySecretProtected ??= "";
                loaded.LastWebDavBackupAt ??= "";
                loaded.LastWebDavSyncAt ??= "";
                loaded.LastUploadedFingerprint ??= "";
                loaded.PeerEtags = loaded.PeerEtags is null
                    ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(loaded.PeerEtags, StringComparer.OrdinalIgnoreCase);
                loaded.PeerWatermarks = loaded.PeerWatermarks is null
                    ? new Dictionary<string, string>(StringComparer.Ordinal)
                    : new Dictionary<string, string>(loaded.PeerWatermarks, StringComparer.Ordinal);

                if (loaded.McpPort is < 1024 or > 65535)
                    loaded.McpPort = DefaultMcpPort;
                loaded.McpTokenProtected ??= "";
                loaded.Shortcuts = loaded.Shortcuts is null
                    ? new Dictionary<string, string>(StringComparer.Ordinal)
                    : new Dictionary<string, string>(loaded.Shortcuts, StringComparer.Ordinal);

                if (loaded.WindowLeft is not double wLeft || !double.IsFinite(wLeft) ||
                    loaded.WindowTop is not double wTop || !double.IsFinite(wTop) ||
                    loaded.WindowWidth is not double wWidth || !double.IsFinite(wWidth) || wWidth <= 0 ||
                    loaded.WindowHeight is not double wHeight || !double.IsFinite(wHeight) || wHeight <= 0)
                {
                    loaded.WindowLeft = null;
                    loaded.WindowTop = null;
                    loaded.WindowWidth = null;
                    loaded.WindowHeight = null;
                }

                if (string.IsNullOrWhiteSpace(loaded.DeviceId))
                {
                    loaded.DeviceId = "win-" + Guid.NewGuid().ToString("N")[..6];
                    needSave = true;
                }

                HlcClock.SetDefaultDeviceId(loaded.DeviceId);

                if (needSave)
                    SaveUnsafe(loaded);

                return loaded;
            }
            catch
            {
                var fallbackId = "win-" + Guid.NewGuid().ToString("N")[..6];
                HlcClock.SetDefaultDeviceId(fallbackId);
                return new AppSettings
                {
                    DeviceId = fallbackId
                };
            }
        }
    }

    public void Save()
    {
        lock (FileLock)
        {
            SaveUnsafe(this);
        }
    }

    private static void SaveUnsafe(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(StoreFile.Folder);
            var tmp = SettingsPath + ".tmp";
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(tmp, json);
            File.Move(tmp, SettingsPath, overwrite: true);
        }
        catch
        {
            // 偏好写盘失败不能影响主流程
        }
    }
}
