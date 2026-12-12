package com.daynew.app.update

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.Settings
import androidx.core.content.FileProvider
import com.daynew.app.data.UiPreferencesStore
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import okhttp3.OkHttpClient
import okhttp3.Request
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.net.URI
import java.util.concurrent.TimeUnit

enum class UpdateStatus {
    IDLE,
    CHECKING,
    UP_TO_DATE,
    DOWNLOADING,
    READY_TO_INSTALL,
    ERROR,
}

data class UpdateUiState(
    val status: UpdateStatus = UpdateStatus.IDLE,
    val currentVersion: String = "",
    val latestVersion: String = "",
    val progressPercent: Int = 0,
    val statusMessage: String = "尚未检查更新",
    val releaseNotes: String = "",
    val downloadedApkPath: String? = null,
    val bannerDismissed: Boolean = false,
) {
    val isBusy: Boolean
        get() = status == UpdateStatus.CHECKING || status == UpdateStatus.DOWNLOADING
    val isReadyToInstall: Boolean
        get() = status == UpdateStatus.READY_TO_INSTALL && !downloadedApkPath.isNullOrBlank()
    val showBanner: Boolean
        get() = isReadyToInstall && !bannerDismissed
}

data class AndroidReleaseAsset(
    val name: String,
    val downloadUrl: String,
)

data class AndroidReleaseInfo(
    val version: String,
    val notes: String,
    val apkAsset: AndroidReleaseAsset?,
)

@Serializable
private data class GithubReleasePayload(
    @SerialName("tag_name") val tagName: String = "",
    val body: String = "",
    val assets: List<GithubAssetPayload> = emptyList(),
)

@Serializable
private data class GithubAssetPayload(
    val name: String = "",
    @SerialName("browser_download_url") val browserDownloadUrl: String = "",
)

/**
 * Android 端自动更新管理器：
 * - 查询 GitHub Releases 最新版本；
 * - 发现新版时自动流式下载 APK（支持可选镜像前缀并在失败时自动回退直连）；
 * - 通过 FileProvider 拉起系统安装包界面覆盖升级。
 */
