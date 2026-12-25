package com.daynew.sync

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class WorkHoursRulesTest {
    @Test
    fun `default segments match cross platform contract`() {
        val defaults = WorkHoursRules.defaultSegments()
        assertEquals(3, defaults.size)
        assertEquals(WorkHourSegmentDto("08:00", "12:00"), defaults[0])
        assertEquals(WorkHourSegmentDto("14:00", "18:00"), defaults[1])
        assertEquals(WorkHourSegmentDto("20:00", "22:00"), defaults[2])
    }

    @Test
    fun `parseMinutes accepts fullwidth colon and 2400 only when allowed`() {
        assertEquals(9 * 60 + 5, WorkHoursRules.parseMinutes("9：05", allow2400 = false))
        assertNull(WorkHoursRules.parseMinutes("24:00", allow2400 = false))
        assertEquals(1440, WorkHoursRules.parseMinutes("24:00", allow2400 = true))
        assertNull(WorkHoursRules.parseMinutes("24:01", allow2400 = true))
    }

    @Test
    fun `parseSegment rejects midnight crossing and equal bounds`() {
        assertTrue(WorkHoursRules.parseSegment("22:00", "06:00") is WorkHourParseResult.Invalid)
        assertTrue(WorkHoursRules.parseSegment("09:00", "09:00") is WorkHourParseResult.Invalid)
        val valid = WorkHoursRules.parseSegment("18:00", "24:00") as WorkHourParseResult.Valid
        assertEquals(1080, valid.range.startMinutes)
        assertEquals(1440, valid.range.endMinutes)
    }

    @Test
    fun `normalize sorts and merges overlapping segments while preserving empty list`() {
        val normalized = WorkHoursRules.normalize(
            listOf(
                WorkHourSegmentDto("14:00", "18:00"),
                WorkHourSegmentDto("08:00", "12:00"),
                WorkHourSegmentDto("11:30", "13:00"),
                WorkHourSegmentDto("18:00", "19:30"),
                WorkHourSegmentDto("22:00", "06:00"), // invalid dropped
            ),
        )
        assertEquals(
            listOf(
                WorkHourSegmentDto("08:00", "13:00"),
                WorkHourSegmentDto("14:00", "19:30"),
            ),
            normalized,
        )
        assertEquals(emptyList<WorkHourSegmentDto>(), WorkHoursRules.normalize(emptyList()))
        assertEquals(3, WorkHoursRules.normalize(null).size)
    }
}
