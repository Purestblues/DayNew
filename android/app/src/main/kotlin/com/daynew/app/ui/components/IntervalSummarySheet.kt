package com.daynew.app.ui.components

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.daynew.app.data.DayNewRepository
import com.daynew.app.focus.FocusIntervalRecord
import com.daynew.app.focus.FocusIntervalSummary
import com.daynew.app.ui.theme.DayNewShapes
import com.daynew.app.ui.theme.LocalNordPalette
import com.daynew.app.ui.theme.rememberDayNewHaptics
import com.daynew.sync.GoalDto
import com.daynew.sync.TagDto
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

private data class IntervalItemDraft(
    val title: String = "",
    val note: String = "",
    val tagIds: List<String> = emptyList(),
    val goalIds: List<String> = emptyList(),
    val urgent: Boolean = false,
    val important: Boolean = false,
)

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun IntervalSummarySheet(
    summary: FocusIntervalSummary,
    tags: List<TagDto>,
    goals: List<GoalDto>,
    onCommit: (List<DayNewRepository.IntervalFocusPersistEntry>) -> Unit,
    onDismiss: () -> Unit,
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    val sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)
    val hasMultiple = summary.focusSegments.size >= 2
    var useUnified by remember(summary) { mutableStateOf(true) }
    var unifiedDraft by remember(summary) { mutableStateOf(IntervalItemDraft()) }
    val perSegDrafts = remember(summary) {
        mutableStateListOf<IntervalItemDraft>().apply {
            repeat(summary.focusSegments.size) { add(IntervalItemDraft()) }
        }
    }
    val numbers = TextStyle(fontFamily = com.daynew.app.ui.theme.DayNewFontFamily, fontFeatureSettings = "tnum")

    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = sheetState,
        containerColor = palette.surface4,
        shape = DayNewShapes.BottomSheet,
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .imePadding()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 18.dp, vertical = 10.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Text(
                text = "已完成 ${summary.completedRounds} 轮自动间歇",
                color = palette.textPrimary,
                fontSize = 18.sp,
                fontWeight = FontWeight.Bold,
            )
            Text(
                text = "总专注 ${formatDurationCn(summary.totalFocusMs)} · 总休息 ${formatDurationCn(summary.totalBreakMs)} · 已自动写入休息 ${summary.persistedBreakCount} 条",
                color = palette.textSecondary,
                style = numbers.copy(fontSize = 12.5.sp),
            )

            if (hasMultiple) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(
                        selected = useUnified,
                        onClick = { useUnified = true },
                        label = { Text("统一使用同一条日程信息", fontSize = 12.sp) },
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = palette.accent.copy(alpha = 0.16f),
                            selectedLabelColor = palette.accent,
                        ),
                    )
                    FilterChip(
                        selected = !useUnified,
                        onClick = { useUnified = false },
                        label = { Text("分段单独设置", fontSize = 12.sp) },
                        colors = FilterChipDefaults.filterChipColors(
                            selectedContainerColor = palette.accent.copy(alpha = 0.16f),
                            selectedLabelColor = palette.accent,
                        ),
                    )
                }
            }

            if (summary.focusSegments.isEmpty()) {
                Text(
                    text = "本次专注时长较短，无需写入专注日程。",
                    color = palette.textSecondary,
                    fontSize = 13.sp,
                )
            } else if (useUnified) {
                IntervalDraftCard(
                    header = "应用到全部 ${summary.focusSegments.size} 段专注（标题留空默认为「专注」）",
                    rangeText = null,
                    draft = unifiedDraft,
                    tags = tags,
                    goals = goals,
                    showReusePrevious = false,
                    onReusePrevious = {},
                    onChange = { unifiedDraft = it },
                )
            } else {
                summary.focusSegments.forEachIndexed { index, seg ->
                    IntervalDraftCard(
                        header = "第 ${index + 1} 段 · 第 ${seg.round} 轮",
                        rangeText = formatSegmentRange(seg),
                        draft = perSegDrafts[index],
                        tags = tags,
                        goals = goals,
                        showReusePrevious = index >= 1,
                        onReusePrevious = {
                            if (index >= 1) {
                                perSegDrafts[index] = perSegDrafts[index - 1]
                            }
                        },
                        onChange = { perSegDrafts[index] = it },
                    )
                }
            }

            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(top = 4.dp, bottom = 12.dp),
                horizontalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                OutlinedButton(
                    onClick = onDismiss,
                    modifier = Modifier
                        .weight(1f)
                        .defaultMinSize(minHeight = 48.dp),
                    shape = DayNewShapes.Control,
                    border = BorderStroke(1.dp, palette.borderSubtle),
                ) {
                    Text("暂不保存", color = palette.textSecondary)
                }
                Button(
                    onClick = {
                        haptics.confirm()
                        val entries = summary.focusSegments.mapIndexed { idx, seg ->
                            val d = if (useUnified) unifiedDraft else perSegDrafts[idx]
                            DayNewRepository.IntervalFocusPersistEntry(
                                segmentId = seg.id,
                                startedEpochMs = seg.startedEpochMs,
                                endedEpochMs = seg.endedEpochMs,
                                title = d.title,
                                note = d.note,
                                tagIds = d.tagIds,
                                goalIds = d.goalIds,
                                urgent = d.urgent,
                                important = d.important,
                            )
                        }
                        onCommit(entries)
                    },
                    modifier = Modifier
                        .weight(1f)
                        .defaultMinSize(minHeight = 48.dp),
                    shape = DayNewShapes.Control,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = palette.accent,
                        contentColor = palette.onAccent,
                    ),
                ) {
                    Text("写入日程表", fontWeight = FontWeight.Bold)
                }
            }

            Spacer(modifier = Modifier.height(6.dp))
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun IntervalDraftCard(
    header: String,
    rangeText: String?,
    draft: IntervalItemDraft,
    tags: List<TagDto>,
    goals: List<GoalDto>,
    showReusePrevious: Boolean,
    onReusePrevious: () -> Unit,
    onChange: (IntervalItemDraft) -> Unit,
) {
    val palette = LocalNordPalette.current
    Surface(
        modifier = Modifier.fillMaxWidth(),
        shape = DayNewShapes.Control,
        color = palette.surface3,
        border = BorderStroke(1.dp, palette.borderSubtle),
        shadowElevation = 0.dp,
    ) {
        Column(
            modifier = Modifier.padding(12.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(header, color = palette.textPrimary, fontSize = 13.sp, fontWeight = FontWeight.Bold)
                    if (!rangeText.isNullOrBlank()) {
                        Text(
                            rangeText,
                            color = palette.textSecondary,
                            style = TextStyle(fontFeatureSettings = "tnum", fontSize = 11.5.sp),
                        )
                    }
                }
                if (showReusePrevious) {
                    TextButton(
                        onClick = onReusePrevious,
                        modifier = Modifier.defaultMinSize(minHeight = 40.dp),
                    ) {
                        Text("复用上条日程信息", color = palette.accent, fontSize = 12.sp)
                    }
                }
            }

            OutlinedTextField(
                value = draft.title,
                onValueChange = { onChange(draft.copy(title = it)) },
                placeholder = { Text("专注标题（留空默认「专注」）", color = palette.textDisabled, fontSize = 12.5.sp) },
                singleLine = true,
                shape = DayNewShapes.Control,
                colors = OutlinedTextFieldDefaults.colors(
                    focusedContainerColor = palette.surface2,
                    unfocusedContainerColor = palette.surface2,
                    focusedBorderColor = palette.accent,
                    unfocusedBorderColor = palette.borderSubtle,
                ),
                modifier = Modifier.fillMaxWidth(),
            )

            OutlinedTextField(
                value = draft.note,
                onValueChange = { onChange(draft.copy(note = it)) },
                placeholder = { Text("备注（可选）", color = palette.textDisabled, fontSize = 12.5.sp) },
                minLines = 2,
                maxLines = 4,
                shape = DayNewShapes.Control,
                colors = OutlinedTextFieldDefaults.colors(
                    focusedContainerColor = palette.surface2,
                    unfocusedContainerColor = palette.surface2,
                    focusedBorderColor = palette.accent,
                    unfocusedBorderColor = palette.borderSubtle,
                ),
                modifier = Modifier.fillMaxWidth(),
            )

            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalArrangement = Arrangement.spacedBy(4.dp),
            ) {
                FilterChip(
                    selected = draft.urgent,
                    onClick = { onChange(draft.copy(urgent = !draft.urgent)) },
                    label = { Text("紧急", fontSize = 11.5.sp) },
                )
                FilterChip(
                    selected = draft.important,
                    onClick = { onChange(draft.copy(important = !draft.important)) },
                    label = { Text("重要", fontSize = 11.5.sp) },
                )
                tags.forEach { tag ->
                    val selected = tag.id in draft.tagIds
                    FilterChip(
                        selected = selected,
                        onClick = {
                            val next = if (selected) draft.tagIds - tag.id else draft.tagIds + tag.id
                            onChange(draft.copy(tagIds = next))
                        },
                        label = { Text("#${tag.name}", fontSize = 11.5.sp) },
                    )
                }
            }

            if (goals.isNotEmpty()) {
                FlowRow(
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalArrangement = Arrangement.spacedBy(4.dp),
                ) {
                    goals.forEach { goal ->
                        val selected = goal.id in draft.goalIds
                        FilterChip(
                            selected = selected,
                            onClick = {
                                val next = if (selected) draft.goalIds - goal.id else draft.goalIds + goal.id
                                onChange(draft.copy(goalIds = next))
                            },
                            label = { Text(goal.title, fontSize = 11.5.sp) },
                        )
                    }
                }
            }
        }
    }
}

private fun formatSegmentRange(seg: FocusIntervalRecord): String {
    val zone = ZoneId.systemDefault()
    val fmt = DateTimeFormatter.ofPattern("MM-dd HH:mm", Locale.ROOT)
    val start = Instant.ofEpochMilli(seg.startedEpochMs).atZone(zone).format(fmt)
    val end = Instant.ofEpochMilli(seg.endedEpochMs).atZone(zone).format(DateTimeFormatter.ofPattern("HH:mm", Locale.ROOT))
    val mins = ((seg.endedEpochMs - seg.startedEpochMs) / 60_000L).coerceAtLeast(1L)
    return "$start – $end · $mins 分钟"
}

private fun formatDurationCn(ms: Long): String {
    val totalMins = (ms / 60_000L).coerceAtLeast(0L)
    if (totalMins < 60L) return "$totalMins 分钟"
    val h = totalMins / 60L
    val m = totalMins % 60L
    return if (m == 0L) "$h 小时" else "$h 小时 $m 分钟"
}
