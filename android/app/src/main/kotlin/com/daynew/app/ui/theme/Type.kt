package com.daynew.app.ui.theme

import androidx.compose.material3.Typography
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp

/** 日新 9 级纯原生语义字阶（零额外字体体积，全数字启用 tnum 等宽对齐）。 */
object DayNewTypography {
    val DisplayTimer = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.SemiBold,
        fontSize = 44.sp,
        lineHeight = 48.sp,
        letterSpacing = (-1.3).sp,
        fontFeatureSettings = "tnum",
    )

    val PageTitle = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.SemiBold,
        fontSize = 22.sp,
        lineHeight = 28.sp,
        letterSpacing = (-0.4).sp,
    )

    val SectionTitle = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.SemiBold,
        fontSize = 16.sp,
        lineHeight = 22.sp,
        letterSpacing = (-0.15).sp,
    )

    val CardTitle = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.SemiBold,
        fontSize = 14.5.sp,
        lineHeight = 21.sp,
    )

    val Body = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.Normal,
        fontSize = 14.sp,
        lineHeight = 21.5.sp,
    )

    val UiControl = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.Medium,
        fontSize = 13.5.sp,
        lineHeight = 18.sp,
    )

    val Eyebrow = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.SemiBold,
        fontSize = 12.sp,
        lineHeight = 16.sp,
        letterSpacing = 0.24.sp,
        fontFeatureSettings = "tnum",
    )

    val Meta = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.Normal,
        fontSize = 12.sp,
        lineHeight = 17.sp,
        fontFeatureSettings = "tnum",
    )

    val MicroBadge = TextStyle(
        fontFamily = FontFamily.Default,
        fontWeight = FontWeight.Medium,
        fontSize = 11.sp,
        lineHeight = 13.sp,
        fontFeatureSettings = "tnum",
    )
}

val Typography = Typography(
    displayLarge = DayNewTypography.DisplayTimer,
    headlineSmall = DayNewTypography.PageTitle,
    titleLarge = DayNewTypography.PageTitle,
    titleMedium = DayNewTypography.SectionTitle,
    titleSmall = DayNewTypography.CardTitle,
    bodyLarge = DayNewTypography.Body,
    bodyMedium = DayNewTypography.Body.copy(fontSize = 13.sp, lineHeight = 19.sp),
    bodySmall = DayNewTypography.Meta,
    labelLarge = DayNewTypography.UiControl,
    labelMedium = DayNewTypography.Eyebrow,
    labelSmall = DayNewTypography.MicroBadge,
)
