package com.daynew.sync

import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.Response
import org.w3c.dom.Element
import org.xml.sax.InputSource
import java.io.IOException
import java.io.StringReader
import java.net.InetAddress
import java.net.URI
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.time.Instant
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.util.Locale
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec
import javax.xml.XMLConstants
import javax.xml.parsers.DocumentBuilderFactory

data class S3Config(
    val endpoint: String,
    val bucket: String,
    val region: String = "",
    val prefix: String = "DayNew/",
    val accessKeyId: String,
    val accessKeySecret: String,
    val forcePathStyle: Boolean = false,
)

data class NormalizedS3Target(
    val scheme: String,
    val host: String,
    val port: Int,
    val bucket: String,
    val region: String,
    val prefix: String,
    val usePathStyle: Boolean,
)

internal data class ListObjectsPage(
    val entries: List<PropfindEntry>,
    val nextContinuationToken: String?,
)

/**
 * 轻量 S3 兼容客户端（零第三方 SDK 依赖，内置 AWS Signature V4），与 Windows 端 Services/S3Service.cs 1:1 对齐：
 *   - 自动适配阿里云 OSS（`oss-cn-xxx.aliyuncs.com` 自动补全 `s3.` 前缀、默认 Virtual-Hosted 寻址、留空自动识别 Region）
 *   - 同时兼容 Cloudflare R2、腾讯云 COS、Backblaze B2 与自建 MinIO（支持可选 Path-Style）
 *   - 共用 `device-<deviceId>.json.gz` 快照格式与 ETag 增量拉取契约
 */
