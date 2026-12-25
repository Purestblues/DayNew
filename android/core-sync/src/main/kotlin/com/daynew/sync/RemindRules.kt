package com.daynew.sync

import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime
import java.util.Locale

data class RemindTrigger(
    val node: String,
    val targetTime: LocalTime,
    val toastTitle: String,
    val isEnd: Boolean,
)

data class ScheduledRemindTrigger(
    val node: String,
    val triggerAt: LocalDateTime,
    val toastTitle: String,
    val isEnd: Boolean,
)

/**
 * 相对提醒规则层（pre7d / pre3d / pre1d / pre15 / pre5 / start / end），与 Windows 端 Core/RemindRules.cs 1:1 对齐。
 * 预留扩展位：「多次提醒」（如 repeatEveryMinutes / repeatCount）后续可作为独立配置项叠加，本期不启用。
 */
object RemindRules {
    const val PRE7D = "pre7d"
    const val PRE3D = "pre3d"
    const val PRE1D = "pre1d"
    const val PRE15 = "pre15"
    const val PRE5 = "pre5"
    const val START = "start"
    const val END = "end"
    const val NONE = "none"
    const val DEFAULT = "pre5,start"

    val defaultDateOnlyAnchorTime: LocalTime = LocalTime.of(9, 0)

    private val orderedNodes = listOf(PRE7D, PRE3D, PRE1D, PRE15, PRE5, START, END)
    private val dateOnlyNodes = setOf(PRE7D, PRE3D, PRE1D, END)

    fun normalize(raw: String?, legacyFallback: String = DEFAULT): String {
        if (raw.isNullOrBlank()) return ""

        val trimmed = raw.trim()
        if (trimmed.equals(NONE, ignoreCase = true)) return ""

        val active = parseValidSet(trimmed)
        if (active.isNotEmpty()) return joinOrdered(active)

        if (isLegacyClock(trimmed)) {
            return if (legacyFallback.isBlank()) "" else joinOrdered(parseValidSet(legacyFallback))
        }

        return ""
    }

    fun hasNode(remind: String?, node: String): Boolean {
        val normalized = normalize(remind)
        if (normalized.isEmpty() || node.isBlank()) return false
        val target = node.trim().lowercase(Locale.ROOT)
        return normalized.split(',').any { it == target }
    }

    fun toggleNode(current: String?, node: String): String {
        if (node.isBlank()) return ""
        val target = node.trim().lowercase(Locale.ROOT)
        if (target == NONE) return ""

        val active = parseValidSet(normalize(current)).toMutableSet()
        if (target !in orderedNodes) return joinOrdered(active)

        if (!active.add(target)) {
            active.remove(target)
        }
        return joinOrdered(active)
    }

    fun normalizeForDeadlineDefault(current: String?): String {
        val normalized = normalize(current)
        if (normalized.isEmpty()) return ""

        val active = parseValidSet(normalized).toMutableSet()
        if (active.remove(START)) {
            active.add(END)
        }
        return joinOrdered(active)
    }

    fun formatLabel(
        remind: String?,
        isDeadlineOnly: Boolean = false,
        isDateOnly: Boolean = false,
    ): String {
        val normalized = normalize(remind)
        if (normalized.isEmpty()) return "不提醒"

        val parts = mutableListOf<String>()
        for (node in normalized.split(',')) {
            if (isDateOnly && node !in dateOnlyNodes) continue
            if (isDeadlineOnly && node == START) continue
            parts += when (node) {
                PRE7D -> "提前1周"
                PRE3D -> "提前3天"
                PRE1D -> "提前1天"
                PRE15 -> "提前15分"
                PRE5 -> "提前5分"
                START -> "开始时"
                END -> if (isDateOnly) "截止日09:00" else if (isDeadlineOnly) "截止时" else "结束时"
                else -> node
            }
        }
        return if (parts.isEmpty()) "不提醒" else parts.joinToString(" · ")
    }

    fun getTriggers(
        remind: String?,
        startTime: LocalTime,
        endTime: LocalTime,
        taskTitle: String,
    ): List<RemindTrigger> {
        val normalized = normalize(remind)
        if (normalized.isEmpty()) return emptyList()

        val startMinutes = startTime.hour * 60 + startTime.minute
        val result = ArrayList<RemindTrigger>(4)
        for (node in normalized.split(',')) {
            when (node) {
                PRE15 -> if (startMinutes >= 15) {
                    result += RemindTrigger(PRE15, startTime.minusMinutes(15), "15 分钟后开始 · $taskTitle", false)
                }
                PRE5 -> if (startMinutes >= 5) {
                    result += RemindTrigger(PRE5, startTime.minusMinutes(5), "5 分钟后开始 · $taskTitle", false)
                }
                START -> result += RemindTrigger(START, startTime, "现在开始 · $taskTitle", false)
                END -> result += RemindTrigger(END, endTime, "日程已结束 · $taskTitle", true)
            }
        }
        return result
    }

