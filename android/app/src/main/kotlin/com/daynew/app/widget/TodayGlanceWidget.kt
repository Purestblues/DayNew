package com.daynew.app.widget

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.runtime.Composable
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.LocalSize
import androidx.glance.action.actionParametersOf
import androidx.glance.action.clickable
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.SizeMode
import androidx.glance.appwidget.action.actionRunCallback
import androidx.glance.appwidget.action.actionStartActivity
import androidx.glance.appwidget.appWidgetBackground
import androidx.glance.appwidget.cornerRadius
import androidx.glance.appwidget.lazy.LazyColumn
import androidx.glance.appwidget.lazy.items
import androidx.glance.appwidget.provideContent
import androidx.glance.background
import androidx.glance.color.ColorProvider
import androidx.glance.unit.ColorProvider as GlanceColorProvider
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxHeight
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.layout.size
import androidx.glance.layout.width
import androidx.glance.text.FontWeight
import androidx.glance.text.Text
import androidx.glance.text.TextStyle
import com.daynew.app.DayNewApplication
import com.daynew.app.MainActivity
import com.daynew.app.R
import com.daynew.app.alarm.ReminderNotificationHelper
import com.daynew.app.data.LaneKind
import com.daynew.app.data.LaneRules
import com.daynew.app.share.ShareToDayNewActivity
import com.daynew.app.ui.theme.AppThemePack
import com.daynew.app.ui.theme.ThemeModeSupport
import com.daynew.sync.DeadlineRules
import com.daynew.sync.ScheduleDto
import com.daynew.sync.StoreDto
import com.daynew.sync.isEnded
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime

internal data class NordWidgetColorSet(
    val surface0: GlanceColorProvider,
    val surface2: GlanceColorProvider,
    val surface3: GlanceColorProvider,
    val borderSubtle: GlanceColorProvider,
    val accent: GlanceColorProvider,
    val onAccent: GlanceColorProvider,
    val textPrimary: GlanceColorProvider,
    val textSecondary: GlanceColorProvider,
    val danger: GlanceColorProvider,
    val dangerBg: GlanceColorProvider,
)

internal object NordWidgetColors {
    fun forTheme(pack: AppThemePack, darkOverride: Boolean?): NordWidgetColorSet {
        val lightPal = when {
            !pack.isDual -> pack.paletteFor(pack.modeSupport == ThemeModeSupport.DARK_ONLY)
            darkOverride != null -> pack.paletteFor(darkOverride)
            else -> pack.paletteFor(false)
        }
        val darkPal = when {
            !pack.isDual -> pack.paletteFor(pack.modeSupport == ThemeModeSupport.DARK_ONLY)
            darkOverride != null -> pack.paletteFor(darkOverride)
            else -> pack.paletteFor(true)
        }
        return NordWidgetColorSet(
            surface0 = ColorProvider(lightPal.surface0, darkPal.surface0),
            surface2 = ColorProvider(lightPal.surface2, darkPal.surface2),
            surface3 = ColorProvider(lightPal.surface3, darkPal.surface3),
            borderSubtle = ColorProvider(lightPal.borderSubtle, darkPal.borderSubtle),
            accent = ColorProvider(lightPal.accent, darkPal.accent),
            onAccent = ColorProvider(lightPal.onAccent, darkPal.onAccent),
            textPrimary = ColorProvider(lightPal.textPrimary, darkPal.textPrimary),
            textSecondary = ColorProvider(lightPal.textSecondary, darkPal.textSecondary),
            danger = ColorProvider(lightPal.danger, darkPal.danger),
            dangerBg = ColorProvider(lightPal.dangerTint, darkPal.dangerTint),
        )
    }
}

internal data class WidgetTaskItem(
    val dto: ScheduleDto,
    val isOverdue: Boolean,
    val timeLabel: String?,
)

internal enum class WidgetDeadlineKind { SCHEDULE, GOAL, GOAL_NODE }

