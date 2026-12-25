package com.daynew.app.alarm

import com.daynew.sync.DeadlineRules
import com.daynew.sync.RemindRules
import com.daynew.sync.StoreDto
import com.daynew.sync.isEnded
import java.time.LocalDateTime

data class PlannedReminder(
    val requestCode: Int,
    val scheduleId: String,
    val node: String,
    val title: String,
    val content: String,
    val triggerAt: LocalDateTime,
    val expectedDue: String? = null,
    val expectedStart: String? = null,
    val expectedRemind: String = "",
)

/**
 * 纯 Kotlin 提醒规划器：按 RemindRules 计算未来 8 天内将触发的全部提醒时刻（兼容长提前量与仅设日期 DDL）。
 */
object ReminderTriggerPlanner {
    private const val TRIGGER_HORIZON_DAYS = 8L
    private const val MAX_DUE_LOOKAHEAD_DAYS = 15L

    fun planUpcoming(
        store: StoreDto,
        now: LocalDateTime = LocalDateTime.now(),
    ): List<PlannedReminder> {
        val today = now.toLocalDate()
        val minDate = today.minusDays(1L)
        val maxDueDate = today.plusDays(MAX_DUE_LOOKAHEAD_DAYS)
        val maxTriggerAt = now.plusDays(TRIGGER_HORIZON_DAYS)
        val result = mutableListOf<PlannedReminder>()

        for (item in store.schedules) {
            if (item.del || item.isEnded) continue
            val remind = RemindRules.normalize(item.remind, legacyFallback = "")
            if (remind.isEmpty()) continue

            val (dueDate, dueTime) = DeadlineRules.parseDue(item.due)
            if (dueDate == null || dueDate.isBefore(minDate) || dueDate.isAfter(maxDueDate)) continue

            val parsedStart = DeadlineRules.tryParseClock(item.start)
            val parsedEnd = DeadlineRules.tryParseClock(item.end)
            val taskTitle = item.title.ifBlank { "未命名日程" }

            val triggers = RemindRules.getScheduledTriggers(
                remind = remind,
                dueDate = dueDate,
                startTime = parsedStart,
                endTime = parsedEnd,
                dueTime = dueTime,
                taskTitle = taskTitle,
            )

            for (trigger in triggers) {
                val triggerAt = trigger.triggerAt
                if (!triggerAt.isAfter(now) || triggerAt.isAfter(maxTriggerAt)) continue

                val key = "${item.id}|$triggerAt|${trigger.node}"
                val requestCode = stableRequestCode(key)
                result += PlannedReminder(
                    requestCode = requestCode,
                    scheduleId = item.id,
                    node = trigger.node,
                    title = trigger.toastTitle,
                    content = item.note.trim().ifEmpty { "点击查看或快速处理该日程" },
                    triggerAt = triggerAt,
                    expectedDue = item.due,
                    expectedStart = item.start,
                    expectedRemind = remind,
                )
            }
        }

        return result.sortedBy { it.triggerAt }
    }

    fun stableRequestCode(key: String): Int = key.hashCode() and 0x7FFFFFFF
}
