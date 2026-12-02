package com.daynew.app.focus

import android.content.Context
import android.os.SystemClock
import android.provider.Settings
import com.daynew.app.data.DayNewRepository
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
                    publish()
                }
            }
        }
    }

    fun start(taskId: String?, countdown: Boolean, minutes: Int) {
        scope.launch {
            serialized {
                initialize()
                if (session != null) {
                    notice = "请先停止当前计时，再开始新的专注"
                    publish()
                    return@serialized
                }
                val task = taskId?.let(repository::getScheduleById)
                if ((taskId != null && (task == null || task.done)) || (countdown && task == null)) {
                    notice = "请选择一个尚未完成的任务；自由专注可使用正计时"
                    publish()
                    return@serialized
                }
                notice = null
                val next = FocusSession(
                    id = UUID.randomUUID().toString(),
                    task = task?.let { FocusOccurrence(it.id, it.due, it.start) },
                    title = task?.title ?: "自由正计时",
                    durationMs = if (countdown) minutes.coerceIn(5, 180) * FocusSession.MINUTE_MS else null,
                    anchorElapsedMs = SystemClock.elapsedRealtime(),
                    bootCount = bootCount,
                )
                commit(next)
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
                notice = if (current.task == null) "自由计时已结束，未创建任务" else "计时已停止，任务保持未完成"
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
        }
        reconcileExpiry()
        publish()
    }

    fun refresh() {
        scope.launch { restoreAndRefresh() }
    }

    suspend fun restoreAndRefresh() = serialized {
        initialize()
        validateTask()
        reconcileExpiry()
        session?.let { alarmHint = alarm.schedule(it) }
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
        if (session == null) alarm.clearNotification()
        validateTask()
        reconcileExpiry()
        session?.let { alarmHint = alarm.schedule(it) }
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

    private fun commit(next: FocusSession?) {
        runtime.save(next) // A failed write must not consume a session or complete its task.
        session?.let(alarm::cancel)
        alarm.clearNotification()
        session = next
        alarmHint = next?.let(alarm::schedule)
        publish()
    }

    private fun publish() {
        val current = session
        _state.value = FocusUiState(
            session = current,
            elapsedMs = current?.elapsedAt(SystemClock.elapsedRealtime()) ?: 0,
            notificationAllowed = alarm.notificationAllowed(),
            exactAlarmAllowed = alarm.exactAllowed(),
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
