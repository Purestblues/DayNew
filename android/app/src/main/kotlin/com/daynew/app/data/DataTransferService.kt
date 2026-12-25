package com.daynew.app.data

import com.daynew.app.sync.KeystoreCrypto
import com.daynew.app.sync.SyncPreferencesStore
import com.daynew.sync.BackupInspectResult
import com.daynew.sync.BackupManifestDto
import com.daynew.sync.BackupPackageCodec
import com.daynew.sync.BackupPackageContent
import com.daynew.sync.CloudSyncBackupDto
import com.daynew.sync.CompletionEntry
import com.daynew.sync.PortablePreferencesDto
import com.daynew.sync.RemindRules
import com.daynew.sync.StoreDto
import java.io.File
import java.io.FileOutputStream
import java.io.InputStream
import java.io.OutputStream
import java.time.LocalDateTime
import java.time.OffsetDateTime
import java.time.format.DateTimeFormatter

data class ImportPackagePreview(
    val fileName: String,
    val dto: StoreDto,
    val completions: List<CompletionEntry>,
    val hasCompletionsEntry: Boolean,
    val manifest: BackupManifestDto? = null,
    val preferences: PortablePreferencesDto? = null,
    val cloudSync: CloudSyncBackupDto? = null,
) {
    val hasPreferences: Boolean get() = preferences != null
    val hasCloudSync: Boolean get() = cloudSync != null
    val sourcePlatform: String get() = manifest?.platform ?: "legacy"
    val schemaVersion: Int get() = manifest?.schemaVersion ?: 1

    val scheduleCount: Int get() = dto.schedules.count { !it.del }
    val goalCount: Int get() = dto.goals.count { !it.del }
    val tagCount: Int get() = dto.tags.count { !it.del }
    val personCount: Int get() = dto.persons.count { !it.del }
    val locationCount: Int get() = dto.locations.count { !it.del }
    val presetCount: Int get() = dto.presets?.count { !it.del } ?: 0
    val completionCount: Int get() = completions.size
}

data class PendingEncryptedImport(
    val fileName: String,
    val rawBytes: ByteArray,
    val manifest: BackupManifestDto,
    val errorMessage: String? = null,
)

data class BackupExportOptions(
    val includeCloudSync: Boolean = false,
    val password: String? = null,
)

data class ImportApplyResult(
    val backupFile: File,
    val addedCompletions: Int,
    val mergedUpdatedCount: Int,
    val appliedPreferences: Boolean = false,
    val appliedCloudSync: Boolean = false,
)

sealed interface ImportInspectOutcome {
    data class NeedsPassword(val pending: PendingEncryptedImport) : ImportInspectOutcome
    data class Ready(val preview: ImportPackagePreview) : ImportInspectOutcome
}

/**
 * 安卓端全部数据导出（v2 .daynew.zip，可选含加密云备份凭据）与导入（覆盖 / 按 ID 合并），
 * 委托给纯 Kotlin :core-sync/BackupPackageCodec，与桌面端 100% 比特级互通。
 */
object DataTransferService {
    const val DATA_ENTRY_NAME = BackupPackageCodec.DATA_ENTRY_NAME
    const val COMPLETIONS_ENTRY_NAME = BackupPackageCodec.COMPLETIONS_ENTRY_NAME

    fun exportToStream(
        repository: DayNewRepository,
        output: OutputStream,
        uiPreferences: UiPreferencesStore? = null,
        syncPreferences: SyncPreferencesStore? = null,
        options: BackupExportOptions = BackupExportOptions(),
        appVersion: String = "1.5.0",
    ) {
        repository.flush()
        val prefs = buildPortablePreferences(uiPreferences, syncPreferences)
        val cloud = if (options.includeCloudSync) buildCloudSyncBackup(syncPreferences) else null
        val content = BackupPackageContent(
            dto = repository.currentStore(),
            completions = repository.readCompletions(),
            preferences = prefs,
            cloudSync = cloud,
        )
        val zipBytes = BackupPackageCodec.encodeToZipBytes(
            content = content,
            includeCloudSync = options.includeCloudSync,
            password = options.password,
            appVersion = appVersion,
            platform = "android",
            exportedAt = OffsetDateTime.now().toString(),
        )
        output.write(zipBytes)
        output.flush()
    }