class S3Client(
    private val httpClient: OkHttpClient = WebDavClient.defaultOkHttpClient(),
) {
    fun testConnection(cfg: S3Config): ConnectionTestResult {
        val target = normalizeTarget(cfg)
        val ak = cfg.accessKeyId.trim()
        val query = linkedMapOf(
            "list-type" to "2",
            "max-keys" to "1",
        )
        if (target.prefix.isNotEmpty()) {
            query["prefix"] = target.prefix
        }

        sendWithRetry {
            buildSignedRequest(
                method = "GET",
                target = target,
                accessKeyId = ak,
                accessKeySecret = cfg.accessKeySecret,
                objectKey = "",
                query = query,
            )
        }.use { resp ->
            if (resp.isSuccessful) {
                return ConnectionTestResult(true, "连接成功")
            }
            return ConnectionTestResult(false, formatS3Error(resp, "连接失败"))
        }
    }

    fun pullRemoteSnapshots(
        cfg: S3Config,
        ownDeviceId: String,
        cachedPeerEtags: Map<String, String> = emptyMap(),
    ): RemotePullBundle {
        val target = normalizeTarget(cfg)
        val ak = cfg.accessKeyId.trim()
        val entries = mutableListOf<PropfindEntry>()
        var continuationToken: String? = null
        val listPrefix = "${target.prefix}device-"

        do {
            val query = linkedMapOf(
                "list-type" to "2",
                "prefix" to listPrefix,
            )
            if (!continuationToken.isNullOrEmpty()) {
                query["continuation-token"] = continuationToken
            }

            val page = sendWithRetry {
                buildSignedRequest(
                    method = "GET",
                    target = target,
                    accessKeyId = ak,
                    accessKeySecret = cfg.accessKeySecret,
                    objectKey = "",
                    query = query,
                )
            }.use { listResp ->
                throwIfS3Error(listResp, "列举远端同步目录失败")
                val xmlText = listResp.body?.string().orEmpty()
                parseListObjectsV2Xml(xmlText, target.prefix)
            }
            entries += page.entries
            continuationToken = page.nextContinuationToken
        } while (!continuationToken.isNullOrEmpty())

        val ownFileName = WebDavClient.getDeviceSnapshotFileName(ownDeviceId)
        var ownExists = false
        var remoteDeviceFiles = 0
        val peers = mutableListOf<RemotePeerSnapshot>()

        for ((fileName, etag) in entries) {
            if (!fileName.startsWith("device-", ignoreCase = true) ||
                !fileName.endsWith(".json.gz", ignoreCase = true)
            ) {
                continue
            }

            if (fileName.equals(ownFileName, ignoreCase = true)) {
                ownExists = true
                continue
            }

            remoteDeviceFiles++
            val cached = cachedPeerEtags[fileName]
            if (etag.isNotEmpty() && cached != null && cached == etag) {
                continue
            }

            val objectKey = target.prefix + fileName
            sendWithRetry {
                buildSignedRequest(
                    method = "GET",
                    target = target,
                    accessKeyId = ak,
                    accessKeySecret = cfg.accessKeySecret,
                    objectKey = objectKey,
                )
            }.use { getResp ->
                if (getResp.code == 404) continue
                throwIfS3Error(getResp, "下载远端快照 $fileName 失败")

                val gzBytes = getResp.body?.bytes() ?: ByteArray(0)
                val resolvedEtag = getResp.header("ETag") ?: etag
                val snapshot = WebDavClient.deserializeSnapshotGzip(gzBytes)
                peers += RemotePeerSnapshot(fileName, resolvedEtag, snapshot)
            }
        }

        return RemotePullBundle(peers, ownExists, remoteDeviceFiles)
    }

    fun pushDeviceSnapshot(
        cfg: S3Config,
        snapshot: DeviceSnapshotDto,
    ) {
        val target = normalizeTarget(cfg)
        val gzBytes = WebDavClient.serializeSnapshotGzip(snapshot)
        val objectKey = target.prefix + WebDavClient.getDeviceSnapshotFileName(snapshot.deviceId)

        sendWithRetry {
            buildSignedRequest(
                method = "PUT",
                target = target,
                accessKeyId = cfg.accessKeyId.trim(),
                accessKeySecret = cfg.accessKeySecret,
                objectKey = objectKey,
                payload = gzBytes,
                contentType = "application/gzip",
            )
        }.use { putResp ->
            throwIfS3Error(putResp, "上传本机快照失败")
        }
    }

    private fun sendWithRetry(requestFactory: () -> Request): Response {
        var attempt = 0
        while (true) {
            val response = httpClient.newCall(requestFactory()).execute()
            val status = response.code
            if ((status == 503 || status == 429) && attempt < RETRY_DELAYS_MS.size) {
                response.close()
                Thread.sleep(RETRY_DELAYS_MS[attempt])
                attempt++
                continue
            }
            return response
        }
    }

    private fun throwIfS3Error(resp: Response, action: String) {
        if (resp.isSuccessful) return
        val message = formatS3Error(resp, action)
        if (resp.code == 401 || resp.code == 403) {
            throw SecurityException(message)
        }
        throw IOException(message)
    }

    private fun formatS3Error(resp: Response, action: String): String {
        var code: String? = null
        var xmlMsg: String? = null

        val body = runCatching { resp.body?.string().orEmpty() }.getOrDefault("")
        if (body.trimStart().startsWith("<")) {
            runCatching {
                val doc = newXmlBuilder().parse(InputSource(StringReader(body)))
                code = doc.getElementsByTagNameNS("*", "Code").let { nodes ->
                    if (nodes.length > 0) nodes.item(0)?.textContent?.trim() else null
                } ?: doc.getElementsByTagName("Code").let { nodes ->
                    if (nodes.length > 0) nodes.item(0)?.textContent?.trim() else null
                }
                xmlMsg = doc.getElementsByTagNameNS("*", "Message").let { nodes ->
                    if (nodes.length > 0) nodes.item(0)?.textContent?.trim() else null
                } ?: doc.getElementsByTagName("Message").let { nodes ->
                    if (nodes.length > 0) nodes.item(0)?.textContent?.trim() else null
                }
            }
        }

        if (code.equals("SecondLevelDomainForbidden", ignoreCase = true)) {
            return "阿里云 OSS 要求关闭路径风格（Path-Style），请取消勾选后重试"
        }

        if (resp.code == 401 || resp.code == 403 ||
            code.equals("SignatureDoesNotMatch", ignoreCase = true) ||
            code.equals("InvalidAccessKeyId", ignoreCase = true) ||
            code.equals("AccessDenied", ignoreCase = true)
        ) {
            return "鉴权失败：请检查 AccessKey ID / Secret 与 Bucket 权限"
        }

        if (resp.code == 404 || code.equals("NoSuchBucket", ignoreCase = true)) {
            return "Bucket 不存在，请检查存储桶名称与 Endpoint 地域"
        }

        val detail = if (!code.isNullOrBlank()) {
            code + if (xmlMsg.isNullOrBlank()) "" else "（$xmlMsg）"
        } else {
            "${resp.code} ${resp.message}"
        }
        return "$action：$detail"
    }

    companion object {
        private const val USER_AGENT = "DayNew-Android/0.1"
        private val RETRY_DELAYS_MS = longArrayOf(500L, 1200L)
        private val AMZ_DATE_FORMATTER = DateTimeFormatter.ofPattern("yyyyMMdd'T'HHmmss'Z'", Locale.US)
            .withZone(ZoneOffset.UTC)
        private val DATE_STAMP_FORMATTER = DateTimeFormatter.ofPattern("yyyyMMdd", Locale.US)
            .withZone(ZoneOffset.UTC)

        private val ALIYUN_BARE_ENDPOINT_REGEX = Regex(
            "^oss-([a-z0-9-]+?)(-internal)?\\.aliyuncs\\.com$",
            RegexOption.IGNORE_CASE,
        )
        private val ALIYUN_S3_ENDPOINT_REGEX = Regex(
            "^s3\\.oss-([a-z0-9-]+?)(?:-internal)?\\.aliyuncs\\.com$",
            RegexOption.IGNORE_CASE,
        )
        private val BACKBLAZE_ENDPOINT_REGEX = Regex(
            "^s3\\.([a-z0-9-]+)\\.backblazeb2\\.com$",
            RegexOption.IGNORE_CASE,
        )
        private val TENCENT_COS_ENDPOINT_REGEX = Regex(
            "^cos\\.([a-z0-9-]+)\\.myqcloud\\.com$",
            RegexOption.IGNORE_CASE,
        )

        fun normalizeTarget(cfg: S3Config): NormalizedS3Target {
            var rawEndpoint = cfg.endpoint.trim()
            require(rawEndpoint.isNotBlank()) { "请先填写 S3 Endpoint 地址" }

            val bucket = cfg.bucket.trim()
            require(bucket.isNotBlank()) { "请先填写 Bucket 存储桶名称" }
            require(!bucket.contains('/') && bucket.none { it.isWhitespace() }) {
                "Bucket 名称不能包含斜杠或空白字符"
            }

            require(cfg.accessKeyId.isNotBlank() && cfg.accessKeySecret.isNotEmpty()) {
                "请先填写 AccessKey ID 与 Secret"
            }

            if (!rawEndpoint.startsWith("http://", ignoreCase = true) &&
                !rawEndpoint.startsWith("https://", ignoreCase = true)
            ) {
                rawEndpoint = "https://$rawEndpoint"
            }

            val parsed = runCatching { URI(rawEndpoint) }.getOrNull()
            val scheme = parsed?.scheme?.lowercase(Locale.US)
            val rawHost = parsed?.host
            require(parsed != null && parsed.isAbsolute && (scheme == "http" || scheme == "https") && !rawHost.isNullOrBlank()) {
                "S3 Endpoint 格式无效，需为有效的 http(s) 地址"
            }

            var host = rawHost
            if (ALIYUN_BARE_ENDPOINT_REGEX.matches(host)) {
                host = "s3.$host"
            }

            val port = parsed.port
            val region = cfg.region.trim().ifEmpty { detectRegionFromHost(host) }
            val usePathStyle = cfg.forcePathStyle || isIpOrLocalhost(host)
            val cleanedPrefix = cfg.prefix.trim().trim('/')
            val prefix = if (cleanedPrefix.isNotEmpty()) "$cleanedPrefix/" else ""

            return NormalizedS3Target(
                scheme = scheme,
                host = host,
                port = port,
                bucket = bucket,
                region = region,
                prefix = prefix,
                usePathStyle = usePathStyle,
            )
        }

        private fun detectRegionFromHost(host: String): String {
            ALIYUN_S3_ENDPOINT_REGEX.matchEntire(host)?.let { m ->
                return m.groupValues[1].lowercase(Locale.US)
            }
            if (host.endsWith(".r2.cloudflarestorage.com", ignoreCase = true)) {
                return "auto"
            }
            BACKBLAZE_ENDPOINT_REGEX.matchEntire(host)?.let { m ->
                return m.groupValues[1].lowercase(Locale.US)
            }
            TENCENT_COS_ENDPOINT_REGEX.matchEntire(host)?.let { m ->
                return m.groupValues[1].lowercase(Locale.US)
            }
            return "us-east-1"
        }

        private fun isIpOrLocalhost(host: String): Boolean {
            if (host.equals("localhost", ignoreCase = true)) return true
            val stripped = host.trim('[', ']')
            val isIpv4 = stripped.all { it.isDigit() || it == '.' } && stripped.count { it == '.' } == 3
            val isIpv6 = stripped.contains(':')
            if (!isIpv4 && !isIpv6) return false
            return runCatching { InetAddress.getByName(stripped) }.isSuccess
        }

        internal fun buildSignedRequest(
            method: String,
            target: NormalizedS3Target,
            accessKeyId: String,
            accessKeySecret: String,
            objectKey: String,
            query: Map<String, String> = emptyMap(),
            payload: ByteArray = ByteArray(0),
            contentType: String? = null,
            nowUtc: Instant = Instant.now(),
        ): Request {
            val amzDate = AMZ_DATE_FORMATTER.format(nowUtc)
            val dateStamp = DATE_STAMP_FORMATTER.format(nowUtc)

            val isDefaultPort = target.port <= 0 ||
                (target.scheme == "http" && target.port == 80) ||
                (target.scheme == "https" && target.port == 443)
            val portPart = if (isDefaultPort) "" else ":${target.port}"

            val requestHost = if (target.usePathStyle) target.host else "${target.bucket}.${target.host}"
            val hostHeader = requestHost + portPart

            val encodedKey = encodeObjectKey(objectKey)
            val canonicalUri = if (target.usePathStyle) {
                "/${awsUriEncode(target.bucket)}" + if (encodedKey.isEmpty()) "/" else "/$encodedKey"
            } else {
                if (encodedKey.isEmpty()) "/" else "/$encodedKey"
            }

            val canonicalQuery = buildCanonicalQueryString(query)
            val requestUrl = if (canonicalQuery.isEmpty()) {
                "${target.scheme}://$hostHeader$canonicalUri"
            } else {
                "${target.scheme}://$hostHeader$canonicalUri?$canonicalQuery"
            }

            val payloadHash = sha256Hex(payload)
            val canonicalHeaders =
                "host:$hostHeader\n" +
                    "x-amz-content-sha256:$payloadHash\n" +
                    "x-amz-date:$amzDate\n"
            val signedHeaders = "host;x-amz-content-sha256;x-amz-date"

            val canonicalRequest =
                "$method\n" +
                    "$canonicalUri\n" +
                    "$canonicalQuery\n" +
                    canonicalHeaders + "\n" +
                    "$signedHeaders\n" +
                    payloadHash

            val credentialScope = "$dateStamp/${target.region}/s3/aws4_request"
            val stringToSign =
                "AWS4-HMAC-SHA256\n" +
                    "$amzDate\n" +
                    "$credentialScope\n" +
                    sha256Hex(canonicalRequest.toByteArray(StandardCharsets.UTF_8))

            val signingKey = deriveSigningKey(accessKeySecret, dateStamp, target.region, "s3")
            val signature = toLowerHex(hmacSha256(signingKey, stringToSign))
            val authHeader =
                "AWS4-HMAC-SHA256 Credential=$accessKeyId/$credentialScope, SignedHeaders=$signedHeaders, Signature=$signature"

            val builder = Request.Builder()
                .url(requestUrl)
                .header("User-Agent", USER_AGENT)
                .header("Host", hostHeader)
                .header("x-amz-date", amzDate)
                .header("x-amz-content-sha256", payloadHash)
                .header("Authorization", authHeader)

            if (method.equals("PUT", ignoreCase = true)) {
                builder.put(payload.toRequestBody(contentType?.toMediaType()))
            } else {
                builder.method(method, null)
            }

            return builder.build()
        }

        internal fun parseListObjectsV2Xml(xmlText: String, prefix: String): ListObjectsPage {
            if (xmlText.isBlank()) return ListObjectsPage(emptyList(), null)
            return try {
                val doc = newXmlBuilder().parse(InputSource(StringReader(xmlText)))
                val contents = doc.getElementsByTagNameNS("*", "Contents")
                val items = ArrayList<PropfindEntry>(contents.length)

                for (i in 0 until contents.length) {
                    val el = contents.item(i) as? Element ?: continue
                    val key = findDirectOrDescendantText(el, "Key")
                    if (key.isNullOrBlank()) continue

                    val relative = if (prefix.isNotEmpty()) {
                        if (!key.startsWith(prefix)) continue
                        key.substring(prefix.length)
                    } else {
                        key
                    }

                    if (relative.isEmpty() || relative.contains('/')) continue

                    val etag = findDirectOrDescendantText(el, "ETag")?.trim() ?: ""
                    items += PropfindEntry(relative, etag)
                }

                val isTruncated = findDirectOrDescendantText(doc.documentElement, "IsTruncated")
                    ?.trim()
                    .equals("true", ignoreCase = true)
                val nextToken = if (isTruncated) {
                    findDirectOrDescendantText(doc.documentElement, "NextContinuationToken")
                        ?.trim()
                        ?.takeIf { it.isNotEmpty() }
                } else {
                    null
                }

                ListObjectsPage(items, nextToken)
            } catch (ex: Exception) {
                throw IOException("解析 S3 对象列表失败：${ex.message ?: ex.javaClass.simpleName}", ex)
            }
        }

        private fun newXmlBuilder() = DocumentBuilderFactory.newInstance().apply {
            isNamespaceAware = true
            isExpandEntityReferences = false
            // Android 内置 Harmony XML 解析器不支持部分桌面 JDK 安全特性，逐项安全降级
            runCatching { setFeature(XMLConstants.FEATURE_SECURE_PROCESSING, true) }
            runCatching { setFeature("http://apache.org/xml/features/disallow-doctype-decl", true) }
        }.newDocumentBuilder()

        private fun findDirectOrDescendantText(root: Element, localName: String): String? {
            val nsNodes = root.getElementsByTagNameNS("*", localName)
            if (nsNodes.length > 0) return nsNodes.item(0)?.textContent
            val plainNodes = root.getElementsByTagName(localName)
            if (plainNodes.length > 0) return plainNodes.item(0)?.textContent
            return null
        }

        private fun encodeObjectKey(key: String): String {
            if (key.isEmpty()) return ""
            return key.split('/').joinToString("/") { awsUriEncode(it) }
        }

        private fun buildCanonicalQueryString(query: Map<String, String>): String {
            if (query.isEmpty()) return ""
            return query.entries
                .map { (k, v) -> awsUriEncode(k) to awsUriEncode(v) }
                .sortedWith(compareBy<Pair<String, String>> { it.first }.thenBy { it.second })
                .joinToString("&") { (k, v) -> "$k=$v" }
        }

        private fun awsUriEncode(value: String): String {
            if (value.isEmpty()) return ""
            val bytes = value.toByteArray(StandardCharsets.UTF_8)
            val sb = StringBuilder(bytes.size)
            for (raw in bytes) {
                val b = raw.toInt() and 0xFF
                val unreserved = (b in 'A'.code..'Z'.code) ||
                    (b in 'a'.code..'z'.code) ||
                    (b in '0'.code..'9'.code) ||
                    b == '-'.code || b == '_'.code || b == '.'.code || b == '~'.code
                if (unreserved) {
                    sb.append(b.toChar())
                } else {
                    sb.append('%')
                    sb.append(HEX_CHARS[b ushr 4])
                    sb.append(HEX_CHARS[b and 0x0F])
                }
            }
            return sb.toString()
        }

        private fun deriveSigningKey(secretKey: String, dateStamp: String, region: String, service: String): ByteArray {
            val kSecret = "AWS4$secretKey".toByteArray(StandardCharsets.UTF_8)
            val kDate = hmacSha256(kSecret, dateStamp)
            val kRegion = hmacSha256(kDate, region)
            val kService = hmacSha256(kRegion, service)
            return hmacSha256(kService, "aws4_request")
        }

        private fun hmacSha256(key: ByteArray, data: String): ByteArray {
            val mac = Mac.getInstance("HmacSHA256")
            mac.init(SecretKeySpec(key, "HmacSHA256"))
            return mac.doFinal(data.toByteArray(StandardCharsets.UTF_8))
        }

        private fun sha256Hex(data: ByteArray): String {
            val digest = MessageDigest.getInstance("SHA-256").digest(data)
            return toLowerHex(digest)
        }

        private fun toLowerHex(bytes: ByteArray): String {
            val chars = CharArray(bytes.size * 2)
            for (i in bytes.indices) {
                val v = bytes[i].toInt() and 0xFF
                chars[i * 2] = LOWER_HEX_CHARS[v ushr 4]
                chars[i * 2 + 1] = LOWER_HEX_CHARS[v and 0x0F]
            }
            return String(chars)
        }

        private val HEX_CHARS = "0123456789ABCDEF".toCharArray()
        private val LOWER_HEX_CHARS = "0123456789abcdef".toCharArray()
    }
}
