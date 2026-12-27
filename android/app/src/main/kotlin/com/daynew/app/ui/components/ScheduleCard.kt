package com.daynew.app.ui.components

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.animateContentSize
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.scaleIn
import androidx.compose.animation.scaleOut
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.daynew.app.data.LaneKind
import com.daynew.app.ui.main.ScheduleCardUi
import com.daynew.app.ui.main.TagChipUi
import com.daynew.app.ui.theme.LocalNordPalette
import com.daynew.app.ui.theme.NordFrostTheme
import com.daynew.app.ui.theme.NordMotion
import com.daynew.app.ui.theme.nordClickable
import com.daynew.app.ui.theme.rememberDayNewHaptics
import com.daynew.sync.ScheduleDto
import com.daynew.sync.isEnded

fun parseHexColorOrNull(hex: String?): Color? {
    if (hex.isNullOrBlank()) return null
    return runCatching {
        val cleaned = hex.trim().removePrefix("#")
        val value = cleaned.toLong(16)
        when (cleaned.length) {
            6 -> Color((0xFF000000L or value).toInt())
            8 -> Color(value.toInt())
            else -> null
        }
    }.getOrNull()
}

fun parseHexColor(hex: String?, fallback: Color): Color = parseHexColorOrNull(hex) ?: fallback

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun ScheduleCard(
    card: ScheduleCardUi,
    onToggleDone: () -> Unit,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    isDraggingGhost: Boolean = false,
    onMarkFailed: (() -> Unit)? = null,
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    val isEnded = card.dto.isEnded
    val isFailed = card.dto.failed
    val borderColor = when {
        isDraggingGhost -> palette.accent
        card.isOverdue && !isEnded -> palette.danger.copy(alpha = 0.55f)
        isFailed -> palette.danger.copy(alpha = 0.35f)
        else -> palette.borderSubtle
    }
    val containerColor = if (isDraggingGhost) palette.surface4 else palette.surface2
    val elevation = if (isDraggingGhost) 6.dp else 0.dp

    Surface(
        modifier = modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(12.dp))
            .nordClickable(pressedScale = 0.985f, onClick = onClick),
        shape = RoundedCornerShape(12.dp),
        color = containerColor,
        shadowElevation = elevation,
        border = BorderStroke(1.dp, borderColor),
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(
                    start = 4.dp,
                    end = if (onMarkFailed != null && !isEnded) 8.dp else 16.dp,
                    top = 10.dp,
                    bottom = 12.dp,
                ),
            verticalAlignment = Alignment.Top,
        ) {
            // 48dp × 48dp 安全触控热区圆形复选框
            Box(
                modifier = Modifier
                    .size(48.dp)
                    .clip(CircleShape)
                    .nordClickable(
                        pressedScale = 0.92f,
                        role = Role.Checkbox,
                        onClick = {
                            haptics.confirm()
                            onToggleDone()
                        },
                    )
                    .semantics {
                        contentDescription = when {
                            isFailed -> "恢复待办 ${card.dto.title}"
                            card.dto.done -> "取消完成 ${card.dto.title}"
                            else -> "完成 ${card.dto.title}"
                        }
                    },
                contentAlignment = Alignment.Center,
            ) {
                val checkBg by animateColorAsState(
                    targetValue = when {
                        card.dto.done -> palette.accent
                        isFailed -> palette.dangerTint
                        else -> Color.Transparent
                    },
                    animationSpec = tween(durationMillis = 140, easing = NordMotion.Standard),
                    label = "cardCheckBg",
                )
                val checkBorder by animateColorAsState(
                    targetValue = when {
                        card.dto.done -> palette.accent
                        isFailed -> palette.danger
                        else -> palette.borderStrong
                    },
                    animationSpec = tween(durationMillis = 140, easing = NordMotion.Standard),
                    label = "cardCheckBorder",
                )
                Box(
                    modifier = Modifier
                        .size(20.dp)
                        .clip(CircleShape)
                        .background(checkBg)
                        .border(1.4.dp, checkBorder, CircleShape),
                    contentAlignment = Alignment.Center,
                ) {
                    androidx.compose.animation.AnimatedVisibility(
                        visible = isEnded,
                        enter = fadeIn(tween(110, easing = NordMotion.Enter)) +
                            scaleIn(initialScale = 0.65f, animationSpec = tween(110, easing = NordMotion.Enter)),
                        exit = fadeOut(tween(90, easing = NordMotion.Leave)) +
                            scaleOut(targetScale = 0.65f, animationSpec = tween(90, easing = NordMotion.Leave)),
                    ) {
                        Icon(
                            imageVector = if (isFailed) DayNewIcons.Close else DayNewIcons.Check,
                            contentDescription = null,
                            tint = if (isFailed) palette.danger else palette.onAccent,
                            modifier = Modifier.size(13.dp),
                        )
                    }
                }
            }

            Column(
                modifier = Modifier
                    .weight(1f)
                    .padding(top = 6.dp)
                    .animateContentSize(tween(durationMillis = 150, easing = NordMotion.Standard)),
                verticalArrangement = Arrangement.spacedBy(4.dp),
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                ) {
                    if (card.goalColorHex != null) {
                        Box(
                            modifier = Modifier
                                .size(6.dp)
                                .clip(CircleShape)
                                .background(parseHexColor(card.goalColorHex, palette.accent)),
                        )
                    }
                    Text(
                        text = card.dto.title,
                        color = if (isEnded) palette.textDisabled else palette.textPrimary,
                        fontSize = 14.5.sp,
                        lineHeight = 21.sp,
                        fontWeight = FontWeight.SemiBold,
                        textDecoration = if (isEnded) TextDecoration.LineThrough else TextDecoration.None,
                        maxLines = 2,
                        overflow = TextOverflow.Ellipsis,
                    )
                }

                if (card.dto.note.isNotBlank()) {
                    Text(
                        text = card.dto.note,
                        color = if (isEnded) palette.textDisabled else palette.textSecondary,
                        fontSize = 13.sp,
                        lineHeight = 19.sp,
                        fontWeight = FontWeight.Normal,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                    )
                }

                val hasMeta = isFailed ||
                    card.timeLabel != null ||
                    card.dueDateLabel != null ||
                    card.repeatLabel != null ||
                    card.remindLabel != null ||
                    card.dto.urgent ||
                    card.dto.important ||
                    !card.goalTitle.isNullOrBlank() ||
                    card.tags.isNotEmpty() ||
                    card.personNames.isNotEmpty() ||
                    card.locationNames.isNotEmpty()

                if (hasMeta) {
                    FlowRow(
                        modifier = Modifier.padding(top = 2.dp),
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalArrangement = Arrangement.spacedBy(4.dp),
                    ) {
                        if (isFailed) {
                            MetaPill(
                                text = "失败",
                                textColor = palette.danger,
                                containerColor = palette.danger.copy(alpha = 0.13f),
                            )
                        }
                        card.dueDateLabel?.let { dateText ->
                            MetaPill(
                                text = dateText,
                                textColor = if (card.isOverdue && !isEnded) palette.danger else palette.textSecondary,
                                containerColor = if (card.isOverdue && !isEnded) palette.danger.copy(alpha = 0.13f) else palette.surface3,
                            )
                        }
                        card.timeLabel?.let { time ->
                            MetaPill(
                                text = time,
                                textColor = palette.accent,
                                containerColor = palette.accentTint,
                            )
                        }
                        card.repeatLabel?.let { repeat ->
                            MetaPill(
                                text = "↻ $repeat",
                                textColor = palette.textSecondary,
                                containerColor = palette.surface3,
                            )
                        }
                        card.remindLabel?.let { remind ->
                            MetaPill(
                                text = remind,
                                textColor = palette.textSecondary,
                                containerColor = palette.surface3,
                            )
                        }
                        if (card.dto.urgent) {
                            MetaPill(
                                text = "紧急",
                                textColor = palette.danger,
                                containerColor = palette.danger.copy(alpha = 0.13f),
                            )
                        }
                        if (card.dto.important) {
                            MetaPill(
                                text = "重要",
                                textColor = palette.warning,
                                containerColor = palette.warning.copy(alpha = 0.14f),
                            )
                        }
                        card.tags.forEach { tag ->
                            TagPill(
                                name = tag.name,
                                dotColor = parseHexColor(tag.colorHex, palette.accent),
                            )
                        }
                        card.personNames.forEach { person ->
                            MetaPill(
                                text = "@$person",
                                textColor = palette.textSecondary,
                                containerColor = palette.surface3,
                            )
                        }
                        card.locationNames.forEach { loc ->
                            MetaPill(
                                text = loc,
                                textColor = palette.textSecondary,
                                containerColor = palette.surface3,
                            )
                        }
                        if (!card.goalTitle.isNullOrBlank()) {
                            Row(
                                modifier = Modifier
                                    .defaultMinSize(minHeight = 20.dp)
                                    .padding(horizontal = 2.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(4.dp),
                            ) {
                                Box(
                                    modifier = Modifier
                                        .size(5.dp)
                                        .clip(CircleShape)
                                        .background(parseHexColor(card.goalColorHex, palette.accent)),
                                )
                                Text(
                                    text = card.goalTitle,
                                    color = palette.textSecondary,
                                    fontSize = 11.5.sp,
                                    lineHeight = 15.sp,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis,
                                )
                            }
                        }
                    }
                }
            }

            if (onMarkFailed != null && !isEnded) {
                Box(
                    modifier = Modifier
                        .defaultMinSize(minWidth = 44.dp, minHeight = 40.dp)
                        .clip(RoundedCornerShape(8.dp))
                        .nordClickable(
                            pressedScale = 0.94f,
                            role = Role.Button,
                            onClick = {
                                haptics.reject()
                                onMarkFailed()
                            },
                        )
                        .semantics {
                            contentDescription = "标为失败 ${card.dto.title}"
                        },
                    contentAlignment = Alignment.Center,
                ) {
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(6.dp))
                            .background(palette.dangerTint)
                            .padding(horizontal = 8.dp, vertical = 4.dp),
                        contentAlignment = Alignment.Center,
                    ) {
                        Text(
                            text = "失败",
                            color = palette.danger,
                            fontSize = 11.5.sp,
                            lineHeight = 14.sp,
                            fontWeight = FontWeight.Medium,
                            maxLines = 1,
                        )
                    }
                }
            } else {
                Spacer(modifier = Modifier.width(2.dp))
            }
        }
    }
}

