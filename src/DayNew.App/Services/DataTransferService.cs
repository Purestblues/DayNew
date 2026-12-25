using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DayNew.Core;
using DayNew.ViewModels;

namespace DayNew.Services;

public sealed class BackupManifestDto
{
    public int SchemaVersion { get; set; } = DataTransferService.CurrentSchemaVersion;
    public string Format { get; set; } = DataTransferService.FormatId;
    public string AppVersion { get; set; } = "";
    public string Platform { get; set; } = "windows";
    public string ExportedAt { get; set; } = "";
    public bool Encrypted { get; set; }
    public bool IncludeCloudSync { get; set; }
    public BackupEncryptionDto? Encryption { get; set; }
    public BackupCountsDto? Counts { get; set; }
    public Dictionary<string, string> Checksums { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class BackupEncryptionDto
{
    public string Kdf { get; set; } = BackupCrypto.KdfAlgorithm;
    public int Iterations { get; set; } = BackupCrypto.DefaultIterations;
    public string SaltBase64 { get; set; } = "";
    public string Cipher { get; set; } = BackupCrypto.CipherAlgorithm;
    public string NonceBase64 { get; set; } = "";
    public int TagBytes { get; set; } = BackupCrypto.TagBytes;
}

public sealed class BackupCountsDto
{
    public int Schedules { get; set; }
    public int Goals { get; set; }
    public int Tags { get; set; }
    public int Persons { get; set; }
    public int Locations { get; set; }
    public int Presets { get; set; }
    public int Completions { get; set; }
}

/// <summary>可跨端导入导出的通用应用偏好；严格排除 MCP Token、窗口位置、DeviceId 与 LastDigestDate。</summary>
public sealed class PortablePreferencesDto
{
    public string ThemeMode { get; set; } = "system";
    public bool NotifyEnabled { get; set; } = true;
    public bool DailyDigestEnabled { get; set; } = true;
    public string DefaultRemind { get; set; } = RemindRules.Default;
    public bool FocusSoundEnabled { get; set; } = true;
    public bool AutoCheckUpdateEnabled { get; set; } = true;
    public string UpdateMirrorPrefix { get; set; } = "";
    public bool WorkHoursEnabled { get; set; } = true;
    public List<WorkHourSegment>? WorkHoursSegments { get; set; }
    public int FocusIntervalWorkMinutes { get; set; } = 45;
    public int FocusIntervalBreakMinutes { get; set; } = 15;
}

/// <summary>仅允许存在于加密载荷内部 payload.enc -> cloud-sync.json 中，严禁明文落盘。</summary>
public sealed class CloudSyncBackupDto
{
    public string SyncProvider { get; set; } = "webdav";
    public bool AutoSyncEnabled { get; set; }
    public string WebDavUrl { get; set; } = "";
    public string WebDavUser { get; set; } = "";
    public string WebDavPassword { get; set; } = "";
    public string S3Endpoint { get; set; } = "";
    public string S3Bucket { get; set; } = "";
    public string S3Region { get; set; } = "";
    public string S3Prefix { get; set; } = "DayNew/";
    public string S3AccessKeyId { get; set; } = "";
    public string S3AccessKeySecret { get; set; } = "";
    public bool S3ForcePathStyle { get; set; }
}

public sealed record BackupExportOptions(bool IncludeCloudSync = false, string? Password = null);

/// <summary>
/// 全部数据的一键导出（.daynew.zip v2）与导入（覆盖 / 按 ID 合并）。
/// 支持 manifest.json 校验、跨端通用偏好、可选云备份配置（强制 PBKDF2 + AES-256-GCM 整包加密），
/// 并向下兼容 v1 .daynew.zip 与单 data.json。
/// </summary>
public static class DataTransferService
{
    public const int CurrentSchemaVersion = 2;
    public const string FormatId = "daynew-backup";

    public const string ManifestEntryName = "manifest.json";
    public const string DataEntryName = "data.json";
    public const string CompletionsEntryName = "completions.ndjson";
    public const string PreferencesEntryName = "preferences.json";
    public const string CloudSyncEntryName = "cloud-sync.json";
    public const string EncryptedPayloadEntryName = "payload.enc";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions PackageJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static string BackupsFolder => Path.Combine(StoreFile.Folder, "backups");

    public sealed class ImportPackagePreview
    {
        public required string FilePath { get; init; }
        public required string FileName { get; init; }
        public BackupManifestDto? Manifest { get; init; }
        public bool RequiresPassword { get; init; }
        public StoreDto? Dto { get; init; }
        public IReadOnlyList<CompletionLog.CompletionEntry> Completions { get; init; } = Array.Empty<CompletionLog.CompletionEntry>();
        public bool HasCompletionsEntry { get; init; }
        public PortablePreferencesDto? Preferences { get; init; }
        public CloudSyncBackupDto? CloudSync { get; init; }

        public bool HasPreferences => Preferences is not null;
        public bool HasCloudSync => CloudSync is not null;
        public string SourcePlatform => Manifest?.Platform ?? "legacy";
        public int SchemaVersion => Manifest?.SchemaVersion ?? 1;

        public int ScheduleCount => Dto?.Schedules.Count(s => !s.Del) ?? 0;
        public int GoalCount => Dto?.Goals.Count(g => !g.Del) ?? 0;
        public int TagCount => Dto?.Tags.Count(t => !t.Del) ?? 0;
        public int PersonCount => Dto?.Persons.Count(p => !p.Del) ?? 0;
        public int LocationCount => Dto?.Locations.Count(l => !l.Del) ?? 0;
        public int PresetCount => Dto?.Presets?.Count(p => !p.Del) ?? 0;
        public int CompletionCount => Completions.Count;
    }

    public sealed record ImportResult(
        string BackupPath,
        int AddedCompletions,
        bool AppliedPreferences,
        bool AppliedCloudSync);

    /// <summary>兼容旧签名：导出全部业务数据与完成记录为 v2 未加密包。</summary>
    public static void ExportToZip(DayStore store, StoreFile storeFile, CompletionLog completionLog, string targetZipPath)
        => ExportToZip(store, storeFile, completionLog, targetZipPath, settings: null, options: null, appVersion: "1.5.0");

    /// <summary>将当前全部数据（可选含加密云备份凭据）原子导出为单个 v2 .daynew.zip 包。</summary>
    public static void ExportToZip(
        DayStore store,
        StoreFile storeFile,
        CompletionLog completionLog,
        string targetZipPath,
        AppSettings? settings,
        BackupExportOptions? options,
        string appVersion = "1.5.0")
    {
        if (string.IsNullOrWhiteSpace(targetZipPath))
            throw new ArgumentException("导出路径不能为空", nameof(targetZipPath));

        var includeCloudSync = options?.IncludeCloudSync == true;
        if (includeCloudSync)
            BackupCrypto.ValidatePasswordForExport(options?.Password);

        storeFile.Flush(store);

        var dto = StoreFile.ToDto(store);
        var completionsText = File.Exists(CompletionLog.Path)
            ? File.ReadAllText(CompletionLog.Path, Encoding.UTF8)
            : CompletionLog.FormatLines(completionLog.ReadAll());
        var completions = CompletionLog.ParseLines(completionsText);

        var preferences = settings is not null ? BuildPortablePreferences(settings) : null;
        var cloudSync = includeCloudSync && settings is not null ? BuildCloudSyncBackup(settings) : null;

        var zipBytes = BuildV2ZipBytes(
            dto,
            completionsText,
            completions.Count,
            preferences,
            cloudSync,
            includeCloudSync,
            options?.Password,
            appVersion,
            platform: "windows",
            exportedAt: DateTimeOffset.Now.ToString("O"));

        AtomicWriteBytes(targetZipPath, zipBytes);
    }

    /// <summary>供单元测试与跨端夹具生成的纯内存 v2 ZIP 构造器。</summary>
    public static byte[] BuildV2ZipBytes(
        StoreDto dto,
        string completionsText,
        int completionCount,
        PortablePreferencesDto? preferences,
        CloudSyncBackupDto? cloudSync,
        bool includeCloudSync,
        string? password,
        string appVersion,
        string platform,
        string exportedAt,
        byte[]? fixedSalt = null,
        byte[]? fixedNonce = null,
        int? fixedIterations = null)
    {
        if (includeCloudSync)
            BackupCrypto.ValidatePasswordForExport(password);

        var dataBytes = Utf8NoBom.GetBytes(StoreFile.SerializeDto(dto));
        var completionsBytes = Utf8NoBom.GetBytes(completionsText);
        var prefsBytes = preferences is not null
            ? Utf8NoBom.GetBytes(JsonSerializer.Serialize(preferences, PackageJsonOptions))
            : null;
        var cloudBytes = includeCloudSync && cloudSync is not null
            ? Utf8NoBom.GetBytes(JsonSerializer.Serialize(cloudSync, PackageJsonOptions))
            : null;

        var counts = new BackupCountsDto
        {
            Schedules = dto.Schedules.Count(s => !s.Del),
            Goals = dto.Goals.Count(g => !g.Del),
            Tags = dto.Tags.Count(t => !t.Del),
            Persons = dto.Persons.Count(p => !p.Del),
            Locations = dto.Locations.Count(l => !l.Del),
            Presets = dto.Presets?.Count(p => !p.Del) ?? 0,
            Completions = completionCount
        };

        using var outerMs = new MemoryStream();
        using (var outerZip = new ZipArchive(outerMs, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: Utf8NoBom))
        {
            if (includeCloudSync)
            {
                var innerZipBytes = BuildInnerPayloadZip(dataBytes, completionsBytes, prefsBytes, cloudBytes);
                BackupEncryptionDto encMeta;
                byte[] encryptedPayload;
                if (fixedSalt is not null && fixedNonce is not null)
                {
                    encryptedPayload = BackupCrypto.EncryptWithParams(
                        innerZipBytes,
                        password!,
                        fixedSalt,
                        fixedNonce,
                        fixedIterations ?? BackupCrypto.DefaultIterations,
                        out encMeta);
                }
                else
                {
                    encryptedPayload = BackupCrypto.Encrypt(innerZipBytes, password!, out encMeta);
                }

                var manifest = new BackupManifestDto
                {
                    SchemaVersion = CurrentSchemaVersion,
                    Format = FormatId,
                    AppVersion = appVersion,
                    Platform = platform,
                    ExportedAt = exportedAt,
                    Encrypted = true,
                    IncludeCloudSync = true,
                    Encryption = encMeta,
                    Counts = null,
                    Checksums = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        [EncryptedPayloadEntryName] = BackupCrypto.Sha256Hex(encryptedPayload)
                    }
                };

                WriteBytesEntry(outerZip, ManifestEntryName, Utf8NoBom.GetBytes(JsonSerializer.Serialize(manifest, PackageJsonOptions)));
                WriteBytesEntry(outerZip, EncryptedPayloadEntryName, encryptedPayload);
            }
            else
            {
                var checksums = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [DataEntryName] = BackupCrypto.Sha256Hex(dataBytes),
                    [CompletionsEntryName] = BackupCrypto.Sha256Hex(completionsBytes)
                };
                if (prefsBytes is not null)
                    checksums[PreferencesEntryName] = BackupCrypto.Sha256Hex(prefsBytes);

                var manifest = new BackupManifestDto
                {
                    SchemaVersion = CurrentSchemaVersion,
                    Format = FormatId,
                    AppVersion = appVersion,
                    Platform = platform,
                    ExportedAt = exportedAt,
                    Encrypted = false,
                    IncludeCloudSync = false,
                    Encryption = null,
                    Counts = counts,
                    Checksums = checksums
                };

                WriteBytesEntry(outerZip, ManifestEntryName, Utf8NoBom.GetBytes(JsonSerializer.Serialize(manifest, PackageJsonOptions)));
                WriteBytesEntry(outerZip, DataEntryName, dataBytes);
                WriteBytesEntry(outerZip, CompletionsEntryName, completionsBytes);
                if (prefsBytes is not null)
                    WriteBytesEntry(outerZip, PreferencesEntryName, prefsBytes);
            }
        }

        return outerMs.ToArray();
    }