    fun backupCurrentToZip(repository: DayNewRepository): File {
        repository.flush()
        val backupsDir = File(repository.storeFile.dataDir, "backups").apply { mkdirs() }
        val stamp = LocalDateTime.now().format(DateTimeFormatter.ofPattern("yyyyMMdd-HHmmss"))
        var candidate = File(backupsDir, "backup-$stamp.daynew.zip")
        var seq = 2
        while (candidate.exists()) {
            candidate = File(backupsDir, "backup-$stamp-$seq.daynew.zip")
            seq++
        }
        val zipBytes = BackupPackageCodec.encodeToZipBytes(
            content = BackupPackageContent(
                dto = repository.currentStore(),
                completions = repository.readCompletions(),
                preferences = null,
                cloudSync = null,
            ),
            includeCloudSync = false,
            password = null,
            appVersion = "1.5.0",
            platform = "android",
            exportedAt = OffsetDateTime.now().toString(),
        )
        FileOutputStream(candidate).use { out ->
            out.write(zipBytes)
            out.flush()
        }
        return candidate
    }

    fun inspectStream(fileName: String, input: InputStream, password: String? = null): ImportPackagePreview {
        val rawBytes = input.readBytes()
        return when (val outcome = inspectBytes(fileName, rawBytes, password)) {
            is ImportInspectOutcome.Ready -> outcome.preview
            is ImportInspectOutcome.NeedsPassword ->
                throw IllegalArgumentException("此备份包已加密，请输入导出时设置的密码")
        }
    }

    fun inspectStreamForUi(fileName: String, input: InputStream): ImportInspectOutcome {
        val rawBytes = input.readBytes()
        return inspectBytes(fileName, rawBytes, password = null)
    }

    fun inspectBytes(fileName: String, rawBytes: ByteArray, password: String? = null): ImportInspectOutcome =
        when (val result = BackupPackageCodec.inspectZipBytes(fileName, rawBytes, password)) {
            is BackupInspectResult.NeedsPassword -> ImportInspectOutcome.NeedsPassword(
                PendingEncryptedImport(
                    fileName = result.fileName,
                    rawBytes = rawBytes,
                    manifest = result.manifest,
                ),
            )
            is BackupInspectResult.Ready -> ImportInspectOutcome.Ready(
                ImportPackagePreview(
                    fileName = result.fileName,
                    dto = result.dto,
                    completions = result.completions,
                    hasCompletionsEntry = result.hasCompletionsEntry,
                    manifest = result.manifest,
                    preferences = result.preferences,
                    cloudSync = result.cloudSync,
                ),
            )
        }

    fun applyImport(
        preview: ImportPackagePreview,
        merge: Boolean,
        repository: DayNewRepository,
        uiPreferences: UiPreferencesStore? = null,
        syncPreferences: SyncPreferencesStore? = null,
    ): ImportApplyResult {
        val backupFile = backupCurrentToZip(repository)
        val mergedUpdatedCount = if (merge) {
            repository.mergeFromImport(preview.dto, preview.completions).updatedCount
        } else {
            repository.replaceAllFromImport(preview.dto, preview.completions)
            preview.scheduleCount
        }

        var appliedPrefs = false
        var appliedCloud = false

        preview.preferences?.let { prefs ->
            applyPortablePreferences(prefs, uiPreferences, syncPreferences)
            appliedPrefs = true
        }

        preview.cloudSync?.let { cloud ->
            if (syncPreferences != null) {
                applyCloudSyncBackup(cloud, syncPreferences)
                appliedCloud = true
            }
        }

        return ImportApplyResult(
            backupFile = backupFile,
            addedCompletions = preview.completions.size,
            mergedUpdatedCount = mergedUpdatedCount,
            appliedPreferences = appliedPrefs,
            appliedCloudSync = appliedCloud,
        )
    }

    private fun buildPortablePreferences(
        uiPreferences: UiPreferencesStore?,
        syncPreferences: SyncPreferencesStore?,
    ): PortablePreferencesDto? {
        if (uiPreferences == null && syncPreferences == null) return null
        val themeMode = when (uiPreferences?.getDarkThemeOverride()) {
            true -> "dark"
            false -> "light"
            null -> "system"
        }
        return PortablePreferencesDto(
            themeMode = themeMode,
            notifyEnabled = syncPreferences?.currentConfig()?.notificationsEnabled ?: true,
            dailyDigestEnabled = true,
            defaultRemind = RemindRules.DEFAULT,
            focusSoundEnabled = true,
            autoCheckUpdateEnabled = uiPreferences?.isAutoCheckUpdateEnabled() ?: true,
            updateMirrorPrefix = uiPreferences?.getUpdateMirrorPrefix() ?: "",
            workHoursEnabled = uiPreferences?.isWorkHoursEnabled() ?: true,
            workHoursSegments = uiPreferences?.getWorkHoursSegments(),
            focusIntervalWorkMinutes = uiPreferences?.getFocusIntervalWorkMinutes() ?: 45,
            focusIntervalBreakMinutes = uiPreferences?.getFocusIntervalBreakMinutes() ?: 15,
        )
    }