internal data class WidgetDeadlineItem(
    val key: String,
    val title: String,
    val kind: WidgetDeadlineKind,
    val targetId: String,
    val dueDate: LocalDate,
    val dueTime: LocalTime?,
    val isOverdue: Boolean,
    val dueLabel: String,
)

internal data class TodayWidgetProjection(
    val leftItems: List<WidgetTaskItem>,
    val overdueCount: Int,
    val totalTodayPending: Int,
    val rightDeadlines: List<WidgetDeadlineItem>,
    val totalDeadlinePending: Int,
)

/** 纯函数投影（可由 JVM 单元测试直接校验）：左栏置顶逾期 + 今日日程；右栏混合日程/目标/子目标 DDL。 */
internal object TodayWidgetProjector {
    const val MAX_LEFT = 12
    const val MAX_RIGHT = 12

    fun project(store: StoreDto?, now: LocalDateTime): TodayWidgetProjection {
        val today = now.toLocalDate()
        val nowTime = now.toLocalTime()

        val overdueTasks = mutableListOf<ScheduleDto>()
        val todayTasks = mutableListOf<ScheduleDto>()
        val deadlines = mutableListOf<WidgetDeadlineItem>()

        for (item in store?.schedules.orEmpty()) {
            if (item.del || item.isEnded) continue
            when (LaneRules.laneFor(item, now)) {
                LaneKind.OVERDUE -> overdueTasks.add(item)
                LaneKind.TODAY -> todayTasks.add(item)
                else -> Unit
            }

            val parsed = DeadlineRules.parseDue(item.due)
            val d = parsed.date
            if (d != null && (item.start.isNullOrBlank() || parsed.dueTime != null)) {
                val overdue = d.isBefore(today) || (d == today && parsed.dueTime != null && !nowTime.isBefore(parsed.dueTime))
                deadlines.add(
                    WidgetDeadlineItem(
                        key = "s:${item.id}",
                        title = item.title.ifBlank { "未命名日程" },
                        kind = WidgetDeadlineKind.SCHEDULE,
                        targetId = item.id,
                        dueDate = d,
                        dueTime = parsed.dueTime,
                        isOverdue = overdue,
                        dueLabel = formatDeadlineLabel(d, parsed.dueTime, today, overdue),
                    ),
                )
            }
        }

        for (goal in store?.goals.orEmpty()) {
            if (goal.del) continue
            if (!goal.isCompleted) {
                val parsedGoal = DeadlineRules.parseDue(goal.due)
                parsedGoal.date?.let { d ->
                    val overdue = d.isBefore(today) || (d == today && parsedGoal.dueTime != null && !nowTime.isBefore(parsedGoal.dueTime))
                    deadlines.add(
                        WidgetDeadlineItem(
                            key = "g:${goal.id}",
                            title = goal.title.ifBlank { "未命名目标" },
                            kind = WidgetDeadlineKind.GOAL,
                            targetId = goal.id,
                            dueDate = d,
                            dueTime = parsedGoal.dueTime,
                            isOverdue = overdue,
                            dueLabel = formatDeadlineLabel(d, parsedGoal.dueTime, today, overdue),
                        ),
                    )
                }
            }
            if (goal.isCompleted) continue
            for (node in goal.nodes) {
                if (node.isCompleted) continue
                val parsedNode = DeadlineRules.parseDue(node.due)
                parsedNode.date?.let { d ->
                    val overdue = d.isBefore(today) || (d == today && parsedNode.dueTime != null && !nowTime.isBefore(parsedNode.dueTime))
                    deadlines.add(
                        WidgetDeadlineItem(
                            key = "n:${goal.id}:${node.id}",
                            title = node.title.ifBlank { "未命名节点" },
                            kind = WidgetDeadlineKind.GOAL_NODE,
                            targetId = goal.id,
                            dueDate = d,
                            dueTime = parsedNode.dueTime,
                            isOverdue = overdue,
                            dueLabel = formatDeadlineLabel(d, parsedNode.dueTime, today, overdue),
                        ),
                    )
                }
            }
        }

        overdueTasks.sortWith(compareBy<ScheduleDto> { it.due ?: "" }.thenBy { it.order })
        todayTasks.sortWith(
            compareBy<ScheduleDto> { it.start.isNullOrBlank() }
                .thenBy { it.start ?: "99:99" }
                .thenBy { it.order }
                .thenBy { it.id },
        )

        val leftItems = (overdueTasks.map { WidgetTaskItem(it, true, formatTaskTime(it)) } +
            todayTasks.map { WidgetTaskItem(it, false, formatTaskTime(it)) })
            .take(MAX_LEFT)

        deadlines.sortWith(
            compareBy<WidgetDeadlineItem> { !it.isOverdue }
                .thenBy { it.dueDate }
                .thenBy { it.dueTime ?: LocalTime.of(23, 59) }
                .thenBy { it.title },
        )

        return TodayWidgetProjection(
            leftItems = leftItems,
            overdueCount = overdueTasks.size,
            totalTodayPending = overdueTasks.size + todayTasks.size,
            rightDeadlines = deadlines.take(MAX_RIGHT),
            totalDeadlinePending = deadlines.size,
        )
    }

