using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DayNew.Core;
using DayNew.ViewModels;

namespace DayNew.Services;

/// <summary>
/// 轻量 S3 兼容客户端（零第三方依赖，内置 AWS Signature V4）：
///   - 自动适配阿里云 OSS（`oss-cn-xxx.aliyuncs.com` 自动补全 `s3.` 前缀、默认 Virtual-Hosted 寻址、留空自动识别 Region）
///   - 同时兼容 Cloudflare R2、腾讯云 COS、Backblaze B2 与自建 MinIO（支持可选 Path-Style）
///   - 复用与 WebDAV 一致的 `backup-latest.daynew.zip` 手动备份与 `device-&lt;deviceId&gt;.json.gz` 多端 HLC 增量同步契约
/// </summary>
public static partial class S3Service
{
    private static readonly int[] RetryDelaysMs = { 500, 1200 };

    public sealed record S3Config(
        string Endpoint,
        string Bucket,
        string Region,
        string Prefix,
        string AccessKeyId,
        string AccessKeySecret,
        bool ForcePathStyle);

    public sealed record NormalizedS3Target(
        Uri BaseEndpoint,
        string Bucket,
        string Region,
        string Prefix,
        bool UsePathStyle);

    [GeneratedRegex(@"^oss-([a-z0-9-]+?)(-internal)?\.aliyuncs\.com$", RegexOptions.IgnoreCase)]
    private static partial Regex AliyunBareEndpointRegex();

    [GeneratedRegex(@"^s3\.oss-([a-z0-9-]+?)(?:-internal)?\.aliyuncs\.com$", RegexOptions.IgnoreCase)]
    private static partial Regex AliyunS3EndpointRegex();

    [GeneratedRegex(@"^s3\.([a-z0-9-]+)\.backblazeb2\.com$", RegexOptions.IgnoreCase)]
    private static partial Regex BackblazeEndpointRegex();

    [GeneratedRegex(@"^cos\.([a-z0-9-]+)\.myqcloud\.com$", RegexOptions.IgnoreCase)]
    private static partial Regex TencentCosEndpointRegex();

    public static NormalizedS3Target NormalizeTarget(S3Config cfg)
    {
        var rawEndpoint = (cfg.Endpoint ?? "").Trim();
        if (string.IsNullOrWhiteSpace(rawEndpoint))
            throw new ArgumentException("请先填写 S3 Endpoint 地址", nameof(cfg));

        var bucket = (cfg.Bucket ?? "").Trim();
        if (string.IsNullOrWhiteSpace(bucket))
            throw new ArgumentException("请先填写 Bucket 存储桶名称", nameof(cfg));
        if (bucket.Contains('/') || bucket.Any(char.IsWhiteSpace))
            throw new ArgumentException("Bucket 名称不能包含斜杠或空白字符", nameof(cfg));

        if (string.IsNullOrWhiteSpace(cfg.AccessKeyId) || string.IsNullOrEmpty(cfg.AccessKeySecret))
            throw new ArgumentException("请先填写 AccessKey ID 与 Secret", nameof(cfg));

        if (!rawEndpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !rawEndpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            rawEndpoint = "https://" + rawEndpoint;
        }

        if (!Uri.TryCreate(rawEndpoint, UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("S3 Endpoint 格式无效，需为有效的 http(s) 地址", nameof(cfg));
        }

        var host = parsed.Host;
        if (AliyunBareEndpointRegex().IsMatch(host))
            host = "s3." + host;

        var builder = new UriBuilder(parsed.Scheme, host, parsed.IsDefaultPort ? -1 : parsed.Port);
        var baseEndpoint = builder.Uri;

        var region = (cfg.Region ?? "").Trim();
        if (string.IsNullOrEmpty(region))
            region = DetectRegionFromHost(host);

        var usePathStyle = cfg.ForcePathStyle ||
                           IPAddress.TryParse(host, out _) ||
                           host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

        var prefix = (cfg.Prefix ?? "").Trim().Trim('/');
        if (!string.IsNullOrEmpty(prefix))
            prefix += "/";

        return new NormalizedS3Target(baseEndpoint, bucket, region, prefix, usePathStyle);
    }

    private static string DetectRegionFromHost(string host)
    {
        var ali = AliyunS3EndpointRegex().Match(host);
        if (ali.Success) return ali.Groups[1].Value.ToLowerInvariant();

        if (host.EndsWith(".r2.cloudflarestorage.com", StringComparison.OrdinalIgnoreCase))
            return "auto";

        var b2 = BackblazeEndpointRegex().Match(host);
        if (b2.Success) return b2.Groups[1].Value.ToLowerInvariant();

        var cos = TencentCosEndpointRegex().Match(host);
        if (cos.Success) return cos.Groups[1].Value.ToLowerInvariant();

        return "us-east-1";
    }

    public static async Task<(bool Ok, string Message)> TestConnectionAsync(
        S3Config cfg,
        CancellationToken ct = default)
    {
        var target = NormalizeTarget(cfg);
        using var client = CreateClient();

        var query = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["list-type"] = "2",
            ["max-keys"] = "1"
        };
        if (!string.IsNullOrEmpty(target.Prefix))
            query["prefix"] = target.Prefix;

        using var resp = await SendWithRetryAsync(
            client,
            () => BuildSignedRequest(HttpMethod.Get, target, cfg.AccessKeyId.Trim(), cfg.AccessKeySecret, objectKey: "", query, payload: Array.Empty<byte>()),
            ct).ConfigureAwait(false);

        if (resp.IsSuccessStatusCode)
            return (true, "连接成功");

        var msg = await FormatS3ErrorAsync(resp, "连接失败", ct).ConfigureAwait(false);
        return (false, msg);
    }