    /// <summary>在 %LOCALAPPDATA%\DayNew\backups\ 生成一份带时间戳的完整备份包（不含云备份凭据）。</summary>
    public static string BackupCurrentToZip(DayStore store, StoreFile storeFile, CompletionLog completionLog)
    {
        storeFile.Flush(store);
        Directory.CreateDirectory(BackupsFolder);

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var candidate = Path.Combine(BackupsFolder, $"backup-{stamp}.daynew.zip");
        var seq = 2;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(BackupsFolder, $"backup-{stamp}-{seq}.daynew.zip");
            seq++;
        }

        ExportToZip(store, storeFile, completionLog, candidate, settings: null, options: null);
        return candidate;
    }

    /// <summary>读取并校验待导入的 .daynew.zip（v1/v2 明文或加密）或单个 .json 数据文件。</summary>
    public static ImportPackagePreview InspectPackage(string filePath, string? password = null)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            throw new FileNotFoundException("找不到指定的数据文件", filePath);

        if (filePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var rawJson = File.ReadAllText(filePath, Encoding.UTF8);
            var jsonDto = ParseStoreDto(rawJson);
            return new ImportPackagePreview
            {
                FilePath = filePath,
                FileName = Path.GetFileName(filePath),
                Dto = jsonDto,
                Completions = Array.Empty<CompletionLog.CompletionEntry>(),
                HasCompletionsEntry = false
            };
        }

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var archive = new ZipArchive(fs, ZipArchiveMode.Read);

        BackupManifestDto? manifest = null;
        var manifestEntry = FindEntry(archive, ManifestEntryName);
        if (manifestEntry is not null)
        {
            var manifestBytes = ReadEntryBytes(manifestEntry);
            manifest = ParseManifest(Encoding.UTF8.GetString(manifestBytes));

            if (manifest.SchemaVersion > CurrentSchemaVersion)
                throw new InvalidDataException(
                    $"备份包版本（v{manifest.SchemaVersion}）高于当前应用支持版本（v{CurrentSchemaVersion}），请先升级日新后再导入");

            if (manifest.Encrypted)
            {
                var payloadEntry = FindEntry(archive, EncryptedPayloadEntryName)
                    ?? throw new InvalidDataException($"加密备份包缺少 {EncryptedPayloadEntryName}");
                var payloadBytes = ReadEntryBytes(payloadEntry);
                VerifyChecksum(manifest, EncryptedPayloadEntryName, payloadBytes);

                if (string.IsNullOrEmpty(password))
                {
                    return new ImportPackagePreview
                    {
                        FilePath = filePath,
                        FileName = Path.GetFileName(filePath),
                        Manifest = manifest,
                        RequiresPassword = true
                    };
                }

                var encMeta = manifest.Encryption
                    ?? throw new InvalidDataException("加密备份包缺少 encryption 参数");
                var innerZipBytes = BackupCrypto.Decrypt(payloadBytes, password, encMeta);

                using var innerMs = new MemoryStream(innerZipBytes);
                using var innerZip = new ZipArchive(innerMs, ZipArchiveMode.Read);
                return ReadArchiveContent(filePath, innerZip, manifest, verifyChecksums: false);
            }
        }

        return ReadArchiveContent(filePath, archive, manifest, verifyChecksums: manifest is not null);
    }

    /// <summary>执行导入：先自动备份当前全部数据，再按覆盖或按 ID 合并落盘，并按需恢复偏好与云备份配置。</summary>
    public static ImportResult ApplyImport(
        ImportPackagePreview pkg,
        bool merge,
        DayStore store,
        StoreFile storeFile,
        CompletionLog completionLog,
        AppSettings? settings = null)
    {
        if (pkg.RequiresPassword || pkg.Dto is null)
            throw new InvalidOperationException("备份包尚未解锁，无法导入");

        var backupPath = BackupCurrentToZip(store, storeFile, completionLog);
        var addedCompletions = 0;

        if (!merge)
        {
            SyncMergeEngine.DeduplicateStore(pkg.Dto);
            StoreFile.Apply(pkg.Dto, store);
            completionLog.ReplaceAll(pkg.Completions);
            addedCompletions = pkg.Completions.Count;
        }
        else
        {
            var currentDto = StoreFile.ToDto(store);
            var mergedDto = StoreFile.MergeDtos(currentDto, pkg.Dto);
            SyncMergeEngine.DeduplicateStore(mergedDto);
            StoreFile.Apply(mergedDto, store);
            if (pkg.Completions.Count > 0)
                addedCompletions = completionLog.MergeEntries(pkg.Completions);
        }

        var appliedPrefs = false;
        var appliedCloud = false;
        if (settings is not null)
        {
            if (pkg.Preferences is { } prefs)
            {
                ApplyPortablePreferences(settings, prefs);
                appliedPrefs = true;
            }

            if (pkg.CloudSync is { } cloud)
            {
                ApplyCloudSyncBackup(settings, cloud);
                appliedCloud = true;
            }

            if (appliedPrefs || appliedCloud)
                settings.Save();
        }

        storeFile.Flush(store);
        return new ImportResult(backupPath, addedCompletions, appliedPrefs, appliedCloud);
    }

    public static PortablePreferencesDto BuildPortablePreferences(AppSettings settings) => new()
    {
        ThemeMode = ThemeService.FormatMode(ThemeService.ParseMode(settings.ThemeMode)),
        NotifyEnabled = settings.NotifyEnabled,
        DailyDigestEnabled = settings.DailyDigestEnabled,
        DefaultRemind = RemindRules.Normalize(settings.DefaultRemind),
        FocusSoundEnabled = settings.FocusSoundEnabled,
        AutoCheckUpdateEnabled = settings.AutoCheckUpdateEnabled,
        UpdateMirrorPrefix = settings.UpdateMirrorPrefix ?? "",
        WorkHoursEnabled = settings.WorkHoursEnabled,
        WorkHoursSegments = WorkHoursRules.NormalizeSegments(settings.WorkHoursSegments),
        FocusIntervalWorkMinutes = Math.Clamp(settings.FocusIntervalWorkMinutes <= 0 ? 45 : settings.FocusIntervalWorkMinutes, 1, 240),
        FocusIntervalBreakMinutes = Math.Clamp(settings.FocusIntervalBreakMinutes <= 0 ? 15 : settings.FocusIntervalBreakMinutes, 1, 240)
    };

    public static CloudSyncBackupDto BuildCloudSyncBackup(AppSettings settings) => new()
    {
        SyncProvider = string.Equals(settings.SyncProvider, "s3", StringComparison.OrdinalIgnoreCase) ? "s3" : "webdav",
        AutoSyncEnabled = settings.AutoSyncEnabled,
        WebDavUrl = settings.WebDavUrl ?? "",
        WebDavUser = settings.WebDavUser ?? "",
        WebDavPassword = settings.GetWebDavPassword(),
        S3Endpoint = settings.S3Endpoint ?? "",
        S3Bucket = settings.S3Bucket ?? "",
        S3Region = settings.S3Region ?? "",
        S3Prefix = settings.S3Prefix ?? "DayNew/",
        S3AccessKeyId = settings.S3AccessKeyId ?? "",
        S3AccessKeySecret = settings.GetS3AccessKeySecret(),
        S3ForcePathStyle = settings.S3ForcePathStyle
    };

    private static void ApplyPortablePreferences(AppSettings settings, PortablePreferencesDto prefs)
    {
        settings.ThemeMode = ThemeService.FormatMode(ThemeService.ParseMode(prefs.ThemeMode));
        settings.NotifyEnabled = prefs.NotifyEnabled;
        settings.DailyDigestEnabled = prefs.DailyDigestEnabled;
        settings.DefaultRemind = RemindRules.Normalize(prefs.DefaultRemind);
        settings.FocusSoundEnabled = prefs.FocusSoundEnabled;
        settings.AutoCheckUpdateEnabled = prefs.AutoCheckUpdateEnabled;
        settings.UpdateMirrorPrefix = prefs.UpdateMirrorPrefix ?? "";
        settings.WorkHoursEnabled = prefs.WorkHoursEnabled;
        if (prefs.WorkHoursSegments is not null)
            settings.WorkHoursSegments = WorkHoursRules.NormalizeSegments(prefs.WorkHoursSegments);
        settings.FocusIntervalWorkMinutes = Math.Clamp(prefs.FocusIntervalWorkMinutes <= 0 ? 45 : prefs.FocusIntervalWorkMinutes, 1, 240);
        settings.FocusIntervalBreakMinutes = Math.Clamp(prefs.FocusIntervalBreakMinutes <= 0 ? 15 : prefs.FocusIntervalBreakMinutes, 1, 240);
    }

    private static void ApplyCloudSyncBackup(AppSettings settings, CloudSyncBackupDto cloud)
    {
        settings.SyncProvider = string.Equals(cloud.SyncProvider, "s3", StringComparison.OrdinalIgnoreCase) ? "s3" : "webdav";
        settings.AutoSyncEnabled = cloud.AutoSyncEnabled;
        if (!string.IsNullOrWhiteSpace(cloud.WebDavUrl)) settings.WebDavUrl = cloud.WebDavUrl;
        settings.WebDavUser = cloud.WebDavUser ?? "";
        settings.SetWebDavPassword(cloud.WebDavPassword ?? "");
        if (!string.IsNullOrWhiteSpace(cloud.S3Endpoint)) settings.S3Endpoint = cloud.S3Endpoint;
        settings.S3Bucket = cloud.S3Bucket ?? "";
        settings.S3Region = cloud.S3Region ?? "";
        settings.S3Prefix = string.IsNullOrWhiteSpace(cloud.S3Prefix) ? "DayNew/" : cloud.S3Prefix;
        settings.S3AccessKeyId = cloud.S3AccessKeyId ?? "";
        settings.SetS3AccessKeySecret(cloud.S3AccessKeySecret ?? "");
        settings.S3ForcePathStyle = cloud.S3ForcePathStyle;
        settings.PeerEtags.Clear();
        settings.LastUploadedFingerprint = "";
    }

    private static ImportPackagePreview ReadArchiveContent(
        string filePath,
        ZipArchive archive,
        BackupManifestDto? manifest,
        bool verifyChecksums)
    {
        var dataEntry = FindEntry(archive, DataEntryName)
            ?? throw new InvalidDataException($"备份包内缺少 {DataEntryName}");
        var dataBytes = ReadEntryBytes(dataEntry);
        if (verifyChecksums && manifest is not null)
            VerifyChecksum(manifest, DataEntryName, dataBytes);
        var dto = ParseStoreDto(Encoding.UTF8.GetString(dataBytes));

        var completionsEntry = FindEntry(archive, CompletionsEntryName);
        IReadOnlyList<CompletionLog.CompletionEntry> completions = Array.Empty<CompletionLog.CompletionEntry>();
        if (completionsEntry is not null)
        {
            var compBytes = ReadEntryBytes(completionsEntry);
            if (verifyChecksums && manifest is not null)
                VerifyChecksum(manifest, CompletionsEntryName, compBytes);
            completions = CompletionLog.ParseLines(Encoding.UTF8.GetString(compBytes));
        }

        PortablePreferencesDto? preferences = null;
        var prefsEntry = FindEntry(archive, PreferencesEntryName);
        if (prefsEntry is not null)
        {
            var prefsBytes = ReadEntryBytes(prefsEntry);
            if (verifyChecksums && manifest is not null)
                VerifyChecksum(manifest, PreferencesEntryName, prefsBytes);
            preferences = JsonSerializer.Deserialize<PortablePreferencesDto>(Encoding.UTF8.GetString(prefsBytes).TrimStart('\uFEFF'), PackageJsonOptions);
        }

        CloudSyncBackupDto? cloudSync = null;
        var cloudEntry = FindEntry(archive, CloudSyncEntryName);
        if (cloudEntry is not null)
        {
            var cloudBytes = ReadEntryBytes(cloudEntry);
            cloudSync = JsonSerializer.Deserialize<CloudSyncBackupDto>(Encoding.UTF8.GetString(cloudBytes).TrimStart('\uFEFF'), PackageJsonOptions);
        }

        return new ImportPackagePreview
        {
            FilePath = filePath,
            FileName = Path.GetFileName(filePath),
            Manifest = manifest,
            RequiresPassword = false,
            Dto = dto,
            Completions = completions,
            HasCompletionsEntry = completionsEntry is not null,
            Preferences = preferences,
            CloudSync = cloudSync
        };
    }

    private static byte[] BuildInnerPayloadZip(
        byte[] dataBytes,
        byte[] completionsBytes,
        byte[]? prefsBytes,
        byte[]? cloudBytes)
    {
        using var innerMs = new MemoryStream();
        using (var innerZip = new ZipArchive(innerMs, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: Utf8NoBom))
        {
            WriteBytesEntry(innerZip, DataEntryName, dataBytes);
            WriteBytesEntry(innerZip, CompletionsEntryName, completionsBytes);
            if (prefsBytes is not null)
                WriteBytesEntry(innerZip, PreferencesEntryName, prefsBytes);
            if (cloudBytes is not null)
                WriteBytesEntry(innerZip, CloudSyncEntryName, cloudBytes);
        }
        return innerMs.ToArray();
    }

    private static void AtomicWriteBytes(string targetPath, byte[] bytes)
    {
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmpPath = targetPath + ".tmp";
        File.WriteAllBytes(tmpPath, bytes);
        File.Move(tmpPath, targetPath, overwrite: true);
    }

    private static void WriteBytesEntry(ZipArchive archive, string entryName, byte[] content)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(content, 0, content.Length);
    }

    private static byte[] ReadEntryBytes(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static ZipArchiveEntry? FindEntry(ZipArchive archive, string fileName)
        => archive.Entries.FirstOrDefault(e => string.Equals(e.FullName, fileName, StringComparison.OrdinalIgnoreCase))
           ?? archive.Entries.FirstOrDefault(e => string.Equals(e.Name, fileName, StringComparison.OrdinalIgnoreCase));

    private static void VerifyChecksum(BackupManifestDto manifest, string entryName, byte[] bytes)
    {
        if (!manifest.Checksums.TryGetValue(entryName, out var expected) || string.IsNullOrWhiteSpace(expected))
            return;

        var actual = BackupCrypto.Sha256Hex(bytes);
        if (!string.Equals(actual, expected.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"备份包校验失败（{entryName}），文件可能已损坏或被篡改");
    }

    private static BackupManifestDto ParseManifest(string json)
    {
        try
        {
            var manifest = JsonSerializer.Deserialize<BackupManifestDto>(json.TrimStart('\uFEFF'), PackageJsonOptions)
                ?? throw new InvalidDataException("manifest.json 内容为空");
            manifest.Checksums ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            return manifest;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("manifest.json 不是有效的 JSON 格式", ex);
        }
    }

    private static StoreDto ParseStoreDto(string json)
    {
        StoreDto? dto;
        try
        {
            dto = StoreFile.DeserializeDto(json.TrimStart('\uFEFF'));
        }
        catch (Exception ex)
        {
            throw new InvalidDataException("data.json 不是有效的 JSON 格式", ex);
        }

        if (dto is null)
            throw new InvalidDataException("data.json 内容为空");

        dto.Goals ??= new List<GoalDto>();
        dto.Tags ??= new List<TagDto>();
        dto.Persons ??= new List<PersonDto>();
        dto.Locations ??= new List<LocationDto>();
        dto.Schedules ??= new List<ScheduleDto>();
        return dto;
    }
}
