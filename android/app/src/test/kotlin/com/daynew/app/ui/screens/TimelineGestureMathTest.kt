package com.daynew.app.ui.screens

import org.junit.Assert.assertEquals
import org.junit.Test
import kotlin.math.hypot

class TimelineGestureMathTest {
    @Test fun cardinalIntentLocksButDiagonalRemainsFree() {
        assertEquals(TimelineGestureMath.Axis.Horizontal, TimelineGestureMath.axis(30f, 4f))
        assertEquals(TimelineGestureMath.Axis.Vertical, TimelineGestureMath.axis(-4f, -30f))
        assertEquals(TimelineGestureMath.Axis.Free, TimelineGestureMath.axis(30f, -20f))
        assertEquals(TimelineGestureMath.Axis.Free, TimelineGestureMath.axis(0f, 0f))
    }

    @Test fun slopIsRemovedRatherThanJumpingByTheWholeDrag() {
        assertEquals(TimelineGestureMath.Vector(0f, 0f), TimelineGestureMath.beyondSlop(3f, 4f, 5f))
        val over = TimelineGestureMath.beyondSlop(6f, 8f, 5f)
        assertEquals(3f, over.x, 0.001f)
        assertEquals(4f, over.y, 0.001f)
        assertEquals(2f, TimelineGestureMath.beyondSlop(12f, 0f, 10f).x, 0.001f)
    }

    @Test fun lockedAxisDiscardsJitterAndFlingVelocityOnTheOtherAxis() {
        assertEquals(
            TimelineGestureMath.Vector(0f, -20f),
            TimelineGestureMath.project(5f, -20f, TimelineGestureMath.Axis.Vertical),
        )
        assertEquals(
            TimelineGestureMath.Vector(300f, 0f),
            TimelineGestureMath.velocity(300f, 150f, TimelineGestureMath.Axis.Horizontal, 50f, 4000f),
        )
    }

    @Test fun diagonalFlingCapsMagnitudeWithoutChangingDirection() {
        val capped = TimelineGestureMath.velocity(6000f, -8000f, TimelineGestureMath.Axis.Free, 50f, 4000f)
        assertEquals(4000f, hypot(capped.x, capped.y), 0.001f)
        assertEquals(-0.75f, capped.x / capped.y, 0.001f)
    }

    @Test fun stationaryOrSlowReleaseDoesNotFling() {
        for (v in listOf(0f, 20f, -20f)) {
            assertEquals(
                TimelineGestureMath.Vector(0f, 0f),
                TimelineGestureMath.velocity(v, v, TimelineGestureMath.Axis.Free, 50f, 4000f),
            )
        }
    }

    @Test fun zoomRangeClampsAtBothEnds() {
        assertEquals(36f, TimelineGestureMath.zoomHeight(-200f), 0f)
        assertEquals(180f, TimelineGestureMath.zoomHeight(500f), 0f)
        assertEquals(73.5f, TimelineGestureMath.zoomHeight(73.5f), 0f)
    }

    @Test fun zoomKeepsVisibleTimeWithExpandedAndCollapsedChrome() {
        for (density in listOf(1f, 2.75f)) {
            for (offset in listOf(0f, -96f * density)) {
                val oldHeight = 56f * density
                val scroll = 8.5f * oldHeight - offset
                val anchor = TimelineGestureMath.anchorHour(scroll, offset, oldHeight)
                assertEquals(8.5f, anchor, 0.0001f)
                for (height in listOf(36f, 80f, 180f)) {
                    val nextScroll = TimelineGestureMath.anchoredScroll(anchor, offset, height * density)
                    assertEquals(anchor, TimelineGestureMath.anchorHour(nextScroll, offset, height * density), 0.0001f)
                }
            }
        }
    }

    @Test fun zoomRoundTripDoesNotAccumulateRoundingDrift() {
        val anchor = TimelineGestureMath.anchorHour(1003f, -75f, 154f)
        val back = TimelineGestureMath.anchoredScroll(anchor, -75f, 154f)
        assertEquals(1003f, back, 0.001f)
        assertEquals(0f, TimelineGestureMath.anchoredScroll(0f, 0f, 180f), 0f)
    }

    @Test fun pinchZoomScalesFromStartHeightAndClamps() {
        assertEquals(112f, TimelineGestureMath.pinchZoomHeight(56f, 100f, 200f), 0.001f)
        assertEquals(42f, TimelineGestureMath.pinchZoomHeight(56f, 200f, 150f), 0.001f)
        assertEquals(180f, TimelineGestureMath.pinchZoomHeight(100f, 100f, 500f), 0.001f)
        assertEquals(36f, TimelineGestureMath.pinchZoomHeight(56f, 200f, 20f), 0.001f)
        assertEquals(56f, TimelineGestureMath.pinchZoomHeight(56f, 0f, 150f), 0.001f)
        assertEquals(56f, TimelineGestureMath.pinchZoomHeight(56f, 100f, 0f), 0.001f)
    }

    @Test fun zoomFractionAndHeightRoundTripAcrossRange() {
        assertEquals(0f, TimelineGestureMath.zoomFraction(20f), 0.0001f)
        assertEquals(1f, TimelineGestureMath.zoomFraction(250f), 0.0001f)
        assertEquals(36f, TimelineGestureMath.heightFromZoomFraction(-0.5f), 0.0001f)
        assertEquals(180f, TimelineGestureMath.heightFromZoomFraction(1.5f), 0.0001f)
        for (h in listOf(36f, 56f, 92f, 140f, 180f)) {
            val f = TimelineGestureMath.zoomFraction(h)
            assertEquals(h, TimelineGestureMath.heightFromZoomFraction(f), 0.001f)
        }
    }

    @Test fun overscrollOffsetDampsMonotonicallyAndRespectsCap() {
        assertEquals(0f, TimelineGestureMath.computeOverscrollOffsetPx(0f, 36f), 0.0001f)
        val small = TimelineGestureMath.computeOverscrollOffsetPx(40f, 36f)
        val large = TimelineGestureMath.computeOverscrollOffsetPx(400f, 36f)
        val huge = TimelineGestureMath.computeOverscrollOffsetPx(10000f, 36f)
        assertEquals(true, small > 0f && small < large && large < huge && huge < 36f)
        assertEquals(-small, TimelineGestureMath.computeOverscrollOffsetPx(-40f, 36f), 0.0001f)
    }
}
