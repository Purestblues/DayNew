package com.daynew.app.data

import android.content.Context
import com.daynew.app.ui.theme.AppThemePack
import com.daynew.sync.WorkHourSegmentDto
import com.daynew.sync.WorkHoursRules
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json

/**
 * 轻量 UI 偏好存储（SharedPreferences）：不经过 JSON/Keystore，确保冷启动首帧零阻塞。
 */
class UiPreferencesStore(context: Context) {
    private val prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
    private val json = Json { ignoreUnknownKeys = true }

    fun getDarkThemeOverride(): Boolean? = when (prefs.getString(KEY_THEME_MODE, MODE_SYSTEM)) {
        MODE_DARK -> true
        MODE_LIGHT -> false
        else -> null
    }

    fun setDarkThemeOverride(isDark: Boolean?) {
        val value = when (isDark) {
            true -> MODE_DARK
            false -> MODE_LIGHT
            null -> MODE_SYSTEM
        }
        prefs.edit().putString(KEY_THEME_MODE, value).apply()
    }

    fun getThemePackId(): String =
        prefs.getString(KEY_THEME_PACK, AppThemePack.DEFAULT.id) ?: AppThemePack.DEFAULT.id

    fun setThemePackId(packId: String) {
        prefs.edit().putString(KEY_THEME_PACK, AppThemePack.fromId(packId).id).apply()
    }

    fun getLastDualThemePackId(): String =
        prefs.getString(KEY_LAST_DUAL_THEME_PACK, AppThemePack.DEFAULT.id) ?: AppThemePack.DEFAULT.id

    fun setLastDualThemePackId(packId: String) {
        prefs.edit().putString(KEY_LAST_DUAL_THEME_PACK, AppThemePack.normalizeDual(packId).id).apply()
    }

    fun isAutoCheckUpdateEnabled(): Boolean = prefs.getBoolean(KEY_AUTO_CHECK_UPDATE, true)

    fun setAutoCheckUpdateEnabled(enabled: Boolean) {
        prefs.edit().putBoolean(KEY_AUTO_CHECK_UPDATE, enabled).apply()
    }

    fun getUpdateMirrorPrefix(): String = prefs.getString(KEY_UPDATE_MIRROR_PREFIX, "") ?: ""

    fun setUpdateMirrorPrefix(prefix: String) {
        prefs.edit().putString(KEY_UPDATE_MIRROR_PREFIX, prefix.trim()).apply()
    }

    fun isWorkHoursEnabled(): Boolean = prefs.getBoolean(KEY_WORK_HOURS_ENABLED, true)

    fun setWorkHoursEnabled(enabled: Boolean) {
        prefs.edit().putBoolean(KEY_WORK_HOURS_ENABLED, enabled).apply()
    }

    fun getWorkHoursSegments(): List<WorkHourSegmentDto> {
        val raw = prefs.getString(KEY_WORK_HOURS_SEGMENTS, null) ?: return WorkHoursRules.defaultSegments()
        return runCatching {
            val decoded = json.decodeFromString<List<WorkHourSegmentDto>>(raw)
            WorkHoursRules.normalize(decoded)
        }.getOrElse { WorkHoursRules.defaultSegments() }
    }

    fun setWorkHoursSegments(segments: List<WorkHourSegmentDto>) {
        val normalized = WorkHoursRules.normalize(segments)
        prefs.edit().putString(KEY_WORK_HOURS_SEGMENTS, json.encodeToString(normalized)).apply()
    }

    fun resetWorkHoursToDefault() {
        val defaults = WorkHoursRules.defaultSegments()
        prefs.edit()
            .putBoolean(KEY_WORK_HOURS_ENABLED, true)
            .putString(KEY_WORK_HOURS_SEGMENTS, json.encodeToString(defaults))
            .apply()
    }

    fun getFocusIntervalWorkMinutes(): Int =
        prefs.getInt(KEY_FOCUS_INTERVAL_WORK_MINUTES, 45).coerceIn(1, 240)

    fun setFocusIntervalWorkMinutes(minutes: Int) {
        prefs.edit().putInt(KEY_FOCUS_INTERVAL_WORK_MINUTES, minutes.coerceIn(1, 240)).apply()
    }

    fun getFocusIntervalBreakMinutes(): Int =
        prefs.getInt(KEY_FOCUS_INTERVAL_BREAK_MINUTES, 15).coerceIn(1, 240)

    fun setFocusIntervalBreakMinutes(minutes: Int) {
        prefs.edit().putInt(KEY_FOCUS_INTERVAL_BREAK_MINUTES, minutes.coerceIn(1, 240)).apply()
    }

    companion object {
        private const val PREFS_NAME = "daynew_ui_prefs"
        private const val KEY_THEME_MODE = "theme_mode"
        private const val KEY_THEME_PACK = "theme_pack"
        private const val KEY_LAST_DUAL_THEME_PACK = "last_dual_theme_pack"
        private const val KEY_AUTO_CHECK_UPDATE = "auto_check_update"
        private const val KEY_UPDATE_MIRROR_PREFIX = "update_mirror_prefix"
        private const val KEY_WORK_HOURS_ENABLED = "work_hours_enabled"
        private const val KEY_WORK_HOURS_SEGMENTS = "work_hours_segments"
        private const val KEY_FOCUS_INTERVAL_WORK_MINUTES = "focus_interval_work_minutes"
        private const val KEY_FOCUS_INTERVAL_BREAK_MINUTES = "focus_interval_break_minutes"
        private const val MODE_SYSTEM = "system"
        private const val MODE_DARK = "dark"
        private const val MODE_LIGHT = "light"
    }
}
