package com.daynew.sync

import kotlinx.serialization.Serializable

/** 工作时间段持久化/跨端交换 DTO（HH:mm，禁止跨零点）。 */
@Serializable
data class WorkHourSegmentDto(
    val start: String = "",
    val end: String = "",
)

/** 规范化后的工作时间分钟区间（0..1440，endMinutes > startMinutes）。 */
data class WorkHourRange(
    val startMinutes: Int,
    val endMinutes: Int,
) {
    val startText: String get() = WorkHoursRules.formatMinutes(startMinutes)
    val endText: String get() = WorkHoursRules.formatMinutes(endMinutes)
    fun toDto(): WorkHourSegmentDto = WorkHourSegmentDto(start = startText, end = endText)
}

/** 校验结果：要么成功返回 [range]，要么失败返回中文 [error]。 */
sealed interface WorkHourParseResult {
    data class Valid(val range: WorkHourRange) : WorkHourParseResult
    data class Invalid(val error: String) : WorkHourParseResult
}

/**
 * 跨端一致的工作时间段解析、校验与合并规则（与 Windows Core/WorkHoursRules.cs 逐字对齐）。
 * 默认三段：08:00–12:00、14:00–18:00、20:00–22:00。
 */
object WorkHoursRules {
    fun defaultSegments(): List<WorkHourSegmentDto> = listOf(
        WorkHourSegmentDto("08:00", "12:00"),
        WorkHourSegmentDto("14:00", "18:00"),
        WorkHourSegmentDto("20:00", "22:00"),
    )

    fun parseMinutes(text: String?, allow2400: Boolean): Int? {
        if (text.isNullOrBlank()) return null
        val normalized = text.trim().replace('：', ':')
        val colon = normalized.indexOf(':')
        if (colon <= 0 || colon != normalized.lastIndexOf(':') || colon >= normalized.length - 1) {
            return null
        }
        val h = normalized.substring(0, colon).trim().toIntOrNull() ?: return null
        val m = normalized.substring(colon + 1).trim().toIntOrNull() ?: return null
        if (m !in 0..59) return null
        if (h == 24 && m == 0 && allow2400) return 1440
        if (h !in 0..23) return null
        return h * 60 + m
    }

    fun formatMinutes(minutes: Int): String {
        val clamped = minutes.coerceIn(0, 1440)
        return "%02d:%02d".format(clamped / 60, clamped % 60)
    }

    fun parseSegment(startText: String?, endText: String?): WorkHourParseResult {
        val startMin = parseMinutes(startText, allow2400 = false)
            ?: return WorkHourParseResult.Invalid("开始时间格式应为 HH:mm（00:00–23:59）")
        val endMin = parseMinutes(endText, allow2400 = true)
            ?: return WorkHourParseResult.Invalid("结束时间格式应为 HH:mm（00:00–24:00）")
        if (endMin <= startMin) {
            return WorkHourParseResult.Invalid("结束时间必须晚于开始时间（不支持跨零点）")
        }
        return WorkHourParseResult.Valid(WorkHourRange(startMin, endMin))
    }

    fun toMinuteRanges(segments: List<WorkHourSegmentDto>?): List<WorkHourRange> {
        if (segments.isNullOrEmpty()) return emptyList()
        val valid = mutableListOf<WorkHourRange>()
        for (seg in segments) {
            val parsed = parseSegment(seg.start, seg.end)
            if (parsed is WorkHourParseResult.Valid) {
                valid += parsed.range
            }
        }
        if (valid.size <= 1) return valid
        valid.sortWith(compareBy<WorkHourRange> { it.startMinutes }.thenBy { it.endMinutes })
        val merged = mutableListOf(valid[0])
        for (i in 1 until valid.size) {
            val cur = valid[i]
            val last = merged.last()
            if (cur.startMinutes <= last.endMinutes) {
                merged[merged.lastIndex] = WorkHourRange(last.startMinutes, maxOf(last.endMinutes, cur.endMinutes))
            } else {
                merged += cur
            }
        }
        return merged
    }

    /** null 视作缺省回落默认 3 段；空列表 [] 保留为空（用户主动清空）。 */
    fun normalize(segments: List<WorkHourSegmentDto>?): List<WorkHourSegmentDto> {
        if (segments == null) return defaultSegments()
        return toMinuteRanges(segments).map { it.toDto() }
    }
}
