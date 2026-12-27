package com.daynew.app.ui.main

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import com.daynew.app.alarm.ReminderAlarmScheduler
import com.daynew.app.data.BackupExportOptions
import com.daynew.app.data.DataTransferService
import com.daynew.app.data.DayNewRepository
import com.daynew.app.data.DuplicateEntityNameException
import com.daynew.app.data.GoalDraft
import com.daynew.app.data.ImportInspectOutcome
import com.daynew.app.data.ImportPackagePreview
import com.daynew.app.data.LaneKind
import com.daynew.app.data.LaneRules
import com.daynew.app.data.LocationDraft
import com.daynew.app.data.PendingEncryptedImport
import com.daynew.app.data.PersonDraft
import com.daynew.app.data.ScheduleDraft
import com.daynew.app.data.TagDraft
import com.daynew.app.data.TimelineBlockInput
import com.daynew.app.data.UiPreferencesStore
import com.daynew.app.data.computeTimelineOverlapLayout
import com.daynew.app.focus.FocusAction
import com.daynew.app.focus.FocusController
import com.daynew.app.focus.FocusSession
import com.daynew.app.focus.FocusSpanSplitter
import com.daynew.app.focus.FocusUiState
import com.daynew.app.sync.SyncCoordinator
import com.daynew.app.sync.SyncExecutionResult
import com.daynew.app.sync.SyncPreferencesStore
import com.daynew.app.sync.SyncStatusUi
import com.daynew.app.ui.theme.AppThemePack
import com.daynew.sync.DeadlineRules
import com.daynew.sync.GoalDto
import com.daynew.sync.LocationDto
import com.daynew.sync.ParsedDue
import com.daynew.sync.PersonDto
import com.daynew.sync.RemindRules
import com.daynew.sync.RepeatRules
import com.daynew.sync.ScheduleDto
import com.daynew.sync.StoreDto
import com.daynew.sync.TagDto
import com.daynew.sync.isEnded
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.InputStream
import java.io.OutputStream
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.ZoneId
import java.time.format.TextStyle as JavaTextStyle
import java.util.Locale

enum class AppPage(val title: String) {
    OVERVIEW("概览"),
    TIMELINE("视图"),
    EISENHOWER("艾森豪威尔看板"),
    GOALS("目标"),
    DEADLINES("截止日期"),
    FUTURE("未来事项"),
    TAGS("标签"),
    FOCUS("专注"),
    SETTINGS("设置"),
}

enum class BottomTab(val title: String, val page: AppPage) {
    OVERVIEW("概览", AppPage.OVERVIEW),
    TIMELINE("视图", AppPage.TIMELINE),
    FOCUS("专注", AppPage.FOCUS),
    EISENHOWER("四象限", AppPage.EISENHOWER),
    DEADLINES("截止日期", AppPage.DEADLINES),
}

enum class TagPageSection(val title: String) {
    TAGS("标签"),
    PERSONS("人物"),
    LOCATIONS("地点"),
}

enum class EisenhowerKind(val title: String, val subtitle: String) {
    URGENT_IMPORTANT("紧急且重要", "优先立即处理"),
    IMPORTANT_ONLY("重要不紧急", "规划推进安排"),
    URGENT_ONLY("紧急不重要", "尽快收尾或委派"),
    UNMARKED("未标记", "常规待整理事项"),
}

data class TagChipUi(
    val id: String,
    val name: String,
    val colorHex: String,
)

data class ScheduleCardUi(
    val id: String,
    val dto: ScheduleDto,
    val lane: LaneKind?,
    val goalTitle: String?,
    val goalColorHex: String?,
    val tags: List<TagChipUi>,
    val personNames: List<String> = emptyList(),
    val locationNames: List<String> = emptyList(),
    val timeLabel: String?,
    val dueDateLabel: String?,
    val repeatLabel: String?,
    val remindLabel: String?,
    val isOverdue: Boolean,
) {
    internal val startMinutes = DeadlineRules.tryParseClock(dto.start)?.let { it.hour * 60 + it.minute }
}

data class GoalProgressUi(
    val goal: GoalDto,
    val totalCount: Int,
    val doneCount: Int,
    val schedules: List<ScheduleCardUi> = emptyList(),
)

data class TimelineBlockUi(
    val card: ScheduleCardUi,
    val startMinutes: Int,
    val endMinutes: Int,
    val columnIndex: Int,
    val columnCount: Int,
)

enum class TimelineDeadlineSourceKind { SCHEDULE, GOAL, GOAL_NODE }

data class TimelineDeadlineItemUi(
    val id: String,
    val title: String,
    val sourceKind: TimelineDeadlineSourceKind,
    val goalId: String? = null,
    val dueDate: LocalDate,
    val dueTime: java.time.LocalTime? = null,
    val isCompleted: Boolean = false,
    val isOverdue: Boolean = false,
    val accentHex: String = "#BF616A",
) {
    val timeLabel: String
        get() = dueTime?.let { "%02d:%02d".format(it.hour, it.minute) } ?: "全天 00:01"

    val kindLabel: String
        get() = when (sourceKind) {
            TimelineDeadlineSourceKind.GOAL -> "目标"
            TimelineDeadlineSourceKind.GOAL_NODE -> "子目标"
            TimelineDeadlineSourceKind.SCHEDULE -> "日程"
        }
}

data class TimelineDeadlineMarkerUi(
    val minutesFromMidnight: Int,
    val items: List<TimelineDeadlineItemUi>,
) {
    val allCompleted: Boolean get() = items.all { it.isCompleted }
    val hasMultiple: Boolean get() = items.size > 1
    val badgeText: String
        get() = if (items.size > 1) {
            "DDL ×${items.size}"
        } else {
            val t = items.first().title.trim()
            "DDL ${if (t.length > 6) t.take(6) + "…" else t}"
        }
}

data class DayTimelineUi(
    val blocks: List<TimelineBlockUi> = emptyList(),
    val allDaySchedules: List<ScheduleCardUi> = emptyList(),
    val deadlineMarkers: List<TimelineDeadlineMarkerUi> = emptyList(),
)

data class DeadlineGoalItemUi(
    val goalId: String,
    val title: String,
    val subtitle: String?,
    val colorHex: String,
    val dueDate: LocalDate,
    val dueTime: java.time.LocalTime? = null,
)

data class DeadlineDayGroupUi(
    val date: LocalDate,
    val dateLabel: String,
    val isToday: Boolean,
    val isOverdue: Boolean,
    val schedules: List<ScheduleCardUi>,
    val goals: List<DeadlineGoalItemUi>,
)

data class EisenhowerBucketUi(
    val kind: EisenhowerKind,
    val title: String,
    val subtitle: String,
    val schedules: List<ScheduleCardUi>,
)

data class TagGroupUi(
    val tag: TagDto,
    val schedules: List<ScheduleCardUi>,
)

data class PersonGroupUi(
    val person: PersonDto,
    val schedules: List<ScheduleCardUi>,
)

data class LocationGroupUi(
    val location: LocationDto,
    val schedules: List<ScheduleCardUi>,
)

data class ToastNotice(
    val id: Long,
    val message: String,
)

