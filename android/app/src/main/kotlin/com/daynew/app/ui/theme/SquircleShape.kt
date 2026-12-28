package com.daynew.app.ui.theme

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.shape.CornerBasedShape
import androidx.compose.foundation.shape.CornerSize
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Shapes
import androidx.compose.material3.Surface
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Outline
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.min
import kotlin.math.sin
import kotlin.math.sqrt
import kotlin.math.tan

/**
 * Apple 连续曲率（Squircle / Figma cornerSmoothing）原生 Compose CornerBasedShape。
 * 继承 CornerBasedShape 以直接兼容 Material3 Shapes、ModalBottomSheet 与所有 Surface/clip/border API。
 * 默认 smoothing = 0.6f（iOS / macOS 通用连续曲率）；smoothing <= 0.005f 时退化为标准圆弧。
 */
class SquircleShape(
    topStart: CornerSize,
    topEnd: CornerSize,
    bottomEnd: CornerSize,
    bottomStart: CornerSize,
    val smoothing: Float = 0.6f,
) : CornerBasedShape(
    topStart = topStart,
    topEnd = topEnd,
    bottomEnd = bottomEnd,
    bottomStart = bottomStart,
) {
    private data class CornerParams(
        val r: Float,
        val p: Float,
        val a: Float,
        val b: Float,
        val c: Float,
        val d: Float,
    )

    private fun computeCorner(radius: Float, s: Float, maxLen: Float): CornerParams {
        val r = radius.coerceIn(0f, maxLen * 0.5f)
        if (r <= 0.01f) return CornerParams(0f, 0f, 0f, 0f, 0f, 0f)
        val p = min(maxLen * 0.5f, (1f + s) * r)
        val effS = if (r > 0f) ((p / r) - 1f).coerceAtLeast(0f) else 0f
        val arcDeg = 90f * (1f - effS)
        val arcRad = arcDeg * PI.toFloat() / 180f
        val bezDeg = (90f - arcDeg) * 0.5f
        val bezRad = bezDeg * PI.toFloat() / 180f

        val p3p4 = r * tan(bezRad * 0.5f)
        val arcSec = sin(arcRad * 0.5f) * r * sqrt(2f)
        val c = p3p4 * cos(bezRad)
        val d = c * tan(bezRad)
        val b = ((p - arcSec - c - d) / 3f).coerceAtLeast(0f)
        val a = 2f * b
        return CornerParams(r, p, a, b, c, d)
    }

    override fun createOutline(
        size: Size,
        topStart: Float,
        topEnd: Float,
        bottomEnd: Float,
        bottomStart: Float,
        layoutDirection: LayoutDirection,
    ): Outline {
        val w = size.width
        val h = size.height
        if (w <= 0.1f || h <= 0.1f) {
            return Outline.Rectangle(Rect(0f, 0f, w, h))
        }
        val minSide = min(w, h)
        val s = smoothing.coerceIn(0f, 1f)

        val rTL = if (layoutDirection == LayoutDirection.Ltr) topStart else topEnd
        val rTR = if (layoutDirection == LayoutDirection.Ltr) topEnd else topStart
        val rBR = if (layoutDirection == LayoutDirection.Ltr) bottomEnd else bottomStart
        val rBL = if (layoutDirection == LayoutDirection.Ltr) bottomStart else bottomEnd

        val pTL = computeCorner(rTL, s, minSide)
        val pTR = computeCorner(rTR, s, minSide)
        val pBR = computeCorner(rBR, s, minSide)
        val pBL = computeCorner(rBL, s, minSide)

        val path = Path().apply {
            moveTo(pTL.p, 0f)

            // Top edge -> Top-Right corner
            lineTo(w - pTR.p, 0f)
            if (pTR.r > 0.01f) {
                if (s <= 0.005f) {
                    arcTo(Rect(w - pTR.r * 2f, 0f, w, pTR.r * 2f), -90f, 90f, false)
                } else {
                    cubicTo(
                        w - (pTR.p - pTR.a), 0f,
                        w - (pTR.p - pTR.a - pTR.b), 0f,
                        w - (pTR.p - pTR.a - pTR.b - pTR.c), pTR.d,
                    )
                    val sweepDeg = 90f * (1f - ((pTR.p / pTR.r) - 1f).coerceAtLeast(0f))
                    val startAngle = -90f + (90f - sweepDeg) * 0.5f
                    arcTo(Rect(w - pTR.r * 2f, 0f, w, pTR.r * 2f), startAngle, sweepDeg, false)
                    cubicTo(
                        w, pTR.p - pTR.a - pTR.b,
                        w, pTR.p - pTR.a,
                        w, pTR.p,
                    )
                }
            }

            // Right edge -> Bottom-Right corner
            lineTo(w, h - pBR.p)
            if (pBR.r > 0.01f) {
                if (s <= 0.005f) {
                    arcTo(Rect(w - pBR.r * 2f, h - pBR.r * 2f, w, h), 0f, 90f, false)
                } else {
                    cubicTo(
                        w, h - (pBR.p - pBR.a),
                        w, h - (pBR.p - pBR.a - pBR.b),
                        w - pBR.d, h - (pBR.p - pBR.a - pBR.b - pBR.c),
                    )
                    val sweepDeg = 90f * (1f - ((pBR.p / pBR.r) - 1f).coerceAtLeast(0f))
                    val startAngle = (90f - sweepDeg) * 0.5f
                    arcTo(Rect(w - pBR.r * 2f, h - pBR.r * 2f, w, h), startAngle, sweepDeg, false)
                    cubicTo(
                        w - (pBR.p - pBR.a - pBR.b), h,
                        w - (pBR.p - pBR.a), h,
                        w - pBR.p, h,
                    )
                }
            }

            // Bottom edge -> Bottom-Left corner
            lineTo(pBL.p, h)
            if (pBL.r > 0.01f) {
                if (s <= 0.005f) {
                    arcTo(Rect(0f, h - pBL.r * 2f, pBL.r * 2f, h), 90f, 90f, false)
                } else {
                    cubicTo(
                        pBL.p - pBL.a, h,
                        pBL.p - pBL.a - pBL.b, h,
                        pBL.p - pBL.a - pBL.b - pBL.c, h - pBL.d,
                    )
                    val sweepDeg = 90f * (1f - ((pBL.p / pBL.r) - 1f).coerceAtLeast(0f))
                    val startAngle = 90f + (90f - sweepDeg) * 0.5f
                    arcTo(Rect(0f, h - pBL.r * 2f, pBL.r * 2f, h), startAngle, sweepDeg, false)
                    cubicTo(
                        0f, h - (pBL.p - pBL.a - pBL.b),
                        0f, h - (pBL.p - pBL.a),
                        0f, h - pBL.p,
                    )
                }
            }

            // Left edge -> Top-Left corner
            lineTo(0f, pTL.p)
            if (pTL.r > 0.01f) {
                if (s <= 0.005f) {
                    arcTo(Rect(0f, 0f, pTL.r * 2f, pTL.r * 2f), 180f, 90f, false)
                } else {
                    cubicTo(
                        0f, pTL.p - pTL.a,
                        0f, pTL.p - pTL.a - pTL.b,
                        pTL.d, pTL.p - pTL.a - pTL.b - pTL.c,
                    )
                    val sweepDeg = 90f * (1f - ((pTL.p / pTL.r) - 1f).coerceAtLeast(0f))
                    val startAngle = 180f + (90f - sweepDeg) * 0.5f
                    arcTo(Rect(0f, 0f, pTL.r * 2f, pTL.r * 2f), startAngle, sweepDeg, false)
                    cubicTo(
                        pTL.p - pTL.a - pTL.b, 0f,
                        pTL.p - pTL.a, 0f,
                        pTL.p, 0f,
                    )
                }
            }

            close()
        }
        return Outline.Generic(path)
    }

    override fun copy(
        topStart: CornerSize,
        topEnd: CornerSize,
        bottomEnd: CornerSize,
        bottomStart: CornerSize,
    ): SquircleShape = SquircleShape(
        topStart = topStart,
        topEnd = topEnd,
        bottomEnd = bottomEnd,
        bottomStart = bottomStart,
        smoothing = smoothing,
    )

    override fun equals(other: Any?): Boolean {
        if (this === other) return true
        if (other !is SquircleShape) return false
        return topStart == other.topStart &&
            topEnd == other.topEnd &&
            bottomEnd == other.bottomEnd &&
            bottomStart == other.bottomStart &&
            smoothing == other.smoothing
    }

    override fun hashCode(): Int {
        var result = topStart.hashCode()
        result = 31 * result + topEnd.hashCode()
        result = 31 * result + bottomEnd.hashCode()
        result = 31 * result + bottomStart.hashCode()
        result = 31 * result + smoothing.hashCode()
        return result
    }

    override fun toString(): String =
        "SquircleShape(topStart=$topStart, topEnd=$topEnd, bottomEnd=$bottomEnd, bottomStart=$bottomStart, smoothing=$smoothing)"
}

