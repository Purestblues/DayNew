package com.daynew.app.ui.main

import android.Manifest
import android.app.Activity
import android.content.Context
import android.content.ContextWrapper
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.OpenableColumns
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.slideOutVertically
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Badge
import androidx.compose.material3.BadgedBox
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.FloatingActionButton
import androidx.compose.material3.FloatingActionButtonDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.zIndex
import androidx.core.view.WindowCompat
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.daynew.app.DayNewApplication
import com.daynew.app.alarm.ReminderNotificationHelper
import com.daynew.app.data.BackupExportOptions
import com.daynew.app.data.GoalDraft
import com.daynew.app.data.LaneKind
import com.daynew.app.data.LocationDraft
import com.daynew.app.data.PersonDraft
import com.daynew.app.data.ScheduleDraft
import com.daynew.app.data.TagDraft
import com.daynew.app.ui.components.DayNewIcons
import com.daynew.app.ui.components.GoalEditorSheet
import com.daynew.app.ui.components.OverviewDragBoard
import com.daynew.app.ui.components.ScheduleEditorSheet
import com.daynew.app.ui.components.SimpleNameEditorSheet
import com.daynew.app.ui.components.TagEditorSheet
import com.daynew.app.ui.screens.DeadlinesScreen
import com.daynew.app.ui.screens.EisenhowerScreen
import com.daynew.app.focus.FocusAction
import com.daynew.app.focus.FocusSession
import com.daynew.app.ui.screens.FocusScreen
import com.daynew.app.ui.screens.FutureScreen
import com.daynew.app.ui.screens.GoalsScreen
import com.daynew.app.ui.screens.TagsHubScreen
import com.daynew.app.ui.screens.TimelineScreen
import com.daynew.app.update.UpdateStatus
import com.daynew.app.update.UpdateUiState
import com.daynew.app.ui.theme.AppThemePack
import com.daynew.app.ui.theme.LocalNordPalette
import com.daynew.app.ui.theme.NordFrostPalette
import com.daynew.app.ui.theme.NordFrostTheme
import com.daynew.app.ui.theme.NordMotion
import com.daynew.app.ui.theme.nordClickable
import com.daynew.app.ui.theme.nordPressScale
import com.daynew.app.ui.theme.rememberDayNewHaptics
import com.daynew.app.widget.WidgetUpdater
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import java.io.InputStream
import java.io.OutputStream
import java.time.LocalDate
import java.time.LocalTime
import java.time.format.TextStyle as JavaTextStyle
import java.util.Locale

@Composable
fun DayNewAppScreen(
    viewModel: MainScreenViewModel,
    modifier: Modifier = Modifier,
) {
    val context = LocalContext.current
    val app = context.applicationContext as? DayNewApplication
    val uiState by viewModel.uiState.collectAsStateWithLifecycle()
    val updateState by (app?.appUpdateManager?.state?.collectAsStateWithLifecycle()
        ?: remember { mutableStateOf(UpdateUiState()) })
    var autoCheckUpdateEnabled by remember {
        mutableStateOf(app?.uiPreferences?.isAutoCheckUpdateEnabled() ?: true)
    }
    var updateMirrorPrefix by remember {
        mutableStateOf(app?.uiPreferences?.getUpdateMirrorPrefix() ?: "")
    }
    val systemDark = isSystemInDarkTheme()
    val isDark = uiState.themePack.resolveEffectiveDark(uiState.isDarkThemeOverride, systemDark)
    val view = LocalView.current

    if (!view.isInEditMode) {
        SideEffect {
            val window = view.context.findActivity()?.window ?: return@SideEffect
            val controller = WindowCompat.getInsetsController(window, view)
            controller.isAppearanceLightStatusBars = !isDark
            controller.isAppearanceLightNavigationBars = !isDark
        }
    }

    NordFrostTheme(themePack = uiState.themePack, darkTheme = isDark) {
        MainScreenContent(
            uiState = uiState,
            isDarkTheme = isDark,
            onSelectPage = viewModel::selectPage,
            onSelectTab = viewModel::selectTab,
            onSelectTagSection = viewModel::selectTagSection,
            onToggleEisenhowerNextThreeDaysOnly = viewModel::setEisenhowerNextThreeDaysOnly,
            onSelectLane = viewModel::selectLane,
            onSelectTimelineDate = viewModel::selectTimelineDate,
            onMoveSchedule = viewModel::moveSchedule,
            onMoveScheduleToDate = viewModel::moveScheduleToDate,
            onReorderFutureSchedule = viewModel::reorderFutureSchedule,
            onRescheduleTimelineBlock = viewModel::rescheduleTimelineBlock,
            onToggleDone = viewModel::toggleDone,
            onMarkFailed = { id -> viewModel.setScheduleFailed(id, true) },
            onOpenCreate = { viewModel.openCreateSheet() },
            onOpenCreateAtHour = viewModel::openCreateTimelineSheet,
            onOpenCreateDeadline = viewModel::openCreateDeadlineSheet,
            onOpenCreateFuture = viewModel::openCreateFutureSheet,
            onOpenEdit = viewModel::openEditSheet,
            onUpdateDraft = viewModel::updateEditingDraft,
            onDismissEditor = viewModel::dismissEditor,
            onSaveEditor = viewModel::saveEditor,
            onDeleteEditor = viewModel::deleteEditing,
            onOpenCreateGoal = viewModel::openCreateGoalSheet,
            onOpenEditGoal = viewModel::openEditGoalSheet,
            onUpdateGoalDraft = viewModel::updateGoalDraft,
            onDismissGoalEditor = viewModel::dismissGoalEditor,
            onSaveGoalEditor = viewModel::saveGoalEditor,
            onDeleteGoalEditor = viewModel::deleteEditingGoal,
            onToggleGoalCompleted = viewModel::toggleGoalCompleted,
            onOpenCreateTag = viewModel::openCreateTagSheet,
            onOpenEditTag = viewModel::openEditTagSheet,
            onUpdateTagDraft = viewModel::updateTagDraft,
            onDismissTagEditor = viewModel::dismissTagEditor,
            onSaveTagEditor = viewModel::saveTagEditor,
            onDeleteTagEditor = viewModel::deleteEditingTag,
            onOpenCreatePerson = viewModel::openCreatePersonSheet,
            onOpenEditPerson = viewModel::openEditPersonSheet,
            onUpdatePersonDraft = viewModel::updatePersonDraft,
            onDismissPersonEditor = viewModel::dismissPersonEditor,
            onSavePersonEditor = viewModel::savePersonEditor,
            onDeletePersonEditor = viewModel::deleteEditingPerson,
            onOpenCreateLocation = viewModel::openCreateLocationSheet,
            onOpenEditLocation = viewModel::openEditLocationSheet,
            onUpdateLocationDraft = viewModel::updateLocationDraft,
            onDismissLocationEditor = viewModel::dismissLocationEditor,
            onSaveLocationEditor = viewModel::saveLocationEditor,
            onDeleteLocationEditor = viewModel::deleteEditingLocation,
            onToggleTheme = {
                viewModel.toggleTheme(isDark)
                WidgetUpdater.refreshAllAsync(context)
            },
            onSelectThemeMode = { mode ->
                viewModel.setThemeOverride(mode)
                WidgetUpdater.refreshAllAsync(context)
            },
            onSelectThemePack = { pack ->
                viewModel.selectThemePack(pack)
                WidgetUpdater.refreshAllAsync(context)
            },
            onConsumeToast = viewModel::consumeToast,
            onSelectSyncProvider = viewModel::setSyncProvider,
            onTestWebDav = viewModel::testWebDavConnection,
            onSaveWebDav = viewModel::saveWebDavConfig,
            onTestS3 = viewModel::testS3Connection,
            onSaveS3 = viewModel::saveS3Config,
            onToggleAutoSync = viewModel::setAutoSyncEnabled,
            onSyncNow = viewModel::triggerManualSync,
            onRefreshPermissions = viewModel::refreshPermissionsState,
            onExportData = viewModel::exportDataToStream,
            onInspectImport = viewModel::inspectImportFromStream,
            onUnlockEncryptedImport = viewModel::unlockPendingEncryptedImport,
            onDismissEncryptedImport = viewModel::dismissEncryptedImport,
            onConfirmImport = viewModel::confirmImport,
            onDismissImportPreview = viewModel::dismissImportPreview,
            onShowToast = viewModel::showToastMessage,
            onStartFocus = viewModel::startFocus,
            onStartFreeFocus = viewModel::startFreeFocus,
            onStartTaskFocus = viewModel::startTaskFocus,
            onUpdateFocusTitle = viewModel::updateFocusTitle,
            onCompleteFreeFocusToSchedule = viewModel::completeFreeFocusToSchedule,
            onFocusAction = viewModel::focusAction,
            onUpdateIntervalMinutes = viewModel::setFocusIntervalMinutes,
            onStartAutoInterval = viewModel::startAutoIntervalFocus,
            onCommitIntervalSummary = viewModel::commitIntervalSummary,
            onDismissIntervalSummary = viewModel::dismissIntervalSummary,
            updateState = updateState,
            autoCheckUpdateEnabled = autoCheckUpdateEnabled,
            updateMirrorPrefix = updateMirrorPrefix,
            onToggleAutoCheckUpdate = { enabled ->
                autoCheckUpdateEnabled = enabled
                app?.uiPreferences?.setAutoCheckUpdateEnabled(enabled)
                viewModel.showToastMessage(
                    if (enabled) "已开启启动自动检查并静默下载更新" else "已关闭自动检查更新"
                )
            },
            onSaveUpdateMirror = { prefix ->
                val normalized = prefix.trim()
                updateMirrorPrefix = normalized
                app?.uiPreferences?.setUpdateMirrorPrefix(normalized)
                viewModel.showToastMessage(
                    if (normalized.isEmpty()) "已恢复 GitHub 直连下载" else "已保存镜像加速前缀"
                )
            },
            onCheckUpdate = {
                app?.appUpdateManager?.checkAndAutoDownloadAsync(
                    silent = false,
                    onMessage = viewModel::showToastMessage,
                )
            },
            onInstallUpdate = {
                val activity = context.findActivity()
                if (activity != null && app != null) {
                    val notice = app.appUpdateManager.installDownloadedApk(activity)
                    if (notice != null) viewModel.showToastMessage(notice)
                }
            },
            onDismissUpdateBanner = {
                app?.appUpdateManager?.dismissBanner()
            },
            onSetWorkHoursEnabled = viewModel::setWorkHoursEnabled,
            onAddWorkHourSegment = viewModel::addWorkHourSegment,
            onUpdateWorkHourSegment = viewModel::updateWorkHourSegment,
            onRemoveWorkHourSegment = viewModel::removeWorkHourSegment,
            onResetWorkHours = viewModel::resetWorkHoursToDefault,
            modifier = modifier,
        )
    }
}

