package com.daynew.app.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.snapping.rememberSnapFlingBehavior
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.input.nestedscroll.NestedScrollConnection
import androidx.compose.ui.input.nestedscroll.NestedScrollSource
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Velocity
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.daynew.app.ui.theme.DayNewShapes
import com.daynew.app.ui.theme.LocalNordPalette
import com.daynew.app.ui.theme.rememberDayNewHaptics
import com.daynew.sync.WorkHoursRules
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.launch
import java.util.Locale
import kotlin.math.abs

internal fun parseHourMinute(text: String, allow2400: Boolean = false): Pair<Int, Int>? {
    val minutes = WorkHoursRules.parseMinutes(text, allow2400 = allow2400) ?: run {
        val trimmed = text.trim()
        if (trimmed.isEmpty()) return null
        val h = trimmed.toIntOrNull() ?: return null
        return when {
            h in 0..23 -> h to 0
            h == 24 && allow2400 -> 24 to 0
            else -> null
        }
    }
    return (minutes / 60) to (minutes % 60)
}

internal fun formatHourMinute(hour: Int, minute: Int, allow2400: Boolean = false): String {
    val maxH = if (allow2400) 24 else 23
    val safeH = hour.coerceIn(0, maxH)
    val safeM = if (safeH == 24) 0 else minute.coerceIn(0, 59)
    return "%02d:%02d".format(Locale.ROOT, safeH, safeM)
}

@Composable
internal fun TimeTriggerCard(
    label: String,
    valueText: String,
    hasValue: Boolean,
    active: Boolean,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    Column(
        modifier = modifier
            .defaultMinSize(minHeight = 48.dp)
            .clip(DayNewShapes.ActionButton)
            .background(if (active) palette.selectionPill else palette.surface3)
            .border(
                width = 1.dp,
                color = if (active) palette.accent else palette.borderSubtle,
                shape = DayNewShapes.ActionButton,
            )
            .clickable(onClick = onClick)
            .padding(horizontal = 12.dp, vertical = 10.dp),
        verticalArrangement = Arrangement.spacedBy(2.dp),
    ) {
        Text(
            text = label,
            color = if (active) palette.accent else palette.textSecondary,
            fontSize = 11.sp,
            fontWeight = FontWeight.Medium,
        )
        Text(
            text = valueText,
            color = if (hasValue || active) palette.textPrimary else palette.textSecondary,
            style = TextStyle(
                fontSize = 15.sp,
                fontWeight = if (hasValue) FontWeight.Bold else FontWeight.Medium,
                fontFeatureSettings = "tnum",
            ),
        )
    }
}

/**
 * 统一时间点选择器（DY-09）：滚轮快选 + 顶部「键盘输入」切换（保留直接输入 HH:mm）。
 * 支持 [allow2400]（工作时段结束时间可选 24:00），切换外部目标时自动重新同步滚轮位置。
 */
