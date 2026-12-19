package com.daynew.app.ui.main

import com.daynew.app.data.DayNewRepository
import com.daynew.app.data.LaneKind
import com.daynew.sync.RepeatRules
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.resetMain
import kotlinx.coroutines.test.setMain
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.time.LocalDateTime

@OptIn(ExperimentalCoroutinesApi::class)
class MainScreenViewModelTest {

    @get:Rule
    val tempFolder = TemporaryFolder()

    private val testDispatcher = StandardTestDispatcher()
    private val fixedNow = LocalDateTime.of(2026, 11, 27, 15, 0) // 周五

    @Before
    fun setup() {
        Dispatchers.setMain(testDispatcher)
    }

    @After
    fun tearDown() {
        Dispatchers.resetMain()
    }

    @Test
    fun seedsDemoDataOnFirstStartAndMovesAcrossLanesUpdatingDue() {
        val dir = tempFolder.newFolder("vm-move")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })

        val state0 = vm.uiState.value
        assertEquals(LaneKind.TODAY, state0.selectedLane)
        assertEquals(3, state0.lanes[LaneKind.TODAY]?.size)
        assertEquals(1, state0.lanes[LaneKind.OVERDUE]?.size)

        // 把「逾期」第一张卡片拖到「今天」第 0 个位置
        val overdueCard = state0.lanes[LaneKind.OVERDUE]!!.first()
        vm.moveSchedule(overdueCard.id, LaneKind.TODAY, 0)
        testDispatcher.scheduler.advanceUntilIdle()

        val afterMove = repo.currentStore().schedules.first { it.id == overdueCard.id }
        assertEquals("2026-11-27", afterMove.due)
        assertTrue((afterMove.fieldHlcs?.get("due") ?: "").isNotEmpty())
        assertEquals(4, repo.currentStore().schedules.count { !it.del && com.daynew.app.data.LaneRules.laneFor(it, fixedNow) == LaneKind.TODAY })
        assertEquals(LaneKind.TODAY, vm.uiState.value.selectedLane)
        assertEquals("已移到「今天」", vm.uiState.value.toast?.message)
    }

    @Test
    fun reorderInsideSameLane_preservesDueAndUpdatesOrder() {
        val dir = tempFolder.newFolder("vm-reorder")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })

        val todayCards = vm.uiState.value.lanes[LaneKind.TODAY]!!
        val first = todayCards[0]
        val second = todayCards[1]
        val originalDue = first.dto.due

        vm.moveSchedule(first.id, LaneKind.TODAY, 1)
        testDispatcher.scheduler.advanceUntilIdle()

        val reordered = repo.currentStore().schedules
            .filter { it.id == first.id || it.id == second.id }
            .associateBy { it.id }

        assertEquals(originalDue, reordered.getValue(first.id).due)
        assertTrue(reordered.getValue(second.id).order < reordered.getValue(first.id).order)
    }

    @Test
    fun toggleDone_writesCompletionLogAndAdvancesRepeatingTask() {
        val dir = tempFolder.newFolder("vm-done")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })

        // 1. 勾选重复任务（sch_toda02 是每日重复）
        val repeatCard = vm.uiState.value.lanes[LaneKind.TODAY]!!
            .first { RepeatRules.hasRepeat(it.dto.repeat) }
        vm.toggleDone(repeatCard.id)

        val updatedRepeat = repo.currentStore().schedules.first { it.id == repeatCard.id }
        assertFalse(updatedRepeat.done)
        assertEquals("2026-11-28", updatedRepeat.due)

        // 2. 勾选普通任务
        val normalCard = vm.uiState.value.lanes[LaneKind.TODAY]!!
            .first { !RepeatRules.hasRepeat(it.dto.repeat) }
        vm.toggleDone(normalCard.id)

        val updatedNormal = repo.currentStore().schedules.first { it.id == normalCard.id }
        assertTrue(updatedNormal.done)

        val logs = repo.readCompletions()
        assertEquals(2, logs.size)
        assertEquals(repeatCard.id, logs[0].id)
        assertTrue(logs[0].done)
        assertEquals(normalCard.id, logs[1].id)
        assertTrue(logs[1].done)
    }

    @Test
    fun createAndSoftDeleteSchedule_persistsTombstoneAndFlushes() {
        val dir = tempFolder.newFolder("vm-crud")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })

        vm.openCreateSheet(LaneKind.TOMORROW)
        vm.updateEditingDraft { it.copy(title = "安卓 A1 真机测试", startText = "09:30", endText = "10:30") }
        vm.saveEditor()

        val created = repo.currentStore().schedules.first { it.title == "安卓 A1 真机测试" }
        assertEquals("2026-11-28", created.due)
        assertEquals("09:30", created.start)
        assertEquals("10:30", created.end)
        assertFalse(created.del)

        vm.openEditSheet(created.id)
        vm.deleteEditing()
        repo.flush()

        val deleted = repo.currentStore().schedules.first { it.id == created.id }
        assertTrue(deleted.del)
        assertNotEquals(created.hlc, deleted.hlc)
    }

    @Test
    fun draftAndNavigationReuseProjectionUntilDataOrClockChanges() {
        var now = fixedNow
        val repo = DayNewRepository(tempFolder.newFolder("projection"), nowProvider = { now })
        val vm = MainScreenViewModel(repo, nowProvider = { now })
        val initial = vm.uiState.value
        vm.selectTimelineDate(now.toLocalDate().plusDays(1))
        vm.openCreateSheet(LaneKind.TODAY)
        vm.updateEditingDraft { it.copy(title = "缓存验证") }
        testDispatcher.scheduler.advanceUntilIdle()
        val editing = vm.uiState.value
        assertEquals("缓存验证", editing.editingDraft?.title)
        assertTrue(initial.lanes === editing.lanes)
        assertTrue(initial.timelineByDate === editing.timelineByDate)
        assertEquals(initial.timelineByDate[editing.selectedTimelineDate]?.blocks.orEmpty(), editing.timelineBlocks)
        vm.saveEditor()
        testDispatcher.scheduler.advanceUntilIdle()
        val saved = vm.uiState.value
        assertTrue(saved.lanes.getValue(LaneKind.TODAY).any { it.dto.title == "缓存验证" })
        for (goal in saved.goalProgressList) {
            val expected = repo.currentStore().schedules.filter { s ->
                !s.del && (s.goalId == goal.goal.id || s.goalRefs.any { it.goalId == goal.goal.id })
            }
            assertEquals(expected.size, goal.totalCount)
            assertEquals(expected.map { it.id }.toSet(), goal.schedules.map { it.id }.toSet())
        }
        now = now.plusDays(1)
        vm.selectPage(AppPage.TIMELINE)
        testDispatcher.scheduler.advanceUntilIdle()
        assertTrue(vm.uiState.value.lanes.getValue(LaneKind.OVERDUE).any { it.dto.title == "缓存验证" })
    }

    @Test
    fun navigationPagesAndTagSections_updateUiStateCorrectly() {
        val dir = tempFolder.newFolder("vm-nav")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })

        assertEquals(AppPage.OVERVIEW, vm.uiState.value.selectedPage)
        assertEquals(BottomTab.OVERVIEW, vm.uiState.value.selectedBottomTab)

        vm.selectTab(BottomTab.FOCUS)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(AppPage.FOCUS, vm.uiState.value.selectedPage)
        assertEquals(BottomTab.FOCUS, vm.uiState.value.selectedBottomTab)

        vm.selectTab(BottomTab.EISENHOWER)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(AppPage.EISENHOWER, vm.uiState.value.selectedPage)
        assertEquals(BottomTab.EISENHOWER, vm.uiState.value.selectedBottomTab)

        vm.selectTab(BottomTab.DEADLINES)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(AppPage.DEADLINES, vm.uiState.value.selectedPage)
        assertEquals(BottomTab.DEADLINES, vm.uiState.value.selectedBottomTab)

        vm.selectPage(AppPage.GOALS)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(AppPage.GOALS, vm.uiState.value.selectedPage)
        assertEquals(null, vm.uiState.value.selectedBottomTab)

        vm.selectPage(AppPage.TAGS)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(AppPage.TAGS, vm.uiState.value.selectedPage)
        assertEquals(null, vm.uiState.value.selectedBottomTab)

        vm.selectTagSection(TagPageSection.PERSONS)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(TagPageSection.PERSONS, vm.uiState.value.selectedTagSection)

        vm.openCreatePersonSheet()
        vm.updatePersonDraft { it.copy(name = "测试联系人") }
        vm.savePersonEditor()
        testDispatcher.scheduler.advanceUntilIdle()
        assertTrue(vm.uiState.value.personGroups.any { it.person.name == "测试联系人" })

        vm.selectTagSection(TagPageSection.LOCATIONS)
        vm.openCreateLocationSheet()
        vm.updateLocationDraft { it.copy(name = "测试地点") }
        vm.saveLocationEditor()
        testDispatcher.scheduler.advanceUntilIdle()
        assertTrue(vm.uiState.value.locationGroups.any { it.location.name == "测试地点" })
    }

    @Test
    fun eisenhowerBoard_hidesCompletedAndDefaultsToNextThreeDays() {
        val dir = tempFolder.newFolder("vm-eisenhower")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val today = fixedNow.toLocalDate()

        repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "今天未完成",
                hasDueDate = true,
                useExactDate = true,
                dueDate = today,
                urgent = true,
                important = true,
            ),
            now = fixedNow,
        )
        repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "后天未完成",
                hasDueDate = true,
                useExactDate = true,
                dueDate = today.plusDays(2),
                urgent = false,
                important = true,
            ),
            now = fixedNow,
        )
        repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "四天后未完成",
                hasDueDate = true,
                useExactDate = true,
                dueDate = today.plusDays(3),
                urgent = true,
                important = false,
            ),
            now = fixedNow,
        )
        val completed = repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "今天已完成",
                hasDueDate = true,
                useExactDate = true,
                dueDate = today,
                urgent = true,
                important = true,
            ),
            now = fixedNow,
        )
        repo.toggleDone(completed.id, fixedNow)

        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })
        testDispatcher.scheduler.advanceUntilIdle()

        val defaultTitles = vm.uiState.value.eisenhowerBuckets.flatMap { it.schedules }.map { it.dto.title }
        assertTrue(vm.uiState.value.eisenhowerNextThreeDaysOnly)
        assertTrue("今天未完成" in defaultTitles)
        assertTrue("后天未完成" in defaultTitles)
        assertFalse("四天后未完成" in defaultTitles)
        assertFalse("今天已完成" in defaultTitles)
        // 超过 3 天或逾期的默认也不出现
        assertTrue(
            vm.uiState.value.eisenhowerBuckets.flatMap { it.schedules }.all { card ->
                val d = com.daynew.sync.DeadlineRules.parseDue(card.dto.due).date
                !card.dto.done && d != null && !d.isBefore(today) && !d.isAfter(today.plusDays(2))
            }
        )

        vm.setEisenhowerNextThreeDaysOnly(false)
        testDispatcher.scheduler.advanceUntilIdle()
        val allPendingTitles = vm.uiState.value.eisenhowerBuckets.flatMap { it.schedules }.map { it.dto.title }
        assertTrue("四天后未完成" in allPendingTitles)
        assertFalse("今天已完成" in allPendingTitles)
    }

    @Test
    fun overviewLane_sortsTimedSchedulesAscendingBeforeUntimedAndCompletedLast() {
        val dir = tempFolder.newFolder("vm-overview-sort")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val today = fixedNow.toLocalDate()

        val doneTimed = repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "已完成早会",
                hasDueDate = true,
                useExactDate = true,
                dueDate = today,
                startText = "08:00",
                endText = "09:00",
            ),
            now = fixedNow,
        )
        repo.toggleDone(doneTimed.id, fixedNow)

        repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "下午评审",
                hasDueDate = true,
                useExactDate = true,
                dueDate = today,
                startText = "16:30",
                endText = "17:30",
            ),
            now = fixedNow,
        )
        repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "上午联调",
                hasDueDate = true,
                useExactDate = true,
                dueDate = today,
                startText = "09:30",
                endText = "10:30",
            ),
            now = fixedNow,
        )

        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })
        testDispatcher.scheduler.advanceUntilIdle()

        val titles = vm.uiState.value.lanes[LaneKind.TODAY].orEmpty().map { it.dto.title }
        val morningIdx = titles.indexOf("上午联调")
        val seedTimedIdx = titles.indexOf("走查竖屏五档位拖拽与开缝手势") // 14:00
        val afternoonIdx = titles.indexOf("下午评审")
        val untimedIdx = titles.indexOf("阅读 Jetpack Compose 手势与合成优化章节")
        val doneIdx = titles.indexOf("已完成早会")

        assertTrue(morningIdx in 0 until seedTimedIdx)
        assertTrue(seedTimedIdx < afternoonIdx)
        assertTrue(afternoonIdx < untimedIdx)
        assertTrue(untimedIdx < doneIdx)
    }

    @Test
    fun failedSchedule_exitsOverdueDoesNotAdvanceRepeatAndRestoresViaToggleDone() {
        val dir = tempFolder.newFolder("vm-failed")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val today = fixedNow.toLocalDate()
        val yesterday = today.minusDays(1)

        val overdueRepeat = repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "昨日逾期重复",
                hasDueDate = true,
                useExactDate = true,
                dueDate = yesterday,
                repeat = "daily",
            ),
            now = fixedNow,
        )
        val todayTimed = repo.upsertSchedule(
            com.daynew.app.data.ScheduleDraft(
                title = "今日待专注",
                hasDueDate = true,
                useExactDate = true,
                dueDate = today,
                startText = "16:00",
                endText = "17:00",
            ),
            now = fixedNow,
        )

        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })
        testDispatcher.scheduler.advanceUntilIdle()

        assertTrue(vm.uiState.value.focusCandidateCards.any { it.id == todayTimed.id })

        // 1. 昨日逾期重复日程标为失败：退出逾期，不推进 due
        vm.setScheduleFailed(overdueRepeat.id, true)
        testDispatcher.scheduler.advanceUntilIdle()

        val afterFail = repo.currentStore().schedules.first { it.id == overdueRepeat.id }
        assertTrue(afterFail.failed)
        assertFalse(afterFail.done)
        assertEquals(yesterday.toString(), afterFail.due)
        assertFalse(vm.uiState.value.lanes[LaneKind.OVERDUE].orEmpty().any { it.id == overdueRepeat.id })

        // 2. 点击失败卡片复选框（toggleDone）直接恢复待办并回到逾期
        vm.toggleDone(overdueRepeat.id)
        testDispatcher.scheduler.advanceUntilIdle()

        val afterRestore = repo.currentStore().schedules.first { it.id == overdueRepeat.id }
        assertFalse(afterRestore.failed)
        assertFalse(afterRestore.done)
        assertTrue(vm.uiState.value.lanes[LaneKind.OVERDUE].orEmpty().any { it.id == overdueRepeat.id })

        // 3. 已完成日程标为失败：清除 done 并追加 done=false 冲抵日志，同时退出专注候选
        vm.toggleDone(todayTimed.id)
        assertTrue(repo.currentStore().schedules.first { it.id == todayTimed.id }.done)

        vm.setScheduleFailed(todayTimed.id, true)
        testDispatcher.scheduler.advanceUntilIdle()

        val failedTimed = repo.currentStore().schedules.first { it.id == todayTimed.id }
        assertTrue(failedTimed.failed)
        assertFalse(failedTimed.done)
        assertFalse(vm.uiState.value.focusCandidateCards.any { it.id == todayTimed.id })
        assertFalse(vm.uiState.value.focusTasks.any { it.id == todayTimed.id })
        val logsForTimed = repo.readCompletions().filter { it.id == todayTimed.id }
        assertEquals(2, logsForTimed.size)
        assertTrue(logsForTimed[0].done)
        assertFalse(logsForTimed[1].done)
    }
}
