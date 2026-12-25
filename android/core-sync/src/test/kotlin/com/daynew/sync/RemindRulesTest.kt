package com.daynew.sync

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime

class RemindRulesTest {
    @Test
    fun `normalizes and orders long lead times with short nodes`() {
        assertEquals(
            "pre7d,pre3d,pre1d,pre5,end",
            RemindRules.normalize("end, pre5, pre1d, pre7d, unknown, pre3d"),
        )
        assertEquals("pre7d,pre1d,end", RemindRules.toggleNode("pre1d,end", RemindRules.PRE7D))
    }

    @Test
    fun `date-only deadline triggers at 09-00 and filters short nodes`() {
        val triggers = RemindRules.getScheduledTriggers(
            remind = "pre7d,pre3d,pre1d,pre15,pre5,start,end",
            dueDate = LocalDate.of(2026, 12, 30),
            startTime = null,
            endTime = null,
            dueTime = null,
            taskTitle = "年终汇报",
        )
        assertEquals(4, triggers.size)
        assertEquals(LocalDateTime.of(2026, 12, 23, 9, 0), triggers[0].triggerAt)
        assertEquals(LocalDateTime.of(2026, 12, 27, 9, 0), triggers[1].triggerAt)
        assertEquals(LocalDateTime.of(2026, 12, 29, 9, 0), triggers[2].triggerAt)
        assertEquals(LocalDateTime.of(2026, 12, 30, 9, 0), triggers[3].triggerAt)
        assertTrue(triggers[3].isEnd)
        assertEquals("提前1周 · 提前3天 · 提前1天 · 截止日09:00", RemindRules.formatLabel("pre7d,pre3d,pre1d,pre15,end", isDateOnly = true))
    }

    @Test
    fun `pre15 before midnight lands on previous day`() {
        val triggers = RemindRules.getScheduledTriggers(
            remind = "pre15,pre5,start",
            dueDate = LocalDate.of(2026, 12, 25),
            startTime = LocalTime.of(0, 5),
            endTime = LocalTime.of(0, 35),
            dueTime = null,
            taskTitle = "凌晨部署",
        )
        assertEquals(LocalDateTime.of(2026, 12, 24, 23, 50), triggers[0].triggerAt)
        assertEquals(LocalDateTime.of(2026, 12, 25, 0, 0), triggers[1].triggerAt)
        assertEquals(LocalDateTime.of(2026, 12, 25, 0, 5), triggers[2].triggerAt)
    }
}
