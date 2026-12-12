using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Velopack;
using Velopack.Sources;

namespace DayNew.Services;

public enum UpdateStatus
{
    Idle,
    Checking,
    UpToDate,
    Downloading,
    ReadyToInstall,
    Error,
}

public sealed record ReleaseAssetInfo(string Name, string DownloadUrl);

public sealed record LatestReleaseInfo(
    string Version,
    string Notes,
    IReadOnlyList<ReleaseAssetInfo> Assets)
{
    public ReleaseAssetInfo? FindWindowsSetupAsset() =>
        Assets.FirstOrDefault(a =>
            string.Equals(a.Name, "DayNew.App-win-Setup.exe", StringComparison.OrdinalIgnoreCase))
        ?? Assets.FirstOrDefault(a =>
            a.Name.EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase));
}

public sealed record UpdateStateSnapshot(
    UpdateStatus Status,
    string CurrentVersion,
    string LatestVersion,
    int ProgressPercent,
    string StatusMessage,
    bool IsVelopackReady,
    string? DownloadedInstallerPath,
    string? ReleaseNotes);

/// <summary>
/// 应用自动更新服务：
/// - Velopack 安装版走 GithubSource 增量下载并在重启/退出时自动应用；
/// - 非安装版（便携版/本地开发态）直接从 GitHub Releases 下载最新 Setup.exe 到下载目录并拉起安装器。
/// 支持可选的 GitHub 下载加速镜像前缀，镜像失败时自动回退直连。
/// </summary>
public sealed class AppUpdateService
{
    public const string RepoUrl = "https://github.com/Purestblues/DayNew";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/Purestblues/DayNew/releases/latest";

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private UpdateManager? _pendingManager;
    private UpdateInfo? _pendingUpdate;

    public UpdateStateSnapshot CurrentState { get; private set; } = new(
        UpdateStatus.Idle,
        CurrentVersion: "",
        LatestVersion: "",
        ProgressPercent: 0,
        StatusMessage: "尚未检查更新",
        IsVelopackReady: false,
        DownloadedInstallerPath: null,
        ReleaseNotes: null);

