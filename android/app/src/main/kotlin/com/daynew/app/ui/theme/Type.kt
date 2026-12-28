package com.daynew.app.ui.theme

import androidx.compose.material3.Typography
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import com.daynew.app.R

/**
 * 日新统一内嵌字体家族：MiSans（单字体原生覆盖中英与 OpenType `tnum` 等宽数字）。
 * 覆盖常用字重槽位（Demibold 500 / Bold 700 / Heavy 800），避免系统回落或伪粗。
 */
val DayNewFontFamily: FontFamily = FontFamily(
    Font(R.font.misans_medium, FontWeight.Normal),
    Font(R.font.misans_medium, FontWeight.Medium),
    Font(R.font.misans_bold, FontWeight.SemiBold),
    Font(R.font.misans_bold, FontWeight.Bold),
    Font(R.font.misans_heavy, FontWeight.ExtraBold),
    Font(R.font.misans_heavy, FontWeight.Black),
)

/** 日新 9 级语义字阶（全局 MiSans，全数字启用 tnum 等宽对齐）。 */
object DayNewTypography {
    val DisplayTimer = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.ExtraBold,
        fontSize = 44.sp,
        lineHeight = 50.sp,
        letterSpacing = (-1.0).sp,
        fontFeatureSettings = "tnum",
    )

    val PageTitle = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.ExtraBold,
        fontSize = 22.sp,
        lineHeight = 29.sp,
        letterSpacing = (-0.2).sp,
    )

    val SectionTitle = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.Bold,
        fontSize = 16.sp,
        lineHeight = 22.sp,
        letterSpacing = (-0.1).sp,
    )

    val CardTitle = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.Bold,
        fontSize = 14.5.sp,
        lineHeight = 21.sp,
    )

    val Body = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.Medium,
        fontSize = 14.sp,
        lineHeight = 21.5.sp,
    )

    val UiControl = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.Bold,
        fontSize = 13.5.sp,
        lineHeight = 18.sp,
    )

    val Eyebrow = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.Bold,
        fontSize = 12.sp,
        lineHeight = 16.sp,
        letterSpacing = 0.2.sp,
        fontFeatureSettings = "tnum",
    )

    val Meta = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.Medium,
        fontSize = 12.sp,
        lineHeight = 17.sp,
        fontFeatureSettings = "tnum",
    )

    val MicroBadge = TextStyle(
        fontFamily = DayNewFontFamily,
        fontWeight = FontWeight.Medium,
        fontSize = 11.sp,
        lineHeight = 13.5.sp,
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
