package com.daynew.app.focus

import android.app.AlarmManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.os.PowerManager
import com.daynew.app.DayNewApplication
import kotlinx.coroutines.launch

/** Non-exported; only immutable app PendingIntents and protected system broadcasts reach this. */
class FocusReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val app = context.applicationContext as? DayNewApplication ?: return
        val command = intent.getStringExtra(FocusAlarm.EXTRA_COMMAND)
            ?.let { runCatching { FocusAction.valueOf(it) }.getOrNull() }
        val isRefresh = intent.action == Intent.ACTION_BOOT_COMPLETED ||
            intent.action == Intent.ACTION_MY_PACKAGE_REPLACED ||
            intent.action == AlarmManager.ACTION_SCHEDULE_EXACT_ALARM_PERMISSION_STATE_CHANGED
        if (!isRefresh && (intent.action != FocusAlarm.ACTION_COMMAND || command == null)) return
        val result = goAsync()
        val wakeLock = runCatching {
            context.getSystemService(PowerManager::class.java)
                ?.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "DayNew:Focus")?.apply {
                    setReferenceCounted(false)
                    acquire(10_000L)
                }
        }.getOrNull()
        app.appScope.launch {
            try {
                if (isRefresh) {
                    app.focusController.restoreAndRefresh()
                } else if (command != null) {
                    app.focusController.receive(
                        intent.getStringExtra(FocusAlarm.EXTRA_SESSION_ID).orEmpty(),
                        intent.getLongExtra(FocusAlarm.EXTRA_REVISION, -1),
                        command,
                    )
                }
            } finally {
                runCatching { if (wakeLock?.isHeld == true) wakeLock.release() }
                result.finish()
            }
        }
    }
}