    public static async Task<string> UploadBackupZipAsync(
        DayStore store,
        StoreFile storeFile,
        CompletionLog completionLog,
        S3Config cfg,
        CancellationToken ct = default)
    {
        var target = NormalizeTarget(cfg);
        using var client = CreateClient();

        Directory.CreateDirectory(DataTransferService.BackupsFolder);
        var tempZipPath = Path.Combine(DataTransferService.BackupsFolder, "s3-upload.daynew.zip");
        DataTransferService.ExportToZip(store, storeFile, completionLog, tempZipPath);
        var payload = await File.ReadAllBytesAsync(tempZipPath, ct).ConfigureAwait(false);

        var objectKey = target.Prefix + WebDavService.CloudBackupFileName;
        using var resp = await SendWithRetryAsync(
            client,
            () => BuildSignedRequest(HttpMethod.Put, target, cfg.AccessKeyId.Trim(), cfg.AccessKeySecret, objectKey, query: null, payload, contentType: "application/zip"),
            ct).ConfigureAwait(false);

        await ThrowIfS3ErrorAsync(resp, "上传备份文件失败", ct).ConfigureAwait(false);
        return DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    }

    public static async Task<string> DownloadBackupZipAsync(
        S3Config cfg,
        CancellationToken ct = default)
    {
        var target = NormalizeTarget(cfg);
        using var client = CreateClient();

        var objectKey = target.Prefix + WebDavService.CloudBackupFileName;
        using var resp = await SendWithRetryAsync(
            client,
            () => BuildSignedRequest(HttpMethod.Get, target, cfg.AccessKeyId.Trim(), cfg.AccessKeySecret, objectKey, query: null, payload: Array.Empty<byte>()),
            ct).ConfigureAwait(false);

        if (resp.StatusCode == HttpStatusCode.NotFound)
            throw new FileNotFoundException($"云端尚无备份文件（{objectKey}）");

        await ThrowIfS3ErrorAsync(resp, "下载云端备份失败", ct).ConfigureAwait(false);

        var bytes = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        Directory.CreateDirectory(DataTransferService.BackupsFolder);

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var localPath = Path.Combine(DataTransferService.BackupsFolder, $"s3-restore-{stamp}.daynew.zip");
        var seq = 2;
        while (File.Exists(localPath))
        {
            localPath = Path.Combine(DataTransferService.BackupsFolder, $"s3-restore-{stamp}-{seq}.daynew.zip");
            seq++;
        }

        var tmpLocalPath = localPath + ".tmp";
        await File.WriteAllBytesAsync(tmpLocalPath, bytes, ct).ConfigureAwait(false);
        File.Move(tmpLocalPath, localPath, overwrite: true);
        return localPath;
    }

