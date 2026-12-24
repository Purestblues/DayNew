package com.daynew.app.focus

import com.daynew.sync.ScheduleDto
import com.daynew.sync.isEnded
import kotlinx.serialization.Serializable
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@Serializable
data class FocusOccurrence(val id: String, val due: String?, val start: String?) {
    fun matches(task: ScheduleDto?): Boolean = task != null && !task.del && !task.isEnded &&
        task.id == id && task.due == due && task.start == start
}

enum class FocusAction {
    PAUSE,
    RESUME,
    EXTEND,
    STOP,
    COMPLETE,
    EXPIRE,
    LONG_FOCUS_ALERT,
    CONFIRM_STILL_FOCUSING,
    END_LONG_FOCUS,
}

/** Private local runtime, deliberately not part of StoreDto or the sync contract. */
@Serializable
data class FocusSession(
    val id: String,
    val revision: Long = 0,
    val task: FocusOccurrence? = null,
    val title: String = "自由正计时",
    val durationMs: Long? = null,
    val accumulatedMs: Long = 0,
    val anchorElapsedMs: Long,
    val bootCount: Int,
    val running: Boolean = true,
    val expiryNotified: Boolean = false,
    val rebootPaused: Boolean = false,
    val autoFollow: Boolean = false,
    val startedEpochMs: Long = 0L,
    val scheduleTimeRange: String? = null,
    val longFocusAnchorMs: Long = 0L,
    val longFocusAlerted: Boolean = false,
) {
    fun elapsedAt(nowElapsedMs: Long): Long = accumulatedMs +
        if (running) (nowElapsedMs - anchorElapsedMs).coerceAtLeast(0) else 0

    fun isOvertime(nowElapsedMs: Long): Boolean = durationMs?.let { elapsedAt(nowElapsedMs) >= it } ?: false

    fun longFocusElapsedAt(nowElapsedMs: Long): Long =
        (elapsedAt(nowElapsedMs) - longFocusAnchorMs).coerceAtLeast(0L)

    fun isLongFocusDue(nowElapsedMs: Long, intervalMs: Long = LONG_FOCUS_INTERVAL_MS): Boolean =
        intervalMs > 0L && running && !longFocusAlerted && longFocusElapsedAt(nowElapsedMs) >= intervalMs

    fun markLongFocusAlerted(nowElapsedMs: Long): FocusSession = copy(
        revision = revision + 1,
        accumulatedMs = elapsedAt(nowElapsedMs),
        anchorElapsedMs = nowElapsedMs,
        longFocusAlerted = true,
    )

    fun confirmStillFocusing(nowElapsedMs: Long): FocusSession {
        val currentElapsed = elapsedAt(nowElapsedMs)
        return copy(
            revision = revision + 1,
            accumulatedMs = currentElapsed,
            anchorElapsedMs = nowElapsedMs,
            longFocusAnchorMs = currentElapsed,
            longFocusAlerted = false,
        )
    }

    fun accepts(sessionId: String, expectedRevision: Long): Boolean = id == sessionId && revision == expectedRevision

    fun withTitle(nextTitle: String): FocusSession = copy(
        title = nextTitle.ifBlank { "自由专注" },
    )

    fun pause(nowElapsedMs: Long): FocusSession = copy(
        revision = revision + 1,
        accumulatedMs = elapsedAt(nowElapsedMs),
        anchorElapsedMs = nowElapsedMs,
        running = false,
    )

    fun resume(nowElapsedMs: Long): FocusSession = copy(
        revision = revision + 1,
        anchorElapsedMs = nowElapsedMs,
        running = true,
        rebootPaused = false,
    )

    fun extend(nowElapsedMs: Long): FocusSession {
        val duration = durationMs ?: return this
        val extended = (duration + 5 * MINUTE_MS).coerceAtMost(180 * MINUTE_MS)
        if (extended == duration) return this
        return copy(
            revision = revision + 1,
            accumulatedMs = elapsedAt(nowElapsedMs),
            anchorElapsedMs = nowElapsedMs,
            durationMs = extended,
            expiryNotified = expiryNotified && elapsedAt(nowElapsedMs) >= extended,
        )
    }

    fun acknowledgeExpiry(nowElapsedMs: Long): FocusSession = copy(
        revision = revision + 1,
        accumulatedMs = elapsedAt(nowElapsedMs),
        anchorElapsedMs = nowElapsedMs,
        expiryNotified = true,
    )

    /** Never invent elapsed time across a reboot (or when boot identity is unavailable). */
    fun restore(currentBoot: Int, nowElapsedMs: Long): FocusSession {
        if (bootCount >= 0 && currentBoot == bootCount && nowElapsedMs >= anchorElapsedMs) return this
        return copy(
            revision = revision + 1,
            running = false,
            anchorElapsedMs = nowElapsedMs,
            bootCount = currentBoot,
            rebootPaused = true,
        )
    }

    companion object {
        const val MINUTE_MS = 60_000L
        const val LONG_FOCUS_INTERVAL_MS = 5L * 60L * MINUTE_MS
    }
}