@Composable
internal fun MainScreenContent(
    uiState: DayNewUiState,
    isDarkTheme: Boolean,
    onSelectPage: (AppPage) -> Unit = {},
    onSelectTab: (BottomTab) -> Unit,
    onSelectTagSection: (TagPageSection) -> Unit = {},
    onToggleEisenhowerNextThreeDaysOnly: (Boolean) -> Unit = {},
    onSelectLane: (LaneKind) -> Unit,
    onSelectTimelineDate: (LocalDate) -> Unit = {},
    onMoveSchedule: (String, LaneKind, Int) -> Unit,
    onMoveScheduleToDate: (String, LocalDate?) -> Unit = { _, _ -> },
    onReorderFutureSchedule: (String, Int) -> Unit = { _, _ -> },
    onRescheduleTimelineBlock: (String, LocalDate, Int) -> Unit = { _, _, _ -> },
    onToggleDone: (String) -> Unit,
    onMarkFailed: (String) -> Unit = {},
    onOpenCreate: () -> Unit,
    onOpenCreateAtHour: (LocalDate, Int) -> Unit = { _, _ -> },
    onOpenCreateDeadline: () -> Unit = {},
    onOpenCreateFuture: () -> Unit = {},
    onOpenEdit: (String) -> Unit,
    onUpdateDraft: ((ScheduleDraft) -> ScheduleDraft) -> Unit,
    onDismissEditor: () -> Unit,
    onSaveEditor: () -> Unit,
    onDeleteEditor: () -> Unit,
    onOpenCreateGoal: () -> Unit = {},
    onOpenEditGoal: (String) -> Unit = {},
    onUpdateGoalDraft: ((GoalDraft) -> GoalDraft) -> Unit = {},
    onDismissGoalEditor: () -> Unit = {},
    onSaveGoalEditor: () -> Unit = {},
    onDeleteGoalEditor: () -> Unit = {},
    onToggleGoalCompleted: (String) -> Unit = {},
    onOpenCreateTag: () -> Unit = {},
    onOpenEditTag: (String) -> Unit = {},
    onUpdateTagDraft: ((TagDraft) -> TagDraft) -> Unit = {},
    onDismissTagEditor: () -> Unit = {},
    onSaveTagEditor: () -> Unit = {},
    onDeleteTagEditor: () -> Unit = {},
    onOpenCreatePerson: () -> Unit = {},
    onOpenEditPerson: (String) -> Unit = {},
    onUpdatePersonDraft: ((PersonDraft) -> PersonDraft) -> Unit = {},
    onDismissPersonEditor: () -> Unit = {},
    onSavePersonEditor: () -> Unit = {},
    onDeletePersonEditor: () -> Unit = {},
    onOpenCreateLocation: () -> Unit = {},
    onOpenEditLocation: (String) -> Unit = {},
    onUpdateLocationDraft: ((LocationDraft) -> LocationDraft) -> Unit = {},
    onDismissLocationEditor: () -> Unit = {},
    onSaveLocationEditor: () -> Unit = {},
    onDeleteLocationEditor: () -> Unit = {},
    onToggleTheme: () -> Unit,
    onSelectThemeMode: (Boolean?) -> Unit = {},
    onSelectThemePack: (AppThemePack) -> Unit = {},
    onSetWorkHoursEnabled: (Boolean) -> Unit = {},
    onAddWorkHourSegment: () -> Unit = {},
    onUpdateWorkHourSegment: (Int, String, String) -> Unit = { _, _, _ -> },
    onRemoveWorkHourSegment: (Int) -> Unit = {},
    onResetWorkHours: () -> Unit = {},
    onConsumeToast: (Long) -> Unit,
    onSelectSyncProvider: (String) -> Unit = {},
    onTestWebDav: (String, String, String) -> Unit = { _, _, _ -> },
    onSaveWebDav: (String, String, String, Boolean) -> Unit = { _, _, _, _ -> },
    onTestS3: (String, String, String, String, String, String, Boolean) -> Unit = { _, _, _, _, _, _, _ -> },
    onSaveS3: (String, String, String, String, String, String, Boolean, Boolean) -> Unit = { _, _, _, _, _, _, _, _ -> },
    onToggleAutoSync: (Boolean) -> Unit = {},
    onSyncNow: () -> Unit = {},
    onRefreshPermissions: () -> Unit = {},
    onExportData: ((() -> OutputStream?, BackupExportOptions) -> Unit) = { _, _ -> },
    onInspectImport: ((String, () -> InputStream?) -> Unit) = { _, _ -> },
    onUnlockEncryptedImport: (String) -> Unit = {},
    onDismissEncryptedImport: () -> Unit = {},
    onConfirmImport: (Boolean) -> Unit = {},
    onDismissImportPreview: () -> Unit = {},
    onShowToast: (String) -> Unit = {},
    onStartFocus: (String?, Boolean, Int) -> Unit = { _, _, _ -> },
    onStartFreeFocus: (String) -> Unit = {},
    onStartTaskFocus: (String, Int?, Boolean) -> Unit = { _, _, _ -> },
    onUpdateFocusTitle: (String) -> Unit = {},
    onCompleteFreeFocusToSchedule: (FocusSession) -> Unit = {},
    onFocusAction: (String, Long, FocusAction) -> Unit = { _, _, _ -> },
    onUpdateIntervalMinutes: (Int, Int) -> Unit = { _, _ -> },
    onStartAutoInterval: () -> Unit = {},
    onCommitIntervalSummary: (List<com.daynew.app.data.DayNewRepository.IntervalFocusPersistEntry>) -> Unit = {},
    onDismissIntervalSummary: () -> Unit = {},
    updateState: UpdateUiState = UpdateUiState(),
    autoCheckUpdateEnabled: Boolean = true,
    updateMirrorPrefix: String = "",
    onToggleAutoCheckUpdate: (Boolean) -> Unit = {},
    onSaveUpdateMirror: (String) -> Unit = {},
    onCheckUpdate: () -> Unit = {},
    onInstallUpdate: () -> Unit = {},
    onDismissUpdateBanner: () -> Unit = {},
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    val density = LocalDensity.current
    val today = remember { LocalDate.now() }
    val weekdayText = remember(today) {
        today.dayOfWeek.getDisplayName(JavaTextStyle.SHORT, Locale.CHINA)
    }
    val drawerState = rememberDrawerState(initialValue = DrawerValue.Closed)
    val coroutineScope = rememberCoroutineScope()

    val scrollThresholdPx = remember(density) { with(density) { 12.dp.toPx() } }
    var chromeVisible by remember { mutableStateOf(true) }
    var scrollAccumulatorPx by remember { mutableFloatStateOf(0f) }

    LaunchedEffect(uiState.selectedPage) {
        chromeVisible = true
        scrollAccumulatorPx = 0f
    }

    val isChromeShown = uiState.selectedPage != AppPage.TIMELINE || chromeVisible
    var topBarHeightPx by remember { mutableFloatStateOf(with(density) { 49.dp.toPx() }) }
    var bottomBarHeightPx by remember { mutableFloatStateOf(with(density) { 80.dp.toPx() }) }
    val topBarHeightDp = with(density) { topBarHeightPx.toDp() }
    val bottomBarHeightDp = with(density) { bottomBarHeightPx.toDp() }

    val chromeProgress by animateFloatAsState(
        targetValue = if (isChromeShown) 1f else 0f,
        animationSpec = tween(
            durationMillis = if (isChromeShown) 140 else 120,
            easing = if (isChromeShown) NordMotion.Enter else NordMotion.Leave,
        ),
        label = "chromeProgress",
    )

    val handleVerticalScrollDelta: (Float) -> Unit = remember(scrollThresholdPx) {
        { dy ->
            if (dy != 0f) {
                if ((scrollAccumulatorPx > 0f && dy < 0f) || (scrollAccumulatorPx < 0f && dy > 0f)) {
                    scrollAccumulatorPx = 0f
                }
                scrollAccumulatorPx += dy
                if (scrollAccumulatorPx <= -scrollThresholdPx) {
                    chromeVisible = false
                    scrollAccumulatorPx = 0f
                } else if (scrollAccumulatorPx >= scrollThresholdPx) {
                    chromeVisible = true
                    scrollAccumulatorPx = 0f
                }
            }
        }
    }

    BackHandler(enabled = drawerState.isOpen || uiState.selectedBottomTab == null) {
        if (drawerState.isOpen) {
            coroutineScope.launch { drawerState.close() }
        } else {
            onSelectPage(AppPage.OVERVIEW)
        }
    }

    LaunchedEffect(uiState.toast?.id) {
        val currentToast = uiState.toast ?: return@LaunchedEffect
        delay(2200L)
        onConsumeToast(currentToast.id)
    }

    ModalNavigationDrawer(
        drawerState = drawerState,
        gesturesEnabled = drawerState.isOpen,
        drawerContent = {
            ModalDrawerSheet(
                modifier = Modifier.width(272.dp),
                drawerContainerColor = palette.surface1,
                drawerContentColor = palette.textPrimary,
                drawerTonalElevation = 0.dp,
                drawerShape = RoundedCornerShape(topEnd = 16.dp, bottomEnd = 16.dp),
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxHeight()
                        .statusBarsPadding()
                        .padding(horizontal = 14.dp, vertical = 14.dp),
                ) {
                    Column(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(10.dp))
                            .nordClickable(pressedScale = 0.985f) {
                                onSelectPage(AppPage.OVERVIEW)
                                coroutineScope.launch { drawerState.close() }
                            }
                            .padding(horizontal = 8.dp, vertical = 6.dp),
                        verticalArrangement = Arrangement.spacedBy(2.dp),
                    ) {
                        Text(
                            text = "日新",
                            color = palette.textPrimary,
                            fontSize = 20.sp,
                            fontWeight = FontWeight.SemiBold,
                        )
                        Text(
                            text = "${today.monthValue}月${today.dayOfMonth}日 $weekdayText",
                            color = palette.textSecondary,
                            style = TextStyle(
                                fontSize = 12.sp,
                                fontFeatureSettings = "tnum",
                            ),
                        )
                    }

                    HorizontalDivider(
                        modifier = Modifier.padding(vertical = 10.dp),
                        thickness = 1.dp,
                        color = palette.borderSubtle,
                    )

                    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        DockMenuRow(
                            title = AppPage.GOALS.title,
                            subtitle = null,
                            icon = DayNewIcons.Goals,
                            selected = uiState.selectedPage == AppPage.GOALS,
                            onClick = {
                                onSelectPage(AppPage.GOALS)
                                coroutineScope.launch { drawerState.close() }
                            },
                        )
                        DockMenuRow(
                            title = AppPage.FUTURE.title,
                            subtitle = null,
                            icon = DayNewIcons.Future,
                            selected = uiState.selectedPage == AppPage.FUTURE,
                            onClick = {
                                onSelectPage(AppPage.FUTURE)
                                coroutineScope.launch { drawerState.close() }
                            },
                        )
                        DockMenuRow(
                            title = AppPage.TAGS.title,
                            subtitle = "标签 · 人物 · 地点",
                            icon = DayNewIcons.Tag,
                            selected = uiState.selectedPage == AppPage.TAGS,
                            onClick = {
                                onSelectPage(AppPage.TAGS)
                                coroutineScope.launch { drawerState.close() }
                            },
                        )
                    }

                    Spacer(modifier = Modifier.weight(1f))

                    HorizontalDivider(
                        modifier = Modifier.padding(vertical = 10.dp),
                        thickness = 1.dp,
                        color = palette.borderSubtle,
                    )

                    DockMenuRow(
                        title = AppPage.SETTINGS.title,
                        subtitle = "外观 · 同步 · 权限",
                        icon = DayNewIcons.Settings,
                        selected = uiState.selectedPage == AppPage.SETTINGS,
                        onClick = {
                            onSelectPage(AppPage.SETTINGS)
                            coroutineScope.launch { drawerState.close() }
                        },
                    )
                }
            }
        },
    ) {
        Box(
            modifier = modifier
                .fillMaxSize()
                .background(palette.surface0),
        ) {
            // 1. 主内容层：视图页保持全屏固定坐标，其余页面固定留出顶底栏安全间距
            val horizontalSlidePx = remember(density) { with(density) { 8.dp.roundToPx() } }
            val verticalSlidePx = remember(density) { with(density) { 4.dp.roundToPx() } }
            AnimatedContent(
                targetState = uiState.selectedPage,
                modifier = Modifier.fillMaxSize(),
                transitionSpec = {
                    val fromTabIdx = BottomTab.entries.indexOfFirst { it.page == initialState }
                    val toTabIdx = BottomTab.entries.indexOfFirst { it.page == targetState }
                    if (fromTabIdx >= 0 && toTabIdx >= 0 && fromTabIdx != toTabIdx) {
                        val forward = toTabIdx > fromTabIdx
                        val enterOffset = if (forward) horizontalSlidePx else -horizontalSlidePx
                        val exitOffset = if (forward) -horizontalSlidePx else horizontalSlidePx
                        (fadeIn(tween(90, easing = NordMotion.Enter)) +
                            slideInHorizontally(tween(90, easing = NordMotion.Enter)) { enterOffset }) togetherWith
                            (fadeOut(tween(60, easing = NordMotion.Leave)) +
                                slideOutHorizontally(tween(60, easing = NordMotion.Leave)) { exitOffset })
                    } else {
                        (fadeIn(tween(90, easing = NordMotion.Enter)) +
                            slideInVertically(tween(90, easing = NordMotion.Enter)) { verticalSlidePx }) togetherWith
                            fadeOut(tween(60, easing = NordMotion.Leave))
                    }
                },
                label = "mainPageTransition",
            ) { page ->
                val pageModifier = if (page == AppPage.TIMELINE) {
                    Modifier
                        .fillMaxSize()
                        .statusBarsPadding()
                } else {
                    Modifier
                        .fillMaxSize()
                        .statusBarsPadding()
                        .padding(
                            top = topBarHeightDp,
                            bottom = if (page == AppPage.SETTINGS) 0.dp else bottomBarHeightDp,
                        )
                }
                Box(modifier = pageModifier) {
                    when (page) {
                        AppPage.OVERVIEW -> {
                            OverviewDragBoard(
                                selectedLane = uiState.selectedLane,
                                lanes = uiState.lanes,
                                lanePendingCounts = uiState.lanePendingCounts,
                                onSelectLane = onSelectLane,
                                onMoveSchedule = onMoveSchedule,
                                onToggleDone = onToggleDone,
                                onMarkFailed = onMarkFailed,
                                onCardClick = onOpenEdit,
                            )
                        }
                        AppPage.TIMELINE -> {
                            TimelineScreen(
                                selectedDate = uiState.selectedTimelineDate,
                                timelineByDate = uiState.timelineByDate,
                                datesWithItems = uiState.timelineDatesWithItems,
                                onSelectDate = onSelectTimelineDate,
                                onCreateAtHour = onOpenCreateAtHour,
                                onRescheduleBlock = onRescheduleTimelineBlock,
                                onToggleDone = onToggleDone,
                                onCardClick = onOpenEdit,
                                onVerticalScrollDelta = handleVerticalScrollDelta,
                                topChromeOffsetPx = { topBarHeightPx * chromeProgress },
                                topChromeMaxHeightDp = topBarHeightDp,
                                bottomChromeMaxHeightDp = bottomBarHeightDp,
                                workHoursEnabled = uiState.workHoursEnabled,
                                workHoursSegments = uiState.workHoursSegments,
                                onOpenEditGoal = onOpenEditGoal,
                            )
                        }
                        AppPage.EISENHOWER -> {
                            EisenhowerScreen(
                                buckets = uiState.eisenhowerBuckets,
                                nextThreeDaysOnly = uiState.eisenhowerNextThreeDaysOnly,
                                onToggleNextThreeDaysOnly = onToggleEisenhowerNextThreeDaysOnly,
                                onToggleDone = onToggleDone,
                                onCardClick = onOpenEdit,
                            )
                        }
                        AppPage.GOALS -> {
                            GoalsScreen(
                                goalProgressList = uiState.goalProgressList,
                                onToggleGoalCompleted = onToggleGoalCompleted,
                                onEditGoal = onOpenEditGoal,
                                onToggleScheduleDone = onToggleDone,
                                onScheduleClick = onOpenEdit,
                            )
                        }
                        AppPage.DEADLINES -> {
                            DeadlinesScreen(
                                groups = uiState.deadlineGroups,
                                onToggleDone = onToggleDone,
                                onCardClick = onOpenEdit,
                                onOpenGoal = onOpenEditGoal,
                            )
                        }
                        AppPage.FUTURE -> {
                            FutureScreen(
                                schedules = uiState.futureSchedules,
                                onToggleDone = onToggleDone,
                                onCardClick = onOpenEdit,
                                onMoveToDate = onMoveScheduleToDate,
                                onReorderSchedule = onReorderFutureSchedule,
                            )
                        }
                        AppPage.TAGS -> {
                            TagsHubScreen(
                                selectedSection = uiState.selectedTagSection,
                                tagGroups = uiState.tagGroups,
                                personGroups = uiState.personGroups,
                                locationGroups = uiState.locationGroups,
                                onSelectSection = onSelectTagSection,
                                onToggleDone = onToggleDone,
                                onCardClick = onOpenEdit,
                                onOpenEditTag = onOpenEditTag,
                                onCreateTag = onOpenCreateTag,
                                onOpenEditPerson = onOpenEditPerson,
                                onCreatePerson = onOpenCreatePerson,
                                onOpenEditLocation = onOpenEditLocation,
                                onCreateLocation = onOpenCreateLocation,
                            )
                        }
                        AppPage.FOCUS -> {
                            FocusScreen(
                                state = uiState.focus,
                                candidates = uiState.focusCandidateCards,
                                intervalWorkMinutes = uiState.focusIntervalWorkMinutes,
                                intervalBreakMinutes = uiState.focusIntervalBreakMinutes,
                                onUpdateIntervalMinutes = onUpdateIntervalMinutes,
                                onStartAutoInterval = onStartAutoInterval,
                                onStartFree = onStartFreeFocus,
                                onStartTask = onStartTaskFocus,
                                onUpdateFreeTitle = onUpdateFocusTitle,
                                onCompleteFreeToSchedule = onCompleteFreeFocusToSchedule,
                                onAction = onFocusAction,
                                onRefreshPermissions = onRefreshPermissions,
                            )
                        }
                        AppPage.SETTINGS -> {
                            SettingsPage(
                                uiState = uiState,
                                isDarkTheme = isDarkTheme,
                                onToggleTheme = onToggleTheme,
                                onSelectThemeMode = onSelectThemeMode,
                                onSelectThemePack = onSelectThemePack,
                                onSelectSyncProvider = onSelectSyncProvider,
                                onTestWebDav = onTestWebDav,
                                onSaveWebDav = onSaveWebDav,
                                onTestS3 = onTestS3,
                                onSaveS3 = onSaveS3,
                                onToggleAutoSync = onToggleAutoSync,
                                onSyncNow = onSyncNow,
                                onRefreshPermissions = onRefreshPermissions,
                                onExportData = onExportData,
                                onInspectImport = onInspectImport,
                                onShowToast = onShowToast,
                                updateState = updateState,
                                autoCheckUpdateEnabled = autoCheckUpdateEnabled,
                                updateMirrorPrefix = updateMirrorPrefix,
                                onToggleAutoCheckUpdate = onToggleAutoCheckUpdate,
                                onSaveUpdateMirror = onSaveUpdateMirror,
                                onCheckUpdate = onCheckUpdate,
                                onInstallUpdate = onInstallUpdate,
                                onSetWorkHoursEnabled = onSetWorkHoursEnabled,
                                onAddWorkHourSegment = onAddWorkHourSegment,
                                onUpdateWorkHourSegment = onUpdateWorkHourSegment,
                                onRemoveWorkHourSegment = onRemoveWorkHourSegment,
                                onResetWorkHours = onResetWorkHours,
                                onUpdateIntervalMinutes = onUpdateIntervalMinutes,
                            )
                        }
                    }
                }
            }

            // 2. 顶部状态栏纯色遮罩（防止顶栏滑出时穿透系统状态栏）
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .align(Alignment.TopCenter)
                    .zIndex(12f)
                    .background(palette.surface1)
                    .statusBarsPadding(),
            )

            // 3. 浮层顶栏：纯 GPU 平移进出，不引起主内容重排与眼动焦点偏移
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .align(Alignment.TopCenter)
                    .zIndex(10f)
                    .statusBarsPadding(),
            ) {
                Surface(
                    color = palette.surface1,
                    shadowElevation = 0.dp,
                    modifier = Modifier
                        .fillMaxWidth()
                        .onSizeChanged { topBarHeightPx = it.height.toFloat() }
                        .graphicsLayer {
                            translationY = -(1f - chromeProgress) * topBarHeightPx
                            alpha = chromeProgress
                        },
                ) {
                    Column {
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(start = 10.dp, end = 6.dp, top = 2.dp, bottom = 2.dp),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Row(
                                modifier = Modifier
                                    .weight(1f, fill = false)
                                    .clip(RoundedCornerShape(10.dp))
                                    .nordClickable(enabled = isChromeShown, pressedScale = 0.98f) {
                                        coroutineScope.launch { drawerState.open() }
                                    }
                                    .defaultMinSize(minHeight = 40.dp)
                                    .padding(horizontal = 8.dp, vertical = 4.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(8.dp),
                            ) {
                                Icon(
                                    imageVector = DayNewIcons.Menu,
                                    contentDescription = "打开侧边收纳栏",
                                    tint = palette.textSecondary,
                                    modifier = Modifier.size(18.dp),
                                )
                                AnimatedContent(
                                    targetState = uiState.selectedPage.title,
                                    transitionSpec = {
                                        (fadeIn(tween(75, easing = NordMotion.Enter)) +
                                            slideInVertically(tween(75, easing = NordMotion.Enter)) { it / 4 }) togetherWith
                                            fadeOut(tween(50, easing = NordMotion.Leave))
                                    },
                                    modifier = Modifier.weight(1f, fill = false),
                                    label = "topBarPageTitle",
                                ) { pageTitle ->
                                    Text(
                                        text = pageTitle,
                                        color = palette.textPrimary,
                                        fontSize = 17.sp,
                                        fontWeight = FontWeight.SemiBold,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis,
                                    )
                                }
                                Text(
                                    text = "${today.monthValue}月${today.dayOfMonth}日",
                                    color = palette.textSecondary,
                                    style = TextStyle(
                                        fontSize = 12.sp,
                                        fontFeatureSettings = "tnum",
                                    ),
                                    maxLines = 1,
                                )
                            }

                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(2.dp),
                            ) {
                                Text(
                                    text = "日新",
                                    color = palette.textSecondary,
                                    fontSize = 14.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    modifier = Modifier.padding(end = 2.dp),
                                )
                                val syncRotation = if (uiState.syncStatus.isSyncing) {
                                    val infiniteTransition = rememberInfiniteTransition(label = "topBarSyncSpin")
                                    infiniteTransition.animateFloat(
                                        initialValue = 0f,
                                        targetValue = 360f,
                                        animationSpec = infiniteRepeatable(
                                            animation = tween(durationMillis = 900, easing = LinearEasing),
                                            repeatMode = RepeatMode.Restart,
                                        ),
                                        label = "syncAngle",
                                    ).value
                                } else {
                                    0f
                                }
                                val syncInteraction = remember { MutableInteractionSource() }
                                IconButton(
                                    onClick = {
                                        if (isChromeShown) {
                                            haptics.tap()
                                            onSyncNow()
                                        }
                                    },
                                    enabled = isChromeShown && !uiState.syncStatus.isSyncing,
                                    interactionSource = syncInteraction,
                                    modifier = Modifier
                                        .defaultMinSize(minWidth = 40.dp, minHeight = 40.dp)
                                        .nordPressScale(syncInteraction, pressedScale = 0.94f),
                                ) {
                                    Icon(
                                        imageVector = DayNewIcons.Sync,
                                        contentDescription = if (uiState.syncStatus.isSyncing) "正在同步" else "手动同步",
                                        tint = if (uiState.syncStatus.isSyncing) palette.accent else palette.textSecondary,
                                        modifier = Modifier
                                            .size(18.dp)
                                            .graphicsLayer { rotationZ = syncRotation },
                                    )
                                }
                                val themeInteraction = remember { MutableInteractionSource() }
                                IconButton(
                                    onClick = {
                                        if (isChromeShown) {
                                            haptics.tap()
                                            onToggleTheme()
                                        }
                                    },
                                    enabled = isChromeShown,
                                    interactionSource = themeInteraction,
                                    modifier = Modifier
                                        .defaultMinSize(minWidth = 40.dp, minHeight = 40.dp)
                                        .nordPressScale(themeInteraction, pressedScale = 0.94f),
                                ) {
                                    Icon(
                                        imageVector = if (isDarkTheme) DayNewIcons.Sun else DayNewIcons.Moon,
                                        contentDescription = if (!uiState.themePack.isDual) {
                                            "切回${uiState.lastDualThemePack.displayName}${if (isDarkTheme) "浅色" else "深色"}"
                                        } else if (isDarkTheme) {
                                            "切换浅色主题"
                                        } else {
                                            "切换深色主题"
                                        },
                                        tint = palette.textSecondary,
                                        modifier = Modifier.size(19.dp),
                                    )
                                }
                            }
                        }
                        HorizontalDivider(thickness = 1.dp, color = palette.borderSubtle)
                    }
                }
            }

            // 4. 浮层底栏：纯 GPU 平移进出
            if (uiState.selectedPage != AppPage.SETTINGS) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .align(Alignment.BottomCenter)
                        .zIndex(10f)
                        .onSizeChanged { bottomBarHeightPx = it.height.toFloat() }
                        .graphicsLayer {
                            translationY = (1f - chromeProgress) * bottomBarHeightPx
                            alpha = chromeProgress
                        },
                ) {
                    HorizontalDivider(thickness = 1.dp, color = palette.borderSubtle)
                    NavigationBar(
                        containerColor = palette.surface1,
                        tonalElevation = 0.dp,
                    ) {
                        BottomTab.entries.forEach { tab ->
                            val icon = when (tab) {
                                BottomTab.OVERVIEW -> DayNewIcons.Overview
                                BottomTab.TIMELINE -> DayNewIcons.Timeline
                                BottomTab.FOCUS -> DayNewIcons.Focus
                                BottomTab.EISENHOWER -> DayNewIcons.Catalog
                                BottomTab.DEADLINES -> DayNewIcons.Deadline
                            }
                            val overdueCount = if (tab == BottomTab.OVERVIEW) {
                                uiState.lanePendingCounts[LaneKind.OVERDUE] ?: 0
                            } else {
                                0
                            }
                            val hasActiveFocus = tab == BottomTab.FOCUS && uiState.focus.session != null
                            val isSelected = uiState.selectedPage == tab.page
                            NavigationBarItem(
                                selected = isSelected,
                                onClick = {
                                    if (isChromeShown) {
                                        haptics.tap()
                                        onSelectTab(tab)
                                    }
                                },
                                icon = {
                                    if (overdueCount > 0) {
                                        BadgedBox(
                                            badge = {
                                                Badge(
                                                    modifier = Modifier.offset(x = 6.dp, y = (-3).dp),
                                                    containerColor = palette.danger,
                                                    contentColor = Color.White,
                                                ) {
                                                    Text(
                                                        text = if (overdueCount > 99) "99+" else overdueCount.toString(),
                                                        style = TextStyle(
                                                            fontSize = 9.5.sp,
                                                            fontFeatureSettings = "tnum",
                                                        ),
                                                    )
                                                }
                                            },
                                        ) {
                                            Icon(
                                                imageVector = icon,
                                                contentDescription = tab.title,
                                                modifier = Modifier.size(21.dp),
                                            )
                                        }
                                    } else if (hasActiveFocus) {
                                        BadgedBox(
                                            badge = {
                                                Badge(containerColor = palette.accent)
                                            },
                                        ) {
                                            Icon(
                                                imageVector = icon,
                                                contentDescription = tab.title,
                                                modifier = Modifier.size(21.dp),
                                            )
                                        }
                                    } else {
                                        Icon(
                                            imageVector = icon,
                                            contentDescription = tab.title,
                                            modifier = Modifier.size(21.dp),
                                        )
                                    }
                                },
                                label = {
                                    Text(
                                        text = tab.title,
                                        fontSize = 11.sp,
                                        maxLines = 1,
                                        softWrap = false,
                                        overflow = TextOverflow.Ellipsis,
                                        fontWeight = if (isSelected) FontWeight.SemiBold else FontWeight.Normal,
                                    )
                                },
                                colors = NavigationBarItemDefaults.colors(
                                    selectedIconColor = palette.accent,
                                    selectedTextColor = palette.textPrimary,
                                    unselectedIconColor = palette.textSecondary,
                                    unselectedTextColor = palette.textSecondary,
                                    indicatorColor = palette.selectionPill,
                                ),
                            )
                        }
                    }
                }
            }

            // 5. 浮层悬浮新建按钮（带微扩轻旋展开衔接动效）
            val isCreateSheetOpen = (uiState.editingDraft != null && uiState.editingDraft.id == null) ||
                (uiState.editingGoalDraft != null && uiState.editingGoalDraft.id == null) ||
                (uiState.editingTagDraft != null && uiState.editingTagDraft.id == null) ||
                (uiState.editingPersonDraft != null && uiState.editingPersonDraft.id == null) ||
                (uiState.editingLocationDraft != null && uiState.editingLocationDraft.id == null)
            val fabExpandProgress by animateFloatAsState(
                targetValue = if (isCreateSheetOpen) 1f else 0f,
                animationSpec = tween(durationMillis = 150, easing = NordMotion.Enter),
                label = "fabExpandProgress",
            )
            if (uiState.selectedPage != AppPage.SETTINGS && uiState.selectedPage != AppPage.FOCUS && chromeProgress > 0.01f && fabExpandProgress < 0.99f) {
                val fabAction: () -> Unit = when (uiState.selectedPage) {
                    AppPage.OVERVIEW, AppPage.EISENHOWER -> onOpenCreate
                    AppPage.TIMELINE -> {
                        { onOpenCreateAtHour(uiState.selectedTimelineDate, LocalTime.now().hour.coerceIn(0, 23)) }
                    }
                    AppPage.GOALS -> onOpenCreateGoal
                    AppPage.DEADLINES -> onOpenCreateDeadline
                    AppPage.FUTURE -> onOpenCreateFuture
                    AppPage.TAGS -> when (uiState.selectedTagSection) {
                        TagPageSection.TAGS -> onOpenCreateTag
                        TagPageSection.PERSONS -> onOpenCreatePerson
                        TagPageSection.LOCATIONS -> onOpenCreateLocation
                    }
                    AppPage.SETTINGS, AppPage.FOCUS -> onOpenCreate
                }
                val fabDesc = when (uiState.selectedPage) {
                    AppPage.GOALS -> "新建目标"
                    AppPage.DEADLINES -> "新建截止日程"
                    AppPage.FUTURE -> "新建未来事项"
                    AppPage.TAGS -> when (uiState.selectedTagSection) {
                        TagPageSection.TAGS -> "新建标签"
                        TagPageSection.PERSONS -> "新建人物"
                        TagPageSection.LOCATIONS -> "新建地点"
                    }
                    else -> "新建日程"
                }
                val fabInteraction = remember { MutableInteractionSource() }
                FloatingActionButton(
                    onClick = {
                        if (isChromeShown && !isCreateSheetOpen) {
                            haptics.tap()
                            fabAction()
                        }
                    },
                    interactionSource = fabInteraction,
                    shape = CircleShape,
                    containerColor = palette.accent,
                    contentColor = palette.onAccent,
                    modifier = Modifier
                        .align(Alignment.BottomEnd)
                        .zIndex(11f)
                        .padding(end = 16.dp, bottom = bottomBarHeightDp + 16.dp)
                        .graphicsLayer {
                            val s = (0.90f + 0.10f * chromeProgress) * (1f + 0.08f * fabExpandProgress)
                            scaleX = s
                            scaleY = s
                            alpha = chromeProgress * (1f - fabExpandProgress)
                        }
                        .nordPressScale(fabInteraction, pressedScale = 0.94f),
                    elevation = FloatingActionButtonDefaults.elevation(
                        defaultElevation = 0.dp,
                        pressedElevation = 0.dp,
                        focusedElevation = 0.dp,
                        hoveredElevation = 0.dp,
                    ),
                ) {
                    Icon(
                        imageVector = DayNewIcons.Add,
                        contentDescription = fabDesc,
                        modifier = Modifier
                            .size(22.dp)
                            .graphicsLayer { rotationZ = 45f * fabExpandProgress },
                    )
                }
            }

            // 6. 新版本已下载完成非打扰提示条
            AnimatedVisibility(
                visible = updateState.showBanner && uiState.selectedPage != AppPage.SETTINGS,
                enter = fadeIn(tween(NordMotion.S)) + slideInVertically(tween(NordMotion.S)) { it / 2 },
                exit = fadeOut(tween(NordMotion.S)) + slideOutVertically(tween(NordMotion.S)) { it / 2 },
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .zIndex(14f)
                    .padding(start = 16.dp, end = 16.dp, bottom = bottomBarHeightDp + 12.dp),
            ) {
                Surface(
                    shape = RoundedCornerShape(12.dp),
                    color = palette.surface4,
                    shadowElevation = 2.dp,
                    border = BorderStroke(1.dp, palette.borderPopup),
                ) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(horizontal = 12.dp, vertical = 8.dp),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Box(
                            modifier = Modifier
                                .size(8.dp)
                                .clip(CircleShape)
                                .background(palette.accent),
                        )
                        Text(
                            text = "新版本 v${updateState.latestVersion} 已下载",
                            color = palette.textPrimary,
                            fontSize = 13.sp,
                            fontWeight = FontWeight.Medium,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                            modifier = Modifier.weight(1f),
                        )
                        TextButton(
                            onClick = {
                                haptics.tap()
                                onDismissUpdateBanner()
                            },
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 4.dp),
                        ) {
                            Text("稍后", fontSize = 12.sp, color = palette.textSecondary)
                        }
                        Button(
                            onClick = {
                                haptics.confirm()
                                onInstallUpdate()
                            },
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp),
                            colors = ButtonDefaults.buttonColors(
                                containerColor = palette.accent,
                                contentColor = palette.onAccent,
                            ),
                        ) {
                            Text("立即安装", fontSize = 12.sp)
                        }
                    }
                }
            }

            // 7. 底部轻量状态胶囊 Toast
            Box(
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .zIndex(15f)
                    .padding(
                        start = 20.dp,
                        end = 20.dp,
                        bottom = if (uiState.selectedPage == AppPage.SETTINGS) 24.dp else bottomBarHeightDp + 16.dp,
                    ),
            ) {
                AnimatedVisibility(
                    visible = uiState.toast != null,
                    enter = fadeIn(tween(NordMotion.S)) + slideInVertically(tween(NordMotion.S)) { it / 2 },
                    exit = fadeOut(tween(NordMotion.S)) + slideOutVertically(tween(NordMotion.S)) { it / 2 },
                ) {
                    uiState.toast?.let { notice ->
                        Surface(
                            shape = RoundedCornerShape(9999.dp),
                            color = palette.surface4,
                            shadowElevation = 4.dp,
                            border = BorderStroke(1.dp, palette.borderPopup),
                        ) {
                            Text(
                                text = notice.message,
                                color = palette.textPrimary,
                                fontSize = 13.sp,
                                fontWeight = FontWeight.Medium,
                                modifier = Modifier.padding(horizontal = 16.dp, vertical = 10.dp),
                            )
                        }
                    }
                }
            }
        }
    }

    uiState.focus.pendingIntervalSummary?.let { summary ->
        com.daynew.app.ui.components.IntervalSummarySheet(
            summary = summary,
            tags = uiState.activeTags,
            goals = uiState.activeGoals,
            onCommit = onCommitIntervalSummary,
            onDismiss = onDismissIntervalSummary,
        )
    }

    uiState.editingDraft?.let { draft ->
        ScheduleEditorSheet(
            draft = draft,
            goals = uiState.activeGoals,
            tags = uiState.activeTags,
            persons = uiState.activePersons,
            locations = uiState.activeLocations,
            onUpdateDraft = onUpdateDraft,
            onDismiss = onDismissEditor,
            onSave = onSaveEditor,
            onDelete = onDeleteEditor,
        )
    }

    uiState.editingGoalDraft?.let { goalDraft ->
        GoalEditorSheet(
            draft = goalDraft,
            onUpdateDraft = onUpdateGoalDraft,
            onDismiss = onDismissGoalEditor,
            onSave = onSaveGoalEditor,
            onDelete = onDeleteGoalEditor,
        )
    }

    uiState.editingTagDraft?.let { tagDraft ->
        TagEditorSheet(
            draft = tagDraft,
            onUpdateDraft = onUpdateTagDraft,
            onDismiss = onDismissTagEditor,
            onSave = onSaveTagEditor,
            onDelete = onDeleteTagEditor,
        )
    }

    uiState.editingPersonDraft?.let { personDraft ->
        SimpleNameEditorSheet(
            title = if (personDraft.id == null) "新建人物" else "编辑人物",
            label = "人物名称",
            placeholder = "例如：张三 / 导师",
            value = personDraft.name,
            isEditing = personDraft.id != null,
            deleteDescription = "删除人物",
            onValueChange = { v -> onUpdatePersonDraft { it.copy(name = v) } },
            onDismiss = onDismissPersonEditor,
            onSave = onSavePersonEditor,
            onDelete = onDeletePersonEditor,
        )
    }

    uiState.editingLocationDraft?.let { locationDraft ->
        SimpleNameEditorSheet(
            title = if (locationDraft.id == null) "新建地点" else "编辑地点",
            label = "地点名称",
            placeholder = "例如：图书馆 / 会议室 A",
            value = locationDraft.name,
            isEditing = locationDraft.id != null,
            deleteDescription = "删除地点",
            onValueChange = { v -> onUpdateLocationDraft { it.copy(name = v) } },
            onDismiss = onDismissLocationEditor,
            onSave = onSaveLocationEditor,
            onDelete = onDeleteLocationEditor,
        )
    }

    uiState.pendingEncryptedImport?.let { pending ->
        var unlockPassword by remember(pending.fileName, pending.manifest.exportedAt) { mutableStateOf("") }
        AlertDialog(
            onDismissRequest = {
                unlockPassword = ""
                onDismissEncryptedImport()
            },
            containerColor = palette.surface4,
            titleContentColor = palette.textPrimary,
            textContentColor = palette.textSecondary,
            shape = RoundedCornerShape(12.dp),
            title = {
                Text(
                    text = "解锁加密备份包",
                    fontSize = 16.sp,
                    fontWeight = FontWeight.SemiBold,
                )
            },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(
                        text = "文件：${pending.fileName}（来自 ${pending.manifest.platform} · v${pending.manifest.schemaVersion}）",
                        color = palette.textPrimary,
                        fontSize = 12.5.sp,
                    )
                    Text(
                        text = "该备份包包含加密数据（含云备份配置），请输入导出时设置的密码。",
                        fontSize = 12.sp,
                    )
                    OutlinedTextField(
                        value = unlockPassword,
                        onValueChange = { unlockPassword = it },
                        label = { Text("解密密码") },
                        singleLine = true,
                        visualTransformation = PasswordVisualTransformation(),
                        modifier = Modifier.fillMaxWidth(),
                    )
                    pending.errorMessage?.let { err ->
                        Text(
                            text = err,
                            color = palette.danger,
                            fontSize = 12.sp,
                        )
                    }
                }
            },
            dismissButton = {
                TextButton(
                    onClick = {
                        unlockPassword = ""
                        onDismissEncryptedImport()
                    },
                ) {
                    Text("取消", color = palette.textSecondary)
                }
            },
            confirmButton = {
                Button(
                    onClick = {
                        haptics.tap()
                        onUnlockEncryptedImport(unlockPassword)
                    },
                    shape = RoundedCornerShape(8.dp),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = palette.accent,
                        contentColor = palette.onAccent,
                    ),
                ) {
                    Text("解锁预览", fontWeight = FontWeight.SemiBold)
                }
            },
        )
    }

    uiState.pendingImportPreview?.let { preview ->
        AlertDialog(
            onDismissRequest = onDismissImportPreview,
            containerColor = palette.surface4,
            titleContentColor = palette.textPrimary,
            textContentColor = palette.textSecondary,
            shape = RoundedCornerShape(12.dp),
            title = {
                Text(
                    text = "确认导入数据",
                    fontSize = 16.sp,
                    fontWeight = FontWeight.SemiBold,
                )
            },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    Text(
                        text = "文件：${preview.fileName}",
                        color = palette.textPrimary,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.Medium,
                    )
                    Text(
                        text = "包含 ${preview.scheduleCount} 条日程 · ${preview.goalCount} 个目标 · ${preview.tagCount} 个标签 · ${preview.personCount} 位人物 · ${preview.locationCount} 个地点 · ${preview.presetCount} 个预设 · ${preview.completionCount} 条完成记录",
                        style = TextStyle(fontSize = 12.5.sp, fontFeatureSettings = "tnum"),
                    )
                    val extras = buildList {
                        if (preview.hasPreferences) add("通用偏好")
                        if (preview.hasCloudSync) add("云备份配置")
                    }
                    if (extras.isNotEmpty()) {
                        Text(
                            text = "附加恢复：${extras.joinToString("、")}（来源 ${preview.sourcePlatform} · v${preview.schemaVersion}）",
                            color = palette.accent,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Medium,
                        )
                    }
                    Text(
                        text = "导入前会自动在本地 backups/ 备份现有全部数据。推荐「按 ID 合并」，可与多端改动平滑融合。",
                        fontSize = 12.sp,
                    )
                }
            },
            dismissButton = {
                Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    TextButton(onClick = onDismissImportPreview) {
                        Text("取消", color = palette.textSecondary)
                    }
                    TextButton(
                        onClick = {
                            haptics.reject()
                            onConfirmImport(false)
                        },
                    ) {
                        Text("覆盖", color = palette.danger, fontWeight = FontWeight.SemiBold)
                    }
                }
            },
            confirmButton = {
                Button(
                    onClick = {
                        haptics.confirm()
                        onConfirmImport(true)
                    },
                    shape = RoundedCornerShape(8.dp),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = palette.accent,
                        contentColor = palette.onAccent,
                    ),
                ) {
                    Text("按 ID 合并", fontWeight = FontWeight.SemiBold)
                }
            },
        )
    }
}

