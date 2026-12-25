package com.daynew.sync

import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.Base64
import java.util.zip.ZipEntry
import java.util.zip.ZipInputStream
import java.util.zip.ZipOutputStream
import javax.crypto.AEADBadTagException
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

@Serializable
data class BackupManifestDto(
    val schemaVersion: Int = BackupPackageCodec.CURRENT_SCHEMA_VERSION,
    val format: String = BackupPackageCodec.FORMAT_ID,
    val appVersion: String = "",
    val platform: String = "android",
    val exportedAt: String = "",
    val encrypted: Boolean = false,
    val includeCloudSync: Boolean = false,
    val encryption: BackupEncryptionDto? = null,
    val counts: BackupCountsDto? = null,
    val checksums: Map<String, String> = emptyMap(),
)

@Serializable
data class BackupEncryptionDto(
    val kdf: String = BackupPackageCodec.KDF_ALGORITHM,
    val iterations: Int = BackupPackageCodec.DEFAULT_ITERATIONS,
    val saltBase64: String = "",
    val cipher: String = BackupPackageCodec.CIPHER_ALGORITHM,
    val nonceBase64: String = "",
    val tagBytes: Int = BackupPackageCodec.TAG_BYTES,
)

@Serializable
data class BackupCountsDto(
    val schedules: Int = 0,
    val goals: Int = 0,
    val tags: Int = 0,
    val persons: Int = 0,
    val locations: Int = 0,
    val presets: Int = 0,
    val completions: Int = 0,
)

/** 可跨端导入导出的通用偏好；严格排除 MCP Token、窗口位置、DeviceId 与 LastDigestDate。 */
@Serializable
data class PortablePreferencesDto(
    val themeMode: String = "system",
    val notifyEnabled: Boolean = true,
    val dailyDigestEnabled: Boolean = true,
    val defaultRemind: String = RemindRules.DEFAULT,
    val focusSoundEnabled: Boolean = true,
    val autoCheckUpdateEnabled: Boolean = true,
    val updateMirrorPrefix: String = "",
    val workHoursEnabled: Boolean = true,
    val workHoursSegments: List<WorkHourSegmentDto>? = null,
    val focusIntervalWorkMinutes: Int = 45,
    val focusIntervalBreakMinutes: Int = 15,
)

/** 仅允许存在于加密载荷内部 payload.enc -> cloud-sync.json 中，严禁明文落盘。 */
@Serializable
data class CloudSyncBackupDto(
    val syncProvider: String = "webdav",
    val autoSyncEnabled: Boolean = false,
    val webDavUrl: String = "",
    val webDavUser: String = "",
    val webDavPassword: String = "",
    val s3Endpoint: String = "",
    val s3Bucket: String = "",
    val s3Region: String = "",
    val s3Prefix: String = "DayNew/",
    val s3AccessKeyId: String = "",
    val s3AccessKeySecret: String = "",
    val s3ForcePathStyle: Boolean = false,
)

data class BackupPackageContent(
    val dto: StoreDto,
    val completions: List<CompletionEntry>,
    val preferences: PortablePreferencesDto? = null,
    val cloudSync: CloudSyncBackupDto? = null,
)

sealed interface BackupInspectResult {
    data class NeedsPassword(
        val fileName: String,
        val manifest: BackupManifestDto,
    ) : BackupInspectResult

    data class Ready(
        val fileName: String,
        val manifest: BackupManifestDto?,
        val dto: StoreDto,
        val completions: List<CompletionEntry>,
        val hasCompletionsEntry: Boolean,
        val preferences: PortablePreferencesDto?,
        val cloudSync: CloudSyncBackupDto?,
    ) : BackupInspectResult
}

/**
 * 跨端通用 v2 `.daynew.zip` 编解码与加密核（零 android.* 依赖，与 Windows C# BackupCrypto / DataTransferService 逐字节互通）。
 */
object BackupPackageCodec {
    const val CURRENT_SCHEMA_VERSION = 2
    const val FORMAT_ID = "daynew-backup"

    const val MANIFEST_ENTRY_NAME = "manifest.json"
    const val DATA_ENTRY_NAME = "data.json"
    const val COMPLETIONS_ENTRY_NAME = "completions.ndjson"
    const val PREFERENCES_ENTRY_NAME = "preferences.json"
    const val CLOUD_SYNC_ENTRY_NAME = "cloud-sync.json"
    const val ENCRYPTED_PAYLOAD_ENTRY_NAME = "payload.enc"

