using System.IO;
using System.IO.Compression;
using System.Text;
using DayNew.Services;
using Xunit;

namespace DayNew.SyncTests;

public sealed class Batch2BackupTests
{
    private const string FixturePassword = "日新Test#2026";
    private static readonly byte[] FixedSalt = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();
    private static readonly byte[] FixedNonce = Enumerable.Range(101, 12).Select(i => (byte)i).ToArray();
    private const int GoldenIterations = 1000;

    private static string FindFixturesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "fixtures");
            if (Directory.Exists(Path.Combine(dir.FullName, "tests")))
            {
                Directory.CreateDirectory(candidate);
                return candidate;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("找不到 tests 目录");
    }

    private static StoreDto BuildSampleStore() => new()
    {
        Goals =
        [
            new GoalDto { Id = "g_b2", Title = "跨端备份目标", Color = "#527CE6", Due = "2026-12-31", Hlc = "0001a0000001-0001-win01" }
        ],
        Tags =
        [
            new TagDto { Id = "t_b2", Name = "跨端标签", Color = "#5C9A64", Hlc = "0001a0000002-0001-win01" }
        ],
        Persons =
        [
            new PersonDto { Id = "p_b2", Name = "测试联系人", Hlc = "0001a0000003-0001-win01" }
        ],
        Locations =
        [
            new LocationDto { Id = "l_b2", Name = "测试书房", Hlc = "0001a0000004-0001-win01" }
        ],
        Presets =
        [
            new PresetDto { Id = "pr_b2", Title = "番茄专注", DurationMinutes = 45, Hlc = "0001a0000005-0001-win01" }
        ],
        Schedules =
        [
            new ScheduleDto
            {
                Id = "s_timed",
                Title = "带时段跨端日程 🚀",
                Note = "包含中文、多行\n与 Emoji 🎯",
                Due = "2026-12-24",
                Start = "09:30",
                End = "11:00",
                Remind = "pre15,start",
                Repeat = "weekly",
                Urgent = true,
                Important = true,
                TagIds = ["t_b2"],
                PersonIds = ["p_b2"],
                LocationIds = ["l_b2"],
                GoalRefs = [new GoalRefDto { GoalId = "g_b2" }],
                Hlc = "0001a0000006-0001-win01"
            },
            new ScheduleDto
            {
                Id = "s_future",
                Title = "无日期未来事项",
                Due = null,
                Hlc = "0001a0000007-0001-win01"
            }
        ]
    };

    [Fact]
    public void BackupCrypto_GoldenVector_RoundtripAndDeterministic()
    {
        var plaintext = Encoding.UTF8.GetBytes("daynew-v2-golden-payload-你好");
        var cipher1 = BackupCrypto.EncryptWithParams(plaintext, FixturePassword, FixedSalt, FixedNonce, GoldenIterations, out var meta);
        var cipher2 = BackupCrypto.EncryptWithParams(plaintext, FixturePassword, FixedSalt, FixedNonce, GoldenIterations, out _);

        Assert.Equal(cipher1, cipher2);
        var decrypted = BackupCrypto.Decrypt(cipher1, FixturePassword, meta);
        Assert.Equal(plaintext, decrypted);

        var wrongEx = Assert.Throws<InvalidDataException>(() => BackupCrypto.Decrypt(cipher1, "wrong-password-1", meta));
        Assert.Contains("密码错误", wrongEx.Message);
    }

    [Fact]
    public void Export_PlainV2_ExcludesCloudCredentialsAndWritesManifest()
    {
        var fixturesDir = FindFixturesDir();
        var plainPath = Path.Combine(fixturesDir, "win-v2-plain.daynew.zip");
        var prefs = new PortablePreferencesDto
        {
            ThemeMode = "light",
            NotifyEnabled = true,
            DailyDigestEnabled = false,
            DefaultRemind = "pre5,start",
            FocusSoundEnabled = false,
            AutoCheckUpdateEnabled = true,
            UpdateMirrorPrefix = "",
            WorkHoursEnabled = true,
            WorkHoursSegments =
            [
                new DayNew.Core.WorkHourSegment("09:00", "12:00"),
                new DayNew.Core.WorkHourSegment("13:30", "18:00")
            ],
            FocusIntervalWorkMinutes = 50,
            FocusIntervalBreakMinutes = 10
        };
        var cloud = new CloudSyncBackupDto
        {
            SyncProvider = "webdav",
            AutoSyncEnabled = true,
            WebDavUrl = "https://example.invalid/dav/",
            WebDavUser = "fixture_user",
            WebDavPassword = "fixture_secret_password_value",
            S3Endpoint = "https://s3.example.invalid",
            S3Bucket = "fixture-bucket",
            S3AccessKeyId = "fixture_ak_id",
            S3AccessKeySecret = "fixture_sk_secret_value"
        };

        var plainBytes = DataTransferService.BuildV2ZipBytes(
            BuildSampleStore(),
            "{\"id\":\"s_timed\",\"for\":\"2026-12-24\",\"at\":\"2026-12-24 11:00:00\",\"done\":true}\n",
            1,
            prefs,
            cloud,
            includeCloudSync: false,
            password: null,
            appVersion: "1.3.1",
            platform: "windows",
            exportedAt: "2026-12-24T01:30:00+08:00");

        File.WriteAllBytes(plainPath, plainBytes);

        // 明文包绝不含任何云备份凭据字段或密码值
        var rawText = Encoding.UTF8.GetString(plainBytes);
        Assert.DoesNotContain("fixture_secret_password_value", rawText);
        Assert.DoesNotContain("fixture_sk_secret_value", rawText);
        Assert.DoesNotContain("cloud-sync.json", rawText);

        var preview = DataTransferService.InspectPackage(plainPath);
        Assert.False(preview.RequiresPassword);
        Assert.Equal(2, preview.SchemaVersion);
        Assert.Equal("windows", preview.SourcePlatform);
        Assert.Equal(2, preview.ScheduleCount);
        Assert.Equal(1, preview.GoalCount);
        Assert.Equal(1, preview.TagCount);
        Assert.Equal(1, preview.PersonCount);
        Assert.Equal(1, preview.LocationCount);
        Assert.Equal(1, preview.PresetCount);
        Assert.Equal(1, preview.CompletionCount);
        Assert.True(preview.HasPreferences);
        Assert.False(preview.HasCloudSync);
        Assert.Equal("light", preview.Preferences!.ThemeMode);
        Assert.True(preview.Preferences.WorkHoursEnabled);
        Assert.Equal(2, preview.Preferences.WorkHoursSegments!.Count);
        Assert.Equal("09:00", preview.Preferences.WorkHoursSegments[0].Start);
        Assert.Equal("13:30", preview.Preferences.WorkHoursSegments[1].Start);
    }

    [Fact]
    public void Export_EncryptedV2_RequiresStrongPasswordAndProtectsCloudCredentials()
    {
        Assert.Throws<ArgumentException>(() =>
            DataTransferService.BuildV2ZipBytes(BuildSampleStore(), "", 0, null, null, includeCloudSync: true, password: "", "1.3.1", "windows", "2026-12-24T01:30:00+08:00"));
        Assert.Throws<ArgumentException>(() =>
            DataTransferService.BuildV2ZipBytes(BuildSampleStore(), "", 0, null, null, includeCloudSync: true, password: "1234567", "1.3.1", "windows", "2026-12-24T01:30:00+08:00"));

        var fixturesDir = FindFixturesDir();
        var encPath = Path.Combine(fixturesDir, "win-v2-encrypted.daynew.zip");
        var prefs = new PortablePreferencesDto
        {
            ThemeMode = "dark",
            NotifyEnabled = false,
            DailyDigestEnabled = true,
            DefaultRemind = "pre15,start",
            FocusSoundEnabled = true,
            AutoCheckUpdateEnabled = false,
            UpdateMirrorPrefix = "",
            WorkHoursEnabled = false,
            WorkHoursSegments =
            [
                new DayNew.Core.WorkHourSegment("08:30", "11:30"),
                new DayNew.Core.WorkHourSegment("14:00", "24:00")
            ]
        };
        var cloud = new CloudSyncBackupDto
        {
            SyncProvider = "s3",
            AutoSyncEnabled = true,
            WebDavUrl = "https://example.invalid/dav/",
            WebDavUser = "fixture_user",
            WebDavPassword = "fixture_webdav_password_value",
            S3Endpoint = "https://s3.example.invalid",
            S3Bucket = "fixture-bucket",
            S3Region = "cn-test-1",
            S3Prefix = "DayNew/",
            S3AccessKeyId = "fixture_ak_id",
            S3AccessKeySecret = "fixture_s3_secret_value",
            S3ForcePathStyle = true
        };

        var encBytes = DataTransferService.BuildV2ZipBytes(
            BuildSampleStore(),
            "{\"id\":\"s_timed\",\"for\":\"2026-12-24\",\"at\":\"2026-12-24 11:00:00\",\"done\":true}\n",
            1,
            prefs,
            cloud,
            includeCloudSync: true,
            password: FixturePassword,
            appVersion: "1.3.1",
            platform: "windows",
            exportedAt: "2026-12-24T01:30:00+08:00",
            fixedSalt: FixedSalt,
            fixedNonce: FixedNonce,
            fixedIterations: GoldenIterations);

        File.WriteAllBytes(encPath, encBytes);

        // 原始 zip 二进制绝不含明文云凭据
        var rawText = Encoding.UTF8.GetString(encBytes);
        Assert.DoesNotContain("fixture_webdav_password_value", rawText);
        Assert.DoesNotContain("fixture_s3_secret_value", rawText);
        Assert.DoesNotContain("cloud-sync.json", rawText);

        var header = DataTransferService.InspectPackage(encPath);
        Assert.True(header.RequiresPassword);
        Assert.Equal(2, header.SchemaVersion);

        Assert.Throws<InvalidDataException>(() => DataTransferService.InspectPackage(encPath, "WrongPwd#99"));

        var unlocked = DataTransferService.InspectPackage(encPath, FixturePassword);
        Assert.False(unlocked.RequiresPassword);
        Assert.True(unlocked.HasPreferences);
        Assert.True(unlocked.HasCloudSync);
        Assert.Equal("dark", unlocked.Preferences!.ThemeMode);
        Assert.False(unlocked.Preferences.WorkHoursEnabled);
        Assert.Equal(2, unlocked.Preferences.WorkHoursSegments!.Count);
        Assert.Equal("24:00", unlocked.Preferences.WorkHoursSegments[1].End);
        Assert.Equal("s3", unlocked.CloudSync!.SyncProvider);
        Assert.Equal("fixture_webdav_password_value", unlocked.CloudSync.WebDavPassword);
        Assert.Equal("fixture_s3_secret_value", unlocked.CloudSync.S3AccessKeySecret);
        Assert.True(unlocked.CloudSync.S3ForcePathStyle);
    }

    [Fact]
    public void InspectPackage_RejectsFutureSchemaVersionAndTamperedPayload()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), "daynew-b2-tests-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmpDir);

        // 1. 未来版本 schemaVersion=99
        var futurePath = Path.Combine(tmpDir, "future.daynew.zip");
        using (var fs = File.Create(futurePath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            using var w = new StreamWriter(zip.CreateEntry("manifest.json").Open(), Encoding.UTF8);
            w.Write("{\"schemaVersion\":99,\"format\":\"daynew-backup\",\"encrypted\":false}");
        }
        var futureEx = Assert.Throws<InvalidDataException>(() => DataTransferService.InspectPackage(futurePath));
        Assert.Contains("v99", futureEx.Message);

        // 2. 校验和篡改
        var tamperedPath = Path.Combine(tmpDir, "tampered.daynew.zip");
        using (var fs = File.Create(tamperedPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open(), Encoding.UTF8))
                w.Write("{\"schemaVersion\":2,\"format\":\"daynew-backup\",\"encrypted\":false,\"checksums\":{\"data.json\":\"0000000000000000\"}}");
            using (var w = new StreamWriter(zip.CreateEntry("data.json").Open(), Encoding.UTF8))
                w.Write("{\"schedules\":[],\"goals\":[],\"tags\":[],\"persons\":[],\"locations\":[]}");
        }
        var tamperEx = Assert.Throws<InvalidDataException>(() => DataTransferService.InspectPackage(tamperedPath));
        Assert.Contains("校验失败", tamperEx.Message);

        // 3. 旧版 v1 无 manifest 兼容
        var legacyPath = Path.Combine(tmpDir, "legacy-v1.daynew.zip");
        using (var fs = File.Create(legacyPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("data.json").Open(), Encoding.UTF8))
                w.Write("{\"schedules\":[{\"id\":\"old1\",\"title\":\"旧版任务\"}],\"goals\":[],\"tags\":[],\"persons\":[],\"locations\":[]}");
        }
        var legacyPreview = DataTransferService.InspectPackage(legacyPath);
        Assert.False(legacyPreview.RequiresPassword);
        Assert.Equal(1, legacyPreview.SchemaVersion);
        Assert.Equal(1, legacyPreview.ScheduleCount);
    }

    [Fact]
    public void PrintGoldenCipherHex_ForCrossPlatformVerification()
    {
        var plaintext = Encoding.UTF8.GetBytes("daynew-v2-golden-payload-你好");
        var cipher = BackupCrypto.EncryptWithParams(plaintext, FixturePassword, FixedSalt, FixedNonce, GoldenIterations, out _);
        Assert.NotEmpty(cipher);
    }
}