@Composable
private fun MetaPill(
    text: String,
    textColor: Color,
    containerColor: Color,
) {
    Box(
        modifier = Modifier
            .defaultMinSize(minHeight = 20.dp)
            .clip(RoundedCornerShape(6.dp))
            .background(containerColor)
            .padding(horizontal = 6.dp, vertical = 2.dp),
        contentAlignment = Alignment.Center,
    ) {
        Text(
            text = text,
            color = textColor,
            style = TextStyle(
                fontSize = 11.5.sp,
                lineHeight = 14.sp,
                fontWeight = FontWeight.Medium,
                fontFeatureSettings = "tnum",
            ),
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
        )
    }
}

@Composable
private fun TagPill(
    name: String,
    dotColor: Color,
) {
    val palette = LocalNordPalette.current
    Row(
        modifier = Modifier
            .defaultMinSize(minHeight = 20.dp)
            .clip(RoundedCornerShape(6.dp))
            .background(palette.surface3)
            .border(1.dp, palette.borderSubtle, RoundedCornerShape(6.dp))
            .padding(horizontal = 6.dp, vertical = 2.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(4.dp),
    ) {
        Box(
            modifier = Modifier
                .size(5.dp)
                .clip(CircleShape)
                .background(dotColor),
        )
        Text(
            text = name,
            color = palette.textSecondary,
            fontSize = 11.5.sp,
            lineHeight = 14.sp,
            maxLines = 1,
        )
    }
}

private fun sampleScheduleCardUi(): ScheduleCardUi = ScheduleCardUi(
    id = "preview-1",
    dto = ScheduleDto(
        id = "preview-1",
        title = "整理 Q4 产品路线图与安卓排期",
        note = "对齐桌面小组件与精确闹钟优先级",
        due = "2026-12-24",
        start = "14:00",
        end = "15:00",
        remind = "pre5,start",
        important = true,
    ),
    lane = LaneKind.TODAY,
    goalTitle = "日新安卓版",
    goalColorHex = "#527CE6",
    tags = listOf(
        TagChipUi(id = "t1", name = "规划", colorHex = "#5E81AC"),
        TagChipUi(id = "t2", name = "Android", colorHex = "#A3BE8C"),
    ),
    timeLabel = "14:00 - 15:00",
    dueDateLabel = null,
    repeatLabel = null,
    remindLabel = "提前5分 · 开始时",
    isOverdue = false,
)

@Preview(name = "ScheduleCard Light", showBackground = true, widthDp = 360)
@Composable
private fun ScheduleCardLightPreview() {
    NordFrostTheme(darkTheme = false) {
        Surface(color = LocalNordPalette.current.surface0) {
            Box(modifier = Modifier.padding(12.dp)) {
                ScheduleCard(
                    card = sampleScheduleCardUi(),
                    onToggleDone = {},
                    onClick = {},
                )
            }
        }
    }
}

@Preview(name = "ScheduleCard Dark", showBackground = true, widthDp = 360)
@Composable
private fun ScheduleCardDarkPreview() {
    NordFrostTheme(darkTheme = true) {
        Surface(color = LocalNordPalette.current.surface0) {
            Box(modifier = Modifier.padding(12.dp)) {
                ScheduleCard(
                    card = sampleScheduleCardUi(),
                    onToggleDone = {},
                    onClick = {},
                )
            }
        }
    }
}
