package com.daynew.app.ui.screens

import android.Manifest
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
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
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.daynew.app.focus.FocusAction
import com.daynew.app.focus.FocusSession
import com.daynew.app.focus.FocusUiState
import com.daynew.app.ui.theme.LocalNordPalette
import com.daynew.app.ui.theme.rememberDayNewHaptics
import com.daynew.sync.ScheduleDto

@Composable
fun FocusScreen(
    state: FocusUiState,
    tasks: List<ScheduleDto>,
    onStart: (String?, Boolean, Int) -> Unit,
    onAction: (String, Long, FocusAction) -> Unit,
    onRefreshPermissions: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    val context = LocalContext.current
    var countdown by rememberSaveable { mutableStateOf(true) }
    var minutesText by rememberSaveable { mutableStateOf("25") }
    var selectedTaskId by rememberSaveable { mutableStateOf<String?>(null) }
    var pickingTask by remember { mutableStateOf(false) }
    var completing by remember { mutableStateOf<FocusSession?>(null) }
    val selectedTask = tasks.firstOrNull { it.id == selectedTaskId }
    val minutes = minutesText.toIntOrNull()
    val session = state.session
    val numbers = TextStyle(fontFeatureSettings = "tnum")
    val permissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {
        onRefreshPermissions()
    }
    LaunchedEffect(Unit) { onRefreshPermissions() }

    Column(
        modifier = modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        Text("一次，只做一件事", color = palette.textPrimary, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
        Text("到期只提醒，不会自动完成任务。", color = palette.textSecondary, fontSize = 14.sp)
        Surface(
            modifier = Modifier.fillMaxWidth(),
            shape = RoundedCornerShape(8.dp),
            color = palette.surface2,
            border = BorderStroke(1.dp, palette.borderSubtle),
            shadowElevation = 0.dp,
        ) {
            Column(Modifier.padding(20.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
                if (session == null) {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        FocusButton("倒计时", modifier = Modifier.weight(1f), selected = countdown) { countdown = true }
                        FocusButton("正计时", modifier = Modifier.weight(1f), selected = !countdown) { countdown = false }
                    }
                    OutlinedButton(
                        onClick = { haptics.tap(); pickingTask = true },
                        shape = RoundedCornerShape(6.dp),
                        modifier = Modifier.fillMaxWidth().defaultMinSize(minHeight = 48.dp),
                    ) { Text(selectedTask?.title ?: if (countdown) "选择一个任务" else "自由正计时 · 可选择任务") }
                    if (countdown) {
                        OutlinedTextField(
                            value = minutesText,
                            onValueChange = { if (it.length <= 3 && it.all(Char::isDigit)) minutesText = it },
                            label = { Text("专注分钟数（5–180）", style = numbers) },
                            textStyle = numbers,
                            singleLine = true,
                            isError = minutes == null || minutes !in 5..180,
                            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                            shape = RoundedCornerShape(6.dp),
                            modifier = Modifier.fillMaxWidth(),
                        )
                    }
                    FocusButton(
                        text = if (countdown) "开始倒计时" else "开始正计时",
                        selected = true,
                        enabled = !countdown || (selectedTask != null && minutes != null && minutes in 5..180),
                        modifier = Modifier.fillMaxWidth(),
                    ) {
                        onStart(selectedTask?.id, countdown, minutes ?: 25)
                    }
                    if (!countdown && selectedTask == null) {
                        Text("自由计时结束后不创建任务。", color = palette.textSecondary, fontSize = 12.sp)
                    }
                } else {
                    Text(session.title, color = palette.textPrimary, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
                    Text(state.statusText, color = if (state.overtime) palette.warning else palette.textSecondary)
                    Text(
                        state.clockText,
                        style = numbers.copy(fontSize = 48.sp, fontWeight = FontWeight.Medium),
                        color = palette.textPrimary,
                        modifier = Modifier.align(Alignment.CenterHorizontally),
                    )
                    session.durationMs?.let {
                        Text("目标 ${it / FocusSession.MINUTE_MS} 分钟 · 超时不会停止计时", style = numbers, color = palette.textSecondary)
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        FocusButton(
                            if (session.running) "暂停" else "继续",
                            selected = true,
                            modifier = Modifier.weight(1f),
                        ) {
                            onAction(session.id, session.revision, if (session.running) FocusAction.PAUSE else FocusAction.RESUME)
                        }
                        if (session.durationMs != null) {
                            FocusButton(
                                "+5 分钟",
                                enabled = session.durationMs < 180 * FocusSession.MINUTE_MS,
                                modifier = Modifier.weight(1f),
                            ) { onAction(session.id, session.revision, FocusAction.EXTEND) }
                        }
                    }
                    FocusButton(
                        if (session.task == null) "结束自由计时" else "停止计时（不完成任务）",
                        modifier = Modifier.fillMaxWidth(),
                    ) { onAction(session.id, session.revision, FocusAction.STOP) }
                    if (session.task != null) {
                        FocusButton("完成任务并结束", modifier = Modifier.fillMaxWidth()) { completing = session }
                    }
                    if (session.rebootPaused) {
                        Text(
                            "设备已重启或无法确认启动标识，已暂停。仅保留上次操作时保存的累计时长，未估算中断期间的时间；可点击继续。",
                            color = palette.warning,
                            fontSize = 14.sp,
                        )
                    }
                }
            }
        }
        state.notice?.let { Text(it, color = palette.textSecondary, fontSize = 14.sp) }
        if (!state.notificationAllowed) {
            Text("专注通知未开启：计时不受影响，但后台到期不会弹出提醒。", color = palette.warning, fontSize = 14.sp)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    FocusButton("允许通知", modifier = Modifier.weight(1f)) {
                        permissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                    }
                }
                FocusButton("通知设置", modifier = Modifier.weight(1f)) {
                    runCatching {
                        context.startActivity(Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, context.packageName))
                    }
                }
            }
        }
        if (!state.exactAlarmAllowed && (session?.durationMs != null || (session == null && countdown))) {
            Text("未开启精确闹钟：将使用非精确闹钟，后台到期提醒可能延迟。", color = palette.warning, fontSize = 14.sp)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                FocusButton("精确闹钟设置") {
                    runCatching {
                        context.startActivity(Intent(Settings.ACTION_REQUEST_SCHEDULE_EXACT_ALARM, Uri.parse("package:${context.packageName}")))
                    }
                }
            }
        }
    }

    if (pickingTask) {
        var query by remember { mutableStateOf("") }
        val filtered = remember(tasks, query) { tasks.filter { it.title.contains(query, ignoreCase = true) } }
        AlertDialog(
            onDismissRequest = { pickingTask = false },
            containerColor = palette.surface4,
            shape = RoundedCornerShape(12.dp),
            title = { Text("选择专注任务") },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(query, { query = it }, label = { Text("搜索任务") }, singleLine = true)
                    if (!countdown) {
                        FocusButton("不关联任务 · 自由正计时", modifier = Modifier.fillMaxWidth()) {
                            selectedTaskId = null
                            pickingTask = false
                        }
                    }
                    LazyColumn(Modifier.heightIn(max = 360.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        items(filtered, key = { it.id }) { task ->
                            OutlinedButton(
                                onClick = { haptics.tap(); selectedTaskId = task.id; pickingTask = false },
                                shape = RoundedCornerShape(6.dp),
                                modifier = Modifier.fillMaxWidth().defaultMinSize(minHeight = 48.dp),
                            ) {
                                Column(Modifier.fillMaxWidth()) {
                                    Text(task.title, color = palette.textPrimary)
                                    Text(
                                        listOfNotNull(task.due ?: "不定日期", task.start).joinToString(" · "),
                                        style = numbers.copy(fontSize = 12.sp),
                                        color = palette.textSecondary,
                                    )
                                }
                            }
                        }
                        if (filtered.isEmpty()) item { Text("没有匹配的待办任务", color = palette.textSecondary) }
                    }
                }
            },
            confirmButton = {
                TextButton(onClick = { pickingTask = false }, modifier = Modifier.defaultMinSize(minHeight = 48.dp)) { Text("取消") }
            },
        )
    }
    completing?.let { target ->
        AlertDialog(
            onDismissRequest = { completing = null },
            containerColor = palette.surface4,
            shape = RoundedCornerShape(12.dp),
            title = { Text("完成这次任务？") },
            text = { Text("将完成「${target.title}」并结束计时。重复任务会推进到下一期；只想结束专注请使用“停止计时”。") },
            confirmButton = {
                TextButton(
                    onClick = {
                        haptics.confirm()
                        // The confirmation retains its original revision: a changed session is never completed.
                        onAction(target.id, target.revision, FocusAction.COMPLETE)
                        completing = null
                    },
                    modifier = Modifier.defaultMinSize(minHeight = 48.dp),
                ) { Text("完成任务") }
            },
            dismissButton = {
                TextButton(onClick = { completing = null }, modifier = Modifier.defaultMinSize(minHeight = 48.dp)) { Text("取消") }
            },
        )
    }
}

@Composable
private fun FocusButton(
    text: String,
    modifier: Modifier = Modifier,
    selected: Boolean = false,
    enabled: Boolean = true,
    onClick: () -> Unit,
) {
    val palette = LocalNordPalette.current
    val haptics = rememberDayNewHaptics()
    Button(
        onClick = { haptics.tap(); onClick() },
        enabled = enabled,
        modifier = modifier.defaultMinSize(minWidth = 48.dp, minHeight = 48.dp),
        shape = RoundedCornerShape(6.dp),
        border = BorderStroke(1.dp, if (selected) palette.accent else palette.borderSubtle),
        colors = ButtonDefaults.buttonColors(
            containerColor = if (selected) palette.accent else palette.surface3,
            contentColor = if (selected) palette.onAccent else palette.textPrimary,
        ),
    ) { Text(text, style = TextStyle(fontFeatureSettings = "tnum")) }
}