    const val KDF_ALGORITHM = "PBKDF2-HMAC-SHA256"
    const val CIPHER_ALGORITHM = "AES-256-GCM"
    const val DEFAULT_ITERATIONS = 200_000
    const val SALT_BYTES = 16
    const val NONCE_BYTES = 12
    const val TAG_BYTES = 16
    const val KEY_BYTES = 32
    const val MIN_PASSWORD_LENGTH = 8

    private val ASSOCIATED_DATA = "daynew-backup-v2".toByteArray(StandardCharsets.UTF_8)
    private val secureRandom = SecureRandom()

    fun validatePasswordForExport(password: String?) {
        if (password.isNullOrEmpty() || password.length < MIN_PASSWORD_LENGTH) {
            throw IllegalArgumentException("导出包含云备份数据时必须设置至少 $MIN_PASSWORD_LENGTH 位密码")
        }
    }

    /** 标准 RFC 2898 PBKDF2-HMAC-SHA256（UTF-8 口令，跨 Win/Android 比特级一致）。 */
    fun pbkdf2HmacSha256(password: String, salt: ByteArray, iterations: Int, keyLength: Int = KEY_BYTES): ByteArray {
        require(salt.size >= 8) { "Salt 长度过短" }
        require(iterations >= 1) { "iterations 必须大于等于 1" }
        val passwordBytes = password.toByteArray(StandardCharsets.UTF_8)
        return try {
            val mac = Mac.getInstance("HmacSHA256")
            mac.init(SecretKeySpec(passwordBytes, "HmacSHA256"))
            val hashLen = mac.macLength
            val blocks = (keyLength + hashLen - 1) / hashLen
            val output = ByteArray(blocks * hashLen)
            val blockIndex = ByteArray(4)
            var offset = 0
            for (i in 1..blocks) {
                blockIndex[0] = (i ushr 24).toByte()
                blockIndex[1] = (i ushr 16).toByte()
                blockIndex[2] = (i ushr 8).toByte()
                blockIndex[3] = i.toByte()
                mac.update(salt)
                mac.update(blockIndex)
                var u = mac.doFinal()
                val t = u.copyOf()
                for (iter in 2..iterations) {
                    u = mac.doFinal(u)
                    for (j in t.indices) {
                        t[j] = (t[j].toInt() xor u[j].toInt()).toByte()
                    }
                }
                System.arraycopy(t, 0, output, offset, hashLen)
                offset += hashLen
            }
            output.copyOf(keyLength)
        } finally {
            passwordBytes.fill(0)
        }
    }

