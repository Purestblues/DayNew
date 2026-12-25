package com.daynew.app.ui.screens

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.AnimationState
import androidx.compose.animation.core.DecayAnimationSpec
import androidx.compose.foundation.MutatePriority
import androidx.compose.animation.core.animateDecay
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.rememberSplineBasedDecay
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ScrollState
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.detectDragGesturesAfterLongPress
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.stopScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.Stable
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.PointerId
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.input.pointer.util.VelocityTracker
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.setProgress
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.unit.times
import androidx.compose.ui.zIndex
import com.daynew.app.ui.components.DayNewIcons
import com.daynew.app.ui.components.ScheduleCard
import com.daynew.app.ui.components.parseHexColorOrNull
import com.daynew.sync.WorkHourSegmentDto
import com.daynew.sync.WorkHoursRules
import com.daynew.sync.isEnded
import com.daynew.app.ui.main.DayTimelineUi
import com.daynew.app.ui.main.TimelineBlockUi
import com.daynew.app.ui.main.TimelineDeadlineItemUi
import com.daynew.app.ui.main.TimelineDeadlineMarkerUi
import com.daynew.app.ui.main.TimelineDeadlineSourceKind
import com.daynew.app.ui.theme.LocalNordPalette
import com.daynew.app.ui.theme.NordMotion
import com.daynew.app.ui.theme.rememberDayNewHaptics
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.ui.graphics.Brush
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.channels.ReceiveChannel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.delay
import kotlinx.coroutines.job
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.filter
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import java.time.DayOfWeek
import java.time.LocalDate
import java.time.LocalTime
import java.time.temporal.ChronoUnit
import java.util.Locale
import kotlin.math.abs
import kotlin.math.hypot
import kotlin.math.roundToInt

private data class TimelineZoomAnchor(val hour: Float, val screenOffset: Float)

private val TimeAxisWidth = 44.dp
private val TimelineTopNavBarHeight = 53.dp
private val DayHeaderHeight = 54.dp
private const val DefaultStartHour = 8
private const val TimelineTotalDays = 73001
private const val TimelineCenterIndex = 36500

@Stable
private class TimelineBlockDragState {
    var draggingBlock by mutableStateOf<TimelineBlockUi?>(null)
    var sourceDate by mutableStateOf<LocalDate?>(null)
    var targetDate by mutableStateOf<LocalDate?>(null)
    var durationMinutes by mutableIntStateOf(60)
    var previewStartMinutes by mutableIntStateOf(0)
    var accumulatedDrag by mutableStateOf(Offset.Zero)

    val isDragging: Boolean
        get() = draggingBlock != null

    fun reset() {
        draggingBlock = null
        sourceDate = null
        targetDate = null
        durationMinutes = 60
        previewStartMinutes = 0
        accumulatedDrag = Offset.Zero
    }
}

private fun formatMinutesClock(minutes: Int): String {
    val clamped = minutes.coerceIn(0, 24 * 60 - 1)
    return "%02d:%02d".format(Locale.ROOT, clamped / 60, clamped % 60)
}

private fun shortWeekdayName(dayOfWeek: DayOfWeek): String = when (dayOfWeek) {
    DayOfWeek.MONDAY -> "周一"
    DayOfWeek.TUESDAY -> "周二"
    DayOfWeek.WEDNESDAY -> "周三"
    DayOfWeek.THURSDAY -> "周四"
    DayOfWeek.FRIDAY -> "周五"
    DayOfWeek.SATURDAY -> "周六"
    DayOfWeek.SUNDAY -> "周日"
}

