package com.daynew.app.focus

import android.content.Context
import android.os.SystemClock
import android.provider.Settings
import com.daynew.app.data.DayNewRepository
import com.daynew.sync.DeadlineRules
import com.daynew.sync.isEnded
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collect
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import java.time.Duration
import java.time.LocalDate
import java.time.LocalTime
import java.util.UUID

/** One application-owned session. UI ticks render a clock; they never advance or persist it. */
class FocusController(
    context: Context,
    private val repository: DayNewRepository,
    private val scope: CoroutineScope,
) {
    private val runtime = FocusRuntimeStore(context.noBackupFilesDir)
    private val alarm = FocusAlarm(context)
    private val bootCount = runCatching {
        Settings.Global.getInt(context.contentResolver, Settings.Global.BOOT_COUNT)
    }.getOrDefault(-1)
    private val mutex = Mutex()
    private var initialized = false
    private var session: FocusSession? = null
    private var dismissedAutoKey: Triple<String, String?, String?>? = null
    private var notice: String? = null
    private var alarmHint: String? = null
    private val _state = MutableStateFlow(FocusUiState())
    val state: StateFlow<FocusUiState> = _state.asStateFlow()

    init {
        scope.launch { serialized { initialize() } }
        // Do not replace repository.onStoreChanged: reminders, widgets and sync own that callback.
        scope.launch {
            repository.storeFlow.collect {
                serialized {
                    initialize()
                    validateTask()
                    tryAutoFollow()
                    publish()
                }
            }
        }
        scope.launch {
            while (isActive) {
                delay(1_000L)
                serialized {
                    initialize()
                    reconcileExpiry()
                    reconcileLongFocus()
                    tryAutoFollow()
                    if (session?.running == true) alarm.syncLiveNotification(session)
                    publish()
                }
            }
        }
    }

    fun start(taskId: String?, countdown: Boolean, minutes: Int) {
        if (taskId == null) {
            startFreeFocus("")
        } else {
            startTaskFocus(taskId, customMinutes = if (countdown) minutes else null, stopwatch = !countdown)
        }
    }

    fun startFreeFocus(title: String) {
        scope.launch {
            serialized {
                initialize()
                if (session != null) {
                    notice = "请先结束当前专注，再开启新的专注"
                    publish()
                    return@serialized
                }
                notice = null
                val next = FocusSession(
                    id = UUID.randomUUID().toString(),
                    task = null,
                    title = title.trim().ifBlank { "自由专注" },
                    durationMs = null,
                    anchorElapsedMs = SystemClock.elapsedRealtime(),
                    bootCount = bootCount,
                    startedEpochMs = System.currentTimeMillis(),
                )
                commit(next)
            }
        }
    }

    fun startTaskFocus(taskId: String, customMinutes: Int?, stopwatch: Boolean) {
        scope.launch {
            serialized {
                initialize()
                if (session != null) {
                    notice = "请先结束当前专注，再开启新的专注"
                    publish()
                    return@serialized
                }
                val task = repository.getScheduleById(taskId)
                if (task == null || task.isEnded) {
                    notice = "该日程已结束或不存在，无法开启专注"
                    publish()
                    return@serialized
                }
                notice = null
                dismissedAutoKey = null
                val nowTime = LocalTime.now()
                val nowElapsed = SystemClock.elapsedRealtime()
                val startClock = DeadlineRules.tryParseClock(task.start)
                val endClock = DeadlineRules.tryParseClock(task.end)
                val rangeText = if (startClock != null && endClock != null && endClock.isAfter(startClock)) {
                    "${task.start} – ${task.end}"
                } else {
                    null
                }
                val durationMs: Long?
                val accumulatedMs: Long
                if (stopwatch) {
                    durationMs = null
                    accumulatedMs = 0L
                } else if (customMinutes != null) {
                    durationMs = customMinutes.coerceIn(1, 180) * FocusSession.MINUTE_MS
                    accumulatedMs = 0L
                } else if (startClock != null && endClock != null && endClock.isAfter(startClock)) {
                    val total = Duration.between(startClock, endClock).toMillis().coerceAtLeast(FocusSession.MINUTE_MS)
                    durationMs = total
                    val isToday = DeadlineRules.parseDue(task.due).date == LocalDate.now()
                    accumulatedMs = if (isToday && !nowTime.isBefore(startClock) && nowTime.isBefore(endClock)) {
                        Duration.between(startClock, nowTime).toMillis().coerceIn(0L, total)
                    } else {
                        0L
                    }
                } else {
                    durationMs = 25 * FocusSession.MINUTE_MS
                    accumulatedMs = 0L
                }
                val next = FocusSession(
                    id = UUID.randomUUID().toString(),
                    task = FocusOccurrence(task.id, task.due, task.start),
                    title = task.title.ifBlank { "未命名日程" },
                    durationMs = durationMs,
                    accumulatedMs = accumulatedMs,
                    anchorElapsedMs = nowElapsed,
                    bootCount = bootCount,
                    startedEpochMs = System.currentTimeMillis(),
                    scheduleTimeRange = rangeText,
                )
                commit(next)
            }
        }
    }

    fun updateFreeTitle(title: String) {
        scope.launch {
            serialized {
                initialize()
                val current = session ?: return@serialized
                if (current.task != null) return@serialized
                val updated = current.withTitle(title)
                if (updated == current) return@serialized
                runtime.save(updated)
                session = updated
                alarm.syncLiveNotification(updated)
                publish()
            }
        }
    }

    fun act(sessionId: String, revision: Long, action: FocusAction) {
        scope.launch { receive(sessionId, revision, action) }
    }

    /** Used by goAsync receiver; caller waits for persistence and guarded completion. */
    suspend fun receive(sessionId: String, revision: Long, action: FocusAction) = serialized {
        initialize()
        validateTask()
        val current = session ?: return@serialized
        if (!current.accepts(sessionId, revision)) return@serialized
        notice = null
        val now = SystemClock.elapsedRealtime()
        when (action) {
            FocusAction.STOP -> {
                if (current.autoFollow && current.task != null) {
                    dismissedAutoKey = Triple(current.task.id, current.task.due, current.task.start)
                }
                notice = if (current.task == null) {
                    "自由计时已结束"
                } else if (current.autoFollow) {
                    "已跳过「${current.title}」本次自动专注"
                } else {
                    "计时已停止，任务保持未完成"
                }
                commit(null)
            }
            FocusAction.COMPLETE -> {
                val task = current.task ?: return@serialized
                // Persist the consumed session first. Duplicate/replayed notification actions cannot toggle it.
                commit(null)
                val result = repository.completeFocusOccurrence(task.id, task.due, task.start)
                repository.flush()
                notice = result ?: "任务已完成、移除或期次已改变；未修改任务"
            }
            FocusAction.PAUSE -> if (current.running) commit(current.pause(now))
            FocusAction.RESUME -> if (!current.running) commit(current.resume(now))
            FocusAction.EXTEND -> {
                val next = current.extend(now)
                if (next != current) commit(next)
            }
            FocusAction.EXPIRE -> {
                // Early or stale delivery never expires a session using a wall-clock estimate.
                if (!current.isOvertime(now)) alarmHint = alarm.schedule(current)
            }
            FocusAction.LONG_FOCUS_ALERT -> {
                if (!current.isLongFocusDue(now)) alarmHint = alarm.schedule(current)
            }
            FocusAction.CONFIRM_STILL_FOCUSING -> {
                val next = current.confirmStillFocusing(now)
                commit(next)
                alarm.clearLongFocusNotification()
                alarm.notifyRestReminder(next)
                notice = "5 小时计时已重新开始，请注意适时休息"
            }
            FocusAction.END_LONG_FOCUS -> {
                alarm.clearLongFocusNotification()
                val task = current.task
                if (task != null) {
                    commit(null)
                    val result = repository.completeFocusOccurrence(task.id, task.due, task.start)
                    repository.flush()
                    notice = result ?: "任务已完成、移除或期次已改变；未修改任务"
                } else {
                    commit(null)
                    notice = "自由计时已结束"
                }
            }
        }
        reconcileExpiry()
        reconcileLongFocus()
        tryAutoFollow()
        publish()
    }

    fun refresh() {
        scope.launch { restoreAndRefresh() }
    }

    suspend fun restoreAndRefresh() = serialized {
        initialize()
        validateTask()
        reconcileExpiry()
        reconcileLongFocus()
        tryAutoFollow()
        session?.let { alarmHint = alarm.schedule(it) }
        alarm.syncLiveNotification(session)
        publish()
    }

    private fun initialize() {
        if (initialized) return
        val loaded = runCatching { runtime.load() }.getOrElse {
            notice = "专注记录无法读取，未恢复计时；任务数据未受影响"
            null
        }
        session = loaded
        val restored = loaded?.restore(bootCount, SystemClock.elapsedRealtime())
        if (restored != loaded) {
            // Only the accumulated duration saved at the last transition is trustworthy after reboot.
            commit(restored)
        }
        initialized = true
        if (session == null) {
            alarm.clearNotification()
            alarm.clearLongFocusNotification()
            alarm.clearLiveNotification()
        }
        validateTask()
        reconcileExpiry()
        reconcileLongFocus()
        tryAutoFollow()
        session?.let {
            alarmHint = alarm.schedule(it)
            alarm.syncLiveNotification(it)
        }
        publish()
    }

    private fun validateTask() {
        val current = session ?: return
        val occurrence = current.task ?: return
        if (!occurrence.matches(repository.getScheduleById(occurrence.id))) {
            notice = "关联任务已完成、移除或日期/开始时间已改变，计时已停止"
            commit(null)
        }
    }

    private fun tryAutoFollow() {
        if (session != null) return
        val today = LocalDate.now()
        val nowTime = LocalTime.now()
        val candidate = repository.currentStore().schedules
            .asSequence()
            .filter { !it.del && !it.isEnded && DeadlineRules.parseDue(it.due).date == today }
            .mapNotNull { item ->
                val startClock = DeadlineRules.tryParseClock(item.start) ?: return@mapNotNull null
                val endClock = DeadlineRules.tryParseClock(item.end) ?: return@mapNotNull null
                if (!endClock.isAfter(startClock)) return@mapNotNull null
                if (nowTime.isBefore(startClock) || !nowTime.isBefore(endClock)) return@mapNotNull null
                Triple(item, startClock, endClock)
            }
            .sortedWith(compareBy({ it.second }, { it.first.order }, { it.first.id }))
            .firstOrNull() ?: return
        val (task, startClock, endClock) = candidate
        val key = Triple(task.id, task.due, task.start)
        if (key == dismissedAutoKey) return
        val total = Duration.between(startClock, endClock).toMillis().coerceAtLeast(FocusSession.MINUTE_MS)
        val elapsed = Duration.between(startClock, nowTime).toMillis().coerceIn(0L, total)
        val next = FocusSession(
            id = UUID.randomUUID().toString(),
            task = FocusOccurrence(task.id, task.due, task.start),
            title = task.title.ifBlank { "未命名日程" },
            durationMs = total,
            accumulatedMs = elapsed,
            anchorElapsedMs = SystemClock.elapsedRealtime(),
            bootCount = bootCount,
            autoFollow = true,
            startedEpochMs = System.currentTimeMillis(),
            scheduleTimeRange = "${task.start} – ${task.end}",
        )
        notice = null
        commit(next)
    }

    private fun reconcileExpiry() {
        validateTask()
        val current = session ?: return
        val now = SystemClock.elapsedRealtime()
        if (!current.expiryNotified && current.isOvertime(now)) {
            val expired = current.acknowledgeExpiry(now)
            // At most one notification attempt per deadline, even after process death or duplicate alarms.
            commit(expired)
            if (!alarm.notifyExpiry(expired)) notice = "倒计时已到期，但到期通知未送达；计时与任务数据不受影响"
        }
    }

    private fun reconcileLongFocus() {
        val current = session ?: return
        val now = SystemClock.elapsedRealtime()
        if (current.isLongFocusDue(now)) {
            val alerted = current.markLongFocusAlerted(now)
            commit(alerted)
            if (!alarm.notifyLongFocus(alerted)) {
                notice = "已连续专注超过 5 小时，请注意适时休息"
            }
        }
    }

    private fun commit(next: FocusSession?) {
        runtime.save(next) // A failed write must not consume a session or complete its task.
        session?.let(alarm::cancel)
        alarm.clearNotification()
        if (next == null || !next.longFocusAlerted) {
            alarm.clearLongFocusNotification()
        }
        session = next
        alarmHint = next?.let(alarm::schedule)
        alarm.syncLiveNotification(next)
        publish()
    }

    private fun publish() {
        val current = session
        _state.value = FocusUiState(
            session = current,
            elapsedMs = current?.elapsedAt(SystemClock.elapsedRealtime()) ?: 0,
            notificationAllowed = alarm.notificationAllowed(),
            exactAlarmAllowed = alarm.exactAllowed(),
            promotedNotificationAllowed = alarm.promotedAllowed(),
            notice = listOfNotNull(notice, alarmHint).joinToString("\n").ifBlank { null },
        )
    }

    private suspend fun serialized(block: () -> Unit) {
        mutex.withLock {
            try {
                block()
            } catch (cancelled: CancellationException) {
                throw cancelled
            } catch (_: Exception) {
                notice = "专注操作未能保存或执行，请重试；不会自动完成任务"
                publish()
            }
        }
    }
}