@Composable
private fun DockMenuRow(
    title: String,
    subtitle: String?,
    icon: ImageVector,
    selected: Boolean,
    onClick: () -> Unit,
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .defaultMinSize(minHeight = 48.dp)
            .clip(RoundedCornerShape(12.dp))
            .background(if (selected) palette.selectionPill else Color.Transparent)
            .nordClickable(pressedScale = 0.985f) {
                haptics.tap()
                onClick()
            }
            .padding(horizontal = 12.dp, vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Icon(
            imageVector = icon,
            contentDescription = title,
            tint = if (selected) palette.accent else palette.textSecondary,
            modifier = Modifier.size(19.dp),
        )
        Column(verticalArrangement = Arrangement.spacedBy(1.dp)) {
            Text(
                text = title,
                color = if (selected) palette.textPrimary else palette.textSecondary,
                fontSize = 14.sp,
                fontWeight = if (selected) FontWeight.SemiBold else FontWeight.Medium,
            )
            if (subtitle != null) {
                Text(
                    text = subtitle,
                    color = palette.textSecondary,
                    style = TextStyle(fontSize = 11.sp, fontFeatureSettings = "tnum"),
                )
            }
        }
    }
}

@Composable
private fun ThemePackSwatchCard(
    pack: AppThemePack,
    selected: Boolean,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    val light = pack.lightPalette ?: pack.darkPalette!!
    val dark = pack.darkPalette ?: pack.lightPalette!!

    Surface(
        modifier = modifier
            .defaultMinSize(minHeight = 84.dp)
            .clip(RoundedCornerShape(10.dp))
            .nordClickable(onClick = onClick),
        shape = RoundedCornerShape(10.dp),
        color = if (selected) palette.accentTint else palette.surface3,
        border = BorderStroke(
            width = if (selected) 1.5.dp else 1.dp,
            color = if (selected) palette.accent else palette.borderSubtle,
        ),
        shadowElevation = 0.dp,
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 8.dp, vertical = 7.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp),
        ) {
            if (pack.isDual) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(34.dp)
                        .clip(RoundedCornerShape(6.dp)),
                ) {
                    ThemePreviewHalf(
                        preview = light,
                        modifier = Modifier
                            .weight(1f)
                            .fillMaxHeight(),
                    )
                    ThemePreviewHalf(
                        preview = dark,
                        modifier = Modifier
                            .weight(1f)
                            .fillMaxHeight(),
                    )
                }
            } else {
                ThemePreviewHalf(
                    preview = pack.primaryPreviewPalette,
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(34.dp)
                        .clip(RoundedCornerShape(6.dp)),
                )
            }

            Column(verticalArrangement = Arrangement.spacedBy(1.dp)) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                ) {
                    Text(
                        text = pack.displayName,
                        color = palette.textPrimary,
                        fontSize = 12.5.sp,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.weight(1f),
                    )
                    Surface(
                        shape = RoundedCornerShape(4.dp),
                        color = palette.surface2,
                        border = BorderStroke(0.5.dp, palette.borderSubtle),
                        shadowElevation = 0.dp,
                    ) {
                        Text(
                            text = pack.modeBadge,
                            color = if (selected) palette.accent else palette.textTertiary,
                            fontSize = 9.5.sp,
                            fontWeight = FontWeight.Medium,
                            modifier = Modifier.padding(horizontal = 4.dp, vertical = 1.dp),
                        )
                    }
                }
                Text(
                    text = pack.subtitle,
                    color = palette.textTertiary,
                    fontSize = 10.5.sp,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
            }
        }
    }
}

