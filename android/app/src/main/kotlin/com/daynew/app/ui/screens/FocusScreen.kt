package com.daynew.app.ui.screens

import android.Manifest
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.daynew.app.focus.FocusAction
import com.daynew.app.focus.FocusSession
import com.daynew.app.focus.FocusUiState
import com.daynew.app.ui.components.parseHexColor
import com.daynew.app.ui.main.ScheduleCardUi
import com.daynew.app.ui.theme.DayNewShapes
import com.daynew.app.ui.theme.LocalNordPalette
import com.daynew.app.ui.theme.rememberDayNewHaptics

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun FocusScreen(
    state: FocusUiState,
    candidates: List<ScheduleCardUi>,
    intervalWorkMinutes: Int = 45,
    intervalBreakMinutes: Int = 15,
    onUpdateIntervalMinutes: (Int, Int) -> Unit = { _, _ -> },
    onStartAutoInterval: () -> Unit = {},
    onStartFree: (String) -> Unit,
    onStartTask: (String, Int?, Boolean) -> Unit,
    onUpdateFreeTitle: (String) -> Unit,
    onCompleteFreeToSchedule: (FocusSession) -> Unit,
    onAction: (String, Long, FocusAction) -> Unit,
    onRefreshPermissions: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    val context = LocalContext.current
    var idleFreeTitle by rememberSaveable { mutableStateOf("") }
    var completing by remember { mutableStateOf<FocusSession?>(null) }
    val session = state.session
    val numbers = TextStyle(fontFamily = com.daynew.app.ui.theme.DayNewFontFamily, fontFeatureSettings = "tnum")

    val permissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {
        onRefreshPermissions()
    }
    LaunchedEffect(Unit) { onRefreshPermissions() }

    Column(
        modifier = modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 16.dp, vertical = 12.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        Text(
            text = "今日时段日程到点自动开始倒计时；不定时长的工作可随时开启自由正计时",
            color = palette.textSecondary,
            fontSize = 12.5.sp,
            lineHeight = 18.sp,
        )

        // 1. 主计时英雄卡（全面对齐 PC 端 FocusPageTemplate）
        Surface(
            modifier = Modifier.fillMaxWidth(),
            shape = DayNewShapes.Card,
            color = palette.surface2,
            border = BorderStroke(1.dp, palette.cardBorderSubtle),
            shadowElevation = if (palette.isDark) 0.dp else 1.5.dp,
        ) {
            if (session != null) {
                var runningFreeTitle by remember(session.id) {
                    mutableStateOf(
                        if (session.title == "自由专注" || session.title == "自由正计时") "" else session.title,
                    )
                }
                val dotColor = when {
                    state.overtime -> palette.warning
                    !session.running -> palette.textDisabled
                    state.isIntervalBreak -> palette.success
                    else -> palette.accent
                }
                Column(
                    modifier = Modifier.padding(18.dp),
                    verticalArrangement = Arrangement.spacedBy(14.dp),
                ) {
                    // 状态胶囊 + 副状态
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(10.dp),
                    ) {
                        Row(
                            modifier = Modifier
                                .clip(DayNewShapes.Badge)
                                .background(palette.surface3)
                                .padding(horizontal = 8.dp, vertical = 3.dp),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(7.dp)
                                    .clip(CircleShape)
                                    .background(dotColor),
                            )
                            Text(
                                text = state.modeLabel,
                                color = palette.textSecondary,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.Bold,
                            )
                        }
                        Text(
                            text = state.subStatusText,
                            color = if (state.overtime) palette.warning else palette.textSecondary,
                            style = numbers.copy(fontSize = 12.sp),
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                        )
                    }

                    // 标题区（自由模式支持直接输入更新标题）
                    if (state.isFreeMode) {
                        OutlinedTextField(
                            value = runningFreeTitle,
                            onValueChange = {
                                runningFreeTitle = it
                                onUpdateFreeTitle(it)
                            },
                            placeholder = {
                                Text(
                                    text = "输入正在做的事（可选，结束时将自动带入日程卡片）",
                                    color = palette.textDisabled,
                                    fontSize = 12.5.sp,
                                )
                            },
                            singleLine = true,
                            textStyle = TextStyle(
                                fontFamily = com.daynew.app.ui.theme.DayNewFontFamily,
                                color = palette.textPrimary,
                                fontSize = 15.sp,
                                fontWeight = FontWeight.Bold,
                            ),
                            shape = DayNewShapes.Control,
                            colors = OutlinedTextFieldDefaults.colors(
                                focusedContainerColor = palette.surface1,
                                unfocusedContainerColor = palette.surface1,
                                focusedBorderColor = palette.accent,
                                unfocusedBorderColor = palette.borderSubtle,
                            ),
                            modifier = Modifier.fillMaxWidth(),
                        )
                    } else {
                        Text(
                            text = session.title,
                            color = palette.textPrimary,
                            fontSize = 20.sp,
                            fontWeight = FontWeight.ExtraBold,
                            lineHeight = 26.sp,
                        )
                    }

                    // 大号等宽数字时钟
                    Text(
                        text = if (state.overtime && state.isCountdown) "+${state.clockText}" else state.clockText,
                        style = numbers.copy(fontSize = 44.sp, fontWeight = FontWeight.ExtraBold, letterSpacing = (-1.0).sp),
                        color = if (state.overtime) palette.warning else palette.textPrimary,
                        modifier = Modifier.align(Alignment.CenterHorizontally),
                    )

                    // 倒计时进度条
                    if (state.isCountdown) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(4.dp)
                                .clip(RoundedCornerShape(2.dp))
                                .background(palette.surface3),
                        ) {
                            if (state.progress > 0f) {
                                Box(
                                    modifier = Modifier
                                        .fillMaxWidth(state.progress)
                                        .fillMaxHeight()
                                        .clip(RoundedCornerShape(2.dp))
                                        .background(
                                            when {
                                                state.overtime -> palette.warning
                                                state.isIntervalBreak -> palette.success
                                                else -> palette.accent
                                            }
                                        ),
                                )
                            }
                        }
                    }

                    // 操作条：自动间歇模式严格只提供「暂停/继续」与「结束模式」（无跳过、无 +5 分、无标为完成）
                    FlowRow(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        FocusGhostButton(
                            text = if (session.running) "暂停" else "继续",
                            onClick = {
                                haptics.tap()
                                onAction(
                                    session.id,
                                    session.revision,
                                    if (session.running) FocusAction.PAUSE else FocusAction.RESUME,
                                )
                            },
                        )
                        if (state.isAutoInterval) {
                            FocusPrimaryButton(
                                text = "结束模式",
                                onClick = {
                                    haptics.confirm()
                                    onAction(session.id, session.revision, FocusAction.END_INTERVAL)
                                },
                            )
                        } else {
                            if (state.isCountdown) {
                                FocusGhostButton(
                                    text = "+5 分钟",
                                    enabled = (session.durationMs ?: 0L) < 180 * FocusSession.MINUTE_MS,
                                    onClick = {
                                        haptics.tap()
                                        onAction(session.id, session.revision, FocusAction.EXTEND)
                                    },
                                )
                            }
                            FocusPrimaryButton(
                                text = if (state.isFreeMode) "结束并存为日程" else "标为完成",
                                onClick = {
                                    if (state.isFreeMode) {
                                        haptics.confirm()
                                        onCompleteFreeToSchedule(session)
                                    } else {
                                        haptics.tap()
                                        completing = session
                                    }
                                },
                            )
                            FocusSubtleTextButton(
                                text = if (session.autoFollow) "跳过" else "结束",
                                onClick = {
                                    haptics.tap()
                                    onAction(session.id, session.revision, FocusAction.STOP)
                                },
                            )
                        }
                    }

                    // 自动间歇模式日程冲突二选一提醒横幅
                    val conflictTitle = state.intervalConflictTitle
                    if (state.isAutoInterval && !conflictTitle.isNullOrBlank()) {
                        Surface(
                            modifier = Modifier.fillMaxWidth(),
                            shape = DayNewShapes.Control,
                            color = palette.warning.copy(alpha = 0.14f),
                            border = BorderStroke(1.dp, palette.warning),
                            shadowElevation = 0.dp,
                        ) {
                            Column(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(horizontal = 12.dp, vertical = 10.dp),
                                verticalArrangement = Arrangement.spacedBy(8.dp),
                            ) {
                                Text(
                                    text = "日程冲突：「$conflictTitle」（${state.intervalConflictRange.orEmpty()}）已开始",
                                    color = palette.warning,
                                    fontSize = 13.sp,
                                    fontWeight = FontWeight.Bold,
                                )
                                FlowRow(
                                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                                    verticalArrangement = Arrangement.spacedBy(6.dp),
                                ) {
                                    FocusGhostButton(
                                        text = "继续当前专注",
                                        onClick = {
                                            haptics.tap()
                                            onAction(session.id, session.revision, FocusAction.INTERVAL_KEEP)
                                        },
                                    )
                                    FocusPrimaryButton(
                                        text = "按原有日程开始专注",
                                        onClick = {
                                            haptics.confirm()
                                            onAction(session.id, session.revision, FocusAction.INTERVAL_SWITCH_TO_SCHEDULE)
                                        },
                                    )
                                }
                            }
                        }
                    }

                    if (session.longFocusAlerted) {
                        Surface(
                            modifier = Modifier.fillMaxWidth(),
                            shape = DayNewShapes.Control,
                            color = palette.warning.copy(alpha = 0.14f),
                            border = BorderStroke(1.dp, palette.warning),
                            shadowElevation = 0.dp,
                        ) {
                            Column(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(horizontal = 12.dp, vertical = 10.dp),
                                verticalArrangement = Arrangement.spacedBy(8.dp),
                            ) {
                                Text(
                                    text = "已连续专注超过 5 小时，还在继续专注吗？",
                                    color = palette.warning,
                                    fontSize = 13.sp,
                                    fontWeight = FontWeight.Bold,
                                )
                                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                    FocusGhostButton(
                                        text = "还在专注",
                                        enabled = true,
                                        onClick = {
                                            haptics.tap()
                                            onAction(session.id, session.revision, FocusAction.CONFIRM_STILL_FOCUSING)
                                        },
                                    )
                                    FocusPrimaryButton(
                                        text = "结束",
                                        onClick = {
                                            if (state.isAutoInterval) {
                                                haptics.confirm()
                                                onAction(session.id, session.revision, FocusAction.END_INTERVAL)
                                            } else if (state.isFreeMode) {
                                                haptics.confirm()
                                                onCompleteFreeToSchedule(session)
                                            } else {
                                                haptics.confirm()
                                                onAction(session.id, session.revision, FocusAction.END_LONG_FOCUS)
                                            }
                                        },
                                    )
                                }
                            }
                        }
                    }

                    if (session.rebootPaused) {
                        Text(
                            text = "设备已重启或无法确认启动标识，已暂停。仅保留上次操作时保存的累计时长，可点击「继续」。",
                            color = palette.warning,
                            fontSize = 13.sp,
                            lineHeight = 18.sp,
                        )
                    }
                }
            } else {
                // 空闲状态：自由专注入口（对齐 PC 端空闲英雄卡）
                Column(
                    modifier = Modifier.padding(18.dp),
                    verticalArrangement = Arrangement.spacedBy(12.dp),
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(10.dp),
                    ) {
                        Box(
                            modifier = Modifier
                                .clip(DayNewShapes.Badge)
                                .background(palette.surface3)
                                .padding(horizontal = 8.dp, vertical = 2.dp),
                        ) {
                            Text(
                                text = "自由专注 · 正计时",
                                color = palette.accent,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.Bold,
                            )
                        }
                        Text(
                            text = "当前时段暂无自动跟随日程",
                            color = palette.textSecondary,
                            fontSize = 12.sp,
                        )
                    }

                    Text(
                        text = "想一口气完成一项不定时长的工作？直接开始正计时，结束时弹出日程卡片并自动保存为已完成。",
                        color = palette.textSecondary,
                        fontSize = 13.sp,
                        lineHeight = 19.sp,
                    )

                    OutlinedTextField(
                        value = idleFreeTitle,
                        onValueChange = { idleFreeTitle = it },
                        placeholder = {
                            Text(
                                text = "准备专注做什么？（可留空，结束时再填）",
                                color = palette.textDisabled,
                                fontSize = 13.sp,
                            )
                        },
                        singleLine = true,
                        textStyle = TextStyle(
                            fontFamily = com.daynew.app.ui.theme.DayNewFontFamily,
                            fontWeight = FontWeight.Medium,
                            color = palette.textPrimary,
                            fontSize = 14.sp,
                        ),
                        keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
                        keyboardActions = KeyboardActions(
                            onDone = {
                                haptics.tap()
                                val title = idleFreeTitle
                                idleFreeTitle = ""
                                onStartFree(title)
                            },
                        ),
                        shape = DayNewShapes.Control,
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedContainerColor = palette.surface1,
                            unfocusedContainerColor = palette.surface1,
                            focusedBorderColor = palette.accent,
                            unfocusedBorderColor = palette.borderSubtle,
                        ),
                        modifier = Modifier.fillMaxWidth(),
                    )

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Text(
                            text = "00:00",
                            style = numbers.copy(fontSize = 34.sp, fontWeight = FontWeight.ExtraBold),
                            color = palette.textDisabled,
                        )
                        FocusPrimaryButton(
                            text = "开始自由专注",
                            onClick = {
                                haptics.tap()
                                val title = idleFreeTitle
                                idleFreeTitle = ""
                                onStartFree(title)
                            },
                        )
                    }
                }
            }
        }

        // 1b. 自动间歇模式（课程表模式）启动卡片（仅空闲时展示）
        if (session == null) {
            Surface(
                modifier = Modifier.fillMaxWidth(),
                shape = DayNewShapes.Control,
                color = palette.surface2,
                border = BorderStroke(1.dp, palette.borderSubtle),
                shadowElevation = 0.dp,
            ) {
                Column(
                    modifier = Modifier.padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Text(
                            text = "自动间歇模式（课程表）",
                            color = palette.textPrimary,
                            fontSize = 14.5.sp,
                            fontWeight = FontWeight.Bold,
                        )
                        Text(
                            text = "$intervalWorkMinutes 分专注 / $intervalBreakMinutes 分休息",
                            color = palette.accent,
                            style = numbers.copy(fontSize = 12.sp, fontWeight = FontWeight.Bold),
                        )
                    }
                    Text(
                        text = "无需先建日程，自动循环专注与休息；每段休息结束自动写入「休息」日程，全部结束后再填专注信息。",
                        color = palette.textSecondary,
                        fontSize = 12.5.sp,
                        lineHeight = 18.sp,
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            FocusQuickChipButton(
                                text = "45/15",
                                accent = intervalWorkMinutes == 45 && intervalBreakMinutes == 15,
                                enabled = true,
                                onClick = { onUpdateIntervalMinutes(45, 15) },
                            )
                            FocusQuickChipButton(
                                text = "25/5",
                                accent = intervalWorkMinutes == 25 && intervalBreakMinutes == 5,
                                enabled = true,
                                onClick = { onUpdateIntervalMinutes(25, 5) },
                            )
                            FocusQuickChipButton(
                                text = "50/10",
                                accent = intervalWorkMinutes == 50 && intervalBreakMinutes == 10,
                                enabled = true,
                                onClick = { onUpdateIntervalMinutes(50, 10) },
                            )
                        }
                        FocusGhostButton(
                            text = "开启自动间歇",
                            onClick = {
                                haptics.tap()
                                onStartAutoInterval()
                            },
                        )
                    }
                }
            }
        }

        // 2. 今日待专注日程（对齐 PC 端左列卡片 + 快选按钮）
        Surface(
            modifier = Modifier.fillMaxWidth(),
            shape = DayNewShapes.Control,
            color = palette.surface2,
            border = BorderStroke(1.dp, palette.borderSubtle),
            shadowElevation = 0.dp,
        ) {
            Column(
                modifier = Modifier.padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Text(
                        text = "今日待专注日程",
                        color = palette.textPrimary,
                        fontSize = 14.5.sp,
                        fontWeight = FontWeight.Bold,
                    )
                    Text(
                        text = "${candidates.size} 项",
                        color = palette.textSecondary,
                        style = numbers.copy(fontSize = 12.sp),
                    )
                }

                if (candidates.isEmpty()) {
                    Text(
                        text = "今天暂无未完成日程，可以直接在上方开启「自由专注」",
                        color = palette.textSecondary,
                        fontSize = 12.5.sp,
                        modifier = Modifier.padding(vertical = 4.dp),
                    )
                } else {
                    candidates.forEach { card ->
                        val hasRange = !card.dto.start.isNullOrBlank() && !card.dto.end.isNullOrBlank()
                        val meta = listOfNotNull(
                            card.timeLabel,
                            card.goalTitle,
                            card.tags.firstOrNull()?.name,
                        ).joinToString(" · ")
                        val goalColor = card.goalColorHex?.let { parseHexColor(it, palette.accent) }

                        Surface(
                            modifier = Modifier.fillMaxWidth(),
                            shape = DayNewShapes.Control,
                            color = palette.surface3,
                            border = BorderStroke(1.dp, palette.borderSubtle),
                            shadowElevation = 0.dp,
                        ) {
                            Column(
                                modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
                                verticalArrangement = Arrangement.spacedBy(8.dp),
                            ) {
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                                ) {
                                    Column(
                                        modifier = Modifier.weight(1f),
                                        verticalArrangement = Arrangement.spacedBy(2.dp),
                                    ) {
                                        Row(
                                            verticalAlignment = Alignment.CenterVertically,
                                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                                        ) {
                                            if (goalColor != null) {
                                                Box(
                                                    modifier = Modifier
                                                        .size(6.dp)
                                                        .clip(CircleShape)
                                                        .background(goalColor),
                                                )
                                            }
                                            Text(
                                                text = card.dto.title,
                                                color = palette.textPrimary,
                                                fontSize = 13.5.sp,
                                                fontWeight = FontWeight.Bold,
                                                maxLines = 2,
                                                overflow = TextOverflow.Ellipsis,
                                            )
                                        }
                                        if (meta.isNotBlank()) {
                                            Text(
                                                text = meta,
                                                color = palette.textSecondary,
                                                style = numbers.copy(fontSize = 11.5.sp),
                                                maxLines = 1,
                                                overflow = TextOverflow.Ellipsis,
                                            )
                                        }
                                    }

                                    if (hasRange) {
                                        FocusQuickChipButton(
                                            text = "开始专注",
                                            accent = true,
                                            enabled = session == null,
                                            onClick = {
                                                haptics.tap()
                                                onStartTask(card.id, null, false)
                                            },
                                        )
                                    }
                                }

                                if (!hasRange) {
                                    Row(
                                        modifier = Modifier.fillMaxWidth(),
                                        horizontalArrangement = Arrangement.End,
                                        verticalAlignment = Alignment.CenterVertically,
                                    ) {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                                            FocusQuickChipButton(
                                                text = "25分",
                                                accent = false,
                                                enabled = session == null,
                                                onClick = {
                                                    haptics.tap()
                                                    onStartTask(card.id, 25, false)
                                                },
                                            )
                                            FocusQuickChipButton(
                                                text = "45分",
                                                accent = false,
                                                enabled = session == null,
                                                onClick = {
                                                    haptics.tap()
                                                    onStartTask(card.id, 45, false)
                                                },
                                            )
                                            FocusQuickChipButton(
                                                text = "正计时",
                                                accent = true,
                                                enabled = session == null,
                                                onClick = {
                                                    haptics.tap()
                                                    onStartTask(card.id, null, true)
                                                },
                                            )
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        // 3. 系统提示与权限引导区（通知 / 精确闹钟 / 灵动岛实时活动）
        state.notice?.let {
            Text(text = it, color = palette.textSecondary, fontSize = 13.sp, lineHeight = 18.sp)
        }
        if (!state.notificationAllowed ||
            !state.exactAlarmAllowed ||
            (Build.VERSION.SDK_INT >= 36 && !state.promotedNotificationAllowed)
        ) {
            Surface(
                modifier = Modifier.fillMaxWidth(),
                shape = DayNewShapes.Control,
                color = palette.surface2,
                border = BorderStroke(1.dp, palette.borderSubtle),
                shadowElevation = 0.dp,
            ) {
                Column(
                    modifier = Modifier.padding(14.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Text(
                        text = "后台提醒与灵动岛权限",
                        color = palette.textPrimary,
                        fontSize = 13.5.sp,
                        fontWeight = FontWeight.Bold,
                    )
                    if (!state.notificationAllowed) {
                        Text(
                            text = "通知未开启：计时不受影响，但无法显示后台提醒与灵动岛实时计时。",
                            color = palette.warning,
                            fontSize = 12.5.sp,
                        )
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                                FocusGhostButton("允许通知", modifier = Modifier.weight(1f)) {
                                    permissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                                }
                            }
                            FocusGhostButton("通知设置", modifier = Modifier.weight(1f)) {
                                runCatching {
                                    context.startActivity(
                                        Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                                            .putExtra(Settings.EXTRA_APP_PACKAGE, context.packageName),
                                    )
                                }
                            }
                        }
                    }
                    if (Build.VERSION.SDK_INT >= 36 && !state.promotedNotificationAllowed) {
                        Text(
                            text = "实时活动（灵动岛）尚未授权：开启后专注计时可在状态栏胶囊中实时显示。",
                            color = palette.textSecondary,
                            fontSize = 12.5.sp,
                        )
                        FocusGhostButton("开启实时活动权限") {
                            val openedPromotion = runCatching {
                                context.startActivity(
                                    Intent("android.settings.APP_NOTIFICATION_PROMOTION_SETTINGS")
                                        .putExtra(Settings.EXTRA_APP_PACKAGE, context.packageName),
                                )
                            }.isSuccess
                            if (!openedPromotion) {
                                runCatching {
                                    context.startActivity(
                                        Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                                            .putExtra(Settings.EXTRA_APP_PACKAGE, context.packageName),
                                    )
                                }
                            }
                        }
                    }
                    if (!state.exactAlarmAllowed) {
                        Text(
                            text = "精确闹钟未授权：后台倒计时到期提醒可能略有延迟。",
                            color = palette.warning,
                            fontSize = 12.5.sp,
                        )
                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                            FocusGhostButton("精确闹钟设置") {
                                runCatching {
                                    context.startActivity(
                                        Intent(
                                            Settings.ACTION_REQUEST_SCHEDULE_EXACT_ALARM,
                                            Uri.parse("package:${context.packageName}"),
                                        ),
                                    )
                                }
                            }
                        }
                    }
                }
            }
        }

        Spacer(modifier = Modifier.height(8.dp))
    }

    completing?.let { target ->
        AlertDialog(
            onDismissRequest = { completing = null },
            containerColor = palette.surface4,
            shape = DayNewShapes.Card,
            title = { Text("完成这次任务？") },
            text = { Text("将完成「${target.title}」并结束计时。重复任务会推进到下一期；只想结束专注请使用“结束”。") },
            confirmButton = {
                TextButton(
                    onClick = {
                        haptics.confirm()
                        // The confirmation retains its original revision: a changed session is never completed.
                        onAction(target.id, target.revision, FocusAction.COMPLETE)
                        completing = null
                    },
                    modifier = Modifier.defaultMinSize(minHeight = 48.dp),
                ) { Text("标为完成") }
            },
            dismissButton = {
                TextButton(
                    onClick = { completing = null },
                    modifier = Modifier.defaultMinSize(minHeight = 48.dp),
                ) { Text("取消") }
            },
        )
    }
}

@Composable
private fun FocusPrimaryButton(
    text: String,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    onClick: () -> Unit,
) {
    val palette = LocalNordPalette.current
    Button(
        onClick = onClick,
        enabled = enabled,
        modifier = modifier.defaultMinSize(minHeight = 40.dp),
        shape = DayNewShapes.Badge,
        contentPadding = PaddingValues(horizontal = 14.dp, vertical = 8.dp),
        colors = ButtonDefaults.buttonColors(
            containerColor = palette.accent,
            contentColor = palette.onAccent,
        ),
    ) {
        Text(text, fontSize = 13.sp, fontWeight = FontWeight.Bold, style = TextStyle(fontFeatureSettings = "tnum"))
    }
}

@Composable
private fun FocusGhostButton(
    text: String,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    onClick: () -> Unit,
) {
    val palette = LocalNordPalette.current
    OutlinedButton(
        onClick = onClick,
        enabled = enabled,
        modifier = modifier.defaultMinSize(minHeight = 40.dp),
        shape = DayNewShapes.Badge,
        border = BorderStroke(1.dp, palette.borderSubtle),
        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
        colors = ButtonDefaults.outlinedButtonColors(
            containerColor = palette.surface3,
            contentColor = palette.textPrimary,
        ),
    ) {
        Text(text, fontSize = 13.sp, fontWeight = FontWeight.Medium, style = TextStyle(fontFeatureSettings = "tnum"))
    }
}

@Composable
private fun FocusSubtleTextButton(
    text: String,
    onClick: () -> Unit,
) {
    val palette = LocalNordPalette.current
    TextButton(
        onClick = onClick,
        modifier = Modifier.defaultMinSize(minHeight = 40.dp),
        shape = DayNewShapes.Badge,
        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
    ) {
        Text(text, color = palette.textSecondary, fontSize = 13.sp)
    }
}

@Composable
private fun FocusQuickChipButton(
    text: String,
    accent: Boolean,
    enabled: Boolean,
    onClick: () -> Unit,
) {
    val palette = LocalNordPalette.current
    OutlinedButton(
        onClick = onClick,
        enabled = enabled,
        modifier = Modifier.defaultMinSize(minHeight = 34.dp),
        shape = DayNewShapes.Badge,
        border = BorderStroke(1.dp, palette.borderSubtle),
        contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp),
        colors = ButtonDefaults.outlinedButtonColors(
            containerColor = palette.surface2,
            contentColor = if (accent) palette.accent else palette.textPrimary,
        ),
    ) {
        Text(
            text = text,
            fontSize = 12.sp,
            fontWeight = if (accent) FontWeight.Bold else FontWeight.Medium,
            style = TextStyle(fontFeatureSettings = "tnum"),
        )
    }
}