    private fun formatTaskTime(item: ScheduleDto): String? {
        val start = item.start
        val end = item.end
        if (!start.isNullOrBlank()) {
            return if (!end.isNullOrBlank()) "$start-$end" else start
        }
        val (_, dueTime) = DeadlineRules.parseDue(item.due)
        return dueTime?.let { DeadlineRules.formatClock(it) }
    }

    fun formatDeadlineLabel(date: LocalDate, time: LocalTime?, today: LocalDate, isOverdue: Boolean): String {
        val timePart = time?.let { " " + DeadlineRules.formatClock(it) } ?: ""
        val datePart = when {
            date == today -> "今天"
            date == today.plusDays(1) -> "明天"
            date.year == today.year -> "%02d-%02d".format(date.monthValue, date.dayOfMonth)
            else -> "%04d-%02d-%02d".format(date.year, date.monthValue, date.dayOfMonth)
        }
        return if (isOverdue && date != today) "逾期 $datePart$timePart" else if (isOverdue) "逾期$timePart" else "$datePart$timePart"
    }
}

class TodayGlanceWidget : GlanceAppWidget() {
    override val sizeMode: SizeMode = SizeMode.Exact

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val app = context.applicationContext as? DayNewApplication
        val now = LocalDateTime.now()
        val projection = TodayWidgetProjector.project(app?.repository?.currentStore(), now)
        val pack = AppThemePack.fromId(app?.uiPreferences?.getThemePackId())
        val darkOverride = app?.uiPreferences?.getDarkThemeOverride()
        val colors = NordWidgetColors.forTheme(pack, darkOverride)

        provideContent {
            TodayWidgetContent(context = context, data = projection, colors = colors)
        }
    }
}

