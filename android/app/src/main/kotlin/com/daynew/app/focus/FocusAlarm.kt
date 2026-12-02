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
        val duration = session.durationMs ?: return null
        if (!session.running || session.expiryNotified) return null
        val deadline = session.anchorElapsedMs + (duration - session.accumulatedMs).coerceAtLeast(0)
        val pending = actionIntent(session, FocusAction.EXPIRE)
        val manager = alarms ?: return "系统闹钟不可用；后台到期可能无法提醒"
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
        val pending = actionIntent(session, FocusAction.EXPIRE)
        runCatching { alarms?.cancel(pending) }
        pending.cancel()
    }

    fun clearNotification() {
        NotificationManagerCompat.from(context).cancel(NOTIFICATION_TAG, NOTIFICATION_ID)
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
            overtime -> "倒计时已到期，仍在计时"
            duration != null -> session.scheduleTimeRange ?: "目标 ${duration / FocusSession.MINUTE_MS} 分钟"
            else -> "正计时进行中"
        }
        val pauseOrResumeAction = if (session.running) FocusAction.PAUSE else FocusAction.RESUME
        val pauseOrResumeLabel = if (session.running) "暂停" else "继续"
        val canExtend = duration != null && duration < 180 * FocusSession.MINUTE_MS
        val stopLabel = if (session.autoFollow) "跳过" else "结束"

        val builder = NotificationCompat.Builder(context, LIVE_CHANNEL)
            .setSmallIcon(R.mipmap.ic_launcher)
            .setContentTitle(session.title)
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
        builder.addAction(0, stopLabel, actionIntent(session, FocusAction.STOP))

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
        private const val FLAGS = PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
    }
}