/** Custom 2-D recognition feeds native ScrollScope sessions, never dispatchRawDelta. */
private suspend fun panTimeline(
    days: LazyListState,
    hours: ScrollState,
    deltas: ReceiveChannel<Offset>,
    releaseVelocity: () -> Offset?,
    decay: DecayAnimationSpec<Float>,
    onVerticalDelta: (Float) -> Unit,
    onVerticalOverscroll: (Float, Boolean) -> Unit = { _, _ -> },
    onOverscrollSettled: () -> Unit = {},
) {
    var accumulatedOverscroll = 0f
    try {
        days.scroll(MutatePriority.UserInput) {
            val horizontal = this
            hours.scroll(MutatePriority.UserInput) {
                for (delta in deltas) {
                    horizontal.scrollBy(-delta.x)
                    val targetY = -delta.y
                    val consumedY = scrollBy(targetY)
                    val unconsumedY = targetY - consumedY
                    if (abs(delta.y) > abs(delta.x) && consumedY != 0f) onVerticalDelta(-consumedY)
                    if (abs(unconsumedY) > 0.5f) {
                        accumulatedOverscroll += -unconsumedY
                        onVerticalOverscroll(accumulatedOverscroll, false)
                    } else if (accumulatedOverscroll != 0f && abs(consumedY) > 0.5f) {
                        accumulatedOverscroll = 0f
                        onVerticalOverscroll(0f, false)
                    }
                }
            }
        }
        val velocity = releaseVelocity() ?: return
        val speed = velocity.getDistance()
        if (speed == 0f) return
        // One spline distance along the release direction; independent decays bend a diagonal path.
        days.scroll {
            val horizontal = this
            hours.scroll {
                val direction = -velocity / speed
                var canMoveX = direction.x != 0f
                var canMoveY = direction.y != 0f
                var previous = 0f
                var hitVerticalEdge = false
                AnimationState(initialValue = 0f, initialVelocity = speed).animateDecay(decay) {
                    val distance = value - previous
                    previous = value
                    if (canMoveX) {
                        val step = distance * direction.x
                        canMoveX = abs(step - horizontal.scrollBy(step)) <= 0.5f
                    }
                    if (canMoveY) {
                        val step = distance * direction.y
                        val consumed = scrollBy(step)
                        if (abs(step - consumed) > 0.5f) {
                            canMoveY = false
                            if (!hitVerticalEdge) {
                                hitVerticalEdge = true
                                val impulse = (if (direction.y < 0f) 1f else -1f) * 32f
                                onVerticalOverscroll(impulse, true)
                            }
                        }
                    }
                    if (!canMoveX && !canMoveY) cancelAnimation()
                }
            }
        }
    } finally {
        onOverscrollSettled()
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun TimelineScreen(
    selectedDate: LocalDate,
    timelineByDate: Map<LocalDate, DayTimelineUi>,
    datesWithItems: Set<LocalDate>,
    onSelectDate: (LocalDate) -> Unit,
    onCreateAtHour: (LocalDate, Int) -> Unit,
    onRescheduleBlock: (String, LocalDate, Int) -> Unit = { _, _, _ -> },
    onToggleDone: (String) -> Unit,
    onCardClick: (String) -> Unit,
    onVerticalScrollDelta: (Float) -> Unit = {},
    topChromeOffsetPx: () -> Float = { 0f },
    topChromeMaxHeightDp: Dp = 0.dp,
    bottomChromeMaxHeightDp: Dp = 0.dp,
    workHoursEnabled: Boolean = true,
    workHoursSegments: List<WorkHourSegmentDto> = WorkHoursRules.defaultSegments(),
    onOpenEditGoal: (String) -> Unit = {},
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    var today by remember { mutableStateOf(LocalDate.now()) }
    var nowMinutes by remember {
        val t = LocalTime.now()
        mutableIntStateOf(t.hour * 60 + t.minute)
    }
    LaunchedEffect(Unit) {
        while (true) {
            delay(30_000L)
            today = LocalDate.now()
            val t = LocalTime.now()
            nowMinutes = t.hour * 60 + t.minute
        }
    }
    val density = LocalDensity.current
    val context = LocalContext.current
    val viewConfig = remember(context) { android.view.ViewConfiguration.get(context) }
    val minFlingVelocityPx = viewConfig.scaledMinimumFlingVelocity.toFloat().coerceAtLeast(50f)
    val maxFlingVelocityPx = minOf(viewConfig.scaledMaximumFlingVelocity.toFloat(), with(density) { 4000.dp.toPx() })
    val coroutineScope = rememberCoroutineScope()
    val flingDecay = rememberSplineBasedDecay<Float>()

    val anchorDate = remember { today }
    val initialDayIndex = remember(anchorDate) {
        (TimelineCenterIndex + ChronoUnit.DAYS.between(anchorDate, selectedDate).toInt())
            .coerceIn(0, TimelineTotalDays - 1)
    }
    val daysListState = rememberLazyListState(initialFirstVisibleItemIndex = initialDayIndex)

    // 触底阻尼与边缘高亮状态（DY-06，无回弹过冲）
    val maxOverscrollPx = remember(density) { with(density) { 12.dp.toPx() } }
    val verticalOverscrollPx = remember { Animatable(0f) }
    var overscrollLatched by remember { mutableStateOf(false) }
    var selectedDeadlineMarker by remember { mutableStateOf<TimelineDeadlineMarkerUi?>(null) }
    val workHourRanges = remember(workHoursEnabled, workHoursSegments) {
        if (workHoursEnabled) WorkHoursRules.toMinuteRanges(workHoursSegments) else emptyList()
    }

    // One scale for the axis, grid, blocks, hit testing and drag ghost; saved across recreation.
    var hourHeight by rememberSaveable { mutableFloatStateOf(TimelineGestureMath.DefaultHourHeight) }
    val hourRowHeight = hourHeight.dp
    val hourRowHeightPx = with(density) { hourRowHeight.toPx() }
    val initialScrollPx = remember(density) {
        with(density) { (DefaultStartHour * hourRowHeight).roundToPx() }
    }
    val verticalScrollState = rememberScrollState(initial = initialScrollPx)

    var expandedAllDayDate by remember { mutableStateOf<LocalDate?>(null) }
    var activeMotionJob by remember { mutableStateOf<Job?>(null) }
    var zoomAnchor by remember { mutableStateOf<TimelineZoomAnchor?>(null) }
    var suppressBlockDrag by remember { mutableStateOf(false) }
    val blockDragState = remember { TimelineBlockDragState() }
    var zoomPillVisible by remember { mutableStateOf(false) }
    var zoomPillHideToken by remember { mutableIntStateOf(0) }

    fun showZoomPill() {
        zoomPillVisible = true
        zoomPillHideToken += 1
    }

    LaunchedEffect(Unit) {
        showZoomPill()
    }

    LaunchedEffect(zoomPillVisible, zoomPillHideToken) {
        if (!zoomPillVisible) return@LaunchedEffect
        delay(5_000L)
        zoomPillVisible = false
    }

    fun cancelMotion() {
        activeMotionJob?.cancel()
        activeMotionJob = null
    }

    fun beginZoom() {
        cancelMotion()
        // Accessibility/keyboard adjustments have no pointer down to stop native navigation.
        coroutineScope.launch(start = CoroutineStart.UNDISPATCHED) {
            daysListState.stopScroll(MutatePriority.UserInput)
            verticalScrollState.stopScroll(MutatePriority.UserInput)
        }
        val screenOffset = topChromeOffsetPx() - with(density) { topChromeMaxHeightDp.toPx() }
        zoomAnchor = TimelineZoomAnchor(
            TimelineGestureMath.anchorHour(verticalScrollState.value.toFloat(), screenOffset, hourRowHeightPx),
            screenOffset,
        )
    }

    val currentOnSelectDate by rememberUpdatedState(onSelectDate)
    val currentSelectedDate by rememberUpdatedState(selectedDate)
    val currentOnVerticalScrollDelta by rememberUpdatedState(onVerticalScrollDelta)
    val currentOnRescheduleBlock by rememberUpdatedState(onRescheduleBlock)

    // 仅在全向滑动/惯性彻底停稳后同步首列日期给 ViewModel，避免滑动期间触发全局重组
    LaunchedEffect(daysListState, anchorDate) {
        snapshotFlow { (activeMotionJob != null || daysListState.isScrollInProgress) to daysListState.firstVisibleItemIndex }
            .filter { (busy, _) -> !busy }
            .map { (_, idx) -> anchorDate.plusDays((idx - TimelineCenterIndex).toLong()) }
            .distinctUntilChanged()
            .collect { date ->
                if (date != currentSelectedDate) {
                    currentOnSelectDate(date)
                }
            }
    }

    // 外部切换 selectedDate 且不在当前可视 3 天内时自动定位（大跨度先跳邻近再平滑滚动）
    LaunchedEffect(selectedDate, anchorDate) {
        val targetIdx = (TimelineCenterIndex + ChronoUnit.DAYS.between(anchorDate, selectedDate).toInt())
            .coerceIn(0, TimelineTotalDays - 1)
        val firstVisible = daysListState.firstVisibleItemIndex
        if (targetIdx !in firstVisible..(firstVisible + 2)) {
            if (abs(firstVisible - targetIdx) > 14) {
                val staging = if (targetIdx > firstVisible) (targetIdx - 4).coerceAtLeast(0) else (targetIdx + 4).coerceAtMost(TimelineTotalDays - 1)
                daysListState.scrollToItem(staging)
            }
            daysListState.animateScrollToItem(targetIdx)
        }
    }

    val navHeaderHeightPx = remember(density) { with(density) { TimelineTopNavBarHeight.toPx() } }
    val gridTopInset = topChromeMaxHeightDp + TimelineTopNavBarHeight + DayHeaderHeight
    val currentHourHeight by rememberUpdatedState(hourHeight)
    val currentHourRowHeightPx by rememberUpdatedState(hourRowHeightPx)
    val currentGridTopInsetPx = with(density) { gridTopInset.toPx() }
    val latestGridTopInsetPx by rememberUpdatedState(currentGridTopInsetPx)

    LaunchedEffect(hourRowHeightPx, zoomAnchor, gridTopInset, bottomChromeMaxHeightDp) {
        val anchor = zoomAnchor ?: return@LaunchedEffect
        val contentHeight = with(density) {
            (gridTopInset + hourRowHeight * 24 + bottomChromeMaxHeightDp).roundToPx()
        }
        // Wait for the new scroll bounds, otherwise zooming in near 24:00 clamps to OLD bounds.
        snapshotFlow { verticalScrollState.maxValue to verticalScrollState.viewportSize }
            .first { (max, viewport) -> viewport > 0 && max == (contentHeight - viewport).coerceAtLeast(0) }
        if (zoomAnchor != anchor) return@LaunchedEffect
        verticalScrollState.scrollTo(
            TimelineGestureMath.anchoredScroll(anchor.hour, anchor.screenOffset, hourRowHeightPx).roundToInt(),
        )
    }

    Box(modifier = Modifier.fillMaxSize().pointerInput(daysListState, verticalScrollState) {
        // Initial pass runs before child clicks/long presses. A stop-fling touch cannot open a card,
        // and two-finger gestures drive continuous pinch-zoom anchored at the pinch centroid.
        awaitEachGesture {
            var released = false
            try {
                val down = awaitFirstDown(requireUnconsumed = false, pass = PointerEventPass.Initial)
                val wasMoving = activeMotionJob != null || daysListState.isScrollInProgress ||
                    verticalScrollState.isScrollInProgress
                cancelMotion()
                zoomAnchor = null
                suppressBlockDrag = wasMoving
                coroutineScope.launch(start = CoroutineStart.UNDISPATCHED) {
                    daysListState.stopScroll(MutatePriority.UserInput)
                    verticalScrollState.stopScroll(MutatePriority.UserInput)
                }
                if (wasMoving) down.consume()
                var multiTouch = false
                var pinchPairIds: Set<PointerId>? = null
                var pinchStartSpan = 0f
                var pinchStartHeight = currentHourHeight
                do {
                    val event = awaitPointerEvent(PointerEventPass.Initial)
                    val pressedChanges = event.changes.filter { it.pressed }
                    if (pressedChanges.size >= 2) {
                        multiTouch = true
                        suppressBlockDrag = true
                        showZoomPill()
                        cancelMotion()
                        blockDragState.reset()
                        coroutineScope.launch(start = CoroutineStart.UNDISPATCHED) {
                            daysListState.stopScroll(MutatePriority.UserInput)
                            verticalScrollState.stopScroll(MutatePriority.UserInput)
                        }
                        val p0 = pressedChanges[0]
                        val p1 = pressedChanges[1]
                        val pairIds = setOf(p0.id, p1.id)
                        val span = hypot(p1.position.x - p0.position.x, p1.position.y - p0.position.y)
                        val centroidY = (p0.position.y + p1.position.y) * 0.5f
                        if (pinchPairIds != pairIds) {
                            if (span > 10f) {
                                pinchPairIds = pairIds
                                pinchStartSpan = span
                                pinchStartHeight = currentHourHeight
                                val screenOffset = centroidY - latestGridTopInsetPx
                                zoomAnchor = TimelineZoomAnchor(
                                    TimelineGestureMath.anchorHour(
                                        verticalScrollState.value.toFloat(),
                                        screenOffset,
                                        currentHourRowHeightPx,
                                    ),
                                    screenOffset,
                                )
                            }
                        } else if (pinchStartSpan > 10f && span > 10f) {
                            hourHeight = TimelineGestureMath.pinchZoomHeight(
                                pinchStartHeight,
                                pinchStartSpan,
                                span,
                            )
                        }
                        event.changes.forEach { it.consume() }
                    } else if (multiTouch) {
                        pinchPairIds = null
                        suppressBlockDrag = true
                        cancelMotion()
                        blockDragState.reset()
                        event.changes.forEach { it.consume() }
                    }
                    released = pressedChanges.isEmpty()
                } while (!released)
            } finally {
                if (!released) {
                    cancelMotion()
                    zoomAnchor = null
                    blockDragState.reset()
                }
            }
        }
    }) {
        // 底层：全屏固定坐标的 24 小时时间表（不随顶底栏收起/展开发生位移动荡）
        BoxWithConstraints(modifier = Modifier.fillMaxSize()) {
            val gridViewportWidth = (maxWidth - TimeAxisWidth).coerceAtLeast(180.dp)
            val dayColumnWidth = (gridViewportWidth / 3f).coerceAtLeast(96.dp)
            val totalGridHeight = hourRowHeight * 24

            Row(modifier = Modifier.fillMaxSize()) {
                TimelineTimeAxis(
                    hourRowHeight = hourRowHeight,
                    gridTopInset = gridTopInset,
                    totalGridHeight = totalGridHeight,
                    bottomInset = bottomChromeMaxHeightDp,
                    verticalScrollState = verticalScrollState,
                    modifier = Modifier
                        .width(TimeAxisWidth)
                        .fillMaxHeight()
                        .background(palette.surface0)
                        .graphicsLayer { translationY = verticalOverscrollPx.value },
                )

                // Keep the long-press block gesture, but scroll only inside Compose mutation locks.
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .fillMaxHeight()
                        .pointerInput(daysListState, verticalScrollState, minFlingVelocityPx, maxFlingVelocityPx) {
                            coroutineScope {
                                awaitEachGesture {
                                    val down = awaitFirstDown(requireUnconsumed = false)
                                    val tracker = VelocityTracker()
                                    tracker.addPosition(down.uptimeMillis, down.position)
                                    var total = Offset.Zero
                                    var axis = TimelineGestureMath.Axis.Free
                                    var deltas: Channel<Offset>? = null
                                    var panJob: Job? = null
                                    var releaseVelocity: Offset? = null
                                    var released = false
                                    try {
                                        while (true) {
                                            val event = awaitPointerEvent()
                                            val change = event.changes.firstOrNull { it.id == down.id } ?: break
                                            // Ownership loss, another finger or cancellation must NEVER become a fling.
                                            if (event.changes.size != 1 || change.isConsumed || blockDragState.isDragging) break
                                            change.historical.forEach { tracker.addPosition(it.uptimeMillis, it.position) }
                                            tracker.addPosition(change.uptimeMillis, change.position)
                                            if (!change.pressed) {
                                                released = true
                                                if (deltas != null) {
                                                    change.consume()
                                                    val raw = tracker.calculateVelocity()
                                                    val v = TimelineGestureMath.velocity(
                                                        raw.x, raw.y, axis, minFlingVelocityPx, maxFlingVelocityPx,
                                                    )
                                                    releaseVelocity = Offset(v.x, v.y)
                                                }
                                                break
                                            }

                                            var delta = change.positionChange()
                                            if (deltas == null) {
                                                total += delta
                                                if (total.getDistance() <= viewConfiguration.touchSlop) continue
                                                axis = TimelineGestureMath.axis(total.x, total.y)
                                                val overSlop = TimelineGestureMath.beyondSlop(total.x, total.y, viewConfiguration.touchSlop)
                                                delta = Offset(overSlop.x, overSlop.y)
                                                val channel = Channel<Offset>(Channel.UNLIMITED)
                                                deltas = channel
                                                panJob = launch {
                                                    try {
                                                        panTimeline(
                                                            daysListState, verticalScrollState, channel,
                                                            { releaseVelocity }, flingDecay,
                                                            { currentOnVerticalScrollDelta(it) },
                                                            onVerticalOverscroll = { raw, fromFling ->
                                                                val damped = TimelineGestureMath.computeOverscrollOffsetPx(raw, maxOverscrollPx)
                                                                if (raw != 0f && !overscrollLatched) {
                                                                    overscrollLatched = true
                                                                    haptics.tick()
                                                                } else if (raw == 0f) {
                                                                    overscrollLatched = false
                                                                }
                                                                launch {
                                                                    if (fromFling) {
                                                                        verticalOverscrollPx.animateTo(damped, tween(durationMillis = 80, easing = NordMotion.Standard))
                                                                        verticalOverscrollPx.animateTo(0f, tween(durationMillis = NordMotion.S, easing = NordMotion.Standard))
                                                                    } else {
                                                                        verticalOverscrollPx.snapTo(damped)
                                                                    }
                                                                }
                                                            },
                                                            onOverscrollSettled = {
                                                                overscrollLatched = false
                                                                if (verticalOverscrollPx.value != 0f) {
                                                                    launch {
                                                                        verticalOverscrollPx.animateTo(0f, tween(durationMillis = NordMotion.S, easing = NordMotion.Standard))
                                                                    }
                                                                }
                                                            },
                                                        )
                                                    } finally {
                                                        channel.cancel()
                                                        if (activeMotionJob === currentCoroutineContext().job) activeMotionJob = null
                                                    }
                                                }
                                                activeMotionJob = panJob
                                            }
                                            val projected = TimelineGestureMath.project(delta.x, delta.y, axis)
                                            change.consume()
                                            if (deltas.trySend(Offset(projected.x, projected.y)).isFailure) break
                                        }
                                    } finally {
                                        // Only a clean final up closes the stream and permits decay.
                                        if (released) deltas?.close() else panJob?.cancel()
                                        if (!released && activeMotionJob === panJob) activeMotionJob = null
                                    }
                                }
                            }
                        },
                ) {
                    Box(
                        modifier = Modifier
                            .fillMaxSize()
                            .verticalScroll(verticalScrollState, enabled = false)
                            .graphicsLayer { translationY = verticalOverscrollPx.value },
                    ) {
                        LazyRow(
                            state = daysListState,
                            userScrollEnabled = false,
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(gridTopInset + totalGridHeight + bottomChromeMaxHeightDp),
                        ) {
                            items(
                                count = TimelineTotalDays,
                                key = { index -> index },
                            ) { index ->
                                val date = anchorDate.plusDays((index - TimelineCenterIndex).toLong())
                                val dayData = timelineByDate[date] ?: DayTimelineUi()
                                val isToday = date == today
                                val hasTimedItems = date in datesWithItems

                                TimelineDayColumn(
                                    date = date,
                                    isToday = isToday,
                                    dayData = dayData,
                                    hasTimedItems = hasTimedItems,
                                    isAllDayExpanded = expandedAllDayDate == date,
                                    dayColumnWidth = dayColumnWidth,
                                    gridTopInset = gridTopInset,
                                    totalGridHeight = totalGridHeight,
                                    bottomInset = bottomChromeMaxHeightDp,
                                    hourRowHeight = hourRowHeight,
                                    hourRowHeightPx = hourRowHeightPx,
                                    nowMinutes = nowMinutes,
                                    navHeaderHeightPx = navHeaderHeightPx,
                                    topChromeOffsetPx = topChromeOffsetPx,
                                    verticalScrollState = verticalScrollState,
                                    onToggleAllDay = {
                                        expandedAllDayDate = if (expandedAllDayDate == date) null else date
                                    },
                                    onCreateAtHour = onCreateAtHour,
                                    onCardClick = onCardClick,
                                    blockDragState = blockDragState,
                                    canStartBlockDrag = { !suppressBlockDrag && zoomAnchor == null },
                                    onCancelPanFling = { cancelMotion() },
                                    onCommitBlockDrag = { id, destDate, startMin ->
                                        currentOnRescheduleBlock(id, destDate, startMin)
                                    },
                                    onDragStartHaptic = { haptics.longPress() },
                                    onDragSnapHaptic = { haptics.tick() },
                                    workHourRanges = workHourRanges,
                                    onDeadlineMarkerClick = { marker ->
                                        if (marker.items.size == 1) {
                                            val item = marker.items.first()
                                            if (item.sourceKind == TimelineDeadlineSourceKind.SCHEDULE) {
                                                onCardClick(item.id)
                                            } else if (item.goalId != null) {
                                                onOpenEditGoal(item.goalId)
                                            }
                                        } else {
                                            selectedDeadlineMarker = marker
                                        }
                                    },
                                )
                            }
                        }
                    }
                }
            }
        }

        AnimatedVisibility(
            visible = zoomPillVisible,
            enter = fadeIn(tween(150)) + slideInHorizontally(tween(150)) { it / 2 },
            exit = fadeOut(tween(180)) + slideOutHorizontally(tween(180)) { it / 2 },
            modifier = Modifier.align(Alignment.CenterEnd).padding(end = 8.dp).zIndex(6f),
        ) {
            TimelineZoomPill(
                hourHeight = hourHeight,
                enabled = !blockDragState.isDragging,
                onZoomStart = {
                    showZoomPill()
                    beginZoom()
                },
                onZoom = { next ->
                    showZoomPill()
                    if (zoomAnchor != null) hourHeight = TimelineGestureMath.zoomHeight(next)
                },
                onStepHaptic = { haptics.tick() },
            )
        }

        // 中层：左侧月份角标（跟随顶栏收起/展开同步平移）
        TimelineMonthCornerBadge(
            daysListState = daysListState,
            anchorDate = anchorDate,
            modifier = Modifier
                .align(Alignment.TopStart)
                .width(TimeAxisWidth)
                .height(DayHeaderHeight)
                .zIndex(4f)
                .graphicsLayer { translationY = topChromeOffsetPx() + navHeaderHeightPx },
        )

        // 顶层：精简导航条（前进 / 后退 / 回今天，纯 GPU 平移贴合顶栏底部）
        Surface(
            color = palette.surface1,
            shadowElevation = 0.dp,
            modifier = Modifier
                .fillMaxWidth()
                .align(Alignment.TopCenter)
                .zIndex(5f)
                .graphicsLayer { translationY = topChromeOffsetPx() },
        ) {
            Column(modifier = Modifier.fillMaxWidth()) {
                TimelineTopNavBar(
                    daysListState = daysListState,
                    anchorDate = anchorDate,
                    today = today,
                    onPrevDay = {
                        cancelMotion()
                        zoomAnchor = null
                        val target = (daysListState.firstVisibleItemIndex - 1).coerceAtLeast(0)
                        coroutineScope.launch { daysListState.animateScrollToItem(target) }
                    },
                    onToday = {
                        haptics.tap()
                        cancelMotion()
                        zoomAnchor = null
                        val nowTime = LocalTime.now()
                        val targetMin = (nowTime.hour * 60 + nowTime.minute - 90).coerceAtLeast(0)
                        val targetScrollPx = ((targetMin / 60f) * hourRowHeightPx)
                            .roundToInt()
                            .coerceIn(0, verticalScrollState.maxValue)
                        val curIdx = daysListState.firstVisibleItemIndex
                        coroutineScope.launch {
                            launch {
                                if (abs(curIdx - TimelineCenterIndex) > 14) {
                                    val staging = if (TimelineCenterIndex > curIdx) TimelineCenterIndex - 4 else TimelineCenterIndex + 4
                                    daysListState.scrollToItem(staging)
                                }
                                daysListState.animateScrollToItem(TimelineCenterIndex)
                            }
                            launch { verticalScrollState.animateScrollTo(targetScrollPx) }
                        }
                    },
                    onNextDay = {
                        cancelMotion()
                        zoomAnchor = null
                        val target = (daysListState.firstVisibleItemIndex + 1).coerceAtMost(TimelineTotalDays - 1)
                        coroutineScope.launch { daysListState.animateScrollToItem(target) }
                    },
                )

                // 可选全天/未排时段展开面板（点击某列顶部小角标打开）
                val expandedSchedules = expandedAllDayDate?.let { timelineByDate[it]?.allDaySchedules }.orEmpty()
                AnimatedVisibility(visible = expandedAllDayDate != null && expandedSchedules.isNotEmpty()) {
                    expandedAllDayDate?.let { targetDate ->
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(start = 12.dp, end = 12.dp, bottom = 8.dp)
                                .clip(RoundedCornerShape(12.dp))
                                .background(palette.surface2)
                                .border(1.dp, palette.borderSubtle, RoundedCornerShape(12.dp))
                                .padding(10.dp),
                            verticalArrangement = Arrangement.spacedBy(8.dp),
                        ) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically,
                            ) {
                                Text(
                                    text = "${targetDate.monthValue}月${targetDate.dayOfMonth}日 · 全天/未排时段（${expandedSchedules.size}）",
                                    color = palette.textSecondary,
                                    style = TextStyle(
                                        fontSize = 12.sp,
                                        fontWeight = FontWeight.SemiBold,
                                        fontFeatureSettings = "tnum",
                                    ),
                                )
                                Text(
                                    text = "收起",
                                    color = palette.accent,
                                    fontSize = 12.sp,
                                    fontWeight = FontWeight.Medium,
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(6.dp))
                                        .clickable { expandedAllDayDate = null }
                                        .padding(horizontal = 6.dp, vertical = 2.dp),
                                )
                            }
                            expandedSchedules.forEach { card ->
                                ScheduleCard(
                                    card = card,
                                    onToggleDone = { onToggleDone(card.id) },
                                    onClick = { onCardClick(card.id) },
                                )
                            }
                        }
                    }
                }

                HorizontalDivider(thickness = 1.dp, color = palette.borderSubtle)
            }
        }

        // DY-06 顶/底触底渐变边缘提示条（随越界阻尼淡入，不遮挡操作）
        val overscrollFraction = (abs(verticalOverscrollPx.value) / maxOverscrollPx).coerceIn(0f, 1f)
        if (overscrollFraction > 0.01f) {
            val isTop = verticalOverscrollPx.value > 0f
            val hintBrush = if (isTop) {
                Brush.verticalGradient(listOf(palette.accent.copy(alpha = 0.28f * overscrollFraction), androidx.compose.ui.graphics.Color.Transparent))
            } else {
                Brush.verticalGradient(listOf(androidx.compose.ui.graphics.Color.Transparent, palette.accent.copy(alpha = 0.28f * overscrollFraction)))
            }
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(22.dp)
                    .align(if (isTop) Alignment.TopCenter else Alignment.BottomCenter)
                    .offset(y = if (isTop) gridTopInset else (-bottomChromeMaxHeightDp))
                    .zIndex(6f)
                    .background(hintBrush),
            )
        }

        // DY-07 多条 DDL 聚合明细底栏
        selectedDeadlineMarker?.let { marker ->
            ModalBottomSheet(
                onDismissRequest = { selectedDeadlineMarker = null },
                sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
                containerColor = palette.surface2,
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 16.dp, vertical = 10.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    Text(
                        text = "截止日期明细（${marker.items.size}）",
                        color = palette.textPrimary,
                        fontSize = 15.sp,
                        fontWeight = FontWeight.SemiBold,
                    )
                    marker.items.forEach { item ->
                        Surface(
                            shape = RoundedCornerShape(10.dp),
                            color = palette.surface3,
                            border = BorderStroke(1.dp, palette.borderSubtle),
                            shadowElevation = 0.dp,
                            modifier = Modifier
                                .fillMaxWidth()
                                .clickable {
                                    selectedDeadlineMarker = null
                                    if (item.sourceKind == TimelineDeadlineSourceKind.SCHEDULE) {
                                        onCardClick(item.id)
                                    } else if (item.goalId != null) {
                                        onOpenEditGoal(item.goalId)
                                    }
                                },
                        ) {
                            Column(
                                modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
                                verticalArrangement = Arrangement.spacedBy(2.dp),
                            ) {
                                Text(
                                    text = if (item.isCompleted) "[已完成] ${item.title}" else item.title,
                                    color = if (item.isCompleted) palette.textSecondary else palette.textPrimary,
                                    fontSize = 13.5.sp,
                                    fontWeight = FontWeight.Medium,
                                )
                                Text(
                                    text = "${item.timeLabel} · ${item.kindLabel}",
                                    color = if (item.isOverdue) palette.danger else palette.textSecondary,
                                    style = TextStyle(fontSize = 11.5.sp, fontFeatureSettings = "tnum"),
                                )
                            }
                        }
                    }
                    Spacer(modifier = Modifier.height(16.dp))
                }
            }
        }
    }
}

