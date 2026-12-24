package com.daynew.app.focus

import java.time.LocalDate
import java.time.LocalDateTime
import java.util.Locale

data class FocusDaySegment(
    val date: LocalDate,
    val startMinutes: Int,
    val endMinutes: Int,
) {
    val startText: String
        get() = "%02d:%02d".format(Locale.ROOT, startMinutes / 60, startMinutes % 60)

    val endText: String
        get() = "%02d:%02d".format(Locale.ROOT, endMinutes / 60, endMinutes % 60)

    val rangeLabel: String
        get() = "%02d-%02d %s–%s".format(Locale.ROOT, date.monthValue, date.dayOfMonth, startText, endText)
}

/**
 * 将专注起止时间按本地自然日 00:00 切分为连续段，每段严格落在 00:00..23:59（0..1439）。
 * 安全封顶最多 7 天，避免极端异常数据生成海量记录。
 */
object FocusSpanSplitter {
    const val MAX_DAYS = 7
    const val MAX_MINUTE_OF_DAY = 24 * 60 - 1 // 1439 (23:59)

    fun split(startedAt: LocalDateTime, rawEndedAt: LocalDateTime): List<FocusDaySegment> {
        var endedAt = if (!rawEndedAt.isAfter(startedAt)) startedAt.plusMinutes(1) else rawEndedAt
        val startDate = startedAt.toLocalDate()
        var endDate = endedAt.toLocalDate()

        if (endDate.isAfter(startDate.plusDays((MAX_DAYS - 1).toLong()))) {
            endDate = startDate.plusDays((MAX_DAYS - 1).toLong())
            endedAt = endDate.atTime(23, 59)
        }

        if (startDate == endDate) {
            val startMin = (startedAt.hour * 60 + startedAt.minute).coerceIn(0, MAX_MINUTE_OF_DAY - 1)
            val endMin = ceilingMinutes(endedAt).coerceAtLeast(startMin + 1).coerceIn(startMin + 1, MAX_MINUTE_OF_DAY)
            return listOf(FocusDaySegment(startDate, startMin, endMin))
        }

        val result = ArrayList<FocusDaySegment>(MAX_DAYS)
        val firstStart = (startedAt.hour * 60 + startedAt.minute).coerceIn(0, MAX_MINUTE_OF_DAY - 1)
        result.add(FocusDaySegment(startDate, firstStart, MAX_MINUTE_OF_DAY))

        var day = startDate.plusDays(1)
        while (day.isBefore(endDate)) {
            result.add(FocusDaySegment(day, 0, MAX_MINUTE_OF_DAY))
            day = day.plusDays(1)
        }

        val lastEnd = ceilingMinutes(endedAt)
        if (lastEnd > 0) {
            result.add(FocusDaySegment(endDate, 0, lastEnd.coerceIn(1, MAX_MINUTE_OF_DAY)))
        }

        return result
    }

    private fun ceilingMinutes(dt: LocalDateTime): Int {
        var minutes = dt.hour * 60 + dt.minute
        if (dt.second > 0 || dt.nano > 0) minutes++
        return minutes
    }
}