    fun encryptAes256Gcm(
        plaintext: ByteArray,
        password: String,
        salt: ByteArray = ByteArray(SALT_BYTES).also { secureRandom.nextBytes(it) },
        nonce: ByteArray = ByteArray(NONCE_BYTES).also { secureRandom.nextBytes(it) },
        iterations: Int = DEFAULT_ITERATIONS,
    ): Pair<ByteArray, BackupEncryptionDto> {
        validatePasswordForExport(password)
        val key = pbkdf2HmacSha256(password, salt, iterations, KEY_BYTES)
        return try {
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(TAG_BYTES * 8, nonce))
            cipher.updateAAD(ASSOCIATED_DATA)
            val cipherWithTag = cipher.doFinal(plaintext)
            val meta = BackupEncryptionDto(
                kdf = KDF_ALGORITHM,
                iterations = iterations,
                saltBase64 = Base64.getEncoder().encodeToString(salt),
                cipher = CIPHER_ALGORITHM,
                nonceBase64 = Base64.getEncoder().encodeToString(nonce),
                tagBytes = TAG_BYTES,
            )
            cipherWithTag to meta
        } finally {
            key.fill(0)
        }
    }

    fun decryptAes256Gcm(cipherWithTag: ByteArray, password: String, meta: BackupEncryptionDto): ByteArray {
        if (password.isEmpty()) throw IllegalArgumentException("请输入备份包密码")
        if (!meta.kdf.equals(KDF_ALGORITHM, ignoreCase = true)) {
            throw IllegalArgumentException("不支持的密钥派生算法：${meta.kdf}")
        }
        if (!meta.cipher.equals(CIPHER_ALGORITHM, ignoreCase = true)) {
            throw IllegalArgumentException("不支持的加密算法：${meta.cipher}")
        }
        if (meta.iterations !in 1..5_000_000) {
            throw IllegalArgumentException("加密迭代参数异常")
        }
        if (meta.tagBytes != TAG_BYTES) {
            throw IllegalArgumentException("不支持的认证标签长度：${meta.tagBytes}")
        }
        val salt = runCatching { Base64.getDecoder().decode(meta.saltBase64) }
            .getOrElse { throw IllegalArgumentException("加密参数格式损坏", it) }
        val nonce = runCatching { Base64.getDecoder().decode(meta.nonceBase64) }
            .getOrElse { throw IllegalArgumentException("加密参数格式损坏", it) }
        if (salt.size < 8 || nonce.size != NONCE_BYTES || cipherWithTag.size < TAG_BYTES) {
            throw IllegalArgumentException("加密载荷长度异常或已损坏")
        }
        val key = pbkdf2HmacSha256(password, salt, meta.iterations, KEY_BYTES)
        return try {
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(TAG_BYTES * 8, nonce))
            cipher.updateAAD(ASSOCIATED_DATA)
            cipher.doFinal(cipherWithTag)
        } catch (ex: AEADBadTagException) {
            throw IllegalArgumentException("密码错误或备份包已损坏", ex)
        } catch (ex: Exception) {
            throw IllegalArgumentException("密码错误或备份包已损坏", ex)
        } finally {
            key.fill(0)
        }
    }

    fun sha256Hex(bytes: ByteArray): String {
        val digest = MessageDigest.getInstance("SHA-256").digest(bytes)
        val chars = CharArray(digest.size * 2)
        val hex = "0123456789abcdef"
        for (i in digest.indices) {
            val v = digest[i].toInt() and 0xFF
            chars[i * 2] = hex[v ushr 4]
            chars[i * 2 + 1] = hex[v and 0x0F]
        }
        return String(chars)
    }

    fun encodeToZipBytes(
        content: BackupPackageContent,
        includeCloudSync: Boolean,
        password: String?,
        appVersion: String,
        platform: String,
        exportedAt: String,
        fixedSalt: ByteArray? = null,
        fixedNonce: ByteArray? = null,
        fixedIterations: Int? = null,
    ): ByteArray {
        if (includeCloudSync) validatePasswordForExport(password)

        val dataBytes = DayNewJson.encodeToString(StoreDto.serializer(), content.dto).toByteArray(StandardCharsets.UTF_8)
        val completionsBytes = CompletionLogCodec.formatLines(content.completions).toByteArray(StandardCharsets.UTF_8)
        val prefsBytes = content.preferences?.let {
            DayNewJson.encodeToString(PortablePreferencesDto.serializer(), it).toByteArray(StandardCharsets.UTF_8)
        }
        val cloudBytes = if (includeCloudSync) {
            content.cloudSync?.let {
                DayNewJson.encodeToString(CloudSyncBackupDto.serializer(), it).toByteArray(StandardCharsets.UTF_8)
            }
        } else {
            null
        }

        val counts = BackupCountsDto(
            schedules = content.dto.schedules.count { !it.del },
            goals = content.dto.goals.count { !it.del },
            tags = content.dto.tags.count { !it.del },
            persons = content.dto.persons.count { !it.del },
            locations = content.dto.locations.count { !it.del },
            presets = content.dto.presets?.count { !it.del } ?: 0,
            completions = content.completions.size,
        )

        val out = ByteArrayOutputStream()
        ZipOutputStream(out, StandardCharsets.UTF_8).use { zip ->
            if (includeCloudSync) {
                val innerZipBytes = buildInnerZip(dataBytes, completionsBytes, prefsBytes, cloudBytes)
                val (payload, encMeta) = encryptAes256Gcm(
                    plaintext = innerZipBytes,
                    password = password!!,
                    salt = fixedSalt ?: ByteArray(SALT_BYTES).also { secureRandom.nextBytes(it) },
                    nonce = fixedNonce ?: ByteArray(NONCE_BYTES).also { secureRandom.nextBytes(it) },
                    iterations = fixedIterations ?: DEFAULT_ITERATIONS,
                )
                val manifest = BackupManifestDto(
                    schemaVersion = CURRENT_SCHEMA_VERSION,
                    format = FORMAT_ID,
                    appVersion = appVersion,
                    platform = platform,
                    exportedAt = exportedAt,
                    encrypted = true,
                    includeCloudSync = true,
                    encryption = encMeta,
                    counts = null,
                    checksums = mapOf(ENCRYPTED_PAYLOAD_ENTRY_NAME to sha256Hex(payload)),
                )
                writeEntry(zip, MANIFEST_ENTRY_NAME, DayNewJson.encodeToString(manifest).toByteArray(StandardCharsets.UTF_8))
                writeEntry(zip, ENCRYPTED_PAYLOAD_ENTRY_NAME, payload)
            } else {
                val checksums = linkedMapOf(
                    DATA_ENTRY_NAME to sha256Hex(dataBytes),
                    COMPLETIONS_ENTRY_NAME to sha256Hex(completionsBytes),
                )
                if (prefsBytes != null) checksums[PREFERENCES_ENTRY_NAME] = sha256Hex(prefsBytes)
                val manifest = BackupManifestDto(
                    schemaVersion = CURRENT_SCHEMA_VERSION,
                    format = FORMAT_ID,
                    appVersion = appVersion,
                    platform = platform,
                    exportedAt = exportedAt,
                    encrypted = false,
                    includeCloudSync = false,
                    encryption = null,
                    counts = counts,
                    checksums = checksums,
                )
                writeEntry(zip, MANIFEST_ENTRY_NAME, DayNewJson.encodeToString(manifest).toByteArray(StandardCharsets.UTF_8))
                writeEntry(zip, DATA_ENTRY_NAME, dataBytes)
                writeEntry(zip, COMPLETIONS_ENTRY_NAME, completionsBytes)
                if (prefsBytes != null) writeEntry(zip, PREFERENCES_ENTRY_NAME, prefsBytes)
            }
        }
        return out.toByteArray()
    }

    fun inspectZipBytes(fileName: String, rawBytes: ByteArray, password: String? = null): BackupInspectResult {
        if (rawBytes.isEmpty()) throw IllegalArgumentException("所选文件为空")

        if (fileName.endsWith(".json", ignoreCase = true)) {
            val dto = parseStoreDto(rawBytes.toString(StandardCharsets.UTF_8))
            return BackupInspectResult.Ready(
                fileName = fileName,
                manifest = null,
                dto = dto,
                completions = emptyList(),
                hasCompletionsEntry = false,
                preferences = null,
                cloudSync = null,
            )
        }

        val entries = readAllZipEntries(rawBytes)
        val manifestBytes = findEntry(entries, MANIFEST_ENTRY_NAME)
        val manifest = manifestBytes?.let { parseManifest(it.toString(StandardCharsets.UTF_8)) }

        if (manifest != null) {
            if (manifest.schemaVersion > CURRENT_SCHEMA_VERSION) {
                throw IllegalArgumentException(
                    "备份包版本（v${manifest.schemaVersion}）高于当前应用支持版本（v$CURRENT_SCHEMA_VERSION），请先升级日新后再导入",
                )
            }

            if (manifest.encrypted) {
                val payloadBytes = findEntry(entries, ENCRYPTED_PAYLOAD_ENTRY_NAME)
                    ?: throw IllegalArgumentException("加密备份包缺少 $ENCRYPTED_PAYLOAD_ENTRY_NAME")
                verifyChecksum(manifest, ENCRYPTED_PAYLOAD_ENTRY_NAME, payloadBytes)

                if (password.isNullOrEmpty()) {
                    return BackupInspectResult.NeedsPassword(fileName = fileName, manifest = manifest)
                }

                val encMeta = manifest.encryption
                    ?: throw IllegalArgumentException("加密备份包缺少 encryption 参数")
                val innerZipBytes = decryptAes256Gcm(payloadBytes, password, encMeta)
                val innerEntries = readAllZipEntries(innerZipBytes)
                return parseEntriesContent(fileName, innerEntries, manifest, verifyChecksums = false)
            }
        }

        return parseEntriesContent(fileName, entries, manifest, verifyChecksums = manifest != null)
    }

    private fun parseEntriesContent(
        fileName: String,
        entries: Map<String, ByteArray>,
        manifest: BackupManifestDto?,
        verifyChecksums: Boolean,
    ): BackupInspectResult.Ready {
        val dataBytes = findEntry(entries, DATA_ENTRY_NAME)
            ?: throw IllegalArgumentException("备份包内缺少 $DATA_ENTRY_NAME")
        if (verifyChecksums && manifest != null) verifyChecksum(manifest, DATA_ENTRY_NAME, dataBytes)
        val dto = parseStoreDto(dataBytes.toString(StandardCharsets.UTF_8))

        val compBytes = findEntry(entries, COMPLETIONS_ENTRY_NAME)
        val completions = if (compBytes != null) {
            if (verifyChecksums && manifest != null) verifyChecksum(manifest, COMPLETIONS_ENTRY_NAME, compBytes)
            CompletionLogCodec.parseLines(compBytes.toString(StandardCharsets.UTF_8).removePrefix("\uFEFF"))
        } else {
            emptyList()
        }

        val prefsBytes = findEntry(entries, PREFERENCES_ENTRY_NAME)
        val prefs = if (prefsBytes != null) {
            if (verifyChecksums && manifest != null) verifyChecksum(manifest, PREFERENCES_ENTRY_NAME, prefsBytes)
            DayNewJson.decodeFromString(
                PortablePreferencesDto.serializer(),
                prefsBytes.toString(StandardCharsets.UTF_8).removePrefix("\uFEFF"),
            )
        } else {
            null
        }

        val cloudBytes = findEntry(entries, CLOUD_SYNC_ENTRY_NAME)
        val cloud = cloudBytes?.let {
            DayNewJson.decodeFromString(
                CloudSyncBackupDto.serializer(),
                it.toString(StandardCharsets.UTF_8).removePrefix("\uFEFF"),
            )
        }

        return BackupInspectResult.Ready(
            fileName = fileName,
            manifest = manifest,
            dto = dto,
            completions = completions,
            hasCompletionsEntry = compBytes != null,
            preferences = prefs,
            cloudSync = cloud,
        )
    }

    private fun buildInnerZip(
        dataBytes: ByteArray,
        completionsBytes: ByteArray,
        prefsBytes: ByteArray?,
        cloudBytes: ByteArray?,
    ): ByteArray {
        val out = ByteArrayOutputStream()
        ZipOutputStream(out, StandardCharsets.UTF_8).use { zip ->
            writeEntry(zip, DATA_ENTRY_NAME, dataBytes)
            writeEntry(zip, COMPLETIONS_ENTRY_NAME, completionsBytes)
            if (prefsBytes != null) writeEntry(zip, PREFERENCES_ENTRY_NAME, prefsBytes)
            if (cloudBytes != null) writeEntry(zip, CLOUD_SYNC_ENTRY_NAME, cloudBytes)
        }
        return out.toByteArray()
    }

    private fun writeEntry(zip: ZipOutputStream, name: String, bytes: ByteArray) {
        zip.putNextEntry(ZipEntry(name))
        zip.write(bytes)
        zip.closeEntry()
    }

    private fun readAllZipEntries(rawZipBytes: ByteArray): Map<String, ByteArray> {
        val result = linkedMapOf<String, ByteArray>()
        ZipInputStream(ByteArrayInputStream(rawZipBytes), StandardCharsets.UTF_8).use { zip ->
            while (true) {
                val entry = zip.nextEntry ?: break
                if (!entry.isDirectory) {
                    val buf = ByteArrayOutputStream()
                    val chunk = ByteArray(8192)
                    while (true) {
                        val read = zip.read(chunk)
                        if (read <= 0) break
                        buf.write(chunk, 0, read)
                    }
                    result[entry.name] = buf.toByteArray()
                }
                zip.closeEntry()
            }
        }
        return result
    }

    private fun findEntry(entries: Map<String, ByteArray>, target: String): ByteArray? =
        entries.entries.firstOrNull {
            it.key.equals(target, ignoreCase = true) ||
                it.key.substringAfterLast('/').equals(target, ignoreCase = true)
        }?.value

    private fun verifyChecksum(manifest: BackupManifestDto, entryName: String, bytes: ByteArray) {
        val expected = manifest.checksums.entries
            .firstOrNull { it.key.equals(entryName, ignoreCase = true) }
            ?.value
            ?.trim()
        if (expected.isNullOrEmpty()) return
        val actual = sha256Hex(bytes)
        if (!actual.equals(expected, ignoreCase = true)) {
            throw IllegalArgumentException("备份包校验失败（$entryName），文件可能已损坏或被篡改")
        }
    }

    private fun parseManifest(json: String): BackupManifestDto =
        runCatching {
            DayNewJson.decodeFromString(BackupManifestDto.serializer(), json.removePrefix("\uFEFF"))
        }.getOrElse { throw IllegalArgumentException("manifest.json 不是有效的 JSON 格式", it) }

    private fun parseStoreDto(json: String): StoreDto =
        runCatching {
            DayNewJson.decodeFromString(StoreDto.serializer(), json.removePrefix("\uFEFF"))
        }.getOrElse { throw IllegalArgumentException("data.json 不是有效的 JSON 格式", it) }
}