    public event Action<UpdateStateSnapshot>? StateChanged;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "DayNew-Windows");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        return client;
    }

    public static int CompareVersions(string? a, string? b)
    {
        var pa = ParseSemVerParts(a);
        var pb = ParseSemVerParts(b);
        var max = Math.Max(pa.Length, pb.Length);
        for (var i = 0; i < max; i++)
        {
            var va = i < pa.Length ? pa[i] : 0;
            var vb = i < pb.Length ? pb[i] : 0;
            if (va != vb) return va.CompareTo(vb);
        }
        return 0;
    }

    private static int[] ParseSemVerParts(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [0];
        var cleaned = raw.Trim();
        if (cleaned.StartsWith('v') || cleaned.StartsWith('V'))
            cleaned = cleaned[1..];
        var dash = cleaned.IndexOf('-');
        if (dash >= 0) cleaned = cleaned[..dash];
        var plus = cleaned.IndexOf('+');
        if (plus >= 0) cleaned = cleaned[..plus];

        return cleaned.Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s.Trim(), out var n) ? n : 0)
            .ToArray();
    }

    public static string NormalizeVersionLabel(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        var plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];
        return s;
    }

    public static string ApplyMirror(string url, string? mirrorPrefix)
    {
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(mirrorPrefix))
            return url;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return url;

        var host = uri.Host;
        var isDownloadHost = string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        if (!isDownloadHost)
            return url;

        var prefix = mirrorPrefix.Trim();
        if (!prefix.EndsWith('/')) prefix += "/";
        return prefix + url;
    }

    public static bool TryParseLatestRelease(string json, out LatestReleaseInfo? info)
    {
        info = null;
        if (string.IsNullOrWhiteSpace(json)) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;

            var tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
            var version = NormalizeVersionLabel(tagName);
            if (string.IsNullOrEmpty(version)) return false;

            var body = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? "") : "";
            var assets = new List<ReleaseAssetInfo>();
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in assetsEl.EnumerateArray())
                {
                    var name = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
                    var dl = item.TryGetProperty("browser_download_url", out var urlEl) ? urlEl.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(dl))
                        assets.Add(new ReleaseAssetInfo(name, dl));
                }
            }

            info = new LatestReleaseInfo(version, body, assets);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<UpdateStateSnapshot> CheckAndAutoDownloadAsync(
        string currentVersion,
        string? mirrorPrefix,
        bool silent,
        CancellationToken ct = default)
    {
        var normalizedCurrent = NormalizeVersionLabel(currentVersion);
        if (!await _gate.WaitAsync(0, ct).ConfigureAwait(false))
            return CurrentState;

        try
        {
            if (CurrentState.Status == UpdateStatus.ReadyToInstall &&
                CompareVersions(CurrentState.LatestVersion, normalizedCurrent) > 0)
            {
                return CurrentState;
            }

            Publish(new UpdateStateSnapshot(
                UpdateStatus.Checking,
                normalizedCurrent,
                LatestVersion: "",
                ProgressPercent: 0,
                StatusMessage: "正在检查更新…",
                IsVelopackReady: false,
                DownloadedInstallerPath: null,
                ReleaseNotes: null));

            var downloader = new MirrorFileDownloader(mirrorPrefix);
            var source = new GithubSource(RepoUrl, accessToken: null, prerelease: false, downloader: downloader);
            var mgr = new UpdateManager(source);

            if (mgr.IsInstalled)
            {
                var info = await mgr.CheckForUpdatesAsync().ConfigureAwait(false);
                if (info is null)
                {
                    return Publish(new UpdateStateSnapshot(
                        UpdateStatus.UpToDate,
                        normalizedCurrent,
                        normalizedCurrent,
                        ProgressPercent: 100,
                        StatusMessage: $"已是最新版本 v{normalizedCurrent}",
                        IsVelopackReady: false,
                        DownloadedInstallerPath: null,
                        ReleaseNotes: null));
                }

                var targetVer = NormalizeVersionLabel(info.TargetFullRelease.Version?.ToString());
                var notes = info.TargetFullRelease.NotesMarkdown;

                Publish(new UpdateStateSnapshot(
                    UpdateStatus.Downloading,
                    normalizedCurrent,
                    targetVer,
                    ProgressPercent: 0,
                    StatusMessage: $"发现新版本 v{targetVer}，正在后台下载增量更新…",
                    IsVelopackReady: false,
                    DownloadedInstallerPath: null,
                    ReleaseNotes: notes));

                await mgr.DownloadUpdatesAsync(
                    info,
                    progress => Publish(new UpdateStateSnapshot(
                        UpdateStatus.Downloading,
                        normalizedCurrent,
                        targetVer,
                        ProgressPercent: Math.Clamp(progress, 0, 100),
                        StatusMessage: $"正在下载 v{targetVer} ({Math.Clamp(progress, 0, 100)}%)…",
                        IsVelopackReady: false,
                        DownloadedInstallerPath: null,
                        ReleaseNotes: notes)),
                    ct).ConfigureAwait(false);

                _pendingManager = mgr;
                _pendingUpdate = info;

                return Publish(new UpdateStateSnapshot(
                    UpdateStatus.ReadyToInstall,
                    normalizedCurrent,
                    targetVer,
                    ProgressPercent: 100,
                    StatusMessage: $"新版本 v{targetVer} 已准备就绪，重启后即可生效",
                    IsVelopackReady: true,
                    DownloadedInstallerPath: null,
                    ReleaseNotes: notes));
            }

            // 非 Velopack 安装版（便携版 / 本地调试）：查询 GitHub 最新 Release 并下载 Setup.exe
            using var apiCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            apiCts.CancelAfter(TimeSpan.FromSeconds(15));
            using var apiResp = await SharedHttp.GetAsync(LatestReleaseApiUrl, apiCts.Token).ConfigureAwait(false);
            apiResp.EnsureSuccessStatusCode();
            var json = await apiResp.Content.ReadAsStringAsync(apiCts.Token).ConfigureAwait(false);

            if (!TryParseLatestRelease(json, out var release) || release is null)
                throw new InvalidDataException("无法解析 GitHub Release 版本信息。");

            if (CompareVersions(release.Version, normalizedCurrent) <= 0)
            {
                return Publish(new UpdateStateSnapshot(
                    UpdateStatus.UpToDate,
                    normalizedCurrent,
                    release.Version,
                    ProgressPercent: 100,
                    StatusMessage: $"已是最新版本 v{normalizedCurrent}",
                    IsVelopackReady: false,
                    DownloadedInstallerPath: null,
                    ReleaseNotes: release.Notes));
            }

            var setupAsset = release.FindWindowsSetupAsset()
                ?? throw new InvalidDataException($"v{release.Version} 未附带 Windows 安装程序（Setup.exe）。");

            var downloadsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads");
            Directory.CreateDirectory(downloadsDir);
            var targetExePath = Path.Combine(downloadsDir, $"DayNew-Setup-v{release.Version}.exe");

            if (!File.Exists(targetExePath) || new FileInfo(targetExePath).Length == 0)
            {
                Publish(new UpdateStateSnapshot(
                    UpdateStatus.Downloading,
                    normalizedCurrent,
                    release.Version,
                    ProgressPercent: 0,
                    StatusMessage: $"发现新版本 v{release.Version}，正在后台下载安装程序…",
                    IsVelopackReady: false,
                    DownloadedInstallerPath: null,
                    ReleaseNotes: release.Notes));

                await DownloadInstallerWithFallbackAsync(
                    setupAsset.DownloadUrl,
                    mirrorPrefix,
                    targetExePath,
                    pct => Publish(new UpdateStateSnapshot(
                        UpdateStatus.Downloading,
                        normalizedCurrent,
                        release.Version,
                        ProgressPercent: pct,
                        StatusMessage: $"正在下载安装程序 v{release.Version} ({pct}%)…",
                        IsVelopackReady: false,
                        DownloadedInstallerPath: null,
                        ReleaseNotes: release.Notes)),
                    ct).ConfigureAwait(false);
            }

            return Publish(new UpdateStateSnapshot(
                UpdateStatus.ReadyToInstall,
                normalizedCurrent,
                release.Version,
                ProgressPercent: 100,
                StatusMessage: $"新版本 v{release.Version} 安装程序已下载至下载目录",
                IsVelopackReady: false,
                DownloadedInstallerPath: targetExePath,
                ReleaseNotes: release.Notes));
        }
        catch (OperationCanceledException)
        {
            return Publish(new UpdateStateSnapshot(
                UpdateStatus.Idle,
                normalizedCurrent,
                LatestVersion: "",
                ProgressPercent: 0,
                StatusMessage: "已取消检查更新",
                IsVelopackReady: false,
                DownloadedInstallerPath: null,
                ReleaseNotes: null));
        }
        catch (Exception ex)
        {
            var msg = silent ? "自动检查更新失败（可在设置中手动重试）" : $"检查更新失败：{ex.Message}";
            return Publish(new UpdateStateSnapshot(
                UpdateStatus.Error,
                normalizedCurrent,
                LatestVersion: "",
                ProgressPercent: 0,
                StatusMessage: msg,
                IsVelopackReady: false,
                DownloadedInstallerPath: null,
                ReleaseNotes: null));
        }
        finally
        {
            _gate.Release();
        }
    }

    public bool ApplyUpdate(Action? beforeRestart = null)
    {
        if (CurrentState.Status != UpdateStatus.ReadyToInstall)
            return false;

        if (CurrentState.IsVelopackReady && _pendingManager is not null && _pendingUpdate is not null)
        {
            beforeRestart?.Invoke();
            _pendingManager.ApplyUpdatesAndRestart(_pendingUpdate.TargetFullRelease);
            return true;
        }

        if (!string.IsNullOrWhiteSpace(CurrentState.DownloadedInstallerPath) &&
            File.Exists(CurrentState.DownloadedInstallerPath))
        {
            Process.Start(new ProcessStartInfo(CurrentState.DownloadedInstallerPath)
            {
                UseShellExecute = true,
            });
            return true;
        }

        return false;
    }

    private static async Task DownloadInstallerWithFallbackAsync(
        string originalUrl,
        string? mirrorPrefix,
        string targetExePath,
        Action<int> onProgress,
        CancellationToken ct)
    {
        var mirrored = ApplyMirror(originalUrl, mirrorPrefix);
        if (!string.Equals(mirrored, originalUrl, StringComparison.Ordinal))
        {
            try
            {
                await StreamDownloadToFileAsync(mirrored, targetExePath, onProgress, ct).ConfigureAwait(false);
                return;
            }
            catch when (!ct.IsCancellationRequested)
            {
                // 镜像不可用时回退直连 GitHub
            }
        }

        await StreamDownloadToFileAsync(originalUrl, targetExePath, onProgress, ct).ConfigureAwait(false);
    }

    private static async Task StreamDownloadToFileAsync(
        string url,
        string targetExePath,
        Action<int> onProgress,
        CancellationToken ct)
    {
        var tmpPath = targetExePath + ".tmp";
        if (File.Exists(tmpPath)) File.Delete(tmpPath);

        try
        {
            using var resp = await SharedHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            var totalBytes = resp.Content.Headers.ContentLength ?? -1L;
            await using (var input = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var output = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long readTotal = 0;
                var lastPct = -1;
                while (true)
                {
                    var read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                    if (read <= 0) break;
                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    readTotal += read;
                    if (totalBytes > 0)
                    {
                        var pct = (int)Math.Clamp(readTotal * 100L / totalBytes, 0, 99);
                        if (pct != lastPct)
                        {
                            lastPct = pct;
                            onProgress(pct);
                        }
                    }
                }
            }

            File.Move(tmpPath, targetExePath, overwrite: true);
            onProgress(100);
        }
        catch
        {
            try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            throw;
        }
    }

    private UpdateStateSnapshot Publish(UpdateStateSnapshot snapshot)
    {
        CurrentState = snapshot;
        StateChanged?.Invoke(snapshot);
        return snapshot;
    }

    private sealed class MirrorFileDownloader(string? mirrorPrefix) : IFileDownloader
    {
        private readonly HttpClientFileDownloader _inner = new();

        public async Task DownloadFile(
            string url,
            string targetFile,
            Action<int> progress,
            IDictionary<string, string>? headers = null,
            double timeout = 30,
            CancellationToken cancelToken = default)
        {
            var mirrored = ApplyMirror(url, mirrorPrefix);
            if (!string.Equals(mirrored, url, StringComparison.Ordinal))
            {
                try
                {
                    await _inner.DownloadFile(mirrored, targetFile, progress, headers, timeout, cancelToken).ConfigureAwait(false);
                    return;
                }
                catch when (!cancelToken.IsCancellationRequested)
                {
                }
            }

            await _inner.DownloadFile(url, targetFile, progress, headers, timeout, cancelToken).ConfigureAwait(false);
        }

        public async Task<byte[]> DownloadBytes(
            string url,
            IDictionary<string, string>? headers = null,
            double timeout = 30)
        {
            var mirrored = ApplyMirror(url, mirrorPrefix);
            if (!string.Equals(mirrored, url, StringComparison.Ordinal))
            {
                try
                {
                    return await _inner.DownloadBytes(mirrored, headers, timeout).ConfigureAwait(false);
                }
                catch
                {
                }
            }

            return await _inner.DownloadBytes(url, headers, timeout).ConfigureAwait(false);
        }

        public async Task<string> DownloadString(
            string url,
            IDictionary<string, string>? headers = null,
            double timeout = 30)
        {
            var mirrored = ApplyMirror(url, mirrorPrefix);
            if (!string.Equals(mirrored, url, StringComparison.Ordinal))
            {
                try
                {
                    return await _inner.DownloadString(mirrored, headers, timeout).ConfigureAwait(false);
                }
                catch
                {
                }
            }

            return await _inner.DownloadString(url, headers, timeout).ConfigureAwait(false);
        }
    }
}
