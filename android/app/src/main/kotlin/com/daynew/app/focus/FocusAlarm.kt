package com.daynew.app.focus

import android.app.AlarmManager
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.SystemClock
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import com.daynew.app.MainActivity
import com.daynew.app.R
import com.daynew.app.alarm.ReminderNotificationHelper

internal class FocusAlarm(private val context: Context) {
    private val alarms = context.getSystemService(AlarmManager::class.java)
    private val notifications = context.getSystemService(NotificationManager::class.java)
    private var lastLiveKey: String? = null

    init {
        notifications?.createNotificationChannel(
            NotificationChannel(CHANNEL, "专注计时", NotificationManager.IMPORTANCE_HIGH).apply {
                description = "专注倒计时到期；只提醒，不自动完成任务"
                enableVibration(true)
            },
        )
        notifications?.createNotificationChannel(
            NotificationChannel(LIVE_CHANNEL, "专注实时活动", NotificationManager.IMPORTANCE_DEFAULT).apply {
                description = "专注期间在状态栏与灵动岛展示实时计时胶囊"
                setSound(null, null)
                enableVibration(false)
                setShowBadge(false)
            },
        )
    }

    fun exactAllowed(): Boolean = Build.VERSION.SDK_INT < Build.VERSION_CODES.S ||
        runCatching { alarms?.canScheduleExactAlarms() == true }.getOrDefault(false)

    fun notificationAllowed(): Boolean = ReminderNotificationHelper.hasNotificationPermission(context) &&
        NotificationManagerCompat.from(context).areNotificationsEnabled() &&
        notifications?.getNotificationChannel(CHANNEL)?.importance != NotificationManager.IMPORTANCE_NONE

    fun promotedAllowed(): Boolean = Build.VERSION.SDK_INT < 36 ||
        runCatching { notifications?.canPostPromotedNotifications() == true }.getOrDefault(false)

    /** Returns an honest scheduling hint, including runtime permission races. */
    fun schedule(session: FocusSession): String? {
        if (!session.running) return null
        val manager = alarms ?: return "系统闹钟不可用；后台到期可能无法提醒"
        var hint: String? = null

        val duration = session.durationMs
        if (duration != null && (session.autoInterval || !session.expiryNotified)) {
            val deadline = session.anchorElapsedMs + (duration - session.accumulatedMs).coerceAtLeast(0)
            hint = scheduleAlarm(manager, deadline, actionIntent(session, FocusAction.EXPIRE))
        }

        // 间歇模式仅在专注阶段排布 5 小时提醒闹钟，休息阶段不累加
        if (!session.longFocusAlerted && !session.isIntervalBreak) {
            val alreadyFocused = if (session.autoInterval) session.intervalFocusAccumulatedMs + session.accumulatedMs else session.accumulatedMs
            val remainingLong = (FocusSession.LONG_FOCUS_INTERVAL_MS - (alreadyFocused - session.longFocusAnchorMs)).coerceAtLeast(0L)
            val longDeadline = session.anchorElapsedMs + remainingLong
            val longHint = scheduleAlarm(manager, longDeadline, actionIntent(session, FocusAction.LONG_FOCUS_ALERT))
            if (hint == null) hint = longHint
        }

        return hint
    }