class AppUpdateManager(
    private val appContext: Context,
    private val uiPreferences: UiPreferencesStore,
    private val scope: CoroutineScope,
) {
    private val checkMutex = Mutex()
    private val httpClient: OkHttpClient = OkHttpClient.Builder()
        .connectTimeout(15, TimeUnit.SECONDS)
        .readTimeout(60, TimeUnit.SECONDS)
        .followRedirects(true)
        .build()

    private val _state = MutableStateFlow(
        UpdateUiState(
            currentVersion = normalizeVersionLabel(readCurrentVersionName()),
            statusMessage = "尚未检查更新",
        )
    )
    val state: StateFlow<UpdateUiState> = _state.asStateFlow()

    fun checkAndAutoDownloadAsync(silent: Boolean, onMessage: ((String) -> Unit)? = null) {
        scope.launch(Dispatchers.IO) {
            val result = checkAndAutoDownload(silent)
            if (!silent && onMessage != null) {
                when (result.status) {
                    UpdateStatus.UP_TO_DATE,
                    UpdateStatus.READY_TO_INSTALL,
                    UpdateStatus.ERROR -> onMessage(result.statusMessage)
                    else -> Unit
                }
            }
        }
    }

    suspend fun checkAndAutoDownload(silent: Boolean): UpdateUiState = withContext(Dispatchers.IO) {
        if (!checkMutex.tryLock()) return@withContext _state.value
        val currentVersion = normalizeVersionLabel(readCurrentVersionName())

        try {
            val existing = _state.value
            if (existing.isReadyToInstall &&
                compareSemVer(existing.latestVersion, currentVersion) > 0 &&
                existing.downloadedApkPath?.let { File(it).exists() } == true
            ) {
                return@withContext existing
            }

            publish(
                UpdateUiState(
                    status = UpdateStatus.CHECKING,
                    currentVersion = currentVersion,
                    statusMessage = "正在检查更新…",
                )
            )

            val apiReq = Request.Builder()
                .url(LATEST_RELEASE_API_URL)
                .header("Accept", "application/vnd.github+json")
                .header("User-Agent", "DayNew-Android")
                .build()

            val bodyJson = httpClient.newCall(apiReq).execute().use { resp ->
                if (!resp.isSuccessful) {
                    throw IOException("GitHub 返回 HTTP ${resp.code}")
                }
                resp.body?.string().orEmpty()
            }

            val release = parseLatestAndroidRelease(bodyJson)
                ?: throw IOException("无法解析最新 Release 信息")

            if (compareSemVer(release.version, currentVersion) <= 0) {
                return@withContext publish(
                    UpdateUiState(
                        status = UpdateStatus.UP_TO_DATE,
                        currentVersion = currentVersion,
                        latestVersion = release.version,
                        progressPercent = 100,
                        statusMessage = "已是最新版本 v$currentVersion",
                        releaseNotes = release.notes,
                    )
                )
            }

            val apkAsset = release.apkAsset
                ?: throw IOException("v${release.version} 暂未上传 Android 安装包")

            val updatesDir = File(appContext.cacheDir, "updates").apply { mkdirs() }
            cleanOldApks(updatesDir, keepFileName = "DayNew-Android-v${release.version}.apk")
            val targetApk = File(updatesDir, "DayNew-Android-v${release.version}.apk")

            if (!targetApk.exists() || targetApk.length() == 0L) {
                publish(
                    UpdateUiState(
                        status = UpdateStatus.DOWNLOADING,
                        currentVersion = currentVersion,
                        latestVersion = release.version,
                        progressPercent = 0,
                        statusMessage = "发现新版本 v${release.version}，正在后台下载…",
                        releaseNotes = release.notes,
                    )
                )

                downloadApkWithFallback(
                    originalUrl = apkAsset.downloadUrl,
                    mirrorPrefix = uiPreferences.getUpdateMirrorPrefix(),
                    targetApk = targetApk,
                ) { pct ->
                    publish(
                        UpdateUiState(
                            status = UpdateStatus.DOWNLOADING,
                            currentVersion = currentVersion,
                            latestVersion = release.version,
                            progressPercent = pct,
                            statusMessage = "正在下载 v${release.version} ($pct%)…",
                            releaseNotes = release.notes,
                        )
                    )
                }
            }

            return@withContext publish(
                UpdateUiState(
                    status = UpdateStatus.READY_TO_INSTALL,
                    currentVersion = currentVersion,
                    latestVersion = release.version,
                    progressPercent = 100,
                    statusMessage = "新版本 v${release.version} 已下载完成，点击即可安装",
                    releaseNotes = release.notes,
                    downloadedApkPath = targetApk.absolutePath,
                    bannerDismissed = false,
                )
            )
        } catch (ce: CancellationException) {
            throw ce
        } catch (ex: Exception) {
            val msg = if (silent) {
                "自动检查更新失败（可在设置中手动重试）"
            } else {
                "检查更新失败：${ex.message ?: ex.javaClass.simpleName}"
            }
            return@withContext publish(
                UpdateUiState(
                    status = UpdateStatus.ERROR,
                    currentVersion = currentVersion,
                    statusMessage = msg,
                )
            )
        } finally {
            checkMutex.unlock()
        }
    }

    fun dismissBanner() {
        val cur = _state.value
        if (!cur.bannerDismissed) {
            _state.value = cur.copy(bannerDismissed = true)
        }
    }

    fun installDownloadedApk(activity: Activity): String? {
        val path = _state.value.downloadedApkPath ?: return "更新包尚未下载完成"
        val apkFile = File(path)
        if (!apkFile.exists() || apkFile.length() == 0L) {
            return "安装包文件不存在，请重新检查更新"
        }

        if (!activity.packageManager.canRequestPackageInstalls()) {
            val permIntent = Intent(
                Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                Uri.parse("package:${activity.packageName}"),
            )
            activity.startActivity(permIntent)
            return "请先开启「允许安装未知应用」，返回后再点击安装"
        }

        val uri = FileProvider.getUriForFile(
            activity,
            "${activity.packageName}.fileprovider",
            apkFile,
        )
        val installIntent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(uri, "application/vnd.android.package-archive")
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        activity.startActivity(installIntent)
        return null
    }

    private fun readCurrentVersionName(): String = runCatching {
        @Suppress("DEPRECATION")
        appContext.packageManager.getPackageInfo(appContext.packageName, 0).versionName.orEmpty()
    }.getOrDefault("1.0.0")

    private fun cleanOldApks(dir: File, keepFileName: String) {
        dir.listFiles()?.forEach { file ->
            if (file.name != keepFileName) {
                runCatching { file.delete() }
            }
        }
    }

    private fun downloadApkWithFallback(
        originalUrl: String,
        mirrorPrefix: String,
        targetApk: File,
        onProgress: (Int) -> Unit,
    ) {
        val mirrored = applyMirrorPrefix(originalUrl, mirrorPrefix)
        if (mirrored != originalUrl) {
            try {
                streamToFile(mirrored, targetApk, onProgress)
                return
            } catch (_: Exception) {
                // 镜像失败时自动回退直连 GitHub
            }
        }
        streamToFile(originalUrl, targetApk, onProgress)
    }

    private fun streamToFile(
        url: String,
        targetApk: File,
        onProgress: (Int) -> Unit,
    ) {
        val tmpFile = File(targetApk.parentFile, "${targetApk.name}.tmp")
        if (tmpFile.exists()) tmpFile.delete()

        val req = Request.Builder()
            .url(url)
            .header("User-Agent", "DayNew-Android")
            .build()

        try {
            httpClient.newCall(req).execute().use { resp ->
                if (!resp.isSuccessful) {
                    throw IOException("下载安装包失败：HTTP ${resp.code}")
                }
                val body = resp.body ?: throw IOException("空响应体")
                val total = body.contentLength()
                body.byteStream().use { input ->
                    FileOutputStream(tmpFile, false).use { output ->
                        val buffer = ByteArray(64 * 1024)
                        var readSum = 0L
                        var lastPct = -1
                        while (true) {
                            val read = input.read(buffer)
                            if (read <= 0) break
                            output.write(buffer, 0, read)
                            readSum += read
                            if (total > 0L) {
                                val pct = ((readSum * 100L) / total).toInt().coerceIn(0, 99)
                                if (pct != lastPct) {
                                    lastPct = pct
                                    onProgress(pct)
                                }
                            }
                        }
                        output.flush()
                    }
                }
            }
            if (targetApk.exists()) targetApk.delete()
            if (!tmpFile.renameTo(targetApk)) {
                tmpFile.copyTo(targetApk, overwrite = true)
                tmpFile.delete()
            }
            onProgress(100)
        } catch (t: Throwable) {
            runCatching { if (tmpFile.exists()) tmpFile.delete() }
            throw t
        }
    }

    private fun publish(next: UpdateUiState): UpdateUiState {
        _state.value = next
        return next
    }

    companion object {
        const val LATEST_RELEASE_API_URL =
            "https://api.github.com/repos/Purestblues/DayNew/releases/latest"

        private val jsonCodec = Json {
            ignoreUnknownKeys = true
            coerceInputValues = true
        }

        fun normalizeVersionLabel(raw: String?): String {
            if (raw.isNullOrBlank()) return ""
            var s = raw.trim()
            if (s.startsWith('v', ignoreCase = true)) s = s.substring(1)
            val plusIdx = s.indexOf('+')
            if (plusIdx >= 0) s = s.substring(0, plusIdx)
            return s
        }

        fun compareSemVer(a: String?, b: String?): Int {
            val pa = parseSemVerParts(a)
            val pb = parseSemVerParts(b)
            val max = maxOf(pa.size, pb.size)
            for (i in 0 until max) {
                val va = if (i < pa.size) pa[i] else 0
                val vb = if (i < pb.size) pb[i] else 0
                if (va != vb) return va.compareTo(vb)
            }
            return 0
        }

        private fun parseSemVerParts(raw: String?): List<Int> {
            if (raw.isNullOrBlank()) return listOf(0)
            var s = raw.trim()
            if (s.startsWith('v', ignoreCase = true)) s = s.substring(1)
            val dash = s.indexOf('-')
            if (dash >= 0) s = s.substring(0, dash)
            val plus = s.indexOf('+')
            if (plus >= 0) s = s.substring(0, plus)
            val parts = s.split('.').filter { it.isNotBlank() }.map { it.trim().toIntOrNull() ?: 0 }
            return parts.ifEmpty { listOf(0) }
        }

        fun applyMirrorPrefix(url: String, mirrorPrefix: String?): String {
            if (url.isBlank() || mirrorPrefix.isNullOrBlank()) return url
            val host = runCatching { URI(url).host.orEmpty() }.getOrDefault("")
            val isDownloadHost = host.equals("github.com", ignoreCase = true) ||
                host.endsWith(".githubusercontent.com", ignoreCase = true)
            if (!isDownloadHost) return url
            val prefix = mirrorPrefix.trim().let { if (it.endsWith('/')) it else "$it/" }
            return prefix + url
        }

        fun parseLatestAndroidRelease(json: String): AndroidReleaseInfo? {
            if (json.isBlank()) return null
            val payload = runCatching {
                jsonCodec.decodeFromString(GithubReleasePayload.serializer(), json)
            }.getOrNull() ?: return null

            val version = normalizeVersionLabel(payload.tagName)
            if (version.isEmpty()) return null

            val assets = payload.assets
                .filter { it.name.isNotBlank() && it.browserDownloadUrl.isNotBlank() }
                .map { AndroidReleaseAsset(it.name, it.browserDownloadUrl) }

            val apkAsset = assets.firstOrNull {
                it.name.startsWith("DayNew-Android-", ignoreCase = true) &&
                    it.name.endsWith(".apk", ignoreCase = true)
            } ?: assets.firstOrNull { it.name.endsWith(".apk", ignoreCase = true) }

            return AndroidReleaseInfo(
                version = version,
                notes = payload.body,
                apkAsset = apkAsset,
            )
        }
    }
}
