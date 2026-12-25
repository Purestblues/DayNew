package com.daynew.app.widget

import com.daynew.sync.GoalDto
import com.daynew.sync.GoalNodeDto
import com.daynew.sync.ScheduleDto
import com.daynew.sync.StoreDto
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime

class TodayWidgetProjectionTest {
    private val now = LocalDateTime.of(2026, 12, 24, 14, 0)
    private val today = LocalDate.of(2026, 12, 24)

    @Test
    fun `left pane pins overdue items first then timed today items then untimed`() {
        val store = StoreDto(
            schedules = listOf(
                ScheduleDto(id = "today_untimed", title = "今日无时段", due = "2026-12-24", order = 1),
                ScheduleDto(id = "today_timed", title = "今日15点", due = "2026-12-24", start = "15:00", end = "16:00", order = 2),
                ScheduleDto(id = "overdue", title = "昨日逾期", due = "2026-12-23", order = 5),
                ScheduleDto(id = "done_today", title = "已完成", due = "2026-12-24", done = true, order = 0),
                ScheduleDto(id = "tomorrow", title = "明日事项", due = "2026-12-25", order = 0),
            ),
        )

        val projection = TodayWidgetProjector.project(store, now)
        assertEquals(1, projection.overdueCount)
        assertEquals(3, projection.totalTodayPending)
        assertEquals(
            listOf("overdue", "today_timed", "today_untimed"),
            projection.leftItems.map { it.dto.id },
        )
        assertTrue(projection.leftItems[0].isOverdue)
        assertFalse(projection.leftItems[1].isOverdue)
    }

    @Test
    fun `right pane mixes schedule goal and node deadlines with exact date time labels`() {
        val store = StoreDto(
            schedules = listOf(
                ScheduleDto(id = "s_overdue", title = "逾期日程", due = "2026-12-23 18:00"),
                ScheduleDto(id = "s_today_ddl", title = "今晚提交", due = "2026-12-24 20:30"),
                ScheduleDto(id = "s_timed_only", title = "普通时段日程", due = "2026-12-24", start = "16:00", end = "17:00"),
                ScheduleDto(id = "s_done_ddl", title = "已完成DDL", due = "2026-12-24 19:00", done = true),
            ),
            goals = listOf(
                GoalDto(
                    id = "g1",
                    title = "年度目标",
                    due = "2026-12-25",
                    nodes = listOf(
                        GoalNodeDto(id = "n1", title = "子目标上午", due = "2026-12-24 10:00"),
                        GoalNodeDto(id = "n2", title = "已完成子目标", due = "2026-12-24 09:00", isCompleted = true),
                    ),
                ),
            ),
        )

        val projection = TodayWidgetProjector.project(store, now)
        assertEquals(4, projection.totalDeadlinePending)
        assertEquals(
            listOf("s:s_overdue", "n:g1:n1", "s:s_today_ddl", "g:g1"),
            projection.rightDeadlines.map { it.key },
        )
        assertEquals("逾期 12-23 18:00", projection.rightDeadlines[0].dueLabel)
        assertTrue(projection.rightDeadlines[0].isOverdue)
        assertEquals("逾期 10:00", projection.rightDeadlines[1].dueLabel)
        assertTrue(projection.rightDeadlines[1].isOverdue)
        assertEquals("今天 20:30", projection.rightDeadlines[2].dueLabel)
        assertFalse(projection.rightDeadlines[2].isOverdue)
        assertEquals("明天", projection.rightDeadlines[3].dueLabel)
    }

    @Test
    fun `formatDeadlineLabel includes year for non current year`() {
        val label = TodayWidgetProjector.formatDeadlineLabel(
            date = LocalDate.of(2027, 1, 5),
            time = LocalTime.of(9, 15),
            today = today,
            isOverdue = false,
        )
        assertEquals("2027-01-05 09:15", label)
    }
}
