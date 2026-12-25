package com.daynew.app.alarm

import android.app.AlarmManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.PowerManager
import android.util.Log
import com.daynew.app.MainActivity
import com.daynew.sync.DayNewJson
import com.daynew.sync.StoreDto
import com.daynew.sync.isEnded
import kotlinx.serialization.Serializable
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.builtins.serializer
import java.io.File
import java.nio.charset.StandardCharsets
import java.time.LocalDateTime
import java.time.ZoneId

@Serializable
private data class ScheduledSnooze(
    val requestCode: Int,
    val scheduleId: String,
    val due: String? = null,
    val start: String? = null,
)

@Serializable
private data class ScheduledAlarmsState(
    val alarmCodes: List<Int> = emptyList(),
    val snoozes: List<ScheduledSnooze> = emptyList(),
)

/**
 * 节点闹钟调度器：有精确闹钟权限时用 setAlarmClock，未授权时自动降级 setAndAllowWhileIdle。
 * 同时跟踪预约闹钟与贪睡条目，编辑/完成/删除时主动取消旧闹钟防止幽灵提醒。
 */
class ReminderAlarmScheduler(
    private val context: Context,
    private val dataDir: File,
    private val nowProvider: () -> LocalDateTime = { LocalDateTime.now() },
) {
    private val stateFile = File(dataDir, "scheduled-alarms.json")
    private val lock = Any()

    @Volatile
    var lastScheduledCount: Int = 0
        private set

    fun canScheduleExactAlarms(): Boolean {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.S) return true
        val am = context.getSystemService(AlarmManager::class.java) ?: return false
        return am.canScheduleExactAlarms()
    }

    fun isIgnoringBatteryOptimizations(): Boolean {
        val pm = context.getSystemService(PowerManager::class.java) ?: return true
        return pm.isIgnoringBatteryOptimizations(context.packageName)
    }

    fun rescheduleAll(store: StoreDto) {
        synchronized(lock) {
            val am = context.getSystemService(AlarmManager::class.java) ?: return
            val prevState = loadState()
            cancelAlarmCodes(am, prevState.alarmCodes)

            // 清理已删除、已结束或期次已变更的贪睡闹钟与对应通知
            val schedulesById = store.schedules.associateBy { it.id }
            val keptSnoozes = mutableListOf<ScheduledSnooze>()
            for (snz in prevState.snoozes) {
                val item = schedulesById[snz.scheduleId]
                val valid = item != null && !item.del && !item.isEnded &&
                    item.due == snz.due && item.start == snz.start
                if (valid) {
                    keptSnoozes += snz
                } else {
                    cancelSingleAlarm(am, snz.requestCode)
                    ReminderNotificationHelper.cancelNotification(context, snz.requestCode)
                }
            }

            val upcoming = ReminderTriggerPlanner.planUpcoming(store, nowProvider())
            val exactAllowed = canScheduleExactAlarms()
            val zoneId = ZoneId.systemDefault()
            val scheduledCodes = ArrayList<Int>(upcoming.size)

            for (item in upcoming) {
                val triggerMillis = item.triggerAt.atZone(zoneId).toInstant().toEpochMilli()
                val pending = buildAlarmPendingIntent(
                    requestCode = item.requestCode,
                    scheduleId = item.scheduleId,
                    title = item.title,
                    content = item.content,
                    isSnooze = false,
                    expectedDue = item.expectedDue,
                    expectedStart = item.expectedStart,
                    expectedRemind = item.expectedRemind,
                )
                schedulePlatformAlarm(am, triggerMillis, pending, exactAllowed)
                scheduledCodes += item.requestCode
            }

            lastScheduledCount = scheduledCodes.size
            saveState(ScheduledAlarmsState(alarmCodes = scheduledCodes, snoozes = keptSnoozes))
        }
    }

    fun scheduleSnooze(
        scheduleId: String,
        title: String,
        content: String,
        delayMinutes: Long = 10L,
        expectedDue: String? = null,
        expectedStart: String? = null,
    ) {
        synchronized(lock) {
            val am = context.getSystemService(AlarmManager::class.java) ?: return
            val triggerAt = nowProvider().plusMinutes(delayMinutes)
            val triggerMillis = triggerAt.atZone(ZoneId.systemDefault()).toInstant().toEpochMilli()
            val requestCode = ReminderTriggerPlanner.stableRequestCode("snooze|$scheduleId")
            val pending = buildAlarmPendingIntent(
                requestCode = requestCode,
                scheduleId = scheduleId,
                title = title,
                content = content,
                isSnooze = true,
                expectedDue = expectedDue,
                expectedStart = expectedStart,
                expectedRemind = "",
            )
            schedulePlatformAlarm(am, triggerMillis, pending, canScheduleExactAlarms())

            val prev = loadState()
            val updatedSnoozes = prev.snoozes.filterNot { it.scheduleId == scheduleId } +
                ScheduledSnooze(requestCode, scheduleId, expectedDue, expectedStart)
            saveState(prev.copy(snoozes = updatedSnoozes))
        }
    }

    fun scheduleTestBackgroundAlarm(delaySeconds: Long = 10L) {
        synchronized(lock) {
            val am = context.getSystemService(AlarmManager::class.java) ?: return
            val triggerAt = nowProvider().plusSeconds(delaySeconds.coerceAtLeast(1L))
            val triggerMillis = triggerAt.atZone(ZoneId.systemDefault()).toInstant().toEpochMilli()
            val requestCode = ReminderTriggerPlanner.stableRequestCode("bgtest|$TEST_ALARM_SCHEDULE_ID")
            val pending = buildAlarmPendingIntent(
                requestCode = requestCode,
                scheduleId = TEST_ALARM_SCHEDULE_ID,
                title = "日新后台提醒测试",
                content = "闹钟级唤醒正常：已于后台/息屏状态下准时触发",
                isSnooze = false,
                expectedDue = null,
                expectedStart = null,
                expectedRemind = "",
            )
            schedulePlatformAlarm(am, triggerMillis, pending, canScheduleExactAlarms())
        }
    }

    private fun schedulePlatformAlarm(
        am: AlarmManager,
        triggerMillis: Long,
        pending: PendingIntent,
        exactAllowed: Boolean,
    ) {
        if (exactAllowed) {
            try {
                val info = AlarmManager.AlarmClockInfo(triggerMillis, buildShowActivityPendingIntent())
                am.setAlarmClock(info, pending)
                return
            } catch (e: SecurityException) {
                Log.w("DayNewAlarm", "setAlarmClock denied, falling back to setAndAllowWhileIdle", e)
            } catch (t: Throwable) {
                Log.w("DayNewAlarm", "setAlarmClock failed, falling back to setAndAllowWhileIdle", t)
            }
        }
        try {
            am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, triggerMillis, pending)
        } catch (t: Throwable) {
            Log.e("DayNewAlarm", "Failed to schedule fallback alarm", t)
        }
    }

    private fun buildShowActivityPendingIntent(): PendingIntent {
        val intent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        return PendingIntent.getActivity(
            context,
            SHOW_ACTIVITY_REQUEST_CODE,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )
    }

    companion object {
        const val TEST_ALARM_SCHEDULE_ID = "__bg_test__"
        private const val SHOW_ACTIVITY_REQUEST_CODE = 0x5A10
    }

    private fun cancelAlarmCodes(am: AlarmManager, oldCodes: List<Int>) {
        for (code in oldCodes) {
            cancelSingleAlarm(am, code)
        }
    }

    private fun cancelSingleAlarm(am: AlarmManager, code: Int) {
        val intent = Intent(context, ReminderAlarmReceiver::class.java).apply {
            data = Uri.parse("daynew://alarm/$code")
        }
        val existing = PendingIntent.getBroadcast(
            context,
            code,
            intent,
            PendingIntent.FLAG_NO_CREATE or PendingIntent.FLAG_IMMUTABLE,
        )
        if (existing != null) {
            am.cancel(existing)
            existing.cancel()
        }
        // 兼容取消旧版无 data Uri 的 PendingIntent
        val legacyIntent = Intent(context, ReminderAlarmReceiver::class.java)
        val legacyExisting = PendingIntent.getBroadcast(
            context,
            code,
            legacyIntent,
            PendingIntent.FLAG_NO_CREATE or PendingIntent.FLAG_IMMUTABLE,
        )
        if (legacyExisting != null) {
            am.cancel(legacyExisting)
            legacyExisting.cancel()
        }
    }

    private fun buildAlarmPendingIntent(
        requestCode: Int,
        scheduleId: String,
        title: String,
        content: String,
        isSnooze: Boolean,
        expectedDue: String?,
        expectedStart: String?,
        expectedRemind: String,
    ): PendingIntent {
        val intent = Intent(context, ReminderAlarmReceiver::class.java).apply {
            data = Uri.parse("daynew://alarm/$requestCode")
            putExtra(ReminderNotificationHelper.EXTRA_SCHEDULE_ID, scheduleId)
            putExtra(ReminderNotificationHelper.EXTRA_TITLE, title)
            putExtra(ReminderNotificationHelper.EXTRA_CONTENT, content)
            putExtra(ReminderNotificationHelper.EXTRA_NOTIFICATION_ID, requestCode)
            putExtra(ReminderNotificationHelper.EXTRA_IS_SNOOZE, isSnooze)
            if (expectedDue != null) putExtra(ReminderNotificationHelper.EXTRA_EXPECTED_DUE, expectedDue)
            if (expectedStart != null) putExtra(ReminderNotificationHelper.EXTRA_EXPECTED_START, expectedStart)
            putExtra(ReminderNotificationHelper.EXTRA_EXPECTED_REMIND, expectedRemind)
        }
        return PendingIntent.getBroadcast(
            context,
            requestCode,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )
    }

    private fun loadState(): ScheduledAlarmsState {
        if (!stateFile.exists()) return ScheduledAlarmsState()
        val raw = runCatching { stateFile.readText(StandardCharsets.UTF_8) }.getOrNull() ?: return ScheduledAlarmsState()
        return runCatching {
            DayNewJson.decodeFromString(ScheduledAlarmsState.serializer(), raw)
        }.getOrElse {
            val legacyCodes = runCatching {
                DayNewJson.decodeFromString(ListSerializer(Int.serializer()), raw)
            }.getOrDefault(emptyList())
            ScheduledAlarmsState(alarmCodes = legacyCodes)
        }
    }

    private fun saveState(state: ScheduledAlarmsState) {
        runCatching {
            dataDir.mkdirs()
            val raw = DayNewJson.encodeToString(ScheduledAlarmsState.serializer(), state)
            stateFile.writeText(raw, StandardCharsets.UTF_8)
        }
    }
}
