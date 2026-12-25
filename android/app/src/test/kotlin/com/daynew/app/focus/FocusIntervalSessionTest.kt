package com.daynew.app.focus

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class FocusIntervalSessionTest {
    @Test
    fun `five hour counter only accumulates focus time in auto-interval mode`() {
        val focusSession = FocusSession(
            id = "int1",
            durationMs = 45 * FocusSession.MINUTE_MS,
            accumulatedMs = 40 * FocusSession.MINUTE_MS,
            anchorElapsedMs = 0L,
            bootCount = 1,
            autoInterval = true,
            intervalPhase = FocusSession.PHASE_FOCUS,
            intervalWorkMinutes = 45,
            intervalBreakMinutes = 15,
            intervalFocusAccumulatedMs = 260 * FocusSession.MINUTE_MS,
        )
        assertEquals(300 * FocusSession.MINUTE_MS, focusSession.longFocusElapsedAt(0L))
        assertTrue(focusSession.isLongFocusDue(0L))

        val breakSession = focusSession.copy(
            intervalPhase = FocusSession.PHASE_BREAK,
            intervalFocusAccumulatedMs = 300 * FocusSession.MINUTE_MS,
            accumulatedMs = 15 * FocusSession.MINUTE_MS,
        )
        assertEquals(300 * FocusSession.MINUTE_MS, breakSession.longFocusElapsedAt(0L))
        assertFalse(breakSession.isLongFocusDue(0L))

        val extended = focusSession.extend(0L)
        assertEquals(focusSession.durationMs, extended.durationMs)
    }

    @Test
    fun `ui state distinguishes focus and break mode labels`() {
        val focus = FocusUiState(
            session = FocusSession(
                id = "i1",
                durationMs = 45 * FocusSession.MINUTE_MS,
                anchorElapsedMs = 0L,
                bootCount = 1,
                autoInterval = true,
                intervalPhase = FocusSession.PHASE_FOCUS,
                intervalRound = 2,
            ),
            elapsedMs = 5 * FocusSession.MINUTE_MS,
        )
        assertTrue(focus.isAutoInterval)
        assertFalse(focus.isIntervalBreak)
        assertEquals("自动间歇 · 第 2 轮专注", focus.modeLabel)
        assertEquals("40:00", focus.clockText)

        val brk = focus.copy(
            session = focus.session!!.copy(
                intervalPhase = FocusSession.PHASE_BREAK,
                durationMs = 15 * FocusSession.MINUTE_MS,
            ),
            elapsedMs = 0L,
        )
        assertTrue(brk.isIntervalBreak)
        assertEquals("自动间歇 · 第 2 轮休息", brk.modeLabel)
        assertEquals("休息中", brk.statusText)
    }
}
