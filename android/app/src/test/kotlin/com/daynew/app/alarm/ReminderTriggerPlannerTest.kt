package com.daynew.app.alarm

import com.daynew.sync.ScheduleDto
import com.daynew.sync.StoreDto
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.LocalDateTime

class ReminderTriggerPlannerTest {
    @Test
    fun `plans pre7d and date-only deadlines within horizon`() {
        val now = LocalDateTime.of(2026, 12, 25, 8, 0)
        val store = StoreDto(
            schedules = listOf(
                ScheduleDto(
                    id = "s_date_only",
                    title = "提交年报",
                    due = "2027-01-01",
                    remind = "pre7d,pre3d,pre1d,end",
                ),
                ScheduleDto(
                    id = "s_done",
                    title = "已完成任务",
                    due = "2026-12-25",
                    start = "10:00",
                    end = "11:00",
                    remind = "pre15,start",
                    done = true,
                ),
            ),
        )

        val planned = ReminderTriggerPlanner.planUpcoming(store, now)
        assertEquals(4, planned.size)
        assertTrue(planned.all { it.scheduleId == "s_date_only" })
        assertEquals(LocalDateTime.of(2026, 12, 25, 9, 0), planned[0].triggerAt)
        assertEquals("pre7d", planned[0].node)
        assertEquals("2027-01-01", planned[0].expectedDue)
        assertEquals("pre7d,pre3d,pre1d,end", planned[0].expectedRemind)
    }
}
