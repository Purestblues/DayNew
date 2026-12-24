package com.daynew.app.focus

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.LocalDate
import java.time.LocalDateTime

class FocusBatch1Test {
    @Test
    fun split_sameDay_returnsSingleSegment() {
        val start = LocalDateTime.of(2026, 12, 23, 14, 10, 0)
        val end = LocalDateTime.of(2026, 12, 23, 15, 30, 10)

        val segments = FocusSpanSplitter.split(start, end)

        assertEquals(1, segments.size)
        assertEquals(LocalDate.of(2026, 12, 23), segments[0].date)
        assertEquals("14:10", segments[0].startText)
        assertEquals("15:31", segments[0].endText)
    }

    @Test
    fun split_crossesMidnight_splitsIntoTwoDays() {
        val start = LocalDateTime.of(2026, 12, 23, 23, 50, 0)
        val end = LocalDateTime.of(2026, 12, 24, 0, 20, 0)

        val segments = FocusSpanSplitter.split(start, end)

        assertEquals(2, segments.size)
        assertEquals(LocalDate.of(2026, 12, 23), segments[0].date)
        assertEquals("23:50", segments[0].startText)
        assertEquals("23:59", segments[0].endText)
        assertEquals(LocalDate.of(2026, 12, 24), segments[1].date)
        assertEquals("00:00", segments[1].startText)
        assertEquals("00:20", segments[1].endText)
    }

    @Test
    fun split_exactMidnightEnd_omitsEmptyNextDay() {
        val start = LocalDateTime.of(2026, 12, 23, 23, 30, 0)
        val end = LocalDateTime.of(2026, 12, 24, 0, 0, 0)

        val segments = FocusSpanSplitter.split(start, end)

        assertEquals(1, segments.size)
        assertEquals(LocalDate.of(2026, 12, 23), segments[0].date)
        assertEquals("23:30", segments[0].startText)
        assertEquals("23:59", segments[0].endText)
    }

    @Test
    fun split_multiDay_capsAndIncludesMiddleDay() {
        val start = LocalDateTime.of(2026, 12, 22, 23, 0, 0)
        val end = LocalDateTime.of(2026, 12, 24, 1, 15, 0)

        val segments = FocusSpanSplitter.split(start, end)

        assertEquals(3, segments.size)
        assertEquals(LocalDate.of(2026, 12, 23), segments[1].date)
        assertEquals("00:00", segments[1].startText)
        assertEquals("23:59", segments[1].endText)
        assertEquals("01:15", segments[2].endText)
    }

    @Test
    fun longFocus_triggersAtFiveHoursAndResetsOnConfirm() {
        val session = FocusSession(
            id = "s1",
            task = null,
            title = "自由专注",
            anchorElapsedMs = 0L,
            bootCount = 1,
        )

        val fourHours = 4L * 60L * FocusSession.MINUTE_MS
        val fiveHours = FocusSession.LONG_FOCUS_INTERVAL_MS

        assertFalse(session.isLongFocusDue(fourHours))
        assertTrue(session.isLongFocusDue(fiveHours))

        val alerted = session.markLongFocusAlerted(fiveHours)
        assertTrue(alerted.longFocusAlerted)
        assertFalse(alerted.isLongFocusDue(fiveHours + FocusSession.MINUTE_MS))

        val reset = alerted.confirmStillFocusing(fiveHours + 10_000L)
        assertFalse(reset.longFocusAlerted)
        assertFalse(reset.isLongFocusDue(fiveHours + fourHours))
        assertTrue(reset.isLongFocusDue(fiveHours + 10_000L + fiveHours))
    }
}