    fun getDeadlineTriggers(
        remind: String?,
        dueTime: LocalTime,
        taskTitle: String,
    ): List<RemindTrigger> {
        val normalized = normalize(remind)
        if (normalized.isEmpty()) return emptyList()

        val dueMinutes = dueTime.hour * 60 + dueTime.minute
        val result = ArrayList<RemindTrigger>(3)
        for (node in normalized.split(',')) {
            when (node) {
                PRE15 -> if (dueMinutes >= 15) {
                    result += RemindTrigger(PRE15, dueTime.minusMinutes(15), "15 分钟后截止 · $taskTitle", false)
                }
                PRE5 -> if (dueMinutes >= 5) {
                    result += RemindTrigger(PRE5, dueTime.minusMinutes(5), "5 分钟后截止 · $taskTitle", false)
                }
                END -> result += RemindTrigger(END, dueTime, "已到截止时间 · $taskTitle", true)
            }
        }
        return result
    }

    /**
     * 按精确本地日期时间计算全部提醒触发点（支持长提前量、跨零点 pre15/pre5 与无时刻 DDL 默认 09:00）。
     */
    fun getScheduledTriggers(
        remind: String?,
        dueDate: LocalDate?,
        startTime: LocalTime?,
        endTime: LocalTime?,
        dueTime: LocalTime?,
        taskTitle: String,
    ): List<ScheduledRemindTrigger> {
        if (dueDate == null) return emptyList()
        val normalized = normalize(remind)
        if (normalized.isEmpty()) return emptyList()

        val hasRange = startTime != null && endTime != null
        val hasDueClock = !hasRange && dueTime != null
        val result = ArrayList<ScheduledRemindTrigger>(7)

        when {
            hasRange -> {
                val startAt = LocalDateTime.of(dueDate, startTime)
                val endAt = LocalDateTime.of(dueDate, endTime)
                for (node in normalized.split(',')) {
                    when (node) {
                        PRE7D -> result += ScheduledRemindTrigger(PRE7D, startAt.minusDays(7), "7 天后开始 · $taskTitle", false)
                        PRE3D -> result += ScheduledRemindTrigger(PRE3D, startAt.minusDays(3), "3 天后开始 · $taskTitle", false)
                        PRE1D -> result += ScheduledRemindTrigger(PRE1D, startAt.minusDays(1), "1 天后开始 · $taskTitle", false)
                        PRE15 -> result += ScheduledRemindTrigger(PRE15, startAt.minusMinutes(15), "15 分钟后开始 · $taskTitle", false)
                        PRE5 -> result += ScheduledRemindTrigger(PRE5, startAt.minusMinutes(5), "5 分钟后开始 · $taskTitle", false)
                        START -> result += ScheduledRemindTrigger(START, startAt, "现在开始 · $taskTitle", false)
                        END -> result += ScheduledRemindTrigger(END, endAt, "日程已结束 · $taskTitle", true)
                    }
                }
            }
            hasDueClock -> {
                val dueAt = LocalDateTime.of(dueDate, dueTime)
                for (node in normalized.split(',')) {
                    when (node) {
                        PRE7D -> result += ScheduledRemindTrigger(PRE7D, dueAt.minusDays(7), "7 天后截止 · $taskTitle", false)
                        PRE3D -> result += ScheduledRemindTrigger(PRE3D, dueAt.minusDays(3), "3 天后截止 · $taskTitle", false)
                        PRE1D -> result += ScheduledRemindTrigger(PRE1D, dueAt.minusDays(1), "1 天后截止 · $taskTitle", false)
                        PRE15 -> result += ScheduledRemindTrigger(PRE15, dueAt.minusMinutes(15), "15 分钟后截止 · $taskTitle", false)
                        PRE5 -> result += ScheduledRemindTrigger(PRE5, dueAt.minusMinutes(5), "5 分钟后截止 · $taskTitle", false)
                        END -> result += ScheduledRemindTrigger(END, dueAt, "已到截止时间 · $taskTitle", true)
                    }
                }
            }
            else -> {
                val anchor = LocalDateTime.of(dueDate, defaultDateOnlyAnchorTime)
                for (node in normalized.split(',')) {
                    when (node) {
                        PRE7D -> result += ScheduledRemindTrigger(PRE7D, anchor.minusDays(7), "7 天后截止 · $taskTitle", false)
                        PRE3D -> result += ScheduledRemindTrigger(PRE3D, anchor.minusDays(3), "3 天后截止 · $taskTitle", false)
                        PRE1D -> result += ScheduledRemindTrigger(PRE1D, anchor.minusDays(1), "1 天后截止 · $taskTitle", false)
                        END -> result += ScheduledRemindTrigger(END, anchor, "今日截止 · $taskTitle", true)
                    }
                }
            }
        }

        return result
    }

    private fun parseValidSet(raw: String): Set<String> {
        val set = LinkedHashSet<String>()
        for (token in raw.split(',')) {
            val lower = token.trim().lowercase(Locale.ROOT)
            if (lower.isNotEmpty() && lower in orderedNodes) {
                set.add(lower)
            }
        }
        return set
    }

    private fun joinOrdered(active: Set<String>): String {
        if (active.isEmpty()) return ""
        return orderedNodes.filter { it in active }.joinToString(",")
    }

    private fun isLegacyClock(text: String): Boolean {
        if (':' in text) return true
        return DeadlineRules.tryParseClock(text) != null
    }
}
