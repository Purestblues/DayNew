package com.daynew.app.focus

import com.daynew.sync.ScheduleDto
import kotlinx.serialization.Serializable
import java.util.Locale

@Serializable
data class FocusOccurrence(val id: String, val due: String?, val start: String?) {
    fun matches(task: ScheduleDto?): Boolean = task != null && !task.del && !task.done &&
        task.id == id && task.due == due && task.start == start
}

enum class FocusAction { PAUSE, RESUME, EXTEND, STOP, COMPLETE, EXPIRE }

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
) {
    fun elapsedAt(nowElapsedMs: Long): Long = accumulatedMs +
        if (running) (nowElapsedMs - anchorElapsedMs).coerceAtLeast(0) else 0

    fun isOvertime(nowElapsedMs: Long): Boolean = durationMs?.let { elapsedAt(nowElapsedMs) >= it } ?: false

    fun accepts(sessionId: String, expectedRevision: Long): Boolean = id == sessionId && revision == expectedRevision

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
    }
}

data class FocusUiState(
    val session: FocusSession? = null,
    val elapsedMs: Long = 0,
    val notificationAllowed: Boolean = true,
    val exactAlarmAllowed: Boolean = true,
    val notice: String? = null,
) {
    val overtime: Boolean get() = session?.durationMs?.let { elapsedMs >= it } ?: false
    val clockText: String get() {
        val duration = session?.durationMs
        val millis = if (duration == null) elapsedMs else if (overtime) elapsedMs - duration else duration - elapsedMs
        // Count remaining partial seconds upwards, elapsed seconds downwards.
        val seconds = if (duration != null && !overtime) (millis + 999) / 1000 else millis / 1000
        return if (seconds >= 3600) String.format(Locale.ROOT, "%d:%02d:%02d", seconds / 3600, seconds / 60 % 60, seconds % 60)
        else String.format(Locale.ROOT, "%02d:%02d", seconds / 60, seconds % 60)
    }
    val statusText: String get() = when {
        session == null -> "准备开始"
        !session.running -> if (overtime) "超时 · 已暂停" else "已暂停"
        overtime -> "已超时"
        session.durationMs == null -> "正计时中"
        else -> "倒计时中"
    }
}