    /// <summary>
    /// 多设备快照双向同步（必须由 UI 线程发起，两次 await 之间自动回到调用上下文读写 DayStore）。
    /// </summary>
    public static async Task<WebDavService.SyncResult> SyncMultiDeviceAsync(
        DayStore store,
        StoreFile storeFile,
        CompletionLog completionLog,
        AppSettings settings,
        CancellationToken ct = default)
    {
        var cfg = new S3Config(
            settings.S3Endpoint,
            settings.S3Bucket,
            settings.S3Region,
            settings.S3Prefix,
            settings.S3AccessKeyId,
            settings.GetS3AccessKeySecret(),
            settings.S3ForcePathStyle);

        var target = NormalizeTarget(cfg);
        var pull = await PullRemoteSnapshotsAsync(target, cfg, settings, ct);

        var localDto = StoreFile.ToDto(store);
        var totalUpdated = 0;
        var totalConflicts = 0;
        var addedCompletions = 0;

        foreach (var peer in pull.Peers)
        {
            var peerId = string.IsNullOrWhiteSpace(peer.Snapshot.DeviceId)
                ? peer.FileName
                : peer.Snapshot.DeviceId;
            settings.PeerWatermarks.TryGetValue(peerId, out var watermark);

            var report = SyncMergeEngine.MergeStore(localDto, peer.Snapshot.Store, watermark);
            localDto = report.MergedDto;
            totalUpdated += report.UpdatedCount;
            totalConflicts += report.ConflictCopiesCount;

            if (peer.Snapshot.Completions.Count > 0)
                addedCompletions += completionLog.MergeEntries(peer.Snapshot.Completions);

            var nextWatermark = HlcClock.Max(report.MaxRemoteHlc, peer.Snapshot.SnapshotHlc);
            if (!string.IsNullOrEmpty(nextWatermark))
            {
                HlcClock.Observe(nextWatermark);
                settings.PeerWatermarks[peerId] = nextWatermark;
            }

            if (!string.IsNullOrEmpty(peer.ETag))
                settings.PeerEtags[peer.FileName] = peer.ETag;
        }

        var storeChanged = totalUpdated > 0 || totalConflicts > 0;
        if (storeChanged)
        {
            StoreFile.Apply(localDto, store);
            storeFile.Flush(store);
        }

        var allCompletions = completionLog.ReadAll();
        var fingerprint = WebDavService.ComputeStoreFingerprint(localDto, allCompletions.Count);
        var needUpload = !pull.OwnFileExistsOnServer ||
                         !string.Equals(settings.LastUploadedFingerprint, fingerprint, StringComparison.Ordinal);

        if (needUpload)
        {
            var snapshot = new DeviceSnapshotDto
            {
                Version = 1,
                DeviceId = settings.DeviceId,
                SnapshotHlc = HlcClock.Tick(settings.DeviceId),
                Store = localDto,
                Completions = allCompletions.ToList()
            };
            await PushDeviceSnapshotAsync(target, cfg, snapshot, ct);
            settings.LastUploadedFingerprint = fingerprint;
        }

        var syncedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        settings.LastWebDavSyncAt = syncedAt;
        settings.Save();

        return new WebDavService.SyncResult(
            RemoteFilesChecked: pull.RemoteDeviceFilesCount,
            RemoteFilesDownloaded: pull.Peers.Count,
            UpdatedCount: totalUpdated,
            ConflictCopiesCount: totalConflicts,
            AddedCompletions: addedCompletions,
            UploadedOwn: needUpload,
            StoreChanged: storeChanged,
            SyncedAt: syncedAt);
    }