fun SquircleShape(radius: Dp, smoothing: Float = 0.6f): SquircleShape = SquircleShape(
    topStart = CornerSize(radius),
    topEnd = CornerSize(radius),
    bottomEnd = CornerSize(radius),
    bottomStart = CornerSize(radius),
    smoothing = smoothing,
)

fun SquircleShape(
    topStart: Dp,
    topEnd: Dp = topStart,
    bottomEnd: Dp = topStart,
    bottomStart: Dp = topStart,
    smoothing: Float = 0.6f,
): SquircleShape = SquircleShape(
    topStart = CornerSize(topStart),
    topEnd = CornerSize(topEnd),
    bottomEnd = CornerSize(bottomEnd),
    bottomStart = CornerSize(bottomStart),
    smoothing = smoothing,
)

/**
 * 双端统一 5 级同心圆角阶梯（满足 R_outer = R_inner + padding）。
 */
object DayNewShapes {
    val ModalRadius = 24.dp
    val LaneRadius = 22.dp
    val PillTrackRadius = 20.dp
    val ActionButtonRadius = 16.dp
    val PillThumbRadius = 16.dp
    val CardRadius = 14.dp
    val FieldRadius = 14.dp
    val ChipRadius = 12.dp
    val ControlRadius = 10.dp
    val BadgeRadius = 6.dp

