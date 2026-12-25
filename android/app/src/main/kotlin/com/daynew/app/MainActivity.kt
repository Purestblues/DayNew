package com.daynew.app

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.lifecycle.ViewModelProvider
import com.daynew.app.alarm.ReminderNotificationHelper
import com.daynew.app.data.LaneKind
import com.daynew.app.focus.FocusAlarm
import com.daynew.app.ui.main.AppPage
import com.daynew.app.sync.SyncWorkScheduler
import com.daynew.app.ui.main.BottomTab
import com.daynew.app.ui.main.DayNewAppScreen
import com.daynew.app.ui.main.MainScreenViewModel
import kotlinx.coroutines.launch

class MainActivity : ComponentActivity() {
    private val app: DayNewApplication
        get() = applicationContext as DayNewApplication

    private lateinit var viewModel: MainScreenViewModel

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        viewModel = ViewModelProvider(
            this,
            MainScreenViewModel.factory(
                repository = app.repository,
                syncCoordinator = app.syncCoordinator,
                alarmScheduler = app.alarmScheduler,
                uiPreferences = app.uiPreferences,
                focusController = app.focusController,
                syncPreferences = app.syncPreferences,
            ),
        )[MainScreenViewModel::class.java]

        handleLaunchIntent(intent)

        setContent {
            DayNewAppScreen(viewModel = viewModel)
        }
    }

    override fun onStart() {
        super.onStart()
        app.appScope.launch {
            viewModel.refreshPermissionsState()
            if (app.syncPreferences.currentConfig().autoSyncEnabled && app.syncPreferences.isConfigured()) {
                SyncWorkScheduler.enqueueDebounced(this@MainActivity, delaySeconds = 0L)
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleLaunchIntent(intent)
    }

    override fun onStop() {
        super.onStop()
        app.repository.flush()
    }

    private fun handleLaunchIntent(intent: Intent?) {
        if (intent == null) return
        if (intent.getBooleanExtra(FocusAlarm.EXTRA_OPEN_FOCUS, false)) {
            viewModel.selectPage(AppPage.FOCUS)
            val endFree = intent.getBooleanExtra(FocusAlarm.EXTRA_END_FREE_FOCUS, false)
            val endInterval = intent.getBooleanExtra(FocusAlarm.EXTRA_END_INTERVAL_FOCUS, false)
            intent.removeExtra(FocusAlarm.EXTRA_OPEN_FOCUS)
            intent.removeExtra(FocusAlarm.EXTRA_END_FREE_FOCUS)
            intent.removeExtra(FocusAlarm.EXTRA_END_INTERVAL_FOCUS)
            if (endInterval) viewModel.endActiveIntervalFocusFromNotification()
            else if (endFree) viewModel.endActiveFreeFocusFromNotification()
            return // Focus notifications never route to the schedule editor.
        }
        val laneName = intent.getStringExtra(EXTRA_OPEN_LANE)
        if (!laneName.isNullOrBlank()) {
            runCatching { LaneKind.valueOf(laneName) }.getOrNull()?.let { lane ->
                viewModel.selectTab(BottomTab.OVERVIEW)
                viewModel.selectLane(lane)
            }
            intent.removeExtra(EXTRA_OPEN_LANE)
        }

        val openPageName = intent.getStringExtra(EXTRA_OPEN_PAGE)
        if (!openPageName.isNullOrBlank()) {
            when (openPageName.lowercase()) {
                "deadlines" -> viewModel.selectPage(AppPage.DEADLINES)
                "timeline" -> viewModel.selectPage(AppPage.TIMELINE)
                "goals" -> viewModel.selectPage(AppPage.GOALS)
                "overview" -> viewModel.selectPage(AppPage.OVERVIEW)
            }
            intent.removeExtra(EXTRA_OPEN_PAGE)
        }

        val goalId = intent.getStringExtra(EXTRA_GOAL_ID)
        if (!goalId.isNullOrBlank()) {
            viewModel.selectPage(AppPage.GOALS)
            viewModel.openEditGoalSheet(goalId)
            intent.removeExtra(EXTRA_GOAL_ID)
        }

        val scheduleId = intent.getStringExtra(ReminderNotificationHelper.EXTRA_SCHEDULE_ID)
        if (!scheduleId.isNullOrBlank()) {
            viewModel.openScheduleFromNotification(scheduleId)
            intent.removeExtra(ReminderNotificationHelper.EXTRA_SCHEDULE_ID)
        }

        if (intent.getBooleanExtra(EXTRA_OPEN_CREATE, false)) {
            viewModel.selectTab(BottomTab.OVERVIEW)
            viewModel.openCreateSheet(LaneKind.TODAY)
            intent.removeExtra(EXTRA_OPEN_CREATE)
        }
    }

    companion object {
        const val EXTRA_OPEN_LANE = "extra_open_lane"
        const val EXTRA_OPEN_CREATE = "extra_open_create"
        const val EXTRA_OPEN_PAGE = "extra_open_page"
        const val EXTRA_GOAL_ID = "extra_goal_id"
    }
}