@Composable
private fun TodayWidgetContent(
    context: Context,
    data: TodayWidgetProjection,
    colors: NordWidgetColorSet,
) {
    val openTodayIntent = Intent(context, MainActivity::class.java).apply {
        flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
        this.data = Uri.parse("daynew://widget/lane/today")
        putExtra(MainActivity.EXTRA_OPEN_LANE, LaneKind.TODAY.name)
    }
    val openDeadlinesIntent = Intent(context, MainActivity::class.java).apply {
        flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
        this.data = Uri.parse("daynew://widget/page/deadlines")
        putExtra(MainActivity.EXTRA_OPEN_PAGE, "deadlines")
    }
    val quickCreateIntent = Intent(context, ShareToDayNewActivity::class.java).apply {
        action = ShareToDayNewActivity.ACTION_QUICK_CAPTURE
        this.data = Uri.parse("daynew://widget/quick-capture")
        flags = Intent.FLAG_ACTIVITY_NEW_TASK
    }

    val splitTwoPanes = LocalSize.current.width >= 240.dp

    if (!splitTwoPanes) {
        // 窄尺寸自动降级为单栏「今日日程」（置顶逾期 + 今日）
        Column(
            modifier = GlanceModifier
                .fillMaxSize()
                .appWidgetBackground()
                .background(colors.surface0)
                .cornerRadius(R.dimen.widget_corner_radius)
                .padding(10.dp),
        ) {
            PaneHeader(
                title = "今日日程",
                count = data.totalTodayPending,
                overdueCount = data.overdueCount,
                headerIntent = openTodayIntent,
                quickCreateIntent = quickCreateIntent,
                colors = colors,
            )
            Spacer(modifier = GlanceModifier.height(6.dp))
            TodayTaskListPane(
                context = context,
                items = data.leftItems,
                totalCount = data.totalTodayPending,
                openIntent = openTodayIntent,
                compact = true,
                idSalt = 0x1000_0000L,
                colors = colors,
            )
        }
        return
    }

    // 宽尺寸（>= 240dp）：左右双栏（左今日日程含逾期置顶 / 右截止日期含具体日期与时间）
    Row(
        modifier = GlanceModifier
            .fillMaxSize()
            .appWidgetBackground()
            .background(colors.surface0)
            .cornerRadius(R.dimen.widget_corner_radius)
            .padding(10.dp),
    ) {
        Column(
            modifier = GlanceModifier
                .defaultWeight()
                .fillMaxHeight()
                .padding(end = 6.dp),
        ) {
            PaneHeader(
                title = "今日日程",
                count = data.totalTodayPending,
                overdueCount = data.overdueCount,
                headerIntent = openTodayIntent,
                quickCreateIntent = null,
                colors = colors,
            )
            Spacer(modifier = GlanceModifier.height(6.dp))
            TodayTaskListPane(
                context = context,
                items = data.leftItems,
                totalCount = data.totalTodayPending,
                openIntent = openTodayIntent,
                compact = true,
                idSalt = 0x1000_0000L,
                colors = colors,
            )
        }

        Box(
            modifier = GlanceModifier
                .width(1.dp)
                .fillMaxHeight()
                .background(colors.borderSubtle),
        ) {}

        Column(
            modifier = GlanceModifier
                .defaultWeight()
                .fillMaxHeight()
                .padding(start = 6.dp),
        ) {
            PaneHeader(
                title = "截止日期",
                count = data.totalDeadlinePending,
                overdueCount = 0,
                headerIntent = openDeadlinesIntent,
                quickCreateIntent = quickCreateIntent,
                colors = colors,
            )
            Spacer(modifier = GlanceModifier.height(6.dp))
            DeadlineListPane(
                context = context,
                items = data.rightDeadlines,
                totalCount = data.totalDeadlinePending,
                openDeadlinesIntent = openDeadlinesIntent,
                idSalt = 0x2000_0000L,
                colors = colors,
            )
        }
    }
}

@Composable
private fun PaneHeader(
    title: String,
    count: Int,
    overdueCount: Int,
    headerIntent: Intent,
    quickCreateIntent: Intent?,
    colors: NordWidgetColorSet,
) {
    Row(
        modifier = GlanceModifier
            .fillMaxWidth()
            .clickable(actionStartActivity(headerIntent)),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(
            text = title,
            maxLines = 1,
            style = TextStyle(
                color = colors.textPrimary,
                fontSize = 13.sp,
                fontWeight = FontWeight.Bold,
            ),
        )
        Spacer(modifier = GlanceModifier.width(4.dp))
        Text(
            text = "$count",
            style = TextStyle(
                color = colors.textSecondary,
                fontSize = 12.sp,
                fontWeight = FontWeight.Medium,
            ),
        )
        if (overdueCount > 0) {
            Spacer(modifier = GlanceModifier.width(4.dp))
            Box(
                modifier = GlanceModifier
                    .background(colors.dangerBg)
                    .cornerRadius(6.dp)
                    .padding(horizontal = 4.dp, vertical = 1.dp),
            ) {
                    Text(
                        text = "逾$overdueCount",
                        style = TextStyle(
                            color = colors.danger,
                            fontSize = 9.sp,
                            fontWeight = FontWeight.Bold,
                        ),
                    )
            }
        }
        Spacer(modifier = GlanceModifier.defaultWeight())
        if (quickCreateIntent != null) {
            Box(
                modifier = GlanceModifier
                    .size(22.dp)
                    .background(colors.accent)
                    .cornerRadius(10.dp)
                    .clickable(actionStartActivity(quickCreateIntent)),
                contentAlignment = Alignment.Center,
            ) {
                Text(
                    text = "+",
                    style = TextStyle(
                        color = colors.onAccent,
                        fontSize = 14.sp,
                        fontWeight = FontWeight.Bold,
                    ),
                )
            }
        }
    }
}

