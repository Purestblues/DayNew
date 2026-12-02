package com.daynew.app.focus

import com.daynew.sync.ScheduleDto
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class FocusSessionTest {
    private fun timer(duration: Long? = 25 * FocusSession.MINUTE_MS) = FocusSession(
        id = "session-a", durationMs = duration, anchorElapsedMs = 10_000, bootCount = 7,
    )

    @Test
    fun `elapsed uses the entire monotonic gap without UI ticks`() {
        val session = timer(null)
        assertEquals(3_600_000L, session.elapsedAt(3_610_000))
        assertEquals(0L, session.elapsedAt(9_000))
    }

    @Test
    fun `pause freezes elapsed and resume excludes the pause interval`() {
        val paused = timer().pause(70_000)
        assertEquals(60_000L, paused.elapsedAt(1_000_000))
        val resumed = paused.resume(1_000_000)
        assertEquals(90_000L, resumed.elapsedAt(1_030_000))
        assertEquals(2L, resumed.revision)
    }

    @Test
    fun `expiry is overtime not completion and extension starts a fresh deadline`() {
        val now = 10_000 + 26 * FocusSession.MINUTE_MS
        val session = timer()
        assertTrue(session.isOvertime(now))
        val expired = session.acknowledgeExpiry(now)
        assertTrue(expired.running)
        assertTrue(expired.expiryNotified)
        val extended = expired.extend(now)
        assertEquals(30 * FocusSession.MINUTE_MS, extended.durationMs)
        assertFalse(extended.isOvertime(now))
        assertFalse(extended.expiryNotified)
        assertEquals("04:00", FocusUiState(extended, extended.elapsedAt(now)).clockText)
    }

    @Test
    fun `extension still in overtime does not notify twice and duration is capped`() {
        val now = 10_000 + 40 * FocusSession.MINUTE_MS
        val expired = timer().acknowledgeExpiry(now)
        assertTrue(expired.extend(now).expiryNotified)
        val capped = timer(180 * FocusSession.MINUTE_MS)
        assertEquals(capped, capped.extend(now))
    }

    @Test
    fun `same boot serialization restore keeps running across process death`() {
        val session = timer().pause(70_000).resume(100_000)
        val persisted = Json.decodeFromString<FocusSession>(Json.encodeToString(session))
        val restored = persisted.restore(7, 200_000)
        assertEquals(session, restored)
        assertEquals(160_000L, restored.elapsedAt(200_000))
    }

    @Test
    fun `reboot restores paused using only saved accumulation even if uptime is larger`() {
        val saved = timer().pause(70_000).resume(100_000)
        val restored = saved.restore(8, 900_000)
        assertFalse(restored.running)
        assertTrue(restored.rebootPaused)
        assertEquals(60_000L, restored.elapsedAt(1_000_000))
        assertFalse(restored.accepts(saved.id, saved.revision))
        assertFalse(timer().restore(-1, 100_000).running)
    }

    @Test
    fun `stale revisions and previous sessions are rejected`() {
        val current = timer().pause(20_000)
        assertTrue(current.accepts("session-a", 1))
        assertFalse(current.accepts("session-a", 0))
        assertFalse(current.accepts("session-b", 1))
        val expired = current.acknowledgeExpiry(20_000)
        assertFalse(expired.accepts(current.id, current.revision))
    }

    @Test
    fun `occurrence guard rejects removed completed and rescheduled tasks`() {
        val task = ScheduleDto(id = "task-a", due = "2026-12-01", start = "09:00")
        val occurrence = FocusOccurrence(task.id, task.due, task.start)
        assertTrue(occurrence.matches(task.copy(title = "Renamed")))
        assertFalse(occurrence.matches(null))
        assertFalse(occurrence.matches(task.copy(del = true)))
        assertFalse(occurrence.matches(task.copy(done = true)))
        assertFalse(occurrence.matches(task.copy(due = "2026-12-02")))
        assertFalse(occurrence.matches(task.copy(start = "10:00")))
    }

    @Test
    fun `display uses remaining ceiling and overtime floor with hours`() {
        val countdown = timer(5 * FocusSession.MINUTE_MS)
        assertEquals("00:01", FocusUiState(countdown, 299_001).clockText)
        assertEquals("00:00", FocusUiState(countdown, 300_000).clockText)
        assertEquals("01:00", FocusUiState(countdown, 360_000).clockText)
        assertEquals("1:01:01", FocusUiState(timer(null), 3_661_000).clockText)
    }

    @Test
    fun `ui state labels and progress match desktop focus semantics`() {
        val auto = timer(20 * FocusSession.MINUTE_MS).copy(
            task = FocusOccurrence("t1", "2026-12-02", "08:00"),
            autoFollow = true,
            title = "高数课",
            scheduleTimeRange = "08:00 – 08:20",
        )
        val runningUi = FocusUiState(auto, 10 * FocusSession.MINUTE_MS)
        assertEquals("自动跟随日程", runningUi.modeLabel)
        assertEquals("08:00 – 08:20", runningUi.subStatusText)
        assertEquals(0.5f, runningUi.progress, 0.001f)
        assertFalse(runningUi.isFreeMode)

        val overtimeUi = FocusUiState(auto, 22 * FocusSession.MINUTE_MS)
        assertEquals("日程已到时", overtimeUi.modeLabel)
        assertEquals("已超时 02:00", overtimeUi.subStatusText)
        assertEquals(1f, overtimeUi.progress, 0.001f)

        val free = timer(null).withTitle("")
        assertEquals("自由专注", free.title)
        val freeUi = FocusUiState(free, 30_000)
        assertTrue(freeUi.isFreeMode)
        assertEquals("自由专注 · 正计时", freeUi.modeLabel)
    }
}