data class FocusUiState(
    val session: FocusSession? = null,
    val elapsedMs: Long = 0,
    val notificationAllowed: Boolean = true,
    val exactAlarmAllowed: Boolean = true,
    val promotedNotificationAllowed: Boolean = true,
    val notice: String? = null,
) {
    val overtime: Boolean get() = session?.durationMs?.let { elapsedMs >= it } ?: false
    val isFreeMode: Boolean get() = session != null && session.task == null
    val isCountdown: Boolean get() = session?.durationMs != null
    val progress: Float
        get() {
            val duration = session?.durationMs ?: return 0f
            if (duration <= 0L) return 0f
            return (elapsedMs.toFloat() / duration.toFloat()).coerceIn(0f, 1f)
        }
    val clockText: String get() {
        val duration = session?.durationMs
        val millis = if (duration == null) elapsedMs else if (overtime) elapsedMs - duration else duration - elapsedMs
        // Count remaining partial seconds upwards, elapsed seconds downwards.
        val seconds = if (duration != null && !overtime) (millis + 999) / 1000 else millis / 1000
        return if (seconds >= 3600) String.format(Locale.ROOT, "%d:%02d:%02d", seconds / 3600, seconds / 60 % 60, seconds % 60)
        else String.format(Locale.ROOT, "%02d:%02d", seconds / 60, seconds % 60)
    }
    val modeLabel: String
        get() {
            val s = session ?: return "空闲"
            return when {
                s.autoFollow -> if (overtime) "日程已到时" else "自动跟随日程"
                s.task == null -> "自由专注 · 正计时"
                s.durationMs != null -> if (overtime) "倒计时已结束" else "倒计时专注"
                else -> "正计时专注"
            }
        }
    val subStatusText: String
        get() {
            val s = session ?: return "时段日程到点自动计时，或随时开启自由专注"
            if (!s.running) return "已暂停"
            val duration = s.durationMs
            if (overtime && duration != null) {
                val overSec = ((elapsedMs - duration) / 1000L).coerceAtLeast(0L)
                val overText = if (overSec >= 3600) {
                    String.format(Locale.ROOT, "%d:%02d:%02d", overSec / 3600, overSec / 60 % 60, overSec % 60)
                } else {
                    String.format(Locale.ROOT, "%02d:%02d", overSec / 60, overSec % 60)
                }
                return "已超时 $overText"
            }
            if (s.autoFollow && !s.scheduleTimeRange.isNullOrBlank()) return s.scheduleTimeRange
            if (duration != null) {
                return "目标 ${((duration + FocusSession.MINUTE_MS - 1) / FocusSession.MINUTE_MS).coerceAtLeast(1)} 分钟"
            }
            val started = if (s.startedEpochMs > 0L) s.startedEpochMs else System.currentTimeMillis()
            val hhmm = SimpleDateFormat("HH:mm", Locale.ROOT).format(Date(started))
            return "开始于 $hhmm"
        }
    val statusText: String get() = when {
        session == null -> "准备开始"
        !session.running -> if (overtime) "超时 · 已暂停" else "已暂停"
        overtime -> "已超时"
        session.durationMs == null -> "正计时中"
        else -> "倒计时中"
    }
}