@Composable
private fun TodayTaskListPane(
    context: Context,
    items: List<WidgetTaskItem>,
    totalCount: Int,
    openIntent: Intent,
    compact: Boolean,
    idSalt: Long,
    colors: NordWidgetColorSet,
) {
    if (items.isEmpty()) {
        Box(
            modifier = GlanceModifier
                .fillMaxSize()
                .background(colors.surface2)
                .cornerRadius(10.dp)
                .clickable(actionStartActivity(openIntent))
                .padding(8.dp),
            contentAlignment = Alignment.Center,
        ) {
            Text(
                text = "今日已清空",
                style = TextStyle(color = colors.textSecondary, fontSize = 11.sp),
            )
        }
        return
    }

    LazyColumn(modifier = GlanceModifier.fillMaxSize()) {
        items(items, itemId = { idSalt or (it.dto.id.hashCode().toLong() and 0x0FFF_FFFFL) }) { item ->
            Column(modifier = GlanceModifier.fillMaxWidth()) {
                TodayWidgetRow(context = context, item = item, compact = compact, colors = colors)
                Spacer(modifier = GlanceModifier.height(5.dp))
            }
        }
        if (totalCount > items.size) {
            item(itemId = idSalt or 0x0FFF_FFFEUL.toLong()) {
                Text(
                    text = "还有 +${totalCount - items.size} 项",
                    modifier = GlanceModifier
                        .fillMaxWidth()
                        .clickable(actionStartActivity(openIntent))
                        .padding(horizontal = 4.dp, vertical = 2.dp),
                    style = TextStyle(color = colors.textSecondary, fontSize = 10.sp),
                )
            }
        }
    }
}