data class DayNewUiState(
    val selectedPage: AppPage = AppPage.OVERVIEW,
    val selectedTagSection: TagPageSection = TagPageSection.TAGS,
    val selectedLane: LaneKind = LaneKind.TODAY,
    val selectedTimelineDate: LocalDate = LocalDate.now(),
    val lanes: Map<LaneKind, List<ScheduleCardUi>> = LaneKind.entries.associateWith { emptyList() },
    val lanePendingCounts: Map<LaneKind, Int> = LaneKind.entries.associateWith { 0 },
    val timelineByDate: Map<LocalDate, DayTimelineUi> = emptyMap(),
    val timelineBlocks: List<TimelineBlockUi> = emptyList(),
    val timelineAllDaySchedules: List<ScheduleCardUi> = emptyList(),
    val timelineDatesWithItems: Set<LocalDate> = emptySet(),
    val deadlineGroups: List<DeadlineDayGroupUi> = emptyList(),
    val futureSchedules: List<ScheduleCardUi> = emptyList(),
    val eisenhowerNextThreeDaysOnly: Boolean = true,
    val eisenhowerBuckets: List<EisenhowerBucketUi> = emptyList(),
    val tagGroups: List<TagGroupUi> = emptyList(),
    val personGroups: List<PersonGroupUi> = emptyList(),
    val locationGroups: List<LocationGroupUi> = emptyList(),
    val activeGoals: List<GoalDto> = emptyList(),
    val activeTags: List<TagDto> = emptyList(),
    val activePersons: List<PersonDto> = emptyList(),
    val activeLocations: List<LocationDto> = emptyList(),
    val goalProgressList: List<GoalProgressUi> = emptyList(),
    val editingDraft: ScheduleDraft? = null,
    val editingGoalDraft: GoalDraft? = null,
    val editingTagDraft: TagDraft? = null,
    val editingPersonDraft: PersonDraft? = null,
    val editingLocationDraft: LocationDraft? = null,
    val toast: ToastNotice? = null,
    val isDarkThemeOverride: Boolean? = null,
    val themePack: AppThemePack = AppThemePack.DEFAULT,
    val lastDualThemePack: AppThemePack = AppThemePack.DEFAULT,
    val workHoursEnabled: Boolean = true,
    val workHoursSegments: List<com.daynew.sync.WorkHourSegmentDto> = com.daynew.sync.WorkHoursRules.defaultSegments(),
    val workHoursError: String? = null,
    val focusIntervalWorkMinutes: Int = 45,
    val focusIntervalBreakMinutes: Int = 15,
    val deviceId: String = "",
    val dataDirPath: String = "",
    val completionsCount: Int = 0,
    val totalScheduleCount: Int = 0,
    val syncStatus: SyncStatusUi = SyncStatusUi(),
    val exactAlarmAllowed: Boolean = true,
    val batteryOptimizationIgnored: Boolean = true,
    val scheduledReminderCount: Int = 0,
    val pendingImportPreview: ImportPackagePreview? = null,
    val pendingEncryptedImport: PendingEncryptedImport? = null,
    val focus: FocusUiState = FocusUiState(),
    val focusTasks: List<ScheduleDto> = emptyList(),
    val focusCandidateCards: List<ScheduleCardUi> = emptyList(),
) {
    val selectedBottomTab: BottomTab?
        get() = BottomTab.entries.firstOrNull { it.page == selectedPage }
}