@Composable
private fun ThemePreviewHalf(
    preview: NordFrostPalette,
    modifier: Modifier = Modifier,
) {
    Box(
        modifier = modifier
            .background(preview.surface0)
            .padding(horizontal = 6.dp, vertical = 5.dp),
        contentAlignment = Alignment.CenterStart,
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(3.dp))
                .background(preview.surface2)
                .padding(horizontal = 5.dp, vertical = 3.dp),
            verticalArrangement = Arrangement.spacedBy(3.dp),
        ) {
            Box(
                modifier = Modifier
                    .width(24.dp)
                    .height(4.dp)
                    .clip(RoundedCornerShape(2.dp))
                    .background(preview.accent),
            )
            Box(
                modifier = Modifier
                    .fillMaxWidth(0.75f)
                    .height(3.dp)
                    .clip(RoundedCornerShape(1.5.dp))
                    .background(preview.textTertiary.copy(alpha = 0.48f)),
            )
        }
    }
}

@Composable
private fun SettingsPage(
    uiState: DayNewUiState,
    isDarkTheme: Boolean,
    onToggleTheme: () -> Unit,
    onSelectThemeMode: (Boolean?) -> Unit = {},
    onSelectThemePack: (AppThemePack) -> Unit = {},
    onSelectSyncProvider: (String) -> Unit,
    onTestWebDav: (String, String, String) -> Unit,
    onSaveWebDav: (String, String, String, Boolean) -> Unit,
    onTestS3: (String, String, String, String, String, String, Boolean) -> Unit,
    onSaveS3: (String, String, String, String, String, String, Boolean, Boolean) -> Unit,
    onToggleAutoSync: (Boolean) -> Unit,
    onSyncNow: () -> Unit,
    onRefreshPermissions: () -> Unit,
    onExportData: ((() -> OutputStream?, BackupExportOptions) -> Unit),
    onInspectImport: ((String, () -> InputStream?) -> Unit),
    onShowToast: (String) -> Unit,
    updateState: UpdateUiState = UpdateUiState(),
    autoCheckUpdateEnabled: Boolean = true,
    updateMirrorPrefix: String = "",
    onToggleAutoCheckUpdate: (Boolean) -> Unit = {},
    onSaveUpdateMirror: (String) -> Unit = {},
    onCheckUpdate: () -> Unit = {},
    onInstallUpdate: () -> Unit = {},
    onSetWorkHoursEnabled: (Boolean) -> Unit = {},
    onAddWorkHourSegment: () -> Unit = {},
    onUpdateWorkHourSegment: (Int, String, String) -> Unit = { _, _, _ -> },
    onRemoveWorkHourSegment: (Int) -> Unit = {},
    onResetWorkHours: () -> Unit = {},
    onUpdateIntervalMinutes: (Int, Int) -> Unit = { _, _ -> },
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    val context = LocalContext.current
    val syncStatus = uiState.syncStatus

    var selectedProvider by remember(syncStatus.syncProvider) { mutableStateOf(syncStatus.syncProvider) }
    var serverUrl by remember(syncStatus.serverUrl) { mutableStateOf(syncStatus.serverUrl) }
    var username by remember(syncStatus.username) { mutableStateOf(syncStatus.username) }
    var passwordInput by remember { mutableStateOf("") }
    var s3Endpoint by remember(syncStatus.s3Endpoint) { mutableStateOf(syncStatus.s3Endpoint) }
    var s3Bucket by remember(syncStatus.s3Bucket) { mutableStateOf(syncStatus.s3Bucket) }
    var s3Region by remember(syncStatus.s3Region) { mutableStateOf(syncStatus.s3Region) }
    var s3Prefix by remember(syncStatus.s3Prefix) { mutableStateOf(syncStatus.s3Prefix) }
    var s3AccessKeyId by remember(syncStatus.s3AccessKeyId) { mutableStateOf(syncStatus.s3AccessKeyId) }
    var s3SecretInput by remember { mutableStateOf("") }
    var s3ForcePathStyle by remember(syncStatus.s3ForcePathStyle) { mutableStateOf(syncStatus.s3ForcePathStyle) }
    var hasNotificationPerm by remember {
        mutableStateOf(ReminderNotificationHelper.hasNotificationPermission(context))
    }

    val notificationPermLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission(),
    ) { granted ->
        hasNotificationPerm = granted || ReminderNotificationHelper.hasNotificationPermission(context)
        onShowToast(if (hasNotificationPerm) "已授予通知权限" else "未授予通知权限，可在系统设置开启")
    }

    var showExportDialog by remember { mutableStateOf(false) }
    var pendingExportOptions by remember { mutableStateOf(BackupExportOptions()) }

    val exportDocLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.CreateDocument("application/zip"),
    ) { uri ->
        val opts = pendingExportOptions
        pendingExportOptions = BackupExportOptions()
        if (uri != null) {
            onExportData({ context.contentResolver.openOutputStream(uri) }, opts)
        }
    }

    if (showExportDialog) {
        var includeCloudSync by remember { mutableStateOf(false) }
        var exportPassword by remember { mutableStateOf("") }
        var exportPasswordConfirm by remember { mutableStateOf("") }
        val passwordError = when {
            !includeCloudSync -> null
            exportPassword.length < 8 -> "请设置至少 8 位加密密码"
            exportPassword != exportPasswordConfirm -> "两次输入的密码不一致"
            else -> null
        }
        AlertDialog(
            onDismissRequest = {
                exportPassword = ""
                exportPasswordConfirm = ""
                showExportDialog = false
            },
            containerColor = palette.surface4,
            titleContentColor = palette.textPrimary,
            textContentColor = palette.textSecondary,
            shape = RoundedCornerShape(12.dp),
            title = {
                Text("导出全部数据", fontSize = 16.sp, fontWeight = FontWeight.SemiBold)
            },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    Text(
                        text = "导出包（v2 .daynew.zip）默认包含全部业务数据与通用偏好，双端通用；不包含 MCP Token、窗口位置与本机设备 ID。",
                        fontSize = 12.sp,
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Column(
                            modifier = Modifier
                                .weight(1f)
                                .padding(end = 10.dp),
                            verticalArrangement = Arrangement.spacedBy(2.dp),
                        ) {
                            Text(
                                text = "包含云备份相关数据",
                                color = palette.textPrimary,
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                            )
                            Text(
                                text = "含 WebDAV / S3 账号与密码/密钥；勾选后强制加密",
                                fontSize = 11.5.sp,
                            )
                        }
                        Switch(
                            checked = includeCloudSync,
                            onCheckedChange = { checked ->
                                includeCloudSync = checked
                                if (!checked) {
                                    exportPassword = ""
                                    exportPasswordConfirm = ""
                                }
                            },
                        )
                    }
                    if (includeCloudSync) {
                        OutlinedTextField(
                            value = exportPassword,
                            onValueChange = { exportPassword = it },
                            label = { Text("设置导出密码（≥8 位）") },
                            singleLine = true,
                            visualTransformation = PasswordVisualTransformation(),
                            modifier = Modifier.fillMaxWidth(),
                        )
                        OutlinedTextField(
                            value = exportPasswordConfirm,
                            onValueChange = { exportPasswordConfirm = it },
                            label = { Text("确认密码") },
                            singleLine = true,
                            visualTransformation = PasswordVisualTransformation(),
                            modifier = Modifier.fillMaxWidth(),
                        )
                        Text(
                            text = "密码不会保存，忘记后无法解密恢复。",
                            color = palette.warning,
                            fontSize = 11.5.sp,
                        )
                        passwordError?.let { err ->
                            Text(text = err, color = palette.danger, fontSize = 12.sp)
                        }
                    }
                }
            },
            dismissButton = {
                TextButton(
                    onClick = {
                        exportPassword = ""
                        exportPasswordConfirm = ""
                        showExportDialog = false
                    },
                ) {
                    Text("取消", color = palette.textSecondary)
                }
            },
            confirmButton = {
                Button(
                    enabled = passwordError == null,
                    onClick = {
                        haptics.confirm()
                        pendingExportOptions = BackupExportOptions(
                            includeCloudSync = includeCloudSync,
                            password = if (includeCloudSync) exportPassword else null,
                        )
                        exportPassword = ""
                        exportPasswordConfirm = ""
                        showExportDialog = false
                        val stamp = LocalDate.now()
                        exportDocLauncher.launch("daynew-$stamp.daynew.zip")
                    },
                    shape = RoundedCornerShape(8.dp),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = palette.accent,
                        contentColor = palette.onAccent,
                    ),
                ) {
                    Text("选择位置并导出", fontWeight = FontWeight.SemiBold)
                }
            },
        )
    }

    val importDocLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.OpenDocument(),
    ) { uri ->
        if (uri != null) {
            val fileName = resolveDisplayName(context, uri)
            onInspectImport(fileName) { context.contentResolver.openInputStream(uri) }
        }
    }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .navigationBarsPadding(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        item {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = palette.surface2,
                shadowElevation = 0.dp,
                border = BorderStroke(1.dp, palette.borderSubtle),
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 16.dp, vertical = 14.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    val modeEnabled = uiState.themePack.isDual
                    Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(
                            text = "外观主题",
                            color = palette.textPrimary,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.SemiBold,
                        )
                        Text(
                            text = uiState.themePack.modeHint,
                            color = palette.textSecondary,
                            fontSize = 12.sp,
                        )
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        val options = listOf<Pair<Boolean?, String>>(
                            null to "跟随系统",
                            false to "浅色",
                            true to "深色",
                        )
                        options.forEach { (modeValue, label) ->
                            val selected = modeEnabled && uiState.isDarkThemeOverride == modeValue
                            Surface(
                                modifier = Modifier
                                    .weight(1f)
                                    .defaultMinSize(minHeight = 48.dp)
                                    .alpha(if (modeEnabled) 1f else 0.42f)
                                    .clip(RoundedCornerShape(8.dp))
                                    .clickable(enabled = modeEnabled) {
                                        haptics.tap()
                                        onSelectThemeMode(modeValue)
                                    },
                                shape = RoundedCornerShape(8.dp),
                                color = if (selected) palette.accentTint else palette.surface3,
                                border = BorderStroke(1.dp, if (selected) palette.accent else palette.borderSubtle),
                                shadowElevation = 0.dp,
                            ) {
                                Box(contentAlignment = Alignment.Center) {
                                    Text(
                                        text = label,
                                        color = when {
                                            !modeEnabled -> palette.textDisabled
                                            selected -> palette.accent
                                            else -> palette.textSecondary
                                        },
                                        fontSize = 13.sp,
                                        fontWeight = if (selected) FontWeight.SemiBold else FontWeight.Medium,
                                    )
                                }
                            }
                        }
                    }

                    HorizontalDivider(
                        modifier = Modifier.padding(vertical = 2.dp),
                        thickness = 1.dp,
                        color = palette.borderSubtle,
                    )

                    Text(
                        text = "双态主题 · 支持深浅切换",
                        color = palette.textTertiary,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Medium,
                    )
                    AppThemePack.dualPacks.chunked(2).forEach { rowPacks ->
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                        ) {
                            rowPacks.forEach { pack ->
                                ThemePackSwatchCard(
                                    pack = pack,
                                    selected = uiState.themePack == pack,
                                    modifier = Modifier.weight(1f),
                                    onClick = {
                                        haptics.tap()
                                        onSelectThemePack(pack)
                                    },
                                )
                            }
                            if (rowPacks.size < 2) {
                                Spacer(modifier = Modifier.weight(1f))
                            }
                        }
                    }

                    Text(
                        text = "单态主题 · 固定质感",
                        color = palette.textTertiary,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Medium,
                        modifier = Modifier.padding(top = 2.dp),
                    )
                    AppThemePack.singlePacks.chunked(2).forEach { rowPacks ->
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                        ) {
                            rowPacks.forEach { pack ->
                                ThemePackSwatchCard(
                                    pack = pack,
                                    selected = uiState.themePack == pack,
                                    modifier = Modifier.weight(1f),
                                    onClick = {
                                        haptics.tap()
                                        onSelectThemePack(pack)
                                    },
                                )
                            }
                            if (rowPacks.size < 2) {
                                Spacer(modifier = Modifier.weight(1f))
                            }
                        }
                    }
                }
            }
        }

        item {
            WorkHoursSettingsCard(
                enabled = uiState.workHoursEnabled,
                segments = uiState.workHoursSegments,
                errorText = uiState.workHoursError,
                onToggleEnabled = onSetWorkHoursEnabled,
                onAdd = onAddWorkHourSegment,
                onUpdate = onUpdateWorkHourSegment,
                onRemove = onRemoveWorkHourSegment,
                onReset = onResetWorkHours,
            )
        }

        item {
            var workText by remember(uiState.focusIntervalWorkMinutes) { mutableStateOf(uiState.focusIntervalWorkMinutes.toString()) }
            var breakText by remember(uiState.focusIntervalBreakMinutes) { mutableStateOf(uiState.focusIntervalBreakMinutes.toString()) }
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = palette.surface2,
                shadowElevation = 0.dp,
                border = BorderStroke(1.dp, palette.borderSubtle),
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Text(
                        text = "专注自动间歇节奏",
                        color = palette.textPrimary,
                        fontSize = 14.sp,
                        fontWeight = FontWeight.SemiBold,
                    )
                    Text(
                        text = "课程表模式每轮专注与休息时长（1–240 分钟），可跨端导出备份",
                        color = palette.textSecondary,
                        fontSize = 12.sp,
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        OutlinedTextField(
                            value = workText,
                            onValueChange = { workText = it.filter(Char::isDigit).take(3) },
                            label = { Text("专注(分)", fontSize = 11.5.sp) },
                            singleLine = true,
                            shape = RoundedCornerShape(8.dp),
                            modifier = Modifier.weight(1f),
                        )
                        OutlinedTextField(
                            value = breakText,
                            onValueChange = { breakText = it.filter(Char::isDigit).take(3) },
                            label = { Text("休息(分)", fontSize = 11.5.sp) },
                            singleLine = true,
                            shape = RoundedCornerShape(8.dp),
                            modifier = Modifier.weight(1f),
                        )
                        Button(
                            onClick = {
                                val w = (workText.toIntOrNull() ?: uiState.focusIntervalWorkMinutes).coerceIn(1, 240)
                                val b = (breakText.toIntOrNull() ?: uiState.focusIntervalBreakMinutes).coerceIn(1, 240)
                                workText = w.toString()
                                breakText = b.toString()
                                onUpdateIntervalMinutes(w, b)
                                onShowToast("已保存间歇节奏：$w / $b 分钟")
                            },
                            shape = RoundedCornerShape(8.dp),
                            colors = ButtonDefaults.buttonColors(
                                containerColor = palette.accent,
                                contentColor = palette.onAccent,
                            ),
                            modifier = Modifier.defaultMinSize(minHeight = 48.dp),
                        ) {
                            Text("保存", fontSize = 12.5.sp, fontWeight = FontWeight.SemiBold)
                        }
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        listOf(45 to 15, 25 to 5, 50 to 10).forEach { (w, b) ->
                            val selected = uiState.focusIntervalWorkMinutes == w && uiState.focusIntervalBreakMinutes == b
                            OutlinedButton(
                                onClick = {
                                    workText = w.toString()
                                    breakText = b.toString()
                                    onUpdateIntervalMinutes(w, b)
                                    onShowToast("已切换为 $w/$b 分钟")
                                },
                                shape = RoundedCornerShape(8.dp),
                                border = BorderStroke(1.dp, if (selected) palette.accent else palette.borderSubtle),
                                contentPadding = PaddingValues(horizontal = 10.dp, vertical = 6.dp),
                            ) {
                                Text(
                                    "$w/$b",
                                    color = if (selected) palette.accent else palette.textSecondary,
                                    style = TextStyle(fontFeatureSettings = "tnum", fontSize = 12.sp),
                                )
                            }
                        }
                    }
                }
            }
        }

        item {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = palette.surface2,
                shadowElevation = 0.dp,
                border = BorderStroke(1.dp, palette.borderSubtle),
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Column(
                            modifier = Modifier
                                .weight(1f)
                                .padding(end = 12.dp),
                            verticalArrangement = Arrangement.spacedBy(2.dp),
                        ) {
                            Text(
                                text = "云端多端同步（WebDAV / S3）",
                                color = palette.textPrimary,
                                fontSize = 14.sp,
                                fontWeight = FontWeight.SemiBold,
                            )
                            Text(
                                text = if (selectedProvider == "s3") {
                                    "兼容阿里云 OSS、Cloudflare R2、B2 与 MinIO，与电脑端共用 .json.gz 增量同步"
                                } else {
                                    "允许移动网络，15 分钟后台周期 + 切回前台/改动自动同步"
                                },
                                color = palette.textSecondary,
                                fontSize = 12.sp,
                            )
                        }
                        Switch(
                            checked = syncStatus.autoSyncEnabled,
                            onCheckedChange = onToggleAutoSync,
                        )
                    }

                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(10.dp))
                            .background(palette.surface3)
                            .padding(3.dp),
                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                    ) {
                        listOf("webdav" to "WebDAV", "s3" to "S3 / 阿里云 OSS").forEach { (key, label) ->
                            val active = selectedProvider == key
                            Box(
                                modifier = Modifier
                                    .weight(1f)
                                    .clip(RoundedCornerShape(8.dp))
                                    .background(if (active) palette.accentTint else Color.Transparent)
                                    .clickable {
                                        selectedProvider = key
                                        onSelectSyncProvider(key)
                                    }
                                    .padding(vertical = 8.dp),
                                contentAlignment = Alignment.Center,
                            ) {
                                Text(
                                    text = label,
                                    color = if (active) palette.accent else palette.textSecondary,
                                    fontSize = 12.5.sp,
                                    fontWeight = if (active) FontWeight.SemiBold else FontWeight.Medium,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                )
                            }
                        }
                    }

                    if (selectedProvider == "s3") {
                        OutlinedTextField(
                            value = s3Endpoint,
                            onValueChange = { s3Endpoint = it },
                            label = { Text("Endpoint") },
                            placeholder = { Text("https://s3.oss-cn-hangzhou.aliyuncs.com") },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                        )
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                        ) {
                            OutlinedTextField(
                                value = s3Bucket,
                                onValueChange = { s3Bucket = it },
                                label = { Text("Bucket") },
                                singleLine = true,
                                modifier = Modifier.weight(1.4f),
                            )
                            OutlinedTextField(
                                value = s3Region,
                                onValueChange = { s3Region = it },
                                label = { Text("地域(可留空)") },
                                placeholder = { Text("cn-hangzhou") },
                                singleLine = true,
                                modifier = Modifier.weight(1f),
                            )
                        }
                        OutlinedTextField(
                            value = s3Prefix,
                            onValueChange = { s3Prefix = it },
                            label = { Text("目录前缀") },
                            placeholder = { Text("DayNew/") },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                        )
                        OutlinedTextField(
                            value = s3AccessKeyId,
                            onValueChange = { s3AccessKeyId = it },
                            label = { Text("AccessKey ID") },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                        )
                        OutlinedTextField(
                            value = s3SecretInput,
                            onValueChange = { s3SecretInput = it },
                            label = {
                                Text(if (syncStatus.hasSavedS3Secret) "AccessKey Secret（留空保持已加密凭证）" else "AccessKey Secret")
                            },
                            visualTransformation = PasswordVisualTransformation(),
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                        )
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Column(
                                modifier = Modifier
                                    .weight(1f)
                                    .padding(end = 12.dp),
                                verticalArrangement = Arrangement.spacedBy(2.dp),
                            ) {
                                Text(
                                    text = "路径风格（Path-Style）",
                                    color = palette.textPrimary,
                                    fontSize = 13.sp,
                                    fontWeight = FontWeight.Medium,
                                )
                                Text(
                                    text = "阿里云 OSS 保持关闭；仅自建 MinIO 等需开启",
                                    color = palette.textSecondary,
                                    fontSize = 11.5.sp,
                                )
                            }
                            Switch(
                                checked = s3ForcePathStyle,
                                onCheckedChange = { s3ForcePathStyle = it },
                            )
                        }
                    } else {
                        OutlinedTextField(
                            value = serverUrl,
                            onValueChange = { serverUrl = it },
                            label = { Text("WebDAV 目录地址") },
                            placeholder = { Text("https://dav.jianguoyun.com/dav/DayNewSync/") },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                        )
                        OutlinedTextField(
                            value = username,
                            onValueChange = { username = it },
                            label = { Text("账号") },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                        )
                        OutlinedTextField(
                            value = passwordInput,
                            onValueChange = { passwordInput = it },
                            label = { Text(if (syncStatus.hasSavedPassword) "应用密码（留空保持已加密凭证）" else "应用专属密码") },
                            visualTransformation = PasswordVisualTransformation(),
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth(),
                        )
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        OutlinedButton(
                            onClick = {
                                if (selectedProvider == "s3") {
                                    onTestS3(s3Endpoint, s3Bucket, s3Region, s3Prefix, s3AccessKeyId, s3SecretInput, s3ForcePathStyle)
                                } else {
                                    onTestWebDav(serverUrl, username, passwordInput)
                                }
                            },
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f),
                        ) {
                            Text("测试连接", fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                        OutlinedButton(
                            onClick = {
                                if (selectedProvider == "s3") {
                                    onSaveS3(
                                        s3Endpoint,
                                        s3Bucket,
                                        s3Region,
                                        s3Prefix,
                                        s3AccessKeyId,
                                        s3SecretInput,
                                        s3ForcePathStyle,
                                        syncStatus.autoSyncEnabled,
                                    )
                                    s3SecretInput = ""
                                } else {
                                    onSaveWebDav(serverUrl, username, passwordInput, syncStatus.autoSyncEnabled)
                                    passwordInput = ""
                                }
                            },
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f),
                        ) {
                            Text("保存", fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                        Button(
                            onClick = onSyncNow,
                            enabled = !syncStatus.isSyncing,
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                            colors = ButtonDefaults.buttonColors(
                                containerColor = palette.accent,
                                contentColor = palette.onAccent,
                            ),
                            modifier = Modifier.weight(1f),
                        ) {
                            Text(
                                text = if (syncStatus.isSyncing) "同步中" else "立即同步",
                                fontSize = 12.5.sp,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                            )
                        }
                    }

                    if (syncStatus.lastSyncAt.isNotEmpty() || syncStatus.lastSyncSummary.isNotEmpty()) {
                        StatusRow(
                            "最近同步",
                            listOf(syncStatus.lastSyncAt, syncStatus.lastSyncSummary)
                                .filter { it.isNotBlank() }
                                .joinToString(" · "),
                        )
                    }
                    if (syncStatus.lastSyncError.isNotEmpty()) {
                        Text(
                            text = "上次异常：${syncStatus.lastSyncError}",
                            color = palette.danger,
                            fontSize = 12.sp,
                        )
                    }
                }
            }
        }

        item {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = palette.surface2,
                shadowElevation = 0.dp,
                border = BorderStroke(1.dp, palette.borderSubtle),
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Text(
                        text = "节点提醒与系统权限",
                        color = palette.textPrimary,
                        fontSize = 14.sp,
                        fontWeight = FontWeight.SemiBold,
                    )
                    StatusRow(
                        "通知权限",
                        if (hasNotificationPerm) "已允许" else "未允许（请点击授权）",
                    )
                    StatusRow(
                        "精确闹钟",
                        if (uiState.exactAlarmAllowed) "已授权（准时触发）" else "未授权（已降级非精确闹钟）",
                    )
                    StatusRow(
                        "后台省电豁免",
                        if (uiState.batteryOptimizationIgnored) "已豁免（无限制）" else "未豁免（息屏可能延迟）",
                    )
                    StatusRow(
                        "未来 8 天已预约提醒",
                        "${uiState.scheduledReminderCount} 条",
                    )
                    Text(
                        text = "提醒通知支持「完成」与「延后 10 分钟」快捷按钮；建议在系统省电设置中设为「无限制」。",
                        color = palette.textSecondary,
                        fontSize = 12.sp,
                    )
                    if ((!hasNotificationPerm && Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) ||
                        (!uiState.exactAlarmAllowed && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) ||
                        !uiState.batteryOptimizationIgnored
                    ) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                        ) {
                            if (!hasNotificationPerm && Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                                OutlinedButton(
                                    onClick = {
                                        notificationPermLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                                    },
                                    shape = RoundedCornerShape(8.dp),
                                    contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                                    modifier = Modifier.weight(1f),
                                ) {
                                    Text("申请通知", fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                }
                            }
                            if (!uiState.exactAlarmAllowed && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                                OutlinedButton(
                                    onClick = {
                                        val intent = Intent(Settings.ACTION_REQUEST_SCHEDULE_EXACT_ALARM).apply {
                                            data = Uri.parse("package:${context.packageName}")
                                        }
                                        runCatching { context.startActivity(intent) }
                                        onRefreshPermissions()
                                    },
                                    shape = RoundedCornerShape(8.dp),
                                    contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                                    modifier = Modifier.weight(1f),
                                ) {
                                    Text("精确闹钟", fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                }
                            }
                            if (!uiState.batteryOptimizationIgnored) {
                                OutlinedButton(
                                    onClick = {
                                        val directIntent = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS).apply {
                                            data = Uri.parse("package:${context.packageName}")
                                        }
                                        val opened = runCatching { context.startActivity(directIntent) }.isSuccess
                                        if (!opened) {
                                            runCatching {
                                                context.startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS))
                                            }
                                        }
                                        onRefreshPermissions()
                                    },
                                    shape = RoundedCornerShape(8.dp),
                                    contentPadding = PaddingValues(horizontal = 8.dp, vertical = 10.dp),
                                    modifier = Modifier.weight(1f),
                                ) {
                                    Text("电池豁免", fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                }
                            }
                        }
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        Button(
                            onClick = {
                                if (!ReminderNotificationHelper.hasNotificationPermission(context) &&
                                    Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU
                                ) {
                                    notificationPermLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                                } else {
                                    ReminderNotificationHelper.showTestNotification(context)
                                    onShowToast("已发送测试提醒通知")
                                }
                            },
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 10.dp, vertical = 10.dp),
                            colors = ButtonDefaults.buttonColors(
                                containerColor = palette.accent,
                                contentColor = palette.onAccent,
                            ),
                            modifier = Modifier.weight(1f),
                        ) {
                            Text("立即测试通知", fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                        OutlinedButton(
                            onClick = {
                                if (!ReminderNotificationHelper.hasNotificationPermission(context) &&
                                    Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU
                                ) {
                                    notificationPermLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                                } else {
                                    (context.applicationContext as? DayNewApplication)
                                        ?.alarmScheduler
                                        ?.scheduleTestBackgroundAlarm(10L)
                                    onShowToast("已预约 10 秒后提醒，请切回桌面或锁屏测试")
                                }
                            },
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 10.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f),
                        ) {
                            Text("10 秒后台测试", fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                    }
                }
            }
        }

        item {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = palette.surface2,
                shadowElevation = 0.dp,
                border = BorderStroke(1.dp, palette.borderSubtle),
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Text(
                        text = "本地原子存储与同步契约状态",
                        color = palette.textPrimary,
                        fontSize = 14.sp,
                        fontWeight = FontWeight.SemiBold,
                    )
                    StatusRow("设备标识", uiState.deviceId)
                    StatusRow("活跃日程", "${uiState.totalScheduleCount} 条")
                    StatusRow("完成日志（completions.ndjson）", "${uiState.completionsCount} 条")
                    Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(
                            text = "主数据路径",
                            color = palette.textSecondary,
                            fontSize = 12.sp,
                        )
                        Text(
                            text = uiState.dataDirPath,
                            color = palette.textPrimary,
                            style = TextStyle(fontSize = 12.sp, fontFeatureSettings = "tnum"),
                            maxLines = 2,
                            overflow = TextOverflow.Ellipsis,
                        )
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        OutlinedButton(
                            onClick = {
                                haptics.tap()
                                showExportDialog = true
                            },
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 10.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f),
                        ) {
                            Text("导出备份包", fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                        OutlinedButton(
                            onClick = {
                                haptics.tap()
                                importDocLauncher.launch(
                                    arrayOf(
                                        "application/zip",
                                        "application/octet-stream",
                                        "application/json",
                                        "*/*",
                                    )
                                )
                            },
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 10.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f),
                        ) {
                            Text("导入备份包", fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                    }
                }
            }
        }

        item {
            var mirrorInput by remember(updateMirrorPrefix) { mutableStateOf(updateMirrorPrefix) }
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = palette.surface2,
                shadowElevation = 0.dp,
                border = BorderStroke(1.dp, palette.borderSubtle),
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Column(
                            modifier = Modifier.weight(1f),
                            verticalArrangement = Arrangement.spacedBy(2.dp),
                        ) {
                            Text(
                                text = "应用更新",
                                color = palette.textPrimary,
                                fontSize = 14.sp,
                                fontWeight = FontWeight.SemiBold,
                            )
                            Text(
                                text = updateState.statusMessage,
                                color = palette.textSecondary,
                                fontSize = 12.sp,
                            )
                        }
                        Text(
                            text = if (updateState.currentVersion.isNotBlank()) "v${updateState.currentVersion}" else "",
                            color = palette.textSecondary,
                            style = TextStyle(
                                fontSize = 12.sp,
                                fontWeight = FontWeight.Medium,
                                fontFeatureSettings = "tnum",
                            ),
                        )
                    }

                    if (updateState.status == UpdateStatus.DOWNLOADING) {
                        LinearProgressIndicator(
                            progress = { (updateState.progressPercent / 100f).coerceIn(0f, 1f) },
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(4.dp)
                                .clip(RoundedCornerShape(2.dp)),
                            color = palette.accent,
                            trackColor = palette.surface3,
                        )
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Column(
                            modifier = Modifier
                                .weight(1f)
                                .padding(end = 12.dp),
                            verticalArrangement = Arrangement.spacedBy(2.dp),
                        ) {
                            Text(
                                text = "启动时自动检查并静默下载",
                                color = palette.textPrimary,
                                fontSize = 13.sp,
                                fontWeight = FontWeight.Medium,
                            )
                            Text(
                                text = "发现新版本时后台自动下载 APK，下完后提示安装",
                                color = palette.textSecondary,
                                fontSize = 11.5.sp,
                            )
                        }
                        Switch(
                            checked = autoCheckUpdateEnabled,
                            onCheckedChange = { enabled ->
                                haptics.tap()
                                onToggleAutoCheckUpdate(enabled)
                            },
                        )
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        OutlinedTextField(
                            value = mirrorInput,
                            onValueChange = { mirrorInput = it },
                            label = { Text("GitHub 镜像前缀（可选）", fontSize = 12.sp) },
                            placeholder = { Text("留空直连，如 https://gh-proxy.com/", fontSize = 12.sp) },
                            singleLine = true,
                            modifier = Modifier.weight(1f),
                        )
                        OutlinedButton(
                            onClick = {
                                haptics.tap()
                                onSaveUpdateMirror(mirrorInput)
                            },
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 12.dp, vertical = 12.dp),
                        ) {
                            Text("保存", fontSize = 12.5.sp)
                        }
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        OutlinedButton(
                            onClick = {
                                haptics.tap()
                                onCheckUpdate()
                            },
                            enabled = !updateState.isBusy,
                            shape = RoundedCornerShape(8.dp),
                            contentPadding = PaddingValues(horizontal = 10.dp, vertical = 10.dp),
                            modifier = Modifier.weight(1f),
                        ) {
                            val checkLabel = when (updateState.status) {
                                UpdateStatus.CHECKING -> "检查中…"
                                UpdateStatus.DOWNLOADING -> "下载中 ${updateState.progressPercent}%"
                                else -> "检查更新"
                            }
                            Text(checkLabel, fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                        if (updateState.isReadyToInstall) {
                            Button(
                                onClick = {
                                    haptics.confirm()
                                    onInstallUpdate()
                                },
                                shape = RoundedCornerShape(8.dp),
                                contentPadding = PaddingValues(horizontal = 10.dp, vertical = 10.dp),
                                colors = ButtonDefaults.buttonColors(
                                    containerColor = palette.accent,
                                    contentColor = palette.onAccent,
                                ),
                                modifier = Modifier.weight(1f),
                            ) {
                                Text("立即安装新版本", fontSize = 12.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            }
                        }
                    }
                }
            }
        }
    }
}

