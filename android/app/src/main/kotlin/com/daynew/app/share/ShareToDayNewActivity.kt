package com.daynew.app.share

import android.content.Intent
import android.os.Bundle
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalView
import androidx.core.view.WindowCompat
import com.daynew.app.DayNewApplication
import com.daynew.app.data.LaneKind
import com.daynew.app.data.LaneRules
import com.daynew.app.data.ScheduleDraft
import com.daynew.app.ui.components.ScheduleEditorSheet
import com.daynew.app.ui.theme.AppThemePack
import com.daynew.app.ui.theme.NordFrostTheme
import com.daynew.sync.RemindRules
import java.time.LocalDate

/**
 * 系统分享快录 & 桌面快速新建透明弹窗：
 * 响应 ACTION_SEND (text/plain) 与内部 QUICK_CAPTURE，统一复用 ScheduleEditorSheet。
 */
class ShareToDayNewActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()

        val app = applicationContext as DayNewApplication
        val subject = intent?.getStringExtra(Intent.EXTRA_SUBJECT)
        val sharedText = intent?.getStringExtra(Intent.EXTRA_TEXT)
        val parsed = ShareTextParser.parse(subject, sharedText)
        val themeOverride = app.uiPreferences.getDarkThemeOverride()
        val themePack = AppThemePack.fromId(app.uiPreferences.getThemePackId())

        setContent {
            val isDark = themePack.resolveEffectiveDark(themeOverride, isSystemInDarkTheme())
            val view = LocalView.current
            if (!view.isInEditMode) {
                SideEffect {
                    val controller = WindowCompat.getInsetsController(window, view)
                    controller.isAppearanceLightStatusBars = !isDark
                    controller.isAppearanceLightNavigationBars = !isDark
                }
            }

            val store = remember { app.repository.currentStore() }
            val activeGoals = remember(store) { store.goals.filter { !it.del } }
            val activeTags = remember(store) { store.tags.filter { !it.del } }
            val activePersons = remember(store) { store.persons.filter { !it.del } }
            val activeLocations = remember(store) { store.locations.filter { !it.del } }

            var draft by remember {
                mutableStateOf(
                    ScheduleDraft(
                        title = parsed.title,
                        note = parsed.note,
                        lane = LaneKind.TODAY,
                        initialLane = LaneKind.TODAY,
                        hasDueDate = true,
                        useExactDate = false,
                        dueDate = LaneRules.dueForLane(LaneKind.TODAY, LocalDate.now()),
                        remind = RemindRules.DEFAULT,
                    ),
                )
            }

            NordFrostTheme(themePack = themePack, darkTheme = isDark) {
                ScheduleEditorSheet(
                    draft = draft,
                    goals = activeGoals,
                    tags = activeTags,
                    persons = activePersons,
                    locations = activeLocations,
                    onUpdateDraft = { transform -> draft = transform(draft) },
                    onDismiss = { finish() },
                    onSave = {
                        val saved = app.repository.upsertSchedule(draft)
                        app.repository.flush()
                        Toast.makeText(
                            this@ShareToDayNewActivity,
                            "已保存 · ${saved.title}",
                            Toast.LENGTH_SHORT,
                        ).show()
                        finish()
                    },
                    onDelete = { finish() },
                )
            }
        }
    }

    companion object {
        const val ACTION_QUICK_CAPTURE = "com.daynew.app.action.QUICK_CAPTURE"
    }
}
