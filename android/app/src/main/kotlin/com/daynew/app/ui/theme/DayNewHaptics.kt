package com.daynew.app.ui.theme

import android.os.Build
import android.os.SystemClock
import android.view.HapticFeedbackConstants
import android.view.View
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalView

/** Semantic, system-controlled feedback; never vibrate directly or override the user's settings. */
class DayNewHaptics(private val view: View) {
    private var lastFeedbackAt = -NordMotion.Xs.toLong()

    fun tap() = perform(
        HapticFeedbackConstants.VIRTUAL_KEY,
        HapticFeedbackConstants.KEYBOARD_TAP,
    )

    fun confirm() = perform(
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) HapticFeedbackConstants.CONFIRM
        else HapticFeedbackConstants.CONTEXT_CLICK,
        HapticFeedbackConstants.CONTEXT_CLICK,
    )

    fun longPress() = perform(HapticFeedbackConstants.LONG_PRESS)

    /** Only discrete snap/selection changes call this, never scroll or animation frames. */
    fun tick() {
        // Also avoid a snap tick immediately following the drag-start long press.
        if (SystemClock.uptimeMillis() - lastFeedbackAt < NordMotion.Xs) return
        perform(
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
                HapticFeedbackConstants.SEGMENT_FREQUENT_TICK
            } else {
                HapticFeedbackConstants.CLOCK_TICK
            },
            HapticFeedbackConstants.CLOCK_TICK,
        )
    }

    fun reject() = perform(
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) HapticFeedbackConstants.REJECT
        else HapticFeedbackConstants.LONG_PRESS,
        HapticFeedbackConstants.LONG_PRESS,
    )

    private fun perform(primary: Int, fallback: Int = primary) {
        if (!view.isAttachedToWindow || !view.isHapticFeedbackEnabled) return
        lastFeedbackAt = SystemClock.uptimeMillis()
        // No IGNORE_* flags: BOTH attempts respect platform/system haptic preferences.
        // A successful primary must never be followed by a second pulse.
        if (!view.performHapticFeedback(primary) && fallback != primary) {
            view.performHapticFeedback(fallback)
        }
    }
}

@Composable
fun rememberDayNewHaptics(): DayNewHaptics {
    val view = LocalView.current
    return remember(view) { DayNewHaptics(view) }
}