@Composable
private fun DeadlineListPane(
    context: Context,
    items: List<WidgetDeadlineItem>,
    totalCount: Int,
    openDeadlinesIntent: Intent,
    idSalt: Long,
    colors: NordWidgetColorSet,
) {
    if (items.isEmpty()) {
        Box(
            modifier = GlanceModifier
                .fillMaxSize()
                .background(colors.surface2)
                .cornerRadius(10.dp)
                .clickable(actionStartActivity(openDeadlinesIntent))
                .padding(8.dp),
            contentAlignment = Alignment.Center,
        ) {
            Text(
                text = "暂无截止事项",
                style = TextStyle(color = colors.textSecondary, fontSize = 11.sp),
            )
        }
        return
    }

    LazyColumn(modifier = GlanceModifier.fillMaxSize()) {
        items(items, itemId = { idSalt or (it.key.hashCode().toLong() and 0x0FFF_FFFFL) }) { item ->
            val targetIntent = Intent(context, MainActivity::class.java).apply {
                flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
                this.data = Uri.parse("daynew://widget/ddl/${item.key}")
                if (item.kind == WidgetDeadlineKind.SCHEDULE) {
                    putExtra(ReminderNotificationHelper.EXTRA_SCHEDULE_ID, item.targetId)
                } else {
                    putExtra(MainActivity.EXTRA_GOAL_ID, item.targetId)
                }
            }
            Column(modifier = GlanceModifier.fillMaxWidth()) {
                Row(
                    modifier = GlanceModifier
                        .fillMaxWidth()
                        .background(if (item.isOverdue) colors.dangerBg else colors.surface2)
                        .cornerRadius(10.dp)
                        .clickable(actionStartActivity(targetIntent))
                        .padding(horizontal = 7.dp, vertical = 6.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Column(modifier = GlanceModifier.defaultWeight()) {
                        Text(
                            text = item.title,
                            maxLines = 1,
                            style = TextStyle(
                                color = colors.textPrimary,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.Bold,
                            ),
                        )
                        Text(
                            text = item.dueLabel,
                            maxLines = 1,
                            style = TextStyle(
                                color = if (item.isOverdue) colors.danger else colors.textSecondary,
                                fontSize = 9.5.sp,
                                fontWeight = if (item.isOverdue) FontWeight.Bold else FontWeight.Medium,
                            ),
                        )
                    }
                }
                Spacer(modifier = GlanceModifier.height(5.dp))
            }
        }
        if (totalCount > items.size) {
            item(itemId = idSalt or 0x0FFF_FFFEUL.toLong()) {
                Text(
                    text = "还有 +${totalCount - items.size} 项",
                    modifier = GlanceModifier
                        .fillMaxWidth()
                        .clickable(actionStartActivity(openDeadlinesIntent))
                        .padding(horizontal = 4.dp, vertical = 2.dp),
                    style = TextStyle(color = colors.textSecondary, fontSize = 10.sp),
                )
            }
        }
    }
}

@Composable
private fun TodayWidgetRow(
    context: Context,
    item: WidgetTaskItem,
    compact: Boolean = false,
    colors: NordWidgetColorSet,
) {
    val editIntent = Intent(context, MainActivity::class.java).apply {
        flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
        this.data = Uri.parse("daynew://widget/schedule/${item.dto.id}")
        putExtra(ReminderNotificationHelper.EXTRA_SCHEDULE_ID, item.dto.id)
    }

    Row(
        modifier = GlanceModifier
            .fillMaxWidth()
            .background(colors.surface2)
            .cornerRadius(10.dp)
            .padding(
                horizontal = if (compact) 6.dp else 8.dp,
                vertical = if (compact) 5.dp else 7.dp,
            ),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(
            modifier = GlanceModifier
                .size(if (compact) 18.dp else 20.dp)
                .background(if (item.isOverdue) colors.dangerBg else colors.surface3)
                .cornerRadius(10.dp)
                .clickable(
                    actionRunCallback<ToggleTaskActionCallback>(
                        actionParametersOf(ToggleTaskActionCallback.KEY_SCHEDULE_ID to item.dto.id),
                    ),
                ),
            contentAlignment = Alignment.Center,
        ) {
            Text(
                text = "○",
                style = TextStyle(
                    color = if (item.isOverdue) colors.danger else colors.accent,
                    fontSize = if (compact) 11.sp else 12.sp,
                    fontWeight = FontWeight.Bold,
                ),
            )
        }
        Spacer(modifier = GlanceModifier.width(5.dp))
        Column(
            modifier = GlanceModifier
                .defaultWeight()
                .clickable(actionStartActivity(editIntent)),
        ) {
            Text(
                text = item.dto.title.ifBlank { "未命名日程" },
                maxLines = 1,
                style = TextStyle(
                    color = colors.textPrimary,
                    fontSize = if (compact) 11.5.sp else 12.5.sp,
                    fontWeight = FontWeight.Bold,
                ),
            )
            if (item.isOverdue || item.timeLabel != null) {
                Text(
                    text = listOfNotNull(if (item.isOverdue) "逾期" else null, item.timeLabel).joinToString(" "),
                    maxLines = 1,
                    style = TextStyle(
                        color = if (item.isOverdue) colors.danger else colors.textSecondary,
                        fontSize = 9.5.sp,
                        fontWeight = if (item.isOverdue) FontWeight.Bold else FontWeight.Medium,
                    ),
                )
            }
        }
    }
}

class TodayGlanceWidgetReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = TodayGlanceWidget()
}