    private fun buildCloudSyncBackup(syncPreferences: SyncPreferencesStore?): CloudSyncBackupDto? {
        syncPreferences ?: return null
        val cfg = syncPreferences.currentConfig()
        val provider = if (cfg.syncProvider.equals("s3", ignoreCase = true)) "s3" else "webdav"
        return CloudSyncBackupDto(
            syncProvider = provider,
            autoSyncEnabled = cfg.autoSyncEnabled,
            webDavUrl = cfg.serverUrl,
            webDavUser = cfg.username,
            webDavPassword = syncPreferences.readDecryptedPassword(),
            s3Endpoint = cfg.s3Endpoint,
            s3Bucket = cfg.s3Bucket,
            s3Region = cfg.s3Region,
            s3Prefix = cfg.s3Prefix,
            s3AccessKeyId = cfg.s3AccessKeyId,
            s3AccessKeySecret = syncPreferences.readDecryptedS3Secret(),
            s3ForcePathStyle = cfg.s3ForcePathStyle,
        )
    }

    private fun applyPortablePreferences(
        prefs: PortablePreferencesDto,
        uiPreferences: UiPreferencesStore?,
        syncPreferences: SyncPreferencesStore?,
    ) {
        uiPreferences?.let { ui ->
            val darkOverride = when (prefs.themeMode.trim().lowercase()) {
                "dark" -> true
                "light" -> false
                else -> null
            }
            ui.setDarkThemeOverride(darkOverride)
            ui.setAutoCheckUpdateEnabled(prefs.autoCheckUpdateEnabled)
            ui.setUpdateMirrorPrefix(prefs.updateMirrorPrefix)
            ui.setWorkHoursEnabled(prefs.workHoursEnabled)
            prefs.workHoursSegments?.let { segments ->
                ui.setWorkHoursSegments(segments)
            }
            ui.setFocusIntervalWorkMinutes(if (prefs.focusIntervalWorkMinutes <= 0) 45 else prefs.focusIntervalWorkMinutes)
            ui.setFocusIntervalBreakMinutes(if (prefs.focusIntervalBreakMinutes <= 0) 15 else prefs.focusIntervalBreakMinutes)
        }
        syncPreferences?.updateConfig { current ->
            current.copy(notificationsEnabled = prefs.notifyEnabled)
        }
    }

    private fun applyCloudSyncBackup(cloud: CloudSyncBackupDto, syncPreferences: SyncPreferencesStore) {
        val provider = if (cloud.syncProvider.equals("s3", ignoreCase = true)) "s3" else "webdav"
        val encWebDavPwd = if (cloud.webDavPassword.isNotEmpty()) KeystoreCrypto.encrypt(cloud.webDavPassword) else ""
        val encS3Secret = if (cloud.s3AccessKeySecret.isNotEmpty()) KeystoreCrypto.encrypt(cloud.s3AccessKeySecret) else ""
        syncPreferences.updateConfig { current ->
            current.copy(
                syncProvider = provider,
                autoSyncEnabled = cloud.autoSyncEnabled,
                serverUrl = cloud.webDavUrl.ifBlank { current.serverUrl },
                username = cloud.webDavUser,
                encryptedPassword = encWebDavPwd,
                s3Endpoint = cloud.s3Endpoint.ifBlank { current.s3Endpoint },
                s3Bucket = cloud.s3Bucket,
                s3Region = cloud.s3Region,
                s3Prefix = cloud.s3Prefix.ifBlank { "DayNew/" },
                s3AccessKeyId = cloud.s3AccessKeyId,
                s3EncryptedSecret = encS3Secret,
                s3ForcePathStyle = cloud.s3ForcePathStyle,
                peerEtags = emptyMap(),
                lastSyncedFingerprint = "",
            )
        }
    }
}
