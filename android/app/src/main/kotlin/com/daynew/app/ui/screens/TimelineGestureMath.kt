package com.daynew.app.ui.screens

import kotlin.math.abs
import kotlin.math.hypot

/** Pure geometry shared by touch handling and regression tests (no Android/Compose dependency). */
internal object TimelineGestureMath {
    const val DefaultHourHeight = 56f
    const val MinHourHeight = 36f
    const val MaxHourHeight = 180f
    const val ZoomStep = 12f

    enum class Axis { Horizontal, Vertical, Free }
    data class Vector(val x: Float, val y: Float)

    // Lock near-cardinal gestures; an intentional diagonal keeps both axes one-to-one.
    fun axis(x: Float, y: Float): Axis = when {
        abs(x) > 2f * abs(y) -> Axis.Horizontal
        abs(y) > 2f * abs(x) -> Axis.Vertical
        else -> Axis.Free
    }

    fun project(x: Float, y: Float, axis: Axis) = Vector(
        if (axis == Axis.Vertical) 0f else x,
        if (axis == Axis.Horizontal) 0f else y,
    )

    fun beyondSlop(x: Float, y: Float, slop: Float): Vector {
        val distance = hypot(x, y)
        if (distance <= slop || distance == 0f) return Vector(0f, 0f)
        val fraction = (distance - slop) / distance
        return Vector(x * fraction, y * fraction)
    }

    // Cap vector magnitude, not each axis separately (diagonals must not fling faster).
    fun velocity(x: Float, y: Float, axis: Axis, minSpeed: Float, maxSpeed: Float): Vector {
        val projected = project(x, y, axis)
        val speed = hypot(projected.x, projected.y)
        if (speed < minSpeed || speed == 0f) return Vector(0f, 0f)
        val fraction = (maxSpeed / speed).coerceAtMost(1f)
        return Vector(projected.x * fraction, projected.y * fraction)
    }

    fun zoomHeight(height: Float) = height.coerceIn(MinHourHeight, MaxHourHeight)

    fun pinchZoomHeight(startHeight: Float, startSpan: Float, currentSpan: Float): Float {
        if (startSpan <= 0f || currentSpan <= 0f) return zoomHeight(startHeight)
        return zoomHeight(startHeight * (currentSpan / startSpan))
    }

    fun zoomFraction(height: Float): Float =
        ((zoomHeight(height) - MinHourHeight) / (MaxHourHeight - MinHourHeight)).coerceIn(0f, 1f)

    fun heightFromZoomFraction(fraction: Float): Float =
        zoomHeight(MinHourHeight + fraction.coerceIn(0f, 1f) * (MaxHourHeight - MinHourHeight))

    // screenOffset = visible grid top - content grid top; includes collapsed chrome.
    fun anchorHour(scroll: Float, screenOffset: Float, hourHeightPx: Float): Float =
        (scroll + screenOffset) / hourHeightPx

    fun anchoredScroll(anchorHour: Float, screenOffset: Float, hourHeightPx: Float): Float =
        (anchorHour * hourHeightPx - screenOffset).coerceAtLeast(0f)

    // Asymptotic damping for vertical edge feedback (no bouncy overshoot).
    fun computeOverscrollOffsetPx(accumulatedUnconsumedPx: Float, maxOffsetPx: Float): Float {
        if (maxOffsetPx <= 0f || accumulatedUnconsumedPx == 0f) return 0f
        val absPull = abs(accumulatedUnconsumedPx)
        val damped = maxOffsetPx * (1f - 1f / (1f + absPull / (maxOffsetPx * 4f)))
        return if (accumulatedUnconsumedPx > 0f) damped else -damped
    }
}
