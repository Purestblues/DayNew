package com.daynew.app.focus

import com.daynew.app.data.DayNewRepository
import com.daynew.app.data.LocalStoreFile
import com.daynew.sync.RepeatRules
import com.daynew.sync.ScheduleDto
import com.daynew.sync.StoreDto
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.time.LocalDateTime

class FocusCompletionTest {
    @get:Rule val temporaryFolder = TemporaryFolder()
    private val now = LocalDateTime.of(2026, 12, 1, 10, 0)
    private val task = ScheduleDto(id = "focus-task", title = "Focus task", due = "2026-12-01", start = "09:00")

    private fun repository(schedule: ScheduleDto, scope: CoroutineScope): DayNewRepository {
        val directory = temporaryFolder.newFolder()
        LocalStoreFile(directory).writeAtomic(StoreDto(schedules = listOf(schedule)))
        return DayNewRepository(directory, nowProvider = { now }, scope = scope)
    }

    @Test
    fun `repeating occurrence completes and advances exactly once on replay`() = runTest {
        val repo = repository(task.copy(repeat = RepeatRules.DAILY), backgroundScope)
        assertNotNull(repo.completeFocusOccurrence(task.id, task.due, task.start))
        assertNull(repo.completeFocusOccurrence(task.id, task.due, task.start))
        val next = repo.getScheduleById(task.id)!!
        assertEquals("2026-12-02", next.due)
        assertFalse(next.done)
        assertTrue(next.fieldHlcs.orEmpty().containsKey("due"))
        assertEquals(1, repo.readCompletions().size)
        assertTrue(repo.readCompletions().single().done)
        assertEquals("2026-12-01", repo.readCompletions().single().forDate)
        repo.flush()
    }

    @Test
    fun `completed task is never toggled back to pending`() = runTest {
        val repo = repository(task, backgroundScope)
        assertNotNull(repo.completeFocusOccurrence(task.id, task.due, task.start))
        assertNull(repo.completeFocusOccurrence(task.id, task.due, task.start))
        assertTrue(repo.getScheduleById(task.id)!!.done)
        assertEquals(1, repo.readCompletions().size)
        repo.flush()
    }

    @Test
    fun `changed date start and deleted occurrence are not completed`() = runTest {
        for (changed in listOf(
            task.copy(due = "2026-12-02"),
            task.copy(start = "10:00"),
            task.copy(del = true),
        )) {
            val repo = repository(changed, backgroundScope)
            assertNull(repo.completeFocusOccurrence(task.id, task.due, task.start))
            assertTrue(repo.readCompletions().isEmpty())
        }
    }

    @Test
    fun `free focus never has an occurrence to complete`() {
        val free = FocusSession(id = "free", anchorElapsedMs = 0, bootCount = 1)
        assertNull(free.task)
        assertNull(free.durationMs)
    }
}