@Composable
private fun TimelineZoomPill(
    hourHeight: Float,
    enabled: Boolean,
    onZoomStart: () -> Unit,
    onZoom: (Float) -> Unit,
    onStepHaptic: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    val density = LocalDensity.current
    val currentOnStart by rememberUpdatedState(onZoomStart)
    val currentOnZoom by rememberUpdatedState(onZoom)
    val currentOnStepHaptic by rememberUpdatedState(onStepHaptic)
    val percent = (hourHeight / TimelineGestureMath.DefaultHourHeight * 100).roundToInt()
    val fraction = TimelineGestureMath.zoomFraction(hourHeight)
    val defaultFraction = remember {
        TimelineGestureMath.zoomFraction(TimelineGestureMath.DefaultHourHeight)
    }
    val trackZoneHeight = 140.dp
    val trackHeight = 120.dp
    val trackPad = (trackZoneHeight - trackHeight) / 2
    val thumbHeight = 10.dp

    Surface(
        modifier = modifier.width(48.dp),
        shape = CircleShape,
        color = palette.surface2,
        border = BorderStroke(1.dp, palette.borderSubtle),
        shadowElevation = 0.dp,
    ) {
        Column(
            modifier = Modifier.padding(vertical = 2.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            IconButton(
                enabled = enabled && hourHeight < TimelineGestureMath.MaxHourHeight,
                onClick = {
                    onZoomStart()
                    onZoom(hourHeight + TimelineGestureMath.ZoomStep)
                    onStepHaptic()
                },
                modifier = Modifier
                    .size(width = 48.dp, height = 42.dp)
                    .semantics { contentDescription = "放大时间轴" },
            ) {
                Text("+", color = palette.accent, fontSize = 20.sp)
            }
            Text(
                text = "${percent}%",
                color = palette.textPrimary,
                style = TextStyle(
                    fontSize = 10.sp,
                    fontWeight = FontWeight.Medium,
                    fontFeatureSettings = "tnum",
                ),
            )
            Box(
                modifier = Modifier
                    .size(width = 48.dp, height = trackZoneHeight)
                    .semantics(mergeDescendants = true) {
                        contentDescription = "时间轴缩放滑块，向上拖动或点按上方放大，向下缩小"
                        stateDescription = "${percent}%"
                        progressBarRangeInfo = ProgressBarRangeInfo(
                            hourHeight, TimelineGestureMath.MinHourHeight..TimelineGestureMath.MaxHourHeight,
                        )
                        if (enabled) setProgress { target ->
                            if (!target.isFinite()) false else {
                                onZoomStart()
                                onZoom(TimelineGestureMath.zoomHeight(target))
                                true
                            }
                        }
                    }
                    .pointerInput(enabled, density) {
                        if (!enabled) return@pointerInput
                        val padPx = with(density) { trackPad.toPx() }
                        val trackPx = with(density) { trackHeight.toPx() }.coerceAtLeast(1f)
                        awaitEachGesture {
                            val down = awaitFirstDown(requireUnconsumed = false)
                            down.consume()
                            currentOnStart()
                            fun updateFromY(y: Float): Float {
                                val nextFraction = (1f - (y - padPx) / trackPx).coerceIn(0f, 1f)
                                val nextHeight = TimelineGestureMath.heightFromZoomFraction(nextFraction)
                                currentOnZoom(nextHeight)
                                return nextHeight
                            }
                            updateFromY(down.position.y)
                            currentOnStepHaptic()
                            while (true) {
                                val event = awaitPointerEvent()
                                val change = event.changes.firstOrNull { it.id == down.id } ?: break
                                if (!change.pressed) break
                                if (change.positionChange() != Offset.Zero) {
                                    change.consume()
                                    updateFromY(change.position.y)
                                }
                            }
                        }
                    },
            ) {
                // 轨道底槽 + 底部已填充段 + 100% 基准刻度线
                Box(
                    modifier = Modifier
                        .align(Alignment.Center)
                        .size(width = 24.dp, height = trackHeight),
                ) {
                    Box(
                        modifier = Modifier
                            .align(Alignment.Center)
                            .width(4.dp)
                            .fillMaxHeight()
                            .clip(CircleShape)
                            .background(palette.surface3)
                            .border(0.5.dp, palette.borderSubtle, CircleShape),
                    )
                    if (fraction > 0f) {
                        Box(
                            modifier = Modifier
                                .align(Alignment.BottomCenter)
                                .width(4.dp)
                                .height(trackHeight * fraction)
                                .clip(CircleShape)
                                .background(palette.accent.copy(alpha = 0.55f)),
                        )
                    }
                    // 默认 100% 刻度短线（方便双指捏合或滑动后快速对齐标准比例）
                    Box(
                        modifier = Modifier
                            .align(Alignment.BottomCenter)
                            .offset(y = -(trackHeight * defaultFraction - 0.75.dp))
                            .width(12.dp)
                            .height(1.5.dp)
                            .clip(CircleShape)
                            .background(palette.borderStrong),
                    )
                }
                // 当前缩放比例滑块指示器
                val thumbTopOffset = trackPad + trackHeight * (1f - fraction) - thumbHeight / 2
                Box(
                    modifier = Modifier
                        .align(Alignment.TopCenter)
                        .offset(y = thumbTopOffset)
                        .size(width = 22.dp, height = thumbHeight)
                        .clip(CircleShape)
                        .background(palette.accent)
                        .border(1.5.dp, palette.surface1, CircleShape),
                )
            }
            IconButton(
                enabled = enabled && hourHeight > TimelineGestureMath.MinHourHeight,
                onClick = {
                    onZoomStart()
                    onZoom(hourHeight - TimelineGestureMath.ZoomStep)
                    onStepHaptic()
                },
                modifier = Modifier
                    .size(width = 48.dp, height = 42.dp)
                    .semantics { contentDescription = "缩小时间轴" },
            ) {
                Text("−", color = palette.accent, fontSize = 20.sp)
            }
        }
    }
}

@Composable
private fun TimelineTopNavBar(
    daysListState: LazyListState,
    anchorDate: LocalDate,
    today: LocalDate,
    onPrevDay: () -> Unit,
    onToday: () -> Unit,
    onNextDay: () -> Unit,
) {
    val palette = LocalNordPalette.current
    val firstVisibleDate by remember(daysListState, anchorDate) {
        derivedStateOf {
            anchorDate.plusDays((daysListState.firstVisibleItemIndex - TimelineCenterIndex).toLong())
        }
    }
    val lastVisibleDate = firstVisibleDate.plusDays(2)
    val showYear = firstVisibleDate.year != today.year || lastVisibleDate.year != today.year || firstVisibleDate.year != lastVisibleDate.year
    val headerRangeText = when {
        firstVisibleDate.year != lastVisibleDate.year ->
            "${firstVisibleDate.year}年${firstVisibleDate.monthValue}月${firstVisibleDate.dayOfMonth}日 - ${lastVisibleDate.year}年${lastVisibleDate.monthValue}月${lastVisibleDate.dayOfMonth}日"
        firstVisibleDate.monthValue == lastVisibleDate.monthValue ->
            "${firstVisibleDate.year}年${firstVisibleDate.monthValue}月 · ${firstVisibleDate.dayOfMonth}日 - ${lastVisibleDate.dayOfMonth}日"
        showYear ->
            "${firstVisibleDate.year}年${firstVisibleDate.monthValue}月${firstVisibleDate.dayOfMonth}日 - ${lastVisibleDate.monthValue}月${lastVisibleDate.dayOfMonth}日"
        else ->
            "${firstVisibleDate.monthValue}月${firstVisibleDate.dayOfMonth}日 - ${lastVisibleDate.monthValue}月${lastVisibleDate.dayOfMonth}日"
    }
    val isAtToday = firstVisibleDate == today

    Row(
        modifier = Modifier
            .fillMaxWidth()
            .height(52.dp)
            .padding(horizontal = 6.dp),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        IconButton(
            onClick = onPrevDay,
            modifier = Modifier.defaultMinSize(minWidth = 44.dp, minHeight = 44.dp),
        ) {
            Icon(
                imageVector = DayNewIcons.ChevronLeft,
                contentDescription = "前一天",
                tint = palette.textSecondary,
                modifier = Modifier.size(19.dp),
            )
        }

        Row(
            modifier = Modifier
                .clip(RoundedCornerShape(10.dp))
                .clickable(onClick = onToday)
                .padding(horizontal = 10.dp, vertical = 6.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Text(
                text = headerRangeText,
                color = palette.textPrimary,
                style = TextStyle(
                    fontSize = 14.sp,
                    fontWeight = FontWeight.SemiBold,
                    fontFeatureSettings = "tnum",
                ),
            )
            Box(
                modifier = Modifier
                    .clip(RoundedCornerShape(6.dp))
                    .background(if (isAtToday) palette.accentTint else palette.surface3)
                    .padding(horizontal = 7.dp, vertical = 2.dp),
            ) {
                Text(
                    text = if (isAtToday) "今日今时" else "回到今日今时",
                    color = palette.accent,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.SemiBold,
                )
            }
        }

        IconButton(
            onClick = onNextDay,
            modifier = Modifier.defaultMinSize(minWidth = 44.dp, minHeight = 44.dp),
        ) {
            Icon(
                imageVector = DayNewIcons.ChevronRight,
                contentDescription = "后一天",
                tint = palette.textSecondary,
                modifier = Modifier.size(19.dp),
            )
        }
    }
}

@Composable
private fun TimelineMonthCornerBadge(
    daysListState: LazyListState,
    anchorDate: LocalDate,
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    val firstVisibleMonth by remember(daysListState, anchorDate) {
        derivedStateOf {
            anchorDate.plusDays((daysListState.firstVisibleItemIndex - TimelineCenterIndex).toLong()).monthValue
        }
    }

    Box(
        modifier = modifier
            .background(palette.surface1),
        contentAlignment = Alignment.Center,
    ) {
        Text(
            text = "${firstVisibleMonth}月",
            color = palette.textSecondary,
            style = TextStyle(
                fontSize = 11.5.sp,
                fontWeight = FontWeight.SemiBold,
                fontFeatureSettings = "tnum",
            ),
        )
        HorizontalDivider(
            thickness = 1.dp,
            color = palette.borderSubtle,
            modifier = Modifier.align(Alignment.BottomCenter),
        )
    }
}

@Composable
private fun TimelineTimeAxis(
    hourRowHeight: Dp,
    gridTopInset: Dp,
    totalGridHeight: Dp,
    bottomInset: Dp,
    verticalScrollState: ScrollState,
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    Box(
        modifier = modifier.verticalScroll(verticalScrollState, enabled = false),
    ) {
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(gridTopInset + totalGridHeight + bottomInset),
        ) {
            for (hour in 0..23) {
                // Absolute offsets avoid accumulating 24 independently rounded row heights.
                Text(
                    text = "%02d:00".format(Locale.ROOT, hour),
                    modifier = Modifier.align(Alignment.TopEnd)
                        .offset(y = gridTopInset + hourRowHeight * hour)
                        .padding(top = 4.dp, end = 6.dp),
                    color = palette.textSecondary,
                    style = TextStyle(fontSize = 10.5.sp, fontFeatureSettings = "tnum"),
                )
            }
        }
    }
}

@Composable
private fun TimelineDayColumn(
    date: LocalDate,
    isToday: Boolean,
    dayData: DayTimelineUi,
    hasTimedItems: Boolean,
    isAllDayExpanded: Boolean,
    dayColumnWidth: Dp,
    gridTopInset: Dp,
    totalGridHeight: Dp,
    bottomInset: Dp,
    hourRowHeight: Dp,
    hourRowHeightPx: Float,
    nowMinutes: Int,
    navHeaderHeightPx: Float,
    topChromeOffsetPx: () -> Float,
    verticalScrollState: ScrollState,
    onToggleAllDay: () -> Unit,
    onCreateAtHour: (LocalDate, Int) -> Unit,
    onCardClick: (String) -> Unit,
    blockDragState: TimelineBlockDragState,
    canStartBlockDrag: () -> Boolean,
    onCancelPanFling: () -> Unit,
    onCommitBlockDrag: (String, LocalDate, Int) -> Unit,
    onDragStartHaptic: () -> Unit,
    onDragSnapHaptic: () -> Unit,
    workHourRanges: List<com.daynew.sync.WorkHourRange> = emptyList(),
    onDeadlineMarkerClick: (TimelineDeadlineMarkerUi) -> Unit = {},
) {
    val palette = LocalNordPalette.current
    val density = LocalDensity.current
    val dayColumnWidthPx = with(density) { dayColumnWidth.toPx() }.coerceAtLeast(1f)
    val allDayCount = dayData.allDaySchedules.size
    val dow = shortWeekdayName(date.dayOfWeek)
    val currentOnCreateAtHour by rememberUpdatedState(onCreateAtHour)
    val currentCanStartBlockDrag by rememberUpdatedState(canStartBlockDrag)
    val gridLineColor = palette.borderSubtle

    Box(
        modifier = Modifier
            .width(dayColumnWidth)
            .height(gridTopInset + totalGridHeight + bottomInset),
    ) {
        // 下层：24 小时 Canvas 网格（单层绘制 + 单一点击检测）+ 日程块 + 当前时刻线
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .padding(top = gridTopInset)
                .height(totalGridHeight),
        ) {
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .drawBehind {
                        val strokePx = 1.dp.toPx()
                        // DY-08 工作时间段淡背景高亮（位于网格线之下，不压过日程块）
                        val workBg = palette.accent.copy(alpha = 0.065f)
                        val workLine = palette.accent.copy(alpha = 0.16f)
                        for (range in workHourRanges) {
                            val topY = (range.startMinutes / 60f) * hourRowHeightPx
                            val endY = (range.endMinutes / 60f) * hourRowHeightPx
                            if (endY > topY) {
                                drawRect(
                                    color = workBg,
                                    topLeft = Offset(0f, topY),
                                    size = androidx.compose.ui.geometry.Size(size.width, endY - topY),
                                )
                                drawLine(color = workLine, start = Offset(0f, topY), end = Offset(size.width, topY), strokeWidth = strokePx)
                                drawLine(color = workLine, start = Offset(0f, endY), end = Offset(size.width, endY), strokeWidth = strokePx)
                            }
                        }
                        for (hour in 0..23) {
                            val y = hour * hourRowHeightPx
                            drawLine(
                                color = gridLineColor,
                                start = Offset(0f, y),
                                end = Offset(size.width, y),
                                strokeWidth = strokePx,
                            )
                        }
                        val rightX = size.width - strokePx / 2f
                        drawLine(
                            color = gridLineColor,
                            start = Offset(rightX, 0f),
                            end = Offset(rightX, size.height),
                            strokeWidth = strokePx,
                        )
                    }
                    .pointerInput(date, hourRowHeightPx) {
                        detectTapGestures { offset ->
                            val hour = (offset.y / hourRowHeightPx).toInt().coerceIn(0, 23)
                            currentOnCreateAtHour(date, hour)
                        }
                    },
            )

            // 日程时间块（支持重叠并排分列 + 长按拖动调整时段/跨天）
            val blockUsableWidth = (dayColumnWidth - 4.dp).coerceAtLeast(36.dp)
            dayData.blocks.forEach { block ->
                val isDraggedSource = blockDragState.isDragging &&
                    blockDragState.draggingBlock?.card?.id == block.card.id &&
                    blockDragState.sourceDate == date
                val startY = (block.startMinutes / 60f) * hourRowHeight
                val durationMin = (block.endMinutes - block.startMinutes).coerceAtLeast(24)
                val blockHeight = ((durationMin / 60f) * hourRowHeight).coerceAtLeast(26.dp)
                val colWidth = blockUsableWidth / block.columnCount
                val offsetX = colWidth * block.columnIndex + 2.dp
                val isDone = block.card.dto.done
                val isFailed = block.card.dto.failed
                val isEnded = block.card.dto.isEnded
                val tagAccentColor = block.card.tags.firstOrNull()?.colorHex?.let(::parseHexColorOrNull)
                val bgTint = when {
                    isFailed -> palette.danger.copy(alpha = 0.14f)
                    isDone -> palette.surface3
                    tagAccentColor != null -> tagAccentColor.copy(alpha = 0.16f)
                    else -> palette.surface2
                }
                val borderColor = when {
                    isFailed -> palette.danger.copy(alpha = 0.72f)
                    isDone -> palette.borderSubtle
                    tagAccentColor != null -> tagAccentColor.copy(alpha = 0.72f)
                    else -> palette.borderStrong
                }

                Surface(
                    modifier = Modifier
                        .offset(x = offsetX, y = startY + 1.dp)
                        .size(
                            width = (colWidth - 2.dp).coerceAtLeast(22.dp),
                            height = blockHeight - 2.dp,
                        )
                        .graphicsLayer { alpha = if (isDraggedSource) 0.25f else 1f }
                        .pointerInput(block.card.id, date, block.startMinutes, block.endMinutes, hourRowHeightPx, dayColumnWidthPx) {
                            detectDragGesturesAfterLongPress(
                                onDragStart = {
                                    if (!currentCanStartBlockDrag()) return@detectDragGesturesAfterLongPress
                                    onCancelPanFling()
                                    onDragStartHaptic()
                                    val duration = (block.endMinutes - block.startMinutes).coerceAtLeast(15)
                                    blockDragState.draggingBlock = block
                                    blockDragState.sourceDate = date
                                    blockDragState.targetDate = date
                                    blockDragState.durationMinutes = duration
                                    blockDragState.previewStartMinutes = block.startMinutes
                                    blockDragState.accumulatedDrag = Offset.Zero
                                },
                                onDrag = { change, dragAmount ->
                                    change.consume()
                                    if (!blockDragState.isDragging) return@detectDragGesturesAfterLongPress
                                    val nextDrag = blockDragState.accumulatedDrag + dragAmount
                                    blockDragState.accumulatedDrag = nextDrag
                                    val deltaMin = (nextDrag.y / hourRowHeightPx * 60f).roundToInt()
                                    val rawStart = block.startMinutes + deltaMin
                                    val maxStart = (24 * 60 - blockDragState.durationMinutes).coerceAtLeast(0)
                                    val snapped = (((rawStart + 7) / 15) * 15).coerceIn(0, maxStart)
                                    val dayOffset = (nextDrag.x / dayColumnWidthPx).roundToInt()
                                    val nextDate = date.plusDays(dayOffset.toLong())
                                    if (snapped != blockDragState.previewStartMinutes ||
                                        nextDate != blockDragState.targetDate
                                    ) {
                                        onDragSnapHaptic()
                                        blockDragState.previewStartMinutes = snapped
                                        blockDragState.targetDate = nextDate
                                    }
                                },
                                onDragEnd = {
                                    val id = blockDragState.draggingBlock?.card?.id
                                    val destDate = blockDragState.targetDate
                                    val startMin = blockDragState.previewStartMinutes
                                    val origDate = blockDragState.sourceDate
                                    val origStart = blockDragState.draggingBlock?.startMinutes
                                    blockDragState.reset()
                                    if (id != null && destDate != null &&
                                        (destDate != origDate || startMin != origStart)
                                    ) {
                                        onCommitBlockDrag(id, destDate, startMin)
                                    }
                                },
                                onDragCancel = {
                                    blockDragState.reset()
                                },
                            )
                        }
                        .clickable { onCardClick(block.card.id) },
                    shape = RoundedCornerShape(8.dp),
                    color = bgTint,
                    border = BorderStroke(1.dp, borderColor),
                    shadowElevation = 0.dp,
                ) {
                    Row(modifier = Modifier.fillMaxSize()) {
                        if (tagAccentColor != null) {
                            Box(
                                modifier = Modifier
                                    .width(2.5.dp)
                                    .fillMaxHeight()
                                    .background(
                                        when {
                                            isFailed -> palette.danger
                                            isDone -> palette.textDisabled
                                            else -> tagAccentColor
                                        }
                                    ),
                            )
                        }
                        Column(
                            modifier = Modifier
                                .weight(1f)
                                .padding(horizontal = 5.dp, vertical = 3.dp),
                            verticalArrangement = Arrangement.spacedBy(1.dp),
                        ) {
                            Text(
                                text = block.card.dto.title,
                                color = when {
                                    isFailed -> palette.textSecondary
                                    isDone -> palette.textDisabled
                                    else -> palette.textPrimary
                                },
                                fontSize = 11.5.sp,
                                lineHeight = 14.sp,
                                fontWeight = FontWeight.SemiBold,
                                textDecoration = if (isEnded) TextDecoration.LineThrough else TextDecoration.None,
                                maxLines = if (blockHeight >= 44.dp) 2 else 1,
                                overflow = TextOverflow.Ellipsis,
                            )
                            if (blockHeight >= 46.dp && block.card.timeLabel != null) {
                                Text(
                                    text = block.card.timeLabel.orEmpty(),
                                    color = when {
                                        isEnded -> palette.textDisabled
                                        tagAccentColor != null -> tagAccentColor
                                        else -> palette.textSecondary
                                    },
                                    style = TextStyle(
                                        fontSize = 10.sp,
                                        fontFeatureSettings = "tnum",
                                    ),
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                )
                            }
                        }
                    }
                }
            }

            // DY-07 当日 DDL 红线叠加层（日程 + 目标/子目标；无时刻落 00:01；已完成弱化）
            dayData.deadlineMarkers.forEach { marker ->
                val markerY = (marker.minutesFromMidnight / 60f) * hourRowHeight
                val lineAlpha = if (marker.allCompleted) 0.28f else 0.86f
                val badgeAlpha = if (marker.allCompleted) 0.45f else 0.96f
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .offset(y = markerY)
                        .height(if (marker.allCompleted) 1.dp else 1.5.dp)
                        .zIndex(2f)
                        .background(palette.danger.copy(alpha = lineAlpha)),
                )
                Surface(
                    shape = RoundedCornerShape(4.dp),
                    color = palette.surface4.copy(alpha = badgeAlpha),
                    border = BorderStroke(1.dp, palette.danger.copy(alpha = lineAlpha)),
                    shadowElevation = 0.dp,
                    modifier = Modifier
                        .align(Alignment.TopEnd)
                        .offset(x = (-3).dp, y = (markerY - 9.dp).coerceAtLeast(0.dp))
                        .zIndex(2.5f)
                        .clickable { onDeadlineMarkerClick(marker) },
                ) {
                    Text(
                        text = marker.badgeText,
                        color = palette.danger.copy(alpha = badgeAlpha),
                        style = TextStyle(
                            fontSize = 9.sp,
                            fontWeight = FontWeight.SemiBold,
                            fontFeatureSettings = "tnum",
                        ),
                        maxLines = 1,
                        modifier = Modifier.padding(horizontal = 4.dp, vertical = 1.dp),
                    )
                }
            }

            val ghostBlock = blockDragState.draggingBlock
            if (ghostBlock != null && blockDragState.targetDate == date) {
                val previewStart = blockDragState.previewStartMinutes
                val previewDuration = blockDragState.durationMinutes.coerceAtLeast(24)
                val previewEnd = (previewStart + blockDragState.durationMinutes).coerceAtMost(24 * 60 - 1)
                val ghostY = (previewStart / 60f) * hourRowHeight
                val ghostHeight = ((previewDuration / 60f) * hourRowHeight).coerceAtLeast(26.dp)
                val ghostTimeLabel = "${formatMinutesClock(previewStart)} - ${formatMinutesClock(previewEnd)}"
                val ghostAccent = ghostBlock.card.tags.firstOrNull()?.colorHex?.let(::parseHexColorOrNull) ?: palette.accent

                Surface(
                    modifier = Modifier
                        .offset(x = 2.dp, y = ghostY + 1.dp)
                        .size(
                            width = (blockUsableWidth - 2.dp).coerceAtLeast(22.dp),
                            height = ghostHeight - 2.dp,
                        )
                        .zIndex(3f),
                    shape = RoundedCornerShape(8.dp),
                    color = ghostAccent.copy(alpha = 0.24f),
                    border = BorderStroke(1.5.dp, ghostAccent),
                    shadowElevation = 0.dp,
                ) {
                    Column(
                        modifier = Modifier
                            .fillMaxSize()
                            .padding(horizontal = 6.dp, vertical = 3.dp),
                        verticalArrangement = Arrangement.spacedBy(1.dp),
                    ) {
                        Text(
                            text = ghostBlock.card.dto.title,
                            color = palette.textPrimary,
                            fontSize = 11.5.sp,
                            lineHeight = 14.sp,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                        if (ghostHeight >= 38.dp) {
                            Text(
                                text = ghostTimeLabel,
                                color = ghostAccent,
                                style = TextStyle(
                                    fontSize = 10.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    fontFeatureSettings = "tnum",
                                ),
                                maxLines = 1,
                            )
                        }
                    }
                }
            }

            // 今天显示当前时刻线
            if (isToday) {
                val nowY = (nowMinutes / 60f) * hourRowHeight
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .offset(y = nowY - 4.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Box(
                        modifier = Modifier
                            .size(7.dp)
                            .clip(CircleShape)
                            .background(palette.danger),
                    )
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .height(1.5.dp)
                            .background(palette.danger),
                    )
                }
            }
        }

        // 顶层：纵向滚动时吸顶的日期列头（叠加顶栏收起/展开偏移，graphicsLayer 仅走绘制阶段）
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(DayHeaderHeight)
                .zIndex(2f)
                .graphicsLayer {
                    translationY = verticalScrollState.value.toFloat() + topChromeOffsetPx() + navHeaderHeightPx
                }
                .background(if (isToday) palette.accentTint.copy(alpha = 0.25f) else palette.surface1)
                .background(palette.surface1.copy(alpha = if (isToday) 0.72f else 1f))
                .clickable(enabled = allDayCount > 0, onClick = onToggleAllDay),
        ) {
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(horizontal = 4.dp, vertical = 5.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.Center,
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                ) {
                    Text(
                        text = dow,
                        color = if (isToday) palette.accent else palette.textSecondary,
                        fontSize = 10.5.sp,
                        fontWeight = if (isToday) FontWeight.SemiBold else FontWeight.Normal,
                    )
                    if (hasTimedItems) {
                        Box(
                            modifier = Modifier
                                .size(4.dp)
                                .clip(CircleShape)
                                .background(palette.accent),
                        )
                    }
                }

                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                ) {
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(8.dp))
                            .background(if (isToday) palette.accent else Color.Transparent)
                            .padding(horizontal = 7.dp, vertical = 1.dp),
                    ) {
                        Text(
                            text = "${date.dayOfMonth}",
                            color = if (isToday) palette.onAccent else palette.textPrimary,
                            style = TextStyle(
                                fontSize = 13.5.sp,
                                fontWeight = FontWeight.SemiBold,
                                fontFeatureSettings = "tnum",
                            ),
                        )
                    }
                    if (allDayCount > 0) {
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(6.dp))
                                .background(
                                    if (isAllDayExpanded) palette.accent else palette.surface3
                                )
                                .padding(horizontal = 5.dp, vertical = 1.dp),
                        ) {
                            Text(
                                text = "$allDayCount",
                                color = if (isAllDayExpanded) palette.onAccent else palette.textSecondary,
                                style = TextStyle(
                                    fontSize = 10.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    fontFeatureSettings = "tnum",
                                ),
                            )
                        }
                    }
                }
            }

            // 右侧分隔线与底部分隔线
            Box(
                modifier = Modifier
                    .align(Alignment.CenterEnd)
                    .width(1.dp)
                    .fillMaxHeight()
                    .background(palette.borderSubtle),
            )
            HorizontalDivider(
                thickness = 1.dp,
                color = if (isToday) palette.accent else palette.borderSubtle,
                modifier = Modifier.align(Alignment.BottomCenter),
            )
        }
    }
}