    private fun scheduleAlarm(manager: AlarmManager, deadline: Long, pending: PendingIntent): String? {
        if (exactAllowed()) {
            try {
                manager.setExactAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, deadline, pending)
                return null
            } catch (_: SecurityException) {
                // Permission may have changed after checking it. Keep the timer running.
            } catch (_: IllegalStateException) {
                // Platform alarm quota: try the inexact API below.
            }
        }
        return try {
            manager.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, deadline, pending)
            "未使用精确闹钟；后台提醒可能延迟，计时仍按实际经过时间计算"
        } catch (_: Exception) {
            "系统未能安排后台提醒；返回应用时仍会显示实际计时"
        }
    }

    fun cancel(session: FocusSession) {
        val expirePending = actionIntent(session, FocusAction.EXPIRE)
        runCatching { alarms?.cancel(expirePending) }
        expirePending.cancel()

        val longPending = actionIntent(session, FocusAction.LONG_FOCUS_ALERT)
        runCatching { alarms?.cancel(longPending) }
        longPending.cancel()
    }

    fun clearNotification() {
        NotificationManagerCompat.from(context).cancel(NOTIFICATION_TAG, NOTIFICATION_ID)
    }

    fun clearLongFocusNotification() {
        NotificationManagerCompat.from(context).cancel(LONG_FOCUS_NOTIFICATION_TAG, LONG_FOCUS_NOTIFICATION_ID)
    }

    fun clearIntervalConflictNotification() {
        NotificationManagerCompat.from(context).cancel(INTERVAL_CONFLICT_TAG, INTERVAL_CONFLICT_ID)
    }

    fun clearLiveNotification() {
        lastLiveKey = null
        NotificationManagerCompat.from(context).cancel(LIVE_NOTIFICATION_TAG, LIVE_NOTIFICATION_ID)
    }

    fun syncLiveNotification(session: FocusSession?) {
        if (session == null || !notificationAllowed() ||
            notifications?.getNotificationChannel(LIVE_CHANNEL)?.importance == NotificationManager.IMPORTANCE_NONE
        ) {
            clearLiveNotification()
            return
        }
        val nowElapsed = SystemClock.elapsedRealtime()
        val nowEpoch = System.currentTimeMillis()
        val elapsed = session.elapsedAt(nowElapsed)
        val duration = session.durationMs
        val overtime = session.isOvertime(nowElapsed)
        val uiClockText = FocusUiState(session = session, elapsedMs = elapsed).clockText
        val shortLabel = when {
            !session.running -> "已暂停"
            duration != null && overtime -> "+$uiClockText"
            else -> uiClockText
        }
        val liveKey = "${session.id}|${session.revision}|${session.title}|$shortLabel|${session.running}|$overtime"
        if (liveKey == lastLiveKey) return
        lastLiveKey = liveKey

        val openIntent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
            data = identity(session, "live-open")
            putExtra(EXTRA_OPEN_FOCUS, true)
            putExtra(EXTRA_SESSION_ID, session.id)
            putExtra(EXTRA_REVISION, session.revision)
        }
        val openPending = PendingIntent.getActivity(context, 0, openIntent, FLAGS)
        val contentText = when {
            !session.running -> if (overtime) "已超时 · 计时已暂停" else "计时已暂停"
            session.autoInterval -> if (session.isIntervalBreak) "第 ${session.intervalRound} 轮休息中" else "第 ${session.intervalRound} 轮专注中"
            overtime -> "倒计时已到期，仍在计时"
            duration != null -> session.scheduleTimeRange ?: "目标 ${duration / FocusSession.MINUTE_MS} 分钟"
            else -> "正计时进行中"
        }
        val pauseOrResumeAction = if (session.running) FocusAction.PAUSE else FocusAction.RESUME
        val pauseOrResumeLabel = if (session.running) "暂停" else "继续"
        val canExtend = !session.autoInterval && duration != null && duration < 180 * FocusSession.MINUTE_MS
        val stopLabel = if (session.autoInterval) "结束模式" else if (session.autoFollow) "跳过" else "结束"
        val stopAction = if (session.autoInterval) FocusAction.END_INTERVAL else FocusAction.STOP

        val builder = NotificationCompat.Builder(context, LIVE_CHANNEL)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle(if (session.autoInterval) (if (session.isIntervalBreak) "休息 · 第 ${session.intervalRound} 轮" else "自动间歇专注 · 第 ${session.intervalRound} 轮") else session.title)
            .setContentText(contentText)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setSilent(true)
            .setCategory(NotificationCompat.CATEGORY_PROGRESS)
            .setContentIntent(openPending)
            .setRequestPromotedOngoing(true)
            .setShortCriticalText(shortLabel)
            .addAction(0, pauseOrResumeLabel, actionIntent(session, pauseOrResumeAction))
        if (canExtend) {
            builder.addAction(0, "+5 分钟", actionIntent(session, FocusAction.EXTEND))
        }
        builder.addAction(0, stopLabel, actionIntent(session, stopAction))

        if (session.running) {
            builder.setShowWhen(true).setUsesChronometer(true)
            if (duration != null && !overtime) {
                builder.setChronometerCountDown(true)
                    .setWhen(nowEpoch + (duration - elapsed).coerceAtLeast(0L))
            } else {
                val baseElapsed = if (duration != null) (elapsed - duration).coerceAtLeast(0L) else elapsed
                builder.setChronometerCountDown(false)
                    .setWhen(nowEpoch - baseElapsed)
            }
        } else {
            builder.setShowWhen(false).setUsesChronometer(false)
        }
        runCatching {
            NotificationManagerCompat.from(context).notify(LIVE_NOTIFICATION_TAG, LIVE_NOTIFICATION_ID, builder.build())
        }
    }

    fun notifyExpiry(session: FocusSession): Boolean {
        if (!notificationAllowed()) return false
        val intent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
            data = identity(session, "open")
            putExtra(EXTRA_OPEN_FOCUS, true)
            putExtra(EXTRA_SESSION_ID, session.id)
            putExtra(EXTRA_REVISION, session.revision)
        }
        val open = PendingIntent.getActivity(context, 0, intent, FLAGS)
        val builder = NotificationCompat.Builder(context, CHANNEL)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle("专注时间到 · ${session.title}")
            .setContentText("倒计时已到期，任务尚未完成。点击返回专注。")
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setContentIntent(open)
            .setAutoCancel(true)
            .setOnlyAlertOnce(true)
            .addAction(0, "停止计时", actionIntent(session, FocusAction.STOP))
        if ((session.durationMs ?: 0) < 180 * FocusSession.MINUTE_MS) {
            builder.addAction(0, "+5 分钟", actionIntent(session, FocusAction.EXTEND))
        }
        if (session.task != null) {
            builder.addAction(0, "完成任务", actionIntent(session, FocusAction.COMPLETE))
        }
        return runCatching {
            NotificationManagerCompat.from(context).notify(NOTIFICATION_TAG, NOTIFICATION_ID, builder.build())
            true
        }.getOrDefault(false)
    }

    fun notifyLongFocus(session: FocusSession): Boolean {
        if (!notificationAllowed()) return false
        val openIntent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
            data = identity(session, "long-open")
            putExtra(EXTRA_OPEN_FOCUS, true)
            putExtra(EXTRA_SESSION_ID, session.id)
            putExtra(EXTRA_REVISION, session.revision)
        }
        val openPending = PendingIntent.getActivity(context, 0, openIntent, FLAGS)

        val endPending = when {
            session.autoInterval -> {
                val endIntervalIntent = Intent(context, MainActivity::class.java).apply {
                    flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
                    data = identity(session, "long-end-interval")
                    putExtra(EXTRA_OPEN_FOCUS, true)
                    putExtra(EXTRA_END_INTERVAL_FOCUS, true)
                    putExtra(EXTRA_SESSION_ID, session.id)
                    putExtra(EXTRA_REVISION, session.revision)
                }
                PendingIntent.getActivity(context, 0, endIntervalIntent, FLAGS)
            }
            session.task == null -> {
                val endFreeIntent = Intent(context, MainActivity::class.java).apply {
                    flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
                    data = identity(session, "long-end-free")
                    putExtra(EXTRA_OPEN_FOCUS, true)
                    putExtra(EXTRA_END_FREE_FOCUS, true)
                    putExtra(EXTRA_SESSION_ID, session.id)
                    putExtra(EXTRA_REVISION, session.revision)
                }
                PendingIntent.getActivity(context, 0, endFreeIntent, FLAGS)
            }
            else -> actionIntent(session, FocusAction.END_LONG_FOCUS)
        }

        val builder = NotificationCompat.Builder(context, CHANNEL)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle("已连续专注 5 小时 · ${session.title}")
            .setContentText("专注时间已较长，请问还在继续专注吗？")
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setContentIntent(openPending)
            .setAutoCancel(true)
            .setOnlyAlertOnce(true)
            .addAction(0, "还在专注", actionIntent(session, FocusAction.CONFIRM_STILL_FOCUSING))
            .addAction(0, "结束", endPending)

        return runCatching {
            NotificationManagerCompat.from(context).notify(LONG_FOCUS_NOTIFICATION_TAG, LONG_FOCUS_NOTIFICATION_ID, builder.build())
            true
        }.getOrDefault(false)
    }

    fun notifyIntervalPhase(session: FocusSession, round: Int, enteringBreak: Boolean, nextMinutes: Int) {
        if (!notificationAllowed()) return
        val openIntent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
            data = identity(session, "interval-phase-$round-$enteringBreak")
            putExtra(EXTRA_OPEN_FOCUS, true)
        }
        val openPending = PendingIntent.getActivity(context, 0, openIntent, FLAGS)
        val title = if (enteringBreak) "第 $round 轮专注完成 · 开始休息" else "休息结束 · 开始第 $round 轮专注"
        val body = if (enteringBreak) {
            "已自动切换为 $nextMinutes 分钟休息，结束后会自动写入「休息」日程。"
        } else {
            "已自动写入上一轮「休息」日程，进入 $nextMinutes 分钟专注。"
        }
        val builder = NotificationCompat.Builder(context, CHANNEL)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle(title)
            .setContentText(body)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_REMINDER)
            .setContentIntent(openPending)
            .setAutoCancel(true)
        runCatching {
            NotificationManagerCompat.from(context).notify(NOTIFICATION_TAG, NOTIFICATION_ID, builder.build())
        }
    }

    fun notifyIntervalConflict(session: FocusSession, conflictTitle: String, rangeText: String) {
        if (!notificationAllowed()) return
        val openIntent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP
            data = identity(session, "interval-conflict-open")
            putExtra(EXTRA_OPEN_FOCUS, true)
        }
        val openPending = PendingIntent.getActivity(context, 0, openIntent, FLAGS)
        val builder = NotificationCompat.Builder(context, CHANNEL)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle("日程时间冲突 · $conflictTitle")
            .setContentText("原定日程（$rangeText）已开始，请选择继续当前间歇专注还是按原有日程开始。")
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setContentIntent(openPending)
            .setAutoCancel(true)
            .setOnlyAlertOnce(true)
            .addAction(0, "继续当前专注", actionIntent(session, FocusAction.INTERVAL_KEEP))
            .addAction(0, "按原有日程开始", actionIntent(session, FocusAction.INTERVAL_SWITCH_TO_SCHEDULE))
        runCatching {
            NotificationManagerCompat.from(context).notify(INTERVAL_CONFLICT_TAG, INTERVAL_CONFLICT_ID, builder.build())
        }
    }

    fun notifyRestReminder(session: FocusSession) {
        if (!notificationAllowed()) return
        val builder = NotificationCompat.Builder(context, CHANNEL)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle("收到，仍在专注中 · ${session.title}")
            .setContentText("5 小时提醒计时已重新开始，记得适时起身活动、注意休息。")
            .setPriority(NotificationCompat.PRIORITY_DEFAULT)
            .setAutoCancel(true)
        runCatching {
            NotificationManagerCompat.from(context).notify(LONG_FOCUS_NOTIFICATION_TAG, LONG_FOCUS_NOTIFICATION_ID, builder.build())
        }
    }

    private fun actionIntent(session: FocusSession, command: FocusAction): PendingIntent = PendingIntent.getBroadcast(
        context, 0,
        Intent(context, FocusReceiver::class.java).apply {
            action = ACTION_COMMAND
            data = identity(session, command.name)
            putExtra(EXTRA_SESSION_ID, session.id)
            putExtra(EXTRA_REVISION, session.revision)
            putExtra(EXTRA_COMMAND, command.name)
        },
        FLAGS,
    )

    private fun identity(session: FocusSession, action: String): Uri = Uri.Builder()
        .scheme("daynew-focus").authority("session").appendPath(session.id)
        .appendPath(session.revision.toString()).appendPath(action).build()

    companion object {
        const val EXTRA_OPEN_FOCUS = "extra_open_focus"
        const val EXTRA_END_FREE_FOCUS = "extra_end_free_focus"
        const val EXTRA_END_INTERVAL_FOCUS = "extra_end_interval_focus"
        const val EXTRA_SESSION_ID = "focus_session_id"
        const val EXTRA_REVISION = "focus_revision"
        const val EXTRA_COMMAND = "focus_command"
        const val ACTION_COMMAND = "com.daynew.app.focus.COMMAND"
        private const val CHANNEL = "daynew_focus"
        private const val LIVE_CHANNEL = "daynew_focus_live"
        private const val NOTIFICATION_TAG = "focus"
        private const val NOTIFICATION_ID = 1
        private const val LIVE_NOTIFICATION_TAG = "focus_live"
        private const val LIVE_NOTIFICATION_ID = 2
        private const val LONG_FOCUS_NOTIFICATION_TAG = "focus_long"
        private const val LONG_FOCUS_NOTIFICATION_ID = 3
        private const val INTERVAL_CONFLICT_TAG = "focus_interval_conflict"
        private const val INTERVAL_CONFLICT_ID = 4
        private const val FLAGS = PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
    }
}