@Composable
internal fun TimeWheelPicker(
    initialHour: Int,
    initialMinute: Int,
    onTimeChanged: (Int, Int) -> Unit,
    allow2400: Boolean = false,
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    val maxHour = if (allow2400) 24 else 23
    val safeInitHour = initialHour.coerceIn(0, maxHour)
    val safeInitMinute = if (safeInitHour == 24) 0 else initialMinute.coerceIn(0, 59)

    val hourState = rememberLazyListState(initialFirstVisibleItemIndex = safeInitHour)
    val minuteState = rememberLazyListState(initialFirstVisibleItemIndex = safeInitMinute)
    val currentOnTimeChanged by rememberUpdatedState(onTimeChanged)

    var keyboardMode by remember { mutableStateOf(false) }
    var keyboardText by remember(safeInitHour, safeInitMinute) {
        mutableStateOf(formatHourMinute(safeInitHour, safeInitMinute, allow2400))
    }
    var keyboardError by remember { mutableStateOf<String?>(null) }
    val coroutineScope = rememberCoroutineScope()

    val selectedHour by remember {
        derivedStateOf {
            val info = hourState.layoutInfo
            val center = (info.viewportStartOffset + info.viewportEndOffset) / 2
            info.visibleItemsInfo.minByOrNull { item ->
                abs((item.offset + item.size / 2) - center)
            }?.index?.coerceIn(0, maxHour) ?: hourState.firstVisibleItemIndex.coerceIn(0, maxHour)
        }
    }

    val selectedMinute by remember {
        derivedStateOf {
            if (selectedHour == 24) 0
            else {
                val info = minuteState.layoutInfo
                val center = (info.viewportStartOffset + info.viewportEndOffset) / 2
                info.visibleItemsInfo.minByOrNull { item ->
                    abs((item.offset + item.size / 2) - center)
                }?.index?.coerceIn(0, 59) ?: minuteState.firstVisibleItemIndex.coerceIn(0, 59)
            }
        }
    }

    val blockParentScroll = remember {
        object : NestedScrollConnection {
            override fun onPostScroll(
                consumed: Offset,
                available: Offset,
                source: NestedScrollSource,
            ): Offset = available

            override suspend fun onPostFling(
                consumed: Velocity,
                available: Velocity,
            ): Velocity = available
        }
    }

    // 外部初值改变时同步滚动位置，防止复用同一选择器实例时停在旧值
    LaunchedEffect(safeInitHour, safeInitMinute) {
        if (!keyboardMode) {
            if (hourState.firstVisibleItemIndex != safeInitHour) {
                hourState.scrollToItem(safeInitHour)
            }
            if (minuteState.firstVisibleItemIndex != safeInitMinute) {
                minuteState.scrollToItem(safeInitMinute)
            }
        }
    }

    LaunchedEffect(keyboardMode) {
        if (!keyboardMode) {
            snapshotFlow { selectedHour to selectedMinute }
                .distinctUntilChanged()
                .drop(1)
                .collect { (h, m) ->
                    haptics.tick()
                    val clampedM = if (h == 24) 0 else m
                    keyboardText = formatHourMinute(h, clampedM, allow2400)
                    keyboardError = null
                    currentOnTimeChanged(h, clampedM)
                }
        }
    }

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .nestedScroll(blockParentScroll),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.End,
        ) {
            Surface(
                shape = DayNewShapes.Badge,
                color = if (keyboardMode) palette.selectionPill else palette.surface3,
                border = BorderStroke(1.dp, if (keyboardMode) palette.accent else palette.borderSubtle),
                shadowElevation = 0.dp,
                modifier = Modifier
                    .defaultMinSize(minHeight = 32.dp)
                    .clickable {
                        keyboardMode = !keyboardMode
                        keyboardError = null
                        if (!keyboardMode) {
                            parseHourMinute(keyboardText, allow2400)?.let { (h, m) ->
                                coroutineScope.launch {
                                    hourState.scrollToItem(h)
                                    minuteState.scrollToItem(m)
                                }
                            }
                        }
                    },
            ) {
                Text(
                    text = if (keyboardMode) "切换滚轮" else "键盘输入",
                    color = if (keyboardMode) palette.accent else palette.textSecondary,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.Medium,
                    modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp),
                )
            }
        }

        if (keyboardMode) {
            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                OutlinedTextField(
                    value = keyboardText,
                    onValueChange = { raw ->
                        keyboardText = raw
                        val parsed = parseHourMinute(raw, allow2400)
                        if (parsed != null) {
                            keyboardError = null
                            currentOnTimeChanged(parsed.first, parsed.second)
                        } else {
                            keyboardError = if (allow2400) "请输入 HH:mm（00:00–24:00）" else "请输入 HH:mm（00:00–23:59）"
                        }
                    },
                    label = { Text(if (allow2400) "时间（00:00–24:00）" else "时间（00:00–23:59）") },
                    placeholder = { Text("09:30") },
                    singleLine = true,
                    textStyle = com.daynew.app.ui.theme.DayNewTypography.Body.copy(fontSize = 15.sp, fontFeatureSettings = "tnum"),
                    modifier = Modifier.fillMaxWidth(),
                )
                keyboardError?.let { err ->
                    Text(text = err, color = palette.danger, fontSize = 11.sp)
                }
            }
        } else {
            Row(modifier = Modifier.fillMaxWidth()) {
                Box(modifier = Modifier.weight(1f), contentAlignment = Alignment.Center) {
                    Text(text = "时", color = palette.textSecondary, fontSize = 12.sp, fontWeight = FontWeight.Bold)
                }
                Box(modifier = Modifier.weight(1f), contentAlignment = Alignment.Center) {
                    Text(text = "分", color = palette.textSecondary, fontSize = 12.sp, fontWeight = FontWeight.Bold)
                }
            }

            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(200.dp),
                contentAlignment = Alignment.Center,
            ) {
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(40.dp)
                        .clip(DayNewShapes.Control)
                        .background(palette.surface3)
                        .border(1.dp, palette.borderSubtle, DayNewShapes.Control),
                )

                Row(modifier = Modifier.fillMaxWidth()) {
                    WheelColumn(
                        count = maxHour + 1,
                        listState = hourState,
                        selectedIndex = selectedHour,
                        modifier = Modifier.weight(1f),
                    )
                    WheelColumn(
                        count = if (selectedHour == 24) 1 else 60,
                        listState = minuteState,
                        selectedIndex = selectedMinute,
                        modifier = Modifier.weight(1f),
                    )
                }
            }
        }
    }
}

@Composable
internal fun WheelColumn(
    count: Int,
    listState: LazyListState,
    selectedIndex: Int,
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    val coroutineScope = rememberCoroutineScope()
    val snapBehavior = rememberSnapFlingBehavior(lazyListState = listState)

    LazyColumn(
        state = listState,
        flingBehavior = snapBehavior,
        contentPadding = PaddingValues(vertical = 80.dp),
        modifier = modifier.height(200.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        items(count = count, key = { it }) { index ->
            val distance = abs(index - selectedIndex)
            val fontSize = when (distance) {
                0 -> 22.sp
                1 -> 18.sp
                else -> 15.sp
            }
            val textColor = when (distance) {
                0 -> palette.textPrimary
                1 -> palette.textSecondary.copy(alpha = 0.65f)
                else -> palette.textSecondary.copy(alpha = 0.30f)
            }
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(40.dp)
                    .clickable {
                        coroutineScope.launch { listState.animateScrollToItem(index) }
                    },
                contentAlignment = Alignment.Center,
            ) {
                Text(
                    text = "%02d".format(Locale.ROOT, index),
                    color = textColor,
                    style = TextStyle(
                        fontSize = fontSize,
                        fontWeight = if (distance == 0) FontWeight.Bold else FontWeight.Medium,
                        fontFeatureSettings = "tnum",
                    ),
                )
            }
        }
    }
}