class MainScreenViewModel(
    private val repository: DayNewRepository,
    private val syncCoordinator: SyncCoordinator? = null,
    private val alarmScheduler: ReminderAlarmScheduler? = null,
    private val uiPreferences: UiPreferencesStore? = null,
    private val nowProvider: () -> LocalDateTime = { LocalDateTime.now() },
    private val focusController: FocusController? = null,
    private val syncPreferences: SyncPreferencesStore? = null,
) : ViewModel() {

    private var toastSequence = 0L

    private data class UiControls(
        val page: AppPage = AppPage.OVERVIEW,
        val tagSection: TagPageSection = TagPageSection.TAGS,
        val lane: LaneKind = LaneKind.TODAY,
        val timelineDate: LocalDate,
        val eisenhowerNextThreeDaysOnly: Boolean = true,
        val draft: ScheduleDraft? = null,
        val goalDraft: GoalDraft? = null,
        val tagDraft: TagDraft? = null,
        val personDraft: PersonDraft? = null,
        val locationDraft: LocationDraft? = null,
        val toast: ToastNotice? = null,
        val darkOverride: Boolean? = null,
        val themePack: AppThemePack = AppThemePack.DEFAULT,
        val lastDualThemePack: AppThemePack = AppThemePack.DEFAULT,
        val workHoursEnabled: Boolean = true,
        val workHoursSegments: List<com.daynew.sync.WorkHourSegmentDto> = com.daynew.sync.WorkHoursRules.defaultSegments(),
        val workHoursError: String? = null,
        val focusIntervalWorkMinutes: Int = 45,
        val focusIntervalBreakMinutes: Int = 15,
        val exactAlarmAllowed: Boolean = true,
        val batteryOptimizationIgnored: Boolean = true,
        val scheduledReminderCount: Int = 0,
        val pendingImportPreview: ImportPackagePreview? = null,
        val pendingEncryptedImport: PendingEncryptedImport? = null,
    )

    private val initialThemePack = AppThemePack.fromId(uiPreferences?.getThemePackId())
    private val initialLastDualThemePack = if (initialThemePack.isDual) {
        initialThemePack
    } else {
        AppThemePack.normalizeDual(uiPreferences?.getLastDualThemePackId())
    }

    private val controlsFlow = MutableStateFlow(
        UiControls(
            timelineDate = nowProvider().toLocalDate(),
            toast = repository.loadNotice?.let { ToastNotice(++toastSequence, it) },
            darkOverride = uiPreferences?.getDarkThemeOverride(),
            themePack = initialThemePack,
            lastDualThemePack = initialLastDualThemePack,
            workHoursEnabled = uiPreferences?.isWorkHoursEnabled() ?: true,
            workHoursSegments = uiPreferences?.getWorkHoursSegments() ?: com.daynew.sync.WorkHoursRules.defaultSegments(),
            focusIntervalWorkMinutes = uiPreferences?.getFocusIntervalWorkMinutes() ?: 45,
            focusIntervalBreakMinutes = uiPreferences?.getFocusIntervalBreakMinutes() ?: 15,
            exactAlarmAllowed = alarmScheduler?.canScheduleExactAlarms() ?: true,
            batteryOptimizationIgnored = alarmScheduler?.isIgnoringBatteryOptimizations() ?: true,
            scheduledReminderCount = alarmScheduler?.lastScheduledCount ?: 0,
        )
    )

    private val syncStatusFlow: StateFlow<SyncStatusUi> =
        syncCoordinator?.preferencesStore?.statusFlow ?: MutableStateFlow(SyncStatusUi())

    private var projectedStore: StoreDto? = null
    private var projectedMinute: LocalDateTime? = null
    private lateinit var projection: DayNewUiState

    private val businessState = combine(
        repository.storeFlow,
        repository.completionsCountFlow,
        controlsFlow,
        syncStatusFlow,
    ) { store, completionsCount, controls, syncStatus ->
        buildUiState(store, completionsCount, controls, syncStatus)
    }.stateIn(
        scope = viewModelScope,
        started = SharingStarted.Eagerly,
        initialValue = buildUiState(
            store = repository.currentStore(),
            completionsCount = repository.completionsCountFlow.value,
            controls = controlsFlow.value,
            syncStatus = syncStatusFlow.value,
        ),
    )

    // Timer emissions only copy the derived state; never rebuild timeline layouts every second.
    val uiState: StateFlow<DayNewUiState> = combine(
        businessState,
        focusController?.state ?: MutableStateFlow(FocusUiState()),
    ) { business, focus -> business.copy(focus = focus) }.stateIn(
        scope = viewModelScope,
        started = SharingStarted.Eagerly,
        initialValue = businessState.value.copy(focus = focusController?.state?.value ?: FocusUiState()),
    )

    fun startFocus(taskId: String?, countdown: Boolean, minutes: Int) {
        focusController?.start(taskId, countdown, minutes)
    }

    fun startFreeFocus(title: String) {
        focusController?.startFreeFocus(title)
    }

    fun setFocusIntervalMinutes(workMinutes: Int, breakMinutes: Int) {
        val w = workMinutes.coerceIn(1, 240)
        val b = breakMinutes.coerceIn(1, 240)
        uiPreferences?.setFocusIntervalWorkMinutes(w)
        uiPreferences?.setFocusIntervalBreakMinutes(b)
        controlsFlow.update { it.copy(focusIntervalWorkMinutes = w, focusIntervalBreakMinutes = b) }
    }

    fun startAutoIntervalFocus() {
        val ctrl = controlsFlow.value
        focusController?.startAutoInterval(ctrl.focusIntervalWorkMinutes, ctrl.focusIntervalBreakMinutes)
    }

    fun commitIntervalSummary(entries: List<DayNewRepository.IntervalFocusPersistEntry>) {
        val count = repository.persistAutoIntervalFocusSegments(entries, nowProvider())
        val switchId = focusController?.clearPendingIntervalSummary()
        if (count > 0) showToast("已写入 $count 条专注日程")
        if (!switchId.isNullOrBlank()) {
            focusController?.startTaskFocus(switchId, customMinutes = null, stopwatch = false)
        }
    }

    fun dismissIntervalSummary() {
        val switchId = focusController?.clearPendingIntervalSummary()
        if (!switchId.isNullOrBlank()) {
            focusController?.startTaskFocus(switchId, customMinutes = null, stopwatch = false)
        }
    }

    fun endActiveIntervalFocusFromNotification() {
        val session = focusController?.state?.value?.session ?: return
        if (session.autoInterval) {
            focusController.endAutoInterval(switchToConflictTaskId = null)
        }
    }

    fun startTaskFocus(taskId: String, minutes: Int?, stopwatch: Boolean) {
        focusController?.startTaskFocus(taskId, minutes, stopwatch)
    }

    fun updateFocusTitle(title: String) {
        focusController?.updateFreeTitle(title)
    }

    fun completeFreeFocusToSchedule(session: FocusSession) {
        val endDt = nowProvider()
        val startDt = if (session.startedEpochMs > 0L) {
            Instant.ofEpochMilli(session.startedEpochMs).atZone(ZoneId.systemDefault()).toLocalDateTime()
        } else {
            endDt.minusMinutes(1)
        }
        val segments = FocusSpanSplitter.split(startDt, endDt)
        val first = segments.first()
        val prefillTitle = if (session.title == "自由专注" || session.title == "自由正计时") "" else session.title

        focusController?.act(session.id, session.revision, FocusAction.STOP)
        controlsFlow.update {
            it.copy(
                draft = ScheduleDraft(
                    createTitle = "自由专注转存日程",
                    title = prefillTitle,
                    lane = LaneKind.TODAY,
                    initialLane = LaneKind.TODAY,
                    hasDueDate = true,
                    useExactDate = true,
                    dueDate = first.date,
                    startText = first.startText,
                    endText = first.endText,
                    markDoneOnSave = true,
                    splitSegments = if (segments.size > 1) segments else emptyList(),
                )
            )
        }
    }

    fun endActiveFreeFocusFromNotification() {
        val session = focusController?.state?.value?.session ?: return
        if (!session.autoInterval && session.task == null) {
            completeFreeFocusToSchedule(session)
        }
    }

    fun focusAction(sessionId: String, revision: Long, action: FocusAction) {
        focusController?.act(sessionId, revision, action)
    }

    fun selectPage(page: AppPage) {
        controlsFlow.update { it.copy(page = page) }
    }

    fun selectTab(tab: BottomTab) {
        selectPage(tab.page)
    }

    fun selectTagSection(section: TagPageSection) {
        controlsFlow.update { it.copy(tagSection = section) }
    }

    fun setEisenhowerNextThreeDaysOnly(enabled: Boolean) {
        controlsFlow.update { it.copy(eisenhowerNextThreeDaysOnly = enabled) }
    }

    fun selectLane(lane: LaneKind) {
        controlsFlow.update { it.copy(lane = lane) }
    }

    fun selectTimelineDate(date: LocalDate) {
        controlsFlow.update { it.copy(timelineDate = date) }
    }

    fun moveSchedule(scheduleId: String, targetLane: LaneKind, targetIndex: Int) {
        val outcome = repository.moveSchedule(scheduleId, targetLane, targetIndex, nowProvider())
        if (outcome.crossLane) {
            controlsFlow.update { it.copy(lane = targetLane) }
        }
        outcome.toastMessage?.let(::showToast)
    }

    fun moveScheduleToDate(scheduleId: String, targetDate: LocalDate?) {
        val msg = repository.moveScheduleToDate(scheduleId, targetDate, nowProvider())
        msg?.let(::showToast)
    }

    fun reorderFutureSchedule(scheduleId: String, targetIndex: Int) {
        repository.reorderFutureSchedule(scheduleId, targetIndex)
    }

    fun rescheduleTimelineBlock(scheduleId: String, targetDate: LocalDate, startMinutes: Int) {
        val formatted = repository.rescheduleTimelineBlock(scheduleId, targetDate, startMinutes)
        if (formatted != null) {
            showToast("已调整至 $formatted")
        }
    }

    fun toggleDone(scheduleId: String) {
        val msg = repository.toggleDone(scheduleId, nowProvider())
        msg?.let(::showToast)
    }

    fun setScheduleFailed(scheduleId: String, failed: Boolean) {
        val msg = repository.setFailed(scheduleId, failed, nowProvider())
        msg?.let(::showToast)
    }

    fun openCreateSheet(lane: LaneKind = controlsFlow.value.lane) {
        val date = LaneRules.dueForLane(lane, nowProvider().toLocalDate())
        controlsFlow.update {
            it.copy(
                draft = ScheduleDraft(
                    lane = lane,
                    initialLane = lane,
                    hasDueDate = true,
                    useExactDate = false,
                    dueDate = date,
                    remind = RemindRules.DEFAULT,
                )
            )
        }
    }

    fun openCreateTimelineSheet(date: LocalDate, startHour: Int) {
        val clampedStart = startHour.coerceIn(0, 23)
        val endHour = (clampedStart + 1).coerceAtMost(23)
        val startStr = "%02d:00".format(Locale.ROOT, clampedStart)
        val endStr = if (clampedStart < 23) "%02d:00".format(Locale.ROOT, endHour) else "23:59"
        val previewLane = LaneRules.laneFor(
            ScheduleDto(due = DeadlineRules.formatDue(date, null)),
            nowProvider(),
        ) ?: LaneKind.TODAY
        controlsFlow.update {
            it.copy(
                draft = ScheduleDraft(
                    lane = previewLane,
                    initialLane = previewLane,
                    hasDueDate = true,
                    useExactDate = true,
                    dueDate = date,
                    startText = startStr,
                    endText = endStr,
                    remind = RemindRules.DEFAULT,
                )
            )
        }
    }

    fun openCreateDeadlineSheet() {
        val today = nowProvider().toLocalDate()
        controlsFlow.update {
            it.copy(
                draft = ScheduleDraft(
                    createTitle = "新建截止事项",
                    lane = LaneKind.TODAY,
                    initialLane = LaneKind.TODAY,
                    hasDueDate = true,
                    useExactDate = true,
                    dueDate = today,
                    remind = RemindRules.DEFAULT,
                )
            )
        }
    }

    fun openCreateFutureSheet() {
        controlsFlow.update {
            it.copy(
                draft = ScheduleDraft(
                    createTitle = "新建未来事项",
                    lane = LaneKind.LATER,
                    initialLane = LaneKind.LATER,
                    hasDueDate = false,
                    useExactDate = false,
                    dueDate = nowProvider().toLocalDate(),
                    remind = "",
                )
            )
        }
    }

    fun openEditSheet(scheduleId: String) {
        val store = repository.currentStore()
        val item = store.schedules.firstOrNull { it.id == scheduleId && !it.del } ?: return
        val now = nowProvider()
        val parsed = DeadlineRules.parseDue(item.due)
        val hasDue = parsed.date != null
        val lane = LaneRules.laneFor(item, now) ?: controlsFlow.value.lane
        val goalId = item.goalRefs.firstOrNull()?.goalId ?: item.goalId
        controlsFlow.update {
            it.copy(
                draft = ScheduleDraft(
                    id = item.id,
                    title = item.title,
                    note = item.note,
                    lane = lane,
                    initialLane = lane,
                    hasDueDate = hasDue,
                    useExactDate = hasDue,
                    dueDate = parsed.date ?: LaneRules.dueForLane(lane, now.toLocalDate()),
                    dueTime = parsed.dueTime,
                    startText = item.start.orEmpty(),
                    endText = item.end.orEmpty(),
                    repeat = RepeatRules.normalize(item.repeat),
                    remind = RemindRules.normalize(item.remind, legacyFallback = ""),
                    urgent = item.urgent,
                    important = item.important,
                    goalId = goalId,
                    tagIds = item.tagIds,
                    personIds = item.personIds,
                    locationIds = item.locationIds,
                    status = when {
                        item.failed -> 2
                        item.done -> 1
                        else -> 0
                    },
                )
            )
        }
    }

    fun updateEditingDraft(transform: (ScheduleDraft) -> ScheduleDraft) {
        controlsFlow.update { state ->
            val current = state.draft ?: return@update state
            val updated = transform(current)
            val dateOrTimeChanged = updated.hasDueDate != current.hasDueDate ||
                updated.useExactDate != current.useExactDate ||
                updated.dueDate != current.dueDate ||
                updated.startText != current.startText ||
                updated.endText != current.endText
            val finalDraft = if (dateOrTimeChanged && updated.splitSegments.isNotEmpty()) {
                updated.copy(splitSegments = emptyList())
            } else {
                updated
            }
            state.copy(draft = finalDraft)
        }
    }

    fun dismissEditor() {
        controlsFlow.update { it.copy(draft = null) }
    }

    fun saveEditor() {
        val draft = controlsFlow.value.draft ?: return
        val now = nowProvider()

        if (draft.id == null && draft.splitSegments.size > 1) {
            var lastSaved = repository.upsertSchedule(
                draft.copy(
                    id = null,
                    hasDueDate = true,
                    useExactDate = true,
                    dueDate = draft.splitSegments.first().date,
                    startText = draft.splitSegments.first().startText,
                    endText = draft.splitSegments.first().endText,
                    splitSegments = emptyList(),
                ),
                now,
            )
            for (seg in draft.splitSegments.drop(1)) {
                lastSaved = repository.upsertSchedule(
                    draft.copy(
                        id = null,
                        hasDueDate = true,
                        useExactDate = true,
                        dueDate = seg.date,
                        startText = seg.startText,
                        endText = seg.endText,
                        splitSegments = emptyList(),
                    ),
                    now,
                )
            }
            val savedDate = DeadlineRules.parseDue(lastSaved.due).date
            controlsFlow.update { state ->
                state.copy(
                    draft = null,
                    timelineDate = if (state.page == AppPage.TIMELINE && savedDate != null) savedDate else state.timelineDate,
                )
            }
            showToast("已跨日保存并完成 ${draft.splitSegments.size} 段「${lastSaved.title}」")
            return
        }

        val saved = repository.upsertSchedule(draft, now)
        val nextLane = LaneRules.laneFor(saved, now)
        val savedDate = DeadlineRules.parseDue(saved.due).date
        controlsFlow.update { state ->
            state.copy(
                draft = null,
                lane = if (state.page == AppPage.OVERVIEW && nextLane != null) nextLane else state.lane,
                timelineDate = if (state.page == AppPage.TIMELINE && savedDate != null) savedDate else state.timelineDate,
            )
        }
        showToast(
            when {
                draft.markDoneOnSave -> "已保存并完成「${saved.title}」"
                draft.id == null -> "已新建「${saved.title}」"
                else -> "已保存「${saved.title}」"
            }
        )
    }

    fun deleteEditing() {
        val draft = controlsFlow.value.draft ?: return
        val id = draft.id ?: return
        if (repository.deleteSchedule(id)) {
            controlsFlow.update { it.copy(draft = null) }
            showToast("已删除「${draft.title.ifBlank { "日程" }}」")
        }
    }

    // ==================== 目标管理 ====================

    fun openCreateGoalSheet() {
        controlsFlow.update { it.copy(goalDraft = GoalDraft()) }
    }

    fun openEditGoalSheet(goalId: String) {
        val goal = repository.currentStore().goals.firstOrNull { it.id == goalId && !it.del } ?: return
        controlsFlow.update {
            it.copy(
                goalDraft = GoalDraft(
                    id = goal.id,
                    title = goal.title,
                    color = goal.color.ifBlank { "#527CE6" },
                    dueText = goal.due.orEmpty(),
                    isCompleted = goal.isCompleted,
                )
            )
        }
    }

    fun updateGoalDraft(transform: (GoalDraft) -> GoalDraft) {
        controlsFlow.update { state ->
            val current = state.goalDraft ?: return@update state
            state.copy(goalDraft = transform(current))
        }
    }

    fun dismissGoalEditor() {
        controlsFlow.update { it.copy(goalDraft = null) }
    }

    fun saveGoalEditor() {
        val draft = controlsFlow.value.goalDraft ?: return
        val saved = repository.upsertGoal(draft)
        controlsFlow.update { it.copy(goalDraft = null) }
        showToast(if (draft.id == null) "已新建目标「${saved.title}」" else "已保存目标「${saved.title}」")
    }

    fun deleteEditingGoal() {
        val draft = controlsFlow.value.goalDraft ?: return
        val id = draft.id ?: return
        if (repository.deleteGoal(id)) {
            controlsFlow.update { it.copy(goalDraft = null) }
            showToast("已删除目标「${draft.title.ifBlank { "目标" }}」（关联日程已保留）")
        }
    }

    fun toggleGoalCompleted(goalId: String) {
        repository.toggleGoalCompleted(goalId)?.let(::showToast)
    }

    // ==================== 标签管理 ====================

    fun openCreateTagSheet() {
        controlsFlow.update { it.copy(tagDraft = TagDraft()) }
    }

    fun openEditTagSheet(tagId: String) {
        val tag = repository.currentStore().tags.firstOrNull { it.id == tagId && !it.del } ?: return
        controlsFlow.update {
            it.copy(
                tagDraft = TagDraft(
                    id = tag.id,
                    name = tag.name,
                    color = tag.color.ifBlank { "#527CE6" },
                )
            )
        }
    }

    fun updateTagDraft(transform: (TagDraft) -> TagDraft) {
        controlsFlow.update { state ->
            val current = state.tagDraft ?: return@update state
            state.copy(tagDraft = transform(current))
        }
    }

    fun dismissTagEditor() {
        controlsFlow.update { it.copy(tagDraft = null) }
    }

    fun saveTagEditor() {
        val draft = controlsFlow.value.tagDraft ?: return
        val saved = try {
            repository.upsertTag(draft)
        } catch (e: DuplicateEntityNameException) {
            showToast(e.message ?: "标签名称已存在")
            return
        }
        controlsFlow.update { it.copy(tagDraft = null) }
        showToast(if (draft.id == null) "已新建标签「${saved.name}」" else "已保存标签「${saved.name}」")
    }

    fun deleteEditingTag() {
        val draft = controlsFlow.value.tagDraft ?: return
        val id = draft.id ?: return
        if (repository.deleteTag(id)) {
            controlsFlow.update { it.copy(tagDraft = null) }
            showToast("已删除标签「${draft.name.ifBlank { "标签" }}」")
        }
    }

    // ==================== 人物管理 ====================

    fun openCreatePersonSheet() {
        controlsFlow.update { it.copy(personDraft = PersonDraft()) }
    }

    fun openEditPersonSheet(personId: String) {
        val person = repository.currentStore().persons.firstOrNull { it.id == personId && !it.del } ?: return
        controlsFlow.update { it.copy(personDraft = PersonDraft(id = person.id, name = person.name)) }
    }

    fun updatePersonDraft(transform: (PersonDraft) -> PersonDraft) {
        controlsFlow.update { state ->
            val current = state.personDraft ?: return@update state
            state.copy(personDraft = transform(current))
        }
    }

    fun dismissPersonEditor() {
        controlsFlow.update { it.copy(personDraft = null) }
    }

    fun savePersonEditor() {
        val draft = controlsFlow.value.personDraft ?: return
        val saved = try {
            repository.upsertPerson(draft)
        } catch (e: DuplicateEntityNameException) {
            showToast(e.message ?: "人物名称已存在")
            return
        }
        controlsFlow.update { it.copy(personDraft = null) }
        showToast(if (draft.id == null) "已新建人物「${saved.name}」" else "已保存人物「${saved.name}」")
    }

    fun deleteEditingPerson() {
        val draft = controlsFlow.value.personDraft ?: return
        val id = draft.id ?: return
        if (repository.deletePerson(id)) {
            controlsFlow.update { it.copy(personDraft = null) }
            showToast("已删除人物「${draft.name.ifBlank { "人物" }}」")
        }
    }

    // ==================== 地点管理 ====================

    fun openCreateLocationSheet() {
        controlsFlow.update { it.copy(locationDraft = LocationDraft()) }
    }

    fun openEditLocationSheet(locationId: String) {
        val loc = repository.currentStore().locations.firstOrNull { it.id == locationId && !it.del } ?: return
        controlsFlow.update { it.copy(locationDraft = LocationDraft(id = loc.id, name = loc.name)) }
    }

    fun updateLocationDraft(transform: (LocationDraft) -> LocationDraft) {
        controlsFlow.update { state ->
            val current = state.locationDraft ?: return@update state
            state.copy(locationDraft = transform(current))
        }
    }

    fun dismissLocationEditor() {
        controlsFlow.update { it.copy(locationDraft = null) }
    }

    fun saveLocationEditor() {
        val draft = controlsFlow.value.locationDraft ?: return
        val saved = try {
            repository.upsertLocation(draft)
        } catch (e: DuplicateEntityNameException) {
            showToast(e.message ?: "地点名称已存在")
            return
        }
        controlsFlow.update { it.copy(locationDraft = null) }
        showToast(if (draft.id == null) "已新建地点「${saved.name}」" else "已保存地点「${saved.name}」")
    }

    fun deleteEditingLocation() {
        val draft = controlsFlow.value.locationDraft ?: return
        val id = draft.id ?: return
        if (repository.deleteLocation(id)) {
            controlsFlow.update { it.copy(locationDraft = null) }
            showToast("已删除地点「${draft.name.ifBlank { "地点" }}」")
        }
    }

    fun selectThemePack(pack: AppThemePack) {
        val nextDual = if (pack.isDual) pack else controlsFlow.value.lastDualThemePack
        uiPreferences?.setThemePackId(pack.id)
        if (pack.isDual) {
            uiPreferences?.setLastDualThemePackId(pack.id)
        }
        controlsFlow.update { it.copy(themePack = pack, lastDualThemePack = nextDual) }
    }

    fun setThemeOverride(override: Boolean?) {
        if (!controlsFlow.value.themePack.isDual) return
        uiPreferences?.setDarkThemeOverride(override)
        controlsFlow.update { it.copy(darkOverride = override) }
    }

    fun toggleTheme(currentlyDark: Boolean) {
        val currentPack = controlsFlow.value.themePack
        val nextDark = !currentlyDark
        if (!currentPack.isDual) {
            val fallback = controlsFlow.value.lastDualThemePack.takeIf { it.isDual } ?: AppThemePack.DEFAULT
            uiPreferences?.setThemePackId(fallback.id)
            uiPreferences?.setLastDualThemePackId(fallback.id)
            uiPreferences?.setDarkThemeOverride(nextDark)
            controlsFlow.update {
                it.copy(
                    themePack = fallback,
                    lastDualThemePack = fallback,
                    darkOverride = nextDark,
                )
            }
            showToast("已切回「${fallback.displayName}」${if (nextDark) "深色" else "浅色"}")
            return
        }
        setThemeOverride(nextDark)
    }

    fun consumeToast(id: Long) {
        controlsFlow.update { state ->
            if (state.toast?.id == id) state.copy(toast = null) else state
        }
    }

    fun openScheduleFromNotification(scheduleId: String) {
        val item = repository.getScheduleById(scheduleId)
        if (item == null || item.del) {
            showToast("该日程已不存在")
            return
        }
        val parsed = DeadlineRules.parseDue(item.due)
        val parsedDate = parsed.date
        val hasRange = !item.start.isNullOrBlank() && !item.end.isNullOrBlank()
        when {
            parsedDate == null -> selectPage(AppPage.FUTURE)
            hasRange -> {
                selectPage(AppPage.TIMELINE)
                selectTimelineDate(parsedDate)
            }
            item.isEnded -> selectPage(AppPage.OVERVIEW)
            else -> selectPage(AppPage.DEADLINES)
        }
        openEditSheet(scheduleId)
    }

    fun refreshPermissionsState() {
        focusController?.refresh()
        val allowed = alarmScheduler?.canScheduleExactAlarms() ?: true
        val batteryIgnored = alarmScheduler?.isIgnoringBatteryOptimizations() ?: true
        val scheduledCount = alarmScheduler?.lastScheduledCount
            ?: com.daynew.app.alarm.ReminderTriggerPlanner.planUpcoming(repository.currentStore(), nowProvider()).size
        controlsFlow.update {
            it.copy(
                exactAlarmAllowed = allowed,
                batteryOptimizationIgnored = batteryIgnored,
                scheduledReminderCount = scheduledCount,
            )
        }
    }

    fun setSyncProvider(provider: String) {
        syncCoordinator?.setSyncProvider(provider)
    }

    fun testWebDavConnection(url: String, username: String, password: String) {
        val coordinator = syncCoordinator ?: return
        viewModelScope.launch {
            val result = coordinator.testConnection(url, username, password)
            showToast(result.message)
        }
    }

    fun testS3Connection(
        endpoint: String,
        bucket: String,
        region: String,
        prefix: String,
        accessKeyId: String,
        secret: String,
        forcePathStyle: Boolean,
    ) {
        val coordinator = syncCoordinator ?: return
        viewModelScope.launch {
            val result = coordinator.testS3Connection(
                endpoint = endpoint,
                bucket = bucket,
                region = region,
                prefix = prefix,
                accessKeyId = accessKeyId,
                secretInput = secret,
                forcePathStyle = forcePathStyle,
            )
            showToast(result.message)
        }
    }

    fun saveWebDavConfig(url: String, username: String, password: String, autoSync: Boolean) {
        val coordinator = syncCoordinator ?: return
        coordinator.saveConfig(url, username, password, autoSync)
        showToast("已保存 WebDAV 同步配置")
    }

    fun saveS3Config(
        endpoint: String,
        bucket: String,
        region: String,
        prefix: String,
        accessKeyId: String,
        secret: String,
        forcePathStyle: Boolean,
        autoSync: Boolean,
    ) {
        val coordinator = syncCoordinator ?: return
        coordinator.saveS3Config(
            endpoint = endpoint,
            bucket = bucket,
            region = region,
            prefix = prefix,
            accessKeyId = accessKeyId,
            secretInput = secret,
            forcePathStyle = forcePathStyle,
            autoSyncEnabled = autoSync,
        )
        showToast("已保存 S3 同步配置")
    }

    fun setAutoSyncEnabled(enabled: Boolean) {
        syncCoordinator?.setAutoSyncEnabled(enabled)
        showToast(if (enabled) "已开启自动增量同步" else "已关闭自动同步")
    }

    fun triggerManualSync() {
        val coordinator = syncCoordinator ?: return
        viewModelScope.launch {
            when (val res = coordinator.syncNow()) {
                is SyncExecutionResult.Success -> showToast("同步完成：${res.summary}")
                is SyncExecutionResult.NotConfigured -> showToast(res.message)
                is SyncExecutionResult.AuthFailure -> showToast(res.message)
                is SyncExecutionResult.TransientFailure -> showToast("同步失败：${res.message}")
            }
        }
    }

    fun showToastMessage(message: String) {
        showToast(message)
    }

    fun exportDataToStream(
        openOutput: () -> OutputStream?,
        options: BackupExportOptions = BackupExportOptions(),
    ) {
        viewModelScope.launch {
            val result = withContext(Dispatchers.IO) {
                runCatching {
                    val out = openOutput() ?: error("无法打开目标文件")
                    out.use {
                        DataTransferService.exportToStream(
                            repository = repository,
                            output = it,
                            uiPreferences = uiPreferences,
                            syncPreferences = syncPreferences,
                            options = options,
                        )
                    }
                }
            }
            result.onSuccess {
                val suffix = if (options.includeCloudSync) "（含已加密云备份配置）" else ""
                showToast("已导出全库备份与通用偏好$suffix")
            }.onFailure { err ->
                showToast("导出失败：${err.message ?: err.javaClass.simpleName}")
            }
        }
    }

    fun inspectImportFromStream(fileName: String, openInput: () -> InputStream?) {
        viewModelScope.launch {
            val result = withContext(Dispatchers.IO) {
                runCatching {
                    val input = openInput() ?: error("无法读取所选文件")
                    input.use { DataTransferService.inspectStreamForUi(fileName, it) }
                }
            }
            result.onSuccess { outcome ->
                when (outcome) {
                    is ImportInspectOutcome.NeedsPassword ->
                        controlsFlow.update {
                            it.copy(
                                pendingEncryptedImport = outcome.pending,
                                pendingImportPreview = null,
                            )
                        }
                    is ImportInspectOutcome.Ready ->
                        controlsFlow.update {
                            it.copy(
                                pendingEncryptedImport = null,
                                pendingImportPreview = outcome.preview,
                            )
                        }
                }
            }.onFailure { err ->
                showToast("解析失败：${err.message ?: err.javaClass.simpleName}")
            }
        }
    }

    fun unlockPendingEncryptedImport(password: String) {
        val pending = controlsFlow.value.pendingEncryptedImport ?: return
        if (password.isEmpty()) {
            controlsFlow.update {
                it.copy(pendingEncryptedImport = pending.copy(errorMessage = "请输入解密密码"))
            }
            return
        }
        viewModelScope.launch {
            val result = withContext(Dispatchers.IO) {
                runCatching {
                    DataTransferService.inspectBytes(pending.fileName, pending.rawBytes, password)
                }
            }
            result.onSuccess { outcome ->
                when (outcome) {
                    is ImportInspectOutcome.Ready ->
                        controlsFlow.update {
                            it.copy(
                                pendingEncryptedImport = null,
                                pendingImportPreview = outcome.preview,
                            )
                        }
                    is ImportInspectOutcome.NeedsPassword ->
                        controlsFlow.update {
                            it.copy(pendingEncryptedImport = pending.copy(errorMessage = "密码错误或备份包已损坏"))
                        }
                }
            }.onFailure { err ->
                controlsFlow.update {
                    it.copy(pendingEncryptedImport = pending.copy(errorMessage = err.message ?: "密码错误或备份包已损坏"))
                }
            }
        }
    }

    fun setWorkHoursEnabled(enabled: Boolean) {
        uiPreferences?.setWorkHoursEnabled(enabled)
        controlsFlow.update { it.copy(workHoursEnabled = enabled, workHoursError = null) }
    }

    fun addWorkHourSegment() {
        val current = controlsFlow.value.workHoursSegments
        val lastEnd = current.lastOrNull()?.let { com.daynew.sync.WorkHoursRules.parseMinutes(it.end, allow2400 = true) }
        val (s, e) = if (lastEnd != null && lastEnd < 23 * 60) {
            val ns = minOf(lastEnd + 60, 22 * 60)
            val ne = minOf(ns + 120, 24 * 60)
            com.daynew.sync.WorkHoursRules.formatMinutes(ns) to com.daynew.sync.WorkHoursRules.formatMinutes(ne)
        } else {
            "09:00" to "12:00"
        }
        val next = com.daynew.sync.WorkHoursRules.normalize(current + com.daynew.sync.WorkHourSegmentDto(s, e))
        uiPreferences?.setWorkHoursSegments(next)
        controlsFlow.update { it.copy(workHoursSegments = next, workHoursError = null) }
    }

    fun updateWorkHourSegment(index: Int, start: String, end: String) {
        val current = controlsFlow.value.workHoursSegments.toMutableList()
        if (index !in current.indices) return
        val parsed = com.daynew.sync.WorkHoursRules.parseSegment(start, end)
        if (parsed is com.daynew.sync.WorkHourParseResult.Invalid) {
            controlsFlow.update { it.copy(workHoursError = parsed.error) }
            return
        }
        current[index] = (parsed as com.daynew.sync.WorkHourParseResult.Valid).range.toDto()
        val normalized = com.daynew.sync.WorkHoursRules.normalize(current)
        uiPreferences?.setWorkHoursSegments(normalized)
        controlsFlow.update { it.copy(workHoursSegments = normalized, workHoursError = null) }
    }

    fun removeWorkHourSegment(index: Int) {
        val current = controlsFlow.value.workHoursSegments.toMutableList()
        if (index !in current.indices) return
        current.removeAt(index)
        uiPreferences?.setWorkHoursSegments(current)
        controlsFlow.update { it.copy(workHoursSegments = current, workHoursError = null) }
    }

    fun resetWorkHoursToDefault() {
        val defaults = com.daynew.sync.WorkHoursRules.defaultSegments()
        uiPreferences?.resetWorkHoursToDefault()
        controlsFlow.update { it.copy(workHoursEnabled = true, workHoursSegments = defaults, workHoursError = null) }
    }

    fun dismissEncryptedImport() {
        controlsFlow.update { it.copy(pendingEncryptedImport = null) }
    }

    fun dismissImportPreview() {
        controlsFlow.update { it.copy(pendingImportPreview = null) }
    }

    fun confirmImport(merge: Boolean) {
        val preview = controlsFlow.value.pendingImportPreview ?: return
        controlsFlow.update { it.copy(pendingImportPreview = null) }
        viewModelScope.launch {
            val result = withContext(Dispatchers.IO) {
                runCatching {
                    DataTransferService.applyImport(
                        preview = preview,
                        merge = merge,
                        repository = repository,
                        uiPreferences = uiPreferences,
                        syncPreferences = syncPreferences,
                    )
                }
            }
            result.onSuccess { res ->
                if (res.appliedPreferences) {
                    controlsFlow.update {
                        it.copy(
                            darkOverride = uiPreferences?.getDarkThemeOverride(),
                            workHoursEnabled = uiPreferences?.isWorkHoursEnabled() ?: it.workHoursEnabled,
                            workHoursSegments = uiPreferences?.getWorkHoursSegments() ?: it.workHoursSegments,
                            workHoursError = null,
                        )
                    }
                }
                val modeLabel = if (merge) "按 ID 合并完成" else "覆盖导入完成"
                val extras = buildList {
                    if (res.appliedPreferences) add("偏好")
                    if (res.appliedCloudSync) add("云备份配置")
                }
                val extraNote = if (extras.isNotEmpty()) "，并已恢复${extras.joinToString("与")}" else ""
                showToast("$modeLabel$extraNote（变更 ${res.mergedUpdatedCount} 项，旧数据已自动备份）")
            }.onFailure { err ->
                showToast("导入失败：${err.message ?: err.javaClass.simpleName}")
            }
        }
    }

    private fun showToast(message: String) {
        controlsFlow.update { it.copy(toast = ToastNotice(++toastSequence, message)) }
    }

    private fun buildUiState(
        store: StoreDto,
        completionsCount: Int,
        controls: UiControls,
        syncStatus: SyncStatusUi,
    ): DayNewUiState {
        val minute = nowProvider().withSecond(0).withNano(0)
        if (projectedStore !== store || projectedMinute != minute ||
            projection.eisenhowerNextThreeDaysOnly != controls.eisenhowerNextThreeDaysOnly
        ) {
            projection = projectSchedules(store, minute, controls.eisenhowerNextThreeDaysOnly)
            projectedStore = store
            projectedMinute = minute
        }
        val currentDay = projection.timelineByDate[controls.timelineDate]
        return projection.copy(
            selectedPage = controls.page,
            selectedTagSection = controls.tagSection,
            selectedLane = controls.lane,
            selectedTimelineDate = controls.timelineDate,
            timelineBlocks = currentDay?.blocks.orEmpty(),
            timelineAllDaySchedules = currentDay?.allDaySchedules.orEmpty(),
            editingDraft = controls.draft,
            editingGoalDraft = controls.goalDraft,
            editingTagDraft = controls.tagDraft,
            editingPersonDraft = controls.personDraft,
            editingLocationDraft = controls.locationDraft,
            toast = controls.toast,
            isDarkThemeOverride = controls.darkOverride,
            themePack = controls.themePack,
            lastDualThemePack = controls.lastDualThemePack,
            workHoursEnabled = controls.workHoursEnabled,
            workHoursSegments = controls.workHoursSegments,
            workHoursError = controls.workHoursError,
            focusIntervalWorkMinutes = controls.focusIntervalWorkMinutes,
            focusIntervalBreakMinutes = controls.focusIntervalBreakMinutes,
            completionsCount = completionsCount,
            syncStatus = syncStatus,
            exactAlarmAllowed = controls.exactAlarmAllowed,
            batteryOptimizationIgnored = controls.batteryOptimizationIgnored,
            scheduledReminderCount = if (controls.scheduledReminderCount > 0) controls.scheduledReminderCount
            else com.daynew.app.alarm.ReminderTriggerPlanner.planUpcoming(store, nowProvider()).size,
            pendingImportPreview = controls.pendingImportPreview,
            pendingEncryptedImport = controls.pendingEncryptedImport,
        )
    }

    private fun projectSchedules(store: StoreDto, now: LocalDateTime, nextThreeDaysOnly: Boolean): DayNewUiState {
        val today = now.toLocalDate()
        val activeGoals = store.goals.filter { !it.del }
        val goalsById = activeGoals.associateBy { it.id }

        val activeTags = store.tags.filter { !it.del }
        val tagsById = activeTags.associateBy { it.id }

        val activePersons = store.persons.filter { !it.del }
        val personsById = activePersons.associateBy { it.id }

        val activeLocations = store.locations.filter { !it.del }
        val locationsById = activeLocations.associateBy { it.id }

        val activeSchedules = store.schedules.filter { !it.del }
        val laneBuckets = LaneKind.entries.associateWith { mutableListOf<ScheduleCardUi>() }
        val cardById = HashMap<String, ScheduleCardUi>(activeSchedules.size)

        val timelineInputsByDate = HashMap<LocalDate, MutableList<TimelineBlockInput>>()
        val timelineAllDayByDate = HashMap<LocalDate, MutableList<ScheduleCardUi>>()
        val timelineDatesWithItems = HashSet<LocalDate>()

        val futureList = mutableListOf<ScheduleCardUi>()

        val deadlineScheduleGroups = sortedMapOf<LocalDate, MutableList<ScheduleCardUi>>()
        val deadlineGoalGroups = sortedMapOf<LocalDate, MutableList<DeadlineGoalItemUi>>()

        val eisenhowerMap = EisenhowerKind.entries.associateWith { mutableListOf<ScheduleCardUi>() }

        val byTag = HashMap<String, MutableList<ScheduleCardUi>>()
        val byPerson = HashMap<String, MutableList<ScheduleCardUi>>()
        val byLocation = HashMap<String, MutableList<ScheduleCardUi>>()
        val byGoal = HashMap<String, MutableList<ScheduleCardUi>>()
        val focusCandidates = mutableListOf<ScheduleCardUi>()
        val eisenhowerWindowEnd = today.plusDays(2)
        val cardOrder = compareBy<ScheduleCardUi> { it.dto.isEnded }.thenBy { it.dto.order }.thenBy { it.id }

        fun MutableMap<String, MutableList<ScheduleCardUi>>.link(id: String, card: ScheduleCardUi) {
            val group = getOrPut(id) { mutableListOf() }
            if (group.lastOrNull() !== card) group.add(card)
        }

        for (item in activeSchedules) {
            val parsed = DeadlineRules.parseDue(item.due)
            val lane = LaneRules.laneFor(item, now, parsed)
            val card = toScheduleCardUi(item, parsed, today, lane, goalsById, tagsById, personsById, locationsById)
            cardById[item.id] = card
            item.tagIds.forEach { byTag.link(it, card) }
            item.personIds.forEach { byPerson.link(it, card) }
            item.locationIds.forEach { byLocation.link(it, card) }
            item.goalId?.let { byGoal.link(it, card) }
            item.goalRefs.forEach { byGoal.link(it.goalId, card) }
            if (!item.isEnded && parsed.date == today) focusCandidates.add(card)

            if (lane != null) {
                laneBuckets.getValue(lane).add(card)
            }

            val parsedDueDate = parsed.date
            if (parsedDueDate != null) {
                val startMinutes = card.startMinutes
                if (startMinutes != null) {
                    timelineDatesWithItems.add(parsedDueDate)
                    val endMinutes = DeadlineRules.tryParseClock(item.end)?.let { it.hour * 60 + it.minute }
                    val rawEndMinutes = if (endMinutes != null && endMinutes > startMinutes) {
                        endMinutes
                    } else {
                        (startMinutes + 30).coerceAtMost(24 * 60)
                    }
                    timelineInputsByDate.getOrPut(parsedDueDate) { mutableListOf() } += TimelineBlockInput(
                        id = item.id,
                        startMinutes = startMinutes,
                        endMinutes = rawEndMinutes,
                    )
                } else {
                    timelineAllDayByDate.getOrPut(parsedDueDate) { mutableListOf() } += card
                }
            } else {
                futureList += card
            }

            if (!item.isEnded && parsedDueDate != null && item.start.isNullOrBlank()) {
                deadlineScheduleGroups.getOrPut(parsedDueDate) { mutableListOf() }.add(card)
            }

            val matchesEisenhowerScope = !item.isEnded && (
                !nextThreeDaysOnly ||
                    (parsedDueDate != null && !parsedDueDate.isBefore(today) && !parsedDueDate.isAfter(eisenhowerWindowEnd))
                )
            if (matchesEisenhowerScope) {
                val qKind = when {
                    item.urgent && item.important -> EisenhowerKind.URGENT_IMPORTANT
                    !item.urgent && item.important -> EisenhowerKind.IMPORTANT_ONLY
                    item.urgent && !item.important -> EisenhowerKind.URGENT_ONLY
                    else -> EisenhowerKind.UNMARKED
                }
                eisenhowerMap.getValue(qKind).add(card)
            }
        }

        val timelineDeadlineItemsByDate = mutableMapOf<LocalDate, MutableList<TimelineDeadlineItemUi>>()
        for (item in activeSchedules) {
            val parsed = DeadlineRules.parseDue(item.due)
            val d = parsed.date ?: continue
            if (!item.start.isNullOrBlank() && parsed.dueTime == null) continue
            val isOverdue = !item.isEnded && (d.isBefore(today) || (d == today && parsed.dueTime != null && !now.toLocalTime().isBefore(parsed.dueTime)))
            timelineDeadlineItemsByDate.getOrPut(d) { mutableListOf() }.add(
                TimelineDeadlineItemUi(
                    id = item.id,
                    title = item.title.ifBlank { "未命名" },
                    sourceKind = TimelineDeadlineSourceKind.SCHEDULE,
                    dueDate = d,
                    dueTime = parsed.dueTime,
                    isCompleted = item.isEnded,
                    isOverdue = isOverdue,
                    accentHex = item.goalRefs.firstOrNull()?.goalId?.let { goalsById[it]?.color }?.ifBlank { "#BF616A" } ?: "#BF616A",
                ),
            )
        }

        // 未完成且有截止日的目标及其子节点汇入截止日期分组；同时全部目标/子目标（含已完成）汇入时间轴 DDL 红线
        for (goal in activeGoals) {
            val goalColor = goal.color.ifBlank { "#527CE6" }
            val parsedGoal = DeadlineRules.parseDue(goal.due)
            parsedGoal.date?.let { dueDate ->
                if (!goal.isCompleted) {
                    deadlineGoalGroups.getOrPut(dueDate) { mutableListOf() }.add(
                        DeadlineGoalItemUi(
                            goalId = goal.id,
                            title = goal.title,
                            subtitle = "远景目标",
                            colorHex = goalColor,
                            dueDate = dueDate,
                            dueTime = parsedGoal.dueTime,
                        )
                    )
                }
                val isOverdue = !goal.isCompleted && (dueDate.isBefore(today) || (dueDate == today && parsedGoal.dueTime != null && !now.toLocalTime().isBefore(parsedGoal.dueTime)))
                timelineDeadlineItemsByDate.getOrPut(dueDate) { mutableListOf() }.add(
                    TimelineDeadlineItemUi(
                        id = goal.id,
                        title = goal.title.ifBlank { "未命名目标" },
                        sourceKind = TimelineDeadlineSourceKind.GOAL,
                        goalId = goal.id,
                        dueDate = dueDate,
                        dueTime = parsedGoal.dueTime,
                        isCompleted = goal.isCompleted,
                        isOverdue = isOverdue,
                        accentHex = goalColor,
                    ),
                )
            }
            for (node in goal.nodes) {
                val parsedNode = DeadlineRules.parseDue(node.due)
                parsedNode.date?.let { nodeDate ->
                    val done = goal.isCompleted || node.isCompleted
                    if (!done) {
                        deadlineGoalGroups.getOrPut(nodeDate) { mutableListOf() }.add(
                            DeadlineGoalItemUi(
                                goalId = goal.id,
                                title = node.title,
                                subtitle = "子节点 · ${goal.title}",
                                colorHex = goalColor,
                                dueDate = nodeDate,
                                dueTime = parsedNode.dueTime,
                            )
                        )
                    }
                    val isOverdue = !done && (nodeDate.isBefore(today) || (nodeDate == today && parsedNode.dueTime != null && !now.toLocalTime().isBefore(parsedNode.dueTime)))
                    timelineDeadlineItemsByDate.getOrPut(nodeDate) { mutableListOf() }.add(
                        TimelineDeadlineItemUi(
                            id = "${goal.id}:${node.id}",
                            title = node.title.ifBlank { "未命名节点" },
                            sourceKind = TimelineDeadlineSourceKind.GOAL_NODE,
                            goalId = goal.id,
                            dueDate = nodeDate,
                            dueTime = parsedNode.dueTime,
                            isCompleted = done,
                            isOverdue = isOverdue,
                            accentHex = goalColor,
                        ),
                    )
                }
            }
        }

        val allTimelineDates = (timelineInputsByDate.keys + timelineAllDayByDate.keys + timelineDeadlineItemsByDate.keys)
        val timelineByDate = allTimelineDates.associateWith { date ->
            val daySlots = computeTimelineOverlapLayout(timelineInputsByDate[date].orEmpty())
            val dayBlocks = daySlots.mapNotNull { slot ->
                val card = cardById[slot.id] ?: return@mapNotNull null
                TimelineBlockUi(
                    card = card,
                    startMinutes = slot.startMinutes,
                    endMinutes = slot.endMinutes,
                    columnIndex = slot.columnIndex,
                    columnCount = slot.columnCount,
                )
            }
            val dayAllDay = timelineAllDayByDate[date].orEmpty().sortedWith(cardOrder)
            val markers = buildDeadlineMarkers(timelineDeadlineItemsByDate[date].orEmpty())
            DayTimelineUi(blocks = dayBlocks, allDaySchedules = dayAllDay, deadlineMarkers = markers)
        }

        val allDeadlineDates = (deadlineScheduleGroups.keys + deadlineGoalGroups.keys).toSortedSet()
        val deadlineGroups = allDeadlineDates.map { date ->
            val schedules = deadlineScheduleGroups[date].orEmpty()
                .sortedWith(compareBy<ScheduleCardUi> { it.dto.order }.thenBy { it.id })
            val goals = deadlineGoalGroups[date].orEmpty()
            DeadlineDayGroupUi(
                date = date,
                dateLabel = formatDeadlineHeader(date, today),
                isToday = date == today,
                isOverdue = date.isBefore(today),
                schedules = schedules,
                goals = goals,
            )
        }

        val sortedLanes = laneBuckets.mapValues { (_, list) ->
            list.sortedWith(
                compareBy<ScheduleCardUi> { it.dto.isEnded }
                    .thenBy { it.startMinutes ?: Int.MAX_VALUE }
                    .thenBy { it.dto.order }
                    .thenBy { it.id }
            )
        }
        val pendingCounts = sortedLanes.mapValues { (_, list) -> list.count { !it.dto.isEnded } }

        val sortedFuture = futureList.sortedWith(cardOrder)

        val eisenhowerBuckets = EisenhowerKind.entries.map { kind ->
            val list = eisenhowerMap.getValue(kind).sortedWith(
                compareBy<ScheduleCardUi> { it.dto.isEnded }
                    .thenBy { it.dto.due ?: "9999-12-31" }
                    .thenBy { it.dto.order }
                    .thenBy { it.id }
            )
            EisenhowerBucketUi(
                kind = kind,
                title = kind.title,
                subtitle = kind.subtitle,
                schedules = list,
            )
        }

        val tagGroups = activeTags.map { TagGroupUi(it, byTag[it.id].orEmpty().sortedWith(cardOrder)) }
        val personGroups = activePersons.map { PersonGroupUi(it, byPerson[it.id].orEmpty().sortedWith(cardOrder)) }
        val locationGroups = activeLocations.map { LocationGroupUi(it, byLocation[it.id].orEmpty().sortedWith(cardOrder)) }
        val goalProgress = activeGoals.map { goal ->
            val linked = byGoal[goal.id].orEmpty().sortedWith(cardOrder)
            GoalProgressUi(
                goal = goal,
                totalCount = linked.size,
                doneCount = linked.count { it.dto.done },
                schedules = linked,
            )
        }

        val focusCandidateCards = focusCandidates.sortedWith(
            compareBy<ScheduleCardUi> { it.dto.start.isNullOrBlank() }
                .thenBy { it.dto.start ?: "99:99" }
                .thenBy { it.dto.order }
        )

        return DayNewUiState(
            focusTasks = activeSchedules.filter { !it.isEnded }.sortedWith(compareBy({ it.due ?: "9999" }, { it.order })),
            focusCandidateCards = focusCandidateCards,
            lanes = sortedLanes,
            lanePendingCounts = pendingCounts,
            timelineByDate = timelineByDate,
            timelineDatesWithItems = timelineDatesWithItems,
            deadlineGroups = deadlineGroups,
            futureSchedules = sortedFuture,
            eisenhowerNextThreeDaysOnly = nextThreeDaysOnly,
            eisenhowerBuckets = eisenhowerBuckets,
            tagGroups = tagGroups,
            personGroups = personGroups,
            locationGroups = locationGroups,
            activeGoals = activeGoals,
            activeTags = activeTags,
            activePersons = activePersons,
            activeLocations = activeLocations,
            goalProgressList = goalProgress,
            deviceId = repository.deviceId,
            dataDirPath = repository.storeFile.dataFile.absolutePath,
            totalScheduleCount = activeSchedules.size,
        )
    }

    private fun toScheduleCardUi(
        item: ScheduleDto,
        parsed: ParsedDue,
        today: LocalDate,
        lane: LaneKind?,
        goalsById: Map<String, GoalDto>,
        tagsById: Map<String, TagDto>,
        personsById: Map<String, PersonDto>,
        locationsById: Map<String, LocationDto>,
    ): ScheduleCardUi {
        val (dueDate, dueTime) = parsed
        val goalId = item.goalRefs.firstOrNull()?.goalId ?: item.goalId
        val goal = goalId?.let { goalsById[it] }
        val tagChips = item.tagIds.mapNotNull { tid ->
            tagsById[tid]?.let { TagChipUi(it.id, it.name, it.color.ifBlank { "#527CE6" }) }
        }
        val personNames = item.personIds.mapNotNull { pid -> personsById[pid]?.name }
        val locationNames = item.locationIds.mapNotNull { lid -> locationsById[lid]?.name }

        val timeLabel = when {
            !item.start.isNullOrBlank() && !item.end.isNullOrBlank() -> "${item.start} - ${item.end}"
            !item.start.isNullOrBlank() -> item.start
            dueTime != null -> "截止 ${DeadlineRules.formatClock(dueTime)}"
            else -> null
        }

        val dueDateLabel = when {
            dueDate == null -> "不定日期"
            dueDate == today -> null
            else -> formatShortDate(dueDate, today)
        }

        val repeatLabel = RepeatRules.normalize(item.repeat).ifEmpty { null }
        val remindLabel = if (!item.start.isNullOrBlank() || dueTime != null) {
            RemindRules.normalize(item.remind).takeIf { it.isNotEmpty() }?.let {
                RemindRules.formatLabel(it, isDeadlineOnly = item.start.isNullOrBlank() && dueTime != null)
            }
        } else {
            null
        }

        return ScheduleCardUi(
            id = item.id,
            dto = item,
            lane = lane,
            goalTitle = goal?.title,
            goalColorHex = goal?.color,
            tags = tagChips,
            personNames = personNames,
            locationNames = locationNames,
            timeLabel = timeLabel,
            dueDateLabel = dueDateLabel,
            repeatLabel = repeatLabel,
            remindLabel = remindLabel,
            isOverdue = lane == LaneKind.OVERDUE,
        )
    }

    private fun formatShortDate(date: LocalDate, today: LocalDate): String {
        return if (date.year == today.year) {
            "${date.monthValue}/${date.dayOfMonth}"
        } else {
            "${date.year}/${date.monthValue}/${date.dayOfMonth}"
        }
    }

    private fun buildDeadlineMarkers(items: List<TimelineDeadlineItemUi>): List<TimelineDeadlineMarkerUi> {
    if (items.isEmpty()) return emptyList()
    val ordered = items
        .map { item -> item to (item.dueTime?.let { it.hour * 60 + it.minute } ?: 1) }
        .sortedWith(
            compareBy<Pair<TimelineDeadlineItemUi, Int>> { it.second }
                .thenBy { if (it.first.isCompleted) 1 else 0 }
                .thenBy { it.first.title },
        )

    val markers = mutableListOf<TimelineDeadlineMarkerUi>()
    var i = 0
    while (i < ordered.size) {
        val anchorMinutes = ordered[i].second
        val group = mutableListOf(ordered[i].first)
        var j = i + 1
        while (j < ordered.size && ordered[j].second - anchorMinutes <= 10) {
            group.add(ordered[j].first)
            j++
        }
        markers.add(TimelineDeadlineMarkerUi(minutesFromMidnight = anchorMinutes, items = group))
        i = j
    }
    return markers
}

private fun formatDeadlineHeader(date: LocalDate, today: LocalDate): String {
        val weekday = date.dayOfWeek.getDisplayName(JavaTextStyle.SHORT, Locale.CHINA)
        val dateText = if (date.year == today.year) {
            "${date.monthValue}月${date.dayOfMonth}日"
        } else {
            "${date.year}年${date.monthValue}月${date.dayOfMonth}日"
        }
        return when {
            date == today -> "今天 · $dateText $weekday"
            date == today.plusDays(1) -> "明天 · $dateText $weekday"
            date.isBefore(today) -> "已逾期 · $dateText $weekday"
            else -> "$dateText $weekday"
        }
    }

    companion object {
        fun factory(
            repository: DayNewRepository,
            syncCoordinator: SyncCoordinator? = null,
            alarmScheduler: ReminderAlarmScheduler? = null,
            uiPreferences: UiPreferencesStore? = null,
            focusController: FocusController? = null,
            syncPreferences: SyncPreferencesStore? = null,
        ): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T {
                    return MainScreenViewModel(
                        repository = repository,
                        syncCoordinator = syncCoordinator,
                        alarmScheduler = alarmScheduler,
                        uiPreferences = uiPreferences,
                        focusController = focusController,
                        syncPreferences = syncPreferences,
                    ) as T
                }
            }
    }
}