    private static async Task<WebDavService.RemotePullBundle> PullRemoteSnapshotsAsync(
        NormalizedS3Target target,
        S3Config cfg,
        AppSettings settings,
        CancellationToken ct)
    {
        using var client = CreateClient();
        var ak = cfg.AccessKeyId.Trim();
        var entries = new List<(string FileName, string ETag)>();
        string? continuationToken = null;
        var listPrefix = target.Prefix + "device-";

        do
        {
            var query = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["list-type"] = "2",
                ["prefix"] = listPrefix
            };
            if (!string.IsNullOrEmpty(continuationToken))
                query["continuation-token"] = continuationToken;

            using var listResp = await SendWithRetryAsync(
                client,
                () => BuildSignedRequest(HttpMethod.Get, target, ak, cfg.AccessKeySecret, objectKey: "", query, Array.Empty<byte>()),
                ct).ConfigureAwait(false);

            await ThrowIfS3ErrorAsync(listResp, "列举远端同步目录失败", ct).ConfigureAwait(false);
            var xmlText = await listResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var (pageItems, nextToken) = ParseListObjectsV2Xml(xmlText, target.Prefix);
            entries.AddRange(pageItems);
            continuationToken = nextToken;
        } while (!string.IsNullOrEmpty(continuationToken));

        var ownFileName = WebDavService.GetDeviceSnapshotFileName(settings.DeviceId);
        var ownExists = false;
        var remoteDeviceFiles = 0;
        var peers = new List<WebDavService.RemotePeerSnapshot>();

        foreach (var (fileName, etag) in entries)
        {
            if (!fileName.StartsWith("device-", StringComparison.OrdinalIgnoreCase) ||
                !fileName.EndsWith(".json.gz", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(fileName, ownFileName, StringComparison.OrdinalIgnoreCase))
            {
                ownExists = true;
                continue;
            }

            remoteDeviceFiles++;
            if (!string.IsNullOrEmpty(etag) &&
                settings.PeerEtags.TryGetValue(fileName, out var cachedEtag) &&
                string.Equals(cachedEtag, etag, StringComparison.Ordinal))
            {
                continue;
            }

            var objectKey = target.Prefix + fileName;
            using var getResp = await SendWithRetryAsync(
                client,
                () => BuildSignedRequest(HttpMethod.Get, target, ak, cfg.AccessKeySecret, objectKey, query: null, Array.Empty<byte>()),
                ct).ConfigureAwait(false);

            if (getResp.StatusCode == HttpStatusCode.NotFound) continue;
            await ThrowIfS3ErrorAsync(getResp, $"下载远端快照 {fileName} 失败", ct).ConfigureAwait(false);

            var gzBytes = await getResp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            var resolvedEtag = getResp.Headers.ETag?.Tag ?? etag;
            var snapshot = WebDavService.DeserializeSnapshotGzip(gzBytes);
            peers.Add(new WebDavService.RemotePeerSnapshot(fileName, resolvedEtag, snapshot));
        }

        return new WebDavService.RemotePullBundle(peers, ownExists, remoteDeviceFiles);
    }

    private static async Task PushDeviceSnapshotAsync(
        NormalizedS3Target target,
        S3Config cfg,
        DeviceSnapshotDto snapshot,
        CancellationToken ct)
    {
        using var client = CreateClient();
        var gzBytes = await Task.Run(() => WebDavService.SerializeSnapshotGzip(snapshot), ct).ConfigureAwait(false);
        var objectKey = target.Prefix + WebDavService.GetDeviceSnapshotFileName(snapshot.DeviceId);

        using var putResp = await SendWithRetryAsync(
            client,
            () => BuildSignedRequest(HttpMethod.Put, target, cfg.AccessKeyId.Trim(), cfg.AccessKeySecret, objectKey, query: null, gzBytes, contentType: "application/gzip"),
            ct).ConfigureAwait(false);

        await ThrowIfS3ErrorAsync(putResp, "上传本机快照失败", ct).ConfigureAwait(false);
    }

    internal static (List<(string FileName, string ETag)> Items, string? NextContinuationToken) ParseListObjectsV2Xml(
        string xmlText,
        string prefix)
    {
        var items = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(xmlText)) return (items, null);