    val Modal: CornerBasedShape = SquircleShape(ModalRadius)
    val BottomSheet: CornerBasedShape = SquircleShape(
        topStart = ModalRadius,
        topEnd = ModalRadius,
        bottomEnd = 0.dp,
        bottomStart = 0.dp,
    )
    val Lane: CornerBasedShape = SquircleShape(LaneRadius)
    val PillTrack: CornerBasedShape = SquircleShape(PillTrackRadius)
    val PillThumb: CornerBasedShape = SquircleShape(PillThumbRadius)
    val ActionButton: CornerBasedShape = SquircleShape(ActionButtonRadius)
    val Card: CornerBasedShape = SquircleShape(CardRadius)
    val Field: CornerBasedShape = SquircleShape(FieldRadius)
    val Chip: CornerBasedShape = SquircleShape(ChipRadius)
    val Control: CornerBasedShape = SquircleShape(ControlRadius)
    val Badge: CornerBasedShape = RoundedCornerShape(BadgeRadius)

    val MaterialShapes = Shapes(
        extraSmall = Field,
        small = Control,
        medium = Card,
        large = Lane,
        extraLarge = Modal,
    )

    fun timelineBlock(heightDp: Float): CornerBasedShape = when {
        heightDp < 34f -> Badge
        heightDp < 52f -> Control
        else -> Card
    }
}

/**
 * 深色模式下在卡片顶部直线段绘制 1dp 极微高光边，替代脏阴影呈现 Apple 质感分层。
 */
fun Modifier.dayNewDarkTopHighlight(
    cornerRadius: Dp = DayNewShapes.CardRadius,
    smoothing: Float = 0.6f,
    enabled: Boolean = true,
    color: Color = Color.White.copy(alpha = 0.09f),
): Modifier {
    if (!enabled || color.alpha <= 0.001f) return this
    return this.drawWithContent {
        drawContent()
        val xPad = min(size.width * 0.5f, cornerRadius.toPx() * (1f + smoothing * 0.65f))
        if (size.width - xPad * 2f > 6f) {
            val y = 1.dp.toPx()
            drawLine(
                color = color,
                start = Offset(xPad, y),
                end = Offset(size.width - xPad, y),
                strokeWidth = 1.dp.toPx(),
                cap = StrokeCap.Round,
            )
        }
    }
}

/**
 * 统一柔和 Apple 质感卡片容器：
 * 浅色模式用极轻阴影 + 极淡中性边；深色模式用 0dp 阴影 + 柔和边 + 顶微高光。
 */
@Composable
fun DayNewCardSurface(
    modifier: Modifier = Modifier,
    shape: Shape = DayNewShapes.Card,
    cornerRadius: Dp = DayNewShapes.CardRadius,
    color: Color? = null,
    borderColor: Color? = null,
    elevationLight: Dp = 1.5.dp,
    content: @Composable () -> Unit,
) {
    val palette = LocalNordPalette.current
    val effectiveElevation = if (palette.isDark) 0.dp else elevationLight
    val effectiveColor = color ?: palette.surface2
    val effectiveBorder = borderColor ?: palette.cardBorderSubtle
    Surface(
        modifier = modifier.dayNewDarkTopHighlight(
            cornerRadius = cornerRadius,
            enabled = palette.isDark,
            color = palette.cardTopHighlight,
        ),
        shape = shape,
        color = effectiveColor,
        shadowElevation = effectiveElevation,
        border = BorderStroke(1.dp, effectiveBorder),
        content = content,
    )
}