private fun resolveDisplayName(context: Context, uri: Uri): String {
    context.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c ->
        if (c.moveToFirst()) {
            val idx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME)
            if (idx >= 0) {
                val name = c.getString(idx)
                if (!name.isNullOrBlank()) return name
            }
        }
    }
    return uri.lastPathSegment ?: "backup.daynew.zip"
}

@Composable
private fun StatusRow(label: String, value: String) {
    val palette = LocalNordPalette.current
    Row(
        modifier = Modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(text = label, color = palette.textSecondary, fontSize = 12.5.sp)
        Text(
            text = value,
            color = palette.textPrimary,
            style = TextStyle(
                fontSize = 12.5.sp,
                fontWeight = FontWeight.Medium,
                fontFeatureSettings = "tnum",
            ),
        )
    }
}

private tailrec fun Context.findActivity(): Activity? = when (this) {
    is Activity -> this
    is ContextWrapper -> baseContext.findActivity()
    else -> null
}

@Composable
private fun WorkHoursSettingsCard(
    enabled: Boolean,
    segments: List<com.daynew.sync.WorkHourSegmentDto>,
    errorText: String?,
    onToggleEnabled: (Boolean) -> Unit,
    onAdd: () -> Unit,
    onUpdate: (Int, String, String) -> Unit,
    onRemove: (Int) -> Unit,
    onReset: () -> Unit,
) {
    val palette = LocalNordPalette.current
    var editingSlot by remember { mutableStateOf<Pair<Int, Boolean>?>(null) }

    Surface(
        shape = RoundedCornerShape(12.dp),
        color = palette.surface2,
        shadowElevation = 0.dp,
        border = BorderStroke(1.dp, palette.borderSubtle),
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 16.dp, vertical = 14.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Column(modifier = Modifier.weight(1f).padding(end = 12.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text(
                        text = "时间轴工作时段",
                        color = palette.textPrimary,
                        fontSize = 14.sp,
                        fontWeight = FontWeight.SemiBold,
                    )
                    Text(
                        text = "在时间轴背景略突出显示工作/学习时段，支持导出与跨端同步",
                        color = palette.textSecondary,
                        fontSize = 12.sp,
                    )
                }
                Switch(
                    checked = enabled,
                    onCheckedChange = {
                        editingSlot = null
                        onToggleEnabled(it)
                    },
                )
            }

            if (enabled) {
                segments.forEachIndexed { idx, seg ->
                    val startActive = editingSlot == (idx to true)
                    val endActive = editingSlot == (idx to false)
                    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            com.daynew.app.ui.components.TimeTriggerCard(
                                label = "开始",
                                valueText = seg.start,
                                hasValue = true,
                                active = startActive,
                                onClick = { editingSlot = if (startActive) null else (idx to true) },
                                modifier = Modifier.weight(1f),
                            )
                            Text(text = "–", color = palette.textSecondary, fontSize = 14.sp)
                            com.daynew.app.ui.components.TimeTriggerCard(
                                label = "结束",
                                valueText = seg.end,
                                hasValue = true,
                                active = endActive,
                                onClick = { editingSlot = if (endActive) null else (idx to false) },
                                modifier = Modifier.weight(1f),
                            )
                            Surface(
                                shape = RoundedCornerShape(8.dp),
                                color = palette.surface3,
                                border = BorderStroke(1.dp, palette.borderSubtle),
                                shadowElevation = 0.dp,
                                modifier = Modifier
                                    .defaultMinSize(minWidth = 48.dp, minHeight = 48.dp)
                                    .clickable {
                                        editingSlot = null
                                        onRemove(idx)
                                    },
                            ) {
                                Box(contentAlignment = Alignment.Center) {
                                    Text(text = "删", color = palette.textSecondary, fontSize = 12.sp)
                                }
                            }
                        }

                        if (startActive || endActive) {
                            val raw = if (startActive) seg.start else seg.end
                            val fallback = if (startActive) (9 to 0) else (18 to 0)
                            val (initH, initM) = com.daynew.app.ui.components.parseHourMinute(raw, allow2400 = endActive) ?: fallback
                            Surface(
                                shape = RoundedCornerShape(10.dp),
                                color = palette.surface3,
                                border = BorderStroke(1.dp, palette.borderSubtle),
                                shadowElevation = 0.dp,
                                modifier = Modifier.fillMaxWidth(),
                            ) {
                                Column(
                                    modifier = Modifier.padding(10.dp),
                                    verticalArrangement = Arrangement.spacedBy(6.dp),
                                ) {
                                    Row(
                                        modifier = Modifier.fillMaxWidth(),
                                        horizontalArrangement = Arrangement.SpaceBetween,
                                        verticalAlignment = Alignment.CenterVertically,
                                    ) {
                                        Text(
                                            text = if (startActive) "调整开始时间" else "调整结束时间（可选 24:00）",
                                            color = palette.textPrimary,
                                            fontSize = 12.sp,
                                            fontWeight = FontWeight.SemiBold,
                                        )
                                        Text(
                                            text = "完成",
                                            color = palette.accent,
                                            fontSize = 12.sp,
                                            fontWeight = FontWeight.SemiBold,
                                            modifier = Modifier
                                                .clickable { editingSlot = null }
                                                .padding(horizontal = 8.dp, vertical = 4.dp),
                                        )
                                    }
                                    key(idx, startActive) {
                                        com.daynew.app.ui.components.TimeWheelPicker(
                                            initialHour = initH,
                                            initialMinute = initM,
                                            allow2400 = endActive,
                                            onTimeChanged = { h, m ->
                                                val formatted = com.daynew.app.ui.components.formatHourMinute(h, m, allow2400 = endActive)
                                                if (startActive) onUpdate(idx, formatted, seg.end)
                                                else onUpdate(idx, seg.start, formatted)
                                            },
                                        )
                                    }
                                }
                            }
                        }
                    }
                }

                errorText?.let { err ->
                    Text(text = err, color = palette.danger, fontSize = 11.5.sp)
                }

                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Surface(
                        shape = RoundedCornerShape(8.dp),
                        color = palette.surface3,
                        border = BorderStroke(1.dp, palette.borderSubtle),
                        shadowElevation = 0.dp,
                        modifier = Modifier
                            .defaultMinSize(minHeight = 40.dp)
                            .clickable(onClick = onAdd),
                    ) {
                        Box(contentAlignment = Alignment.Center, modifier = Modifier.padding(horizontal = 12.dp)) {
                            Text(text = "＋ 添加时段", color = palette.accent, fontSize = 12.5.sp, fontWeight = FontWeight.SemiBold)
                        }
                    }
                    Surface(
                        shape = RoundedCornerShape(8.dp),
                        color = palette.surface3,
                        border = BorderStroke(1.dp, palette.borderSubtle),
                        shadowElevation = 0.dp,
                        modifier = Modifier
                            .defaultMinSize(minHeight = 40.dp)
                            .clickable {
                                editingSlot = null
                                onReset()
                            },
                    ) {
                        Box(contentAlignment = Alignment.Center, modifier = Modifier.padding(horizontal = 12.dp)) {
                            Text(text = "恢复默认", color = palette.textSecondary, fontSize = 12.5.sp, fontWeight = FontWeight.Medium)
                        }
                    }
                }
            }
        }
    }
}