        try
        {
            var doc = XDocument.Parse(xmlText);
            foreach (var content in doc.Descendants().Where(e => e.Name.LocalName == "Contents"))
            {
                var key = content.Elements().FirstOrDefault(e => e.Name.LocalName == "Key")?.Value;
                if (string.IsNullOrWhiteSpace(key)) continue;

                var relative = key;
                if (!string.IsNullOrEmpty(prefix))
                {
                    if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    relative = key[prefix.Length..];
                }

                if (string.IsNullOrEmpty(relative) || relative.Contains('/')) continue;

                var etag = content.Elements().FirstOrDefault(e => e.Name.LocalName == "ETag")?.Value?.Trim() ?? "";
                items.Add((relative, etag));
            }

            var isTruncated = string.Equals(
                doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "IsTruncated")?.Value?.Trim(),
                "true",
                StringComparison.OrdinalIgnoreCase);

            var nextToken = isTruncated
                ? doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "NextContinuationToken")?.Value?.Trim()
                : null;

            return (items, string.IsNullOrWhiteSpace(nextToken) ? null : nextToken);
        }
        catch
        {
            return (items, null);
        }
    }

    internal static HttpRequestMessage BuildSignedRequest(
        HttpMethod method,
        NormalizedS3Target target,
        string accessKeyId,
        string accessKeySecret,
        string objectKey,
        IReadOnlyDictionary<string, string>? query,
        byte[] payload,
        string? contentType = null,
        DateTimeOffset? timestampOverride = null)
    {
        var utcNow = (timestampOverride ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var amzDate = utcNow.ToString("yyyyMMddTHHmmssZ");
        var dateStamp = utcNow.ToString("yyyyMMdd");

        var scheme = target.BaseEndpoint.Scheme;
        var baseHost = target.BaseEndpoint.Host;
        var portPart = target.BaseEndpoint.IsDefaultPort ? "" : ":" + target.BaseEndpoint.Port;

        var requestHost = target.UsePathStyle ? baseHost : $"{target.Bucket}.{baseHost}";
        var hostHeader = requestHost + portPart;

        var encodedKey = EncodeObjectKey(objectKey);
        var canonicalUri = target.UsePathStyle
            ? "/" + AwsUriEncode(target.Bucket) + (string.IsNullOrEmpty(encodedKey) ? "/" : "/" + encodedKey)
            : (string.IsNullOrEmpty(encodedKey) ? "/" : "/" + encodedKey);

        var canonicalQuery = BuildCanonicalQueryString(query);
        var requestUri = string.IsNullOrEmpty(canonicalQuery)
            ? $"{scheme}://{hostHeader}{canonicalUri}"
            : $"{scheme}://{hostHeader}{canonicalUri}?{canonicalQuery}";

        var payloadHash = Sha256Hex(payload);
        var canonicalHeaders =
            $"host:{hostHeader}\n" +
            $"x-amz-content-sha256:{payloadHash}\n" +
            $"x-amz-date:{amzDate}\n";
        const string signedHeaders = "host;x-amz-content-sha256;x-amz-date";

        var canonicalRequest =
            $"{method.Method}\n" +
            $"{canonicalUri}\n" +
            $"{canonicalQuery}\n" +
            $"{canonicalHeaders}\n" +
            $"{signedHeaders}\n" +
            $"{payloadHash}";

        var credentialScope = $"{dateStamp}/{target.Region}/s3/aws4_request";
        var stringToSign =
            $"AWS4-HMAC-SHA256\n" +
            $"{amzDate}\n" +
            $"{credentialScope}\n" +
            $"{Sha256Hex(Encoding.UTF8.GetBytes(canonicalRequest))}";

        var signingKey = DeriveSigningKey(accessKeySecret, dateStamp, target.Region, "s3");
        var signature = Convert.ToHexString(HmacSha256(signingKey, stringToSign)).ToLowerInvariant();
        var authHeader =
            $"AWS4-HMAC-SHA256 Credential={accessKeyId}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";

        var req = new HttpRequestMessage(method, requestUri);
        req.Headers.Host = hostHeader;
        req.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        req.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);
        req.Headers.TryAddWithoutValidation("Authorization", authHeader);

        if (method == HttpMethod.Put)
        {
            req.Content = new ByteArrayContent(payload);
            if (!string.IsNullOrEmpty(contentType))
                req.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        }

        return req;
    }

    private static string EncodeObjectKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        var segments = key.Split('/');
        for (var i = 0; i < segments.Length; i++)
            segments[i] = AwsUriEncode(segments[i]);
        return string.Join('/', segments);
    }

    private static string BuildCanonicalQueryString(IReadOnlyDictionary<string, string>? query)
    {
        if (query is null || query.Count == 0) return "";

        var pairs = query
            .Select(kv => (Key: AwsUriEncode(kv.Key), Value: AwsUriEncode(kv.Value)))
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .ThenBy(p => p.Value, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value}");

        return string.Join('&', pairs);
    }

    private static string AwsUriEncode(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var bytes = Encoding.UTF8.GetBytes(value);
        var sb = new StringBuilder(bytes.Length);
        foreach (var b in bytes)
        {
            var isUnreserved =
                (b >= 'A' && b <= 'Z') ||
                (b >= 'a' && b <= 'z') ||
                (b >= '0' && b <= '9') ||
                b is (byte)'-' or (byte)'_' or (byte)'.' or (byte)'~';

            if (isUnreserved)
                sb.Append((char)b);
            else
                sb.Append('%').Append(b.ToString("X2"));
        }
        return sb.ToString();
    }

    private static byte[] DeriveSigningKey(string secretKey, string dateStamp, string region, string service)
    {
        var kSecret = Encoding.UTF8.GetBytes("AWS4" + secretKey);
        var kDate = HmacSha256(kSecret, dateStamp);
        var kRegion = HmacSha256(kDate, region);
        var kService = HmacSha256(kRegion, service);
        return HmacSha256(kService, "aws4_request");
    }

    private static byte[] HmacSha256(byte[] key, string data)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
    }

    private static string Sha256Hex(byte[] data)
    {
        var hash = SHA256.HashData(data);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DayNew/1.1");
        return client;
    }

    private static async Task<HttpResponseMessage> SendWithRetryAsync(
        HttpClient client,
        Func<HttpRequestMessage> requestFactory,
        CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = requestFactory();
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

            var status = (int)response.StatusCode;
            if ((status == 503 || status == 429) && attempt < RetryDelaysMs.Length)
            {
                response.Dispose();
                await Task.Delay(RetryDelaysMs[attempt], ct).ConfigureAwait(false);
                continue;
            }

            return response;
        }
    }

    private static async Task ThrowIfS3ErrorAsync(HttpResponseMessage resp, string action, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode) return;

        var message = await FormatS3ErrorAsync(resp, action, ct).ConfigureAwait(false);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new UnauthorizedAccessException(message);

        throw new HttpRequestException(message);
    }

    private static async Task<string> FormatS3ErrorAsync(HttpResponseMessage resp, string action, CancellationToken ct)
    {
        string? code = null;
        string? xmlMsg = null;

        try
        {
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(body) && body.TrimStart().StartsWith('<'))
            {
                var doc = XDocument.Parse(body);
                code = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Code")?.Value?.Trim();
                xmlMsg = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Message")?.Value?.Trim();
            }
        }
        catch
        {
            // 非 XML 错误体忽略
        }

        if (string.Equals(code, "SecondLevelDomainForbidden", StringComparison.OrdinalIgnoreCase))
            return "阿里云 OSS 要求关闭路径风格（Path-Style），请取消勾选后重试";

        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ||
            string.Equals(code, "SignatureDoesNotMatch", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(code, "InvalidAccessKeyId", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(code, "AccessDenied", StringComparison.OrdinalIgnoreCase))
        {
            return "鉴权失败：请检查 AccessKey ID / Secret 与 Bucket 权限";
        }

        if (resp.StatusCode == HttpStatusCode.NotFound ||
            string.Equals(code, "NoSuchBucket", StringComparison.OrdinalIgnoreCase))
        {
            return "Bucket 不存在，请检查存储桶名称与 Endpoint 地域";
        }

        var detail = !string.IsNullOrWhiteSpace(code)
            ? $"{code}" + (string.IsNullOrWhiteSpace(xmlMsg) ? "" : $"（{xmlMsg}）")
            : $"{(int)resp.StatusCode} {resp.ReasonPhrase}";
        return $"{action}：{detail}";
    }
}
