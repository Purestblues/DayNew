package com.daynew.app.ui.theme

import androidx.compose.animation.core.CubicBezierEasing
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Indication
import androidx.compose.foundation.LocalIndication
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.InteractionSource
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material.ripple.RippleAlpha
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.LocalRippleConfiguration
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RippleConfiguration
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.composed
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.semantics.Role

@Immutable
data class NordFrostPalette(
    val surface0: Color,
    val surface1: Color,
    val surface2: Color,
    val surface3: Color,
    val surface4: Color,
    val borderSubtle: Color,
    val borderStrong: Color,
    val borderPopup: Color,
    val accent: Color,
    val accentTint: Color,
    val onAccent: Color,
    val selectionPill: Color,
    val textPrimary: Color,
    val textSecondary: Color,
    val textDisabled: Color,
    val success: Color,
    val warning: Color,
    val danger: Color,
    val surfaceLane: Color = surface1,
    val textTertiary: Color = textSecondary,
    val successTint: Color = success.copy(alpha = 0.12f),
    val warningTint: Color = warning.copy(alpha = 0.13f),
    val dangerTint: Color = danger.copy(alpha = 0.12f),
    val isDark: Boolean = false,
    val cardBorderSubtle: Color = if (isDark) Color(0x17FFFFFF) else textPrimary.copy(alpha = 0.08f),
    val cardTopHighlight: Color = if (isDark) Color(0x18FFFFFF) else Color.Transparent,
)

// 1. nord-frost — 极地霜蓝 (Light)
val LightNordPalette = NordFrostPalette(
    surface0 = Color(0xFFEEF2F7),
    surface1 = Color(0xFFE6ECF3),
    surfaceLane = Color(0x75FFFFFF),
    surface2 = Color(0xFFFFFFFF),
    surface3 = Color(0xFFF3F6FA),
    surface4 = Color(0xFFFFFFFF),
    borderSubtle = Color(0xFFDCE3EE),
    borderStrong = Color(0xFFC3CEDF),
    borderPopup = Color(0xFFC3CEDF),
    accent = Color(0xFF4A77E5),
    accentTint = Color(0x1C4A77E5),
    onAccent = Color(0xFFFFFFFF),
    selectionPill = Color(0xFFD9E5FA),
    textPrimary = Color(0xFF1E2633),
    textSecondary = Color(0xFF525F75),
    textTertiary = Color(0xFF738096),
    textDisabled = Color(0xFF9AA6B8),
    success = Color(0xFF4E9460),
    successTint = Color(0x1F4E9460),
    warning = Color(0xFFC58335),
    warningTint = Color(0x21C58335),
    danger = Color(0xFFC75863),
    dangerTint = Color(0x1FC75863),
)

// 1. nord-frost — 极地霜蓝 (Dark)
val DarkNordPalette = NordFrostPalette(
    isDark = true,
    surface0 = Color(0xFF161921),
    surface1 = Color(0xFF11141B),
    surfaceLane = Color(0x7A1E232E),
    surface2 = Color(0xFF1E232E),
    surface3 = Color(0xFF262C39),
    surface4 = Color(0xFF2A3140),
    borderSubtle = Color(0xFF2A3140),
    borderStrong = Color(0xFF3B4457),
    borderPopup = Color(0xFF3B4457),
    accent = Color(0xFF749EF2),
    accentTint = Color(0x26749EF2),
    onAccent = Color(0xFF0E131C),
    selectionPill = Color(0xFF243452),
    textPrimary = Color(0xFFEEF2F7),
    textSecondary = Color(0xFFA3AFC4),
    textTertiary = Color(0xFF7C889E),
    textDisabled = Color(0xFF566073),
    success = Color(0xFF93BA82),
    successTint = Color(0x2493BA82),
    warning = Color(0xFFE5C07B),
    warningTint = Color(0x24E5C07B),
    danger = Color(0xFFDF6E79),
    dangerTint = Color(0x24DF6E79),
)

// 2. sage-mist — 晨雾松青 (Light)
val LightSageMistPalette = NordFrostPalette(
    surface0 = Color(0xFFEDF3F1),
    surface1 = Color(0xFFE3ECE9),
    surfaceLane = Color(0x78FFFFFF),
    surface2 = Color(0xFFFFFFFF),
    surface3 = Color(0xFFF2F7F5),
    surface4 = Color(0xFFFFFFFF),
    borderSubtle = Color(0xFFD4E1DC),
    borderStrong = Color(0xFFB8CCC5),
    borderPopup = Color(0xFFB8CCC5),
    accent = Color(0xFF2F7D6E),
    accentTint = Color(0x1C2F7D6E),
    onAccent = Color(0xFFFFFFFF),
    selectionPill = Color(0xFFD4ECE6),
    textPrimary = Color(0xFF1A2A26),
    textSecondary = Color(0xFF4B615B),
    textTertiary = Color(0xFF6D827C),
    textDisabled = Color(0xFF95A8A2),
    success = Color(0xFF3D8B5B),
    successTint = Color(0x1F3D8B5B),
    warning = Color(0xFFB97D2E),
    warningTint = Color(0x21B97D2E),
    danger = Color(0xFFC2555E),
    dangerTint = Color(0x1FC2555E),
)

// 2. sage-mist — 晨雾松青 (Dark)
val DarkSageMistPalette = NordFrostPalette(
    isDark = true,
    surface0 = Color(0xFF131B1A),
    surface1 = Color(0xFF0E1514),
    surfaceLane = Color(0x7A1A2524),
    surface2 = Color(0xFF1B2624),
    surface3 = Color(0xFF22302D),
    surface4 = Color(0xFF263532),
    borderSubtle = Color(0xFF263633),
    borderStrong = Color(0xFF374C48),
    borderPopup = Color(0xFF374C48),
    accent = Color(0xFF64BFA9),
    accentTint = Color(0x2664BFA9),
    onAccent = Color(0xFF0C1714),
    selectionPill = Color(0xFF1D3833),
    textPrimary = Color(0xFFEBF3F1),
    textSecondary = Color(0xFF9DB4AE),
    textTertiary = Color(0xFF758E88),
    textDisabled = Color(0xFF506661),
    success = Color(0xFF7EC48E),
    successTint = Color(0x247EC48E),
    warning = Color(0xFFE0BA72),
    warningTint = Color(0x24E0BA72),
    danger = Color(0xFFDF717A),
    dangerTint = Color(0x24DF717A),
)

// 3. wisteria — 柔雾紫藤 (Light)
val LightWisteriaPalette = NordFrostPalette(
    surface0 = Color(0xFFF2F0F7),
    surface1 = Color(0xFFE9E6F2),
    surfaceLane = Color(0x78FFFFFF),
    surface2 = Color(0xFFFFFFFF),
    surface3 = Color(0xFFF6F4FA),
    surface4 = Color(0xFFFFFFFF),
    borderSubtle = Color(0xFFDFDAE9),
    borderStrong = Color(0xFFC7BFD9),
    borderPopup = Color(0xFFC7BFD9),
    accent = Color(0xFF6F5CC3),
    accentTint = Color(0x1C6F5CC3),
    onAccent = Color(0xFFFFFFFF),
    selectionPill = Color(0xFFE4DDF7),
    textPrimary = Color(0xFF241E33),
    textSecondary = Color(0xFF5B5270),
    textTertiary = Color(0xFF7B7291),
    textDisabled = Color(0xFFA39BB5),
    success = Color(0xFF4A8E62),
    successTint = Color(0x1F4A8E62),
    warning = Color(0xFFC48238),
    warningTint = Color(0x21C48238),
    danger = Color(0xFFC6566B),
    dangerTint = Color(0x1FC6566B),
)

// 3. wisteria — 柔雾紫藤 (Dark)
val DarkWisteriaPalette = NordFrostPalette(
    isDark = true,
    surface0 = Color(0xFF171520),
    surface1 = Color(0xFF12101A),
    surfaceLane = Color(0x7A211E2E),
    surface2 = Color(0xFF201D2C),
    surface3 = Color(0xFF282436),
    surface4 = Color(0xFF2E293E),
    borderSubtle = Color(0xFF2F2A3F),
    borderStrong = Color(0xFF423C57),
    borderPopup = Color(0xFF423C57),
    accent = Color(0xFFA593F2),
    accentTint = Color(0x26A593F2),
    onAccent = Color(0xFF130F21),
    selectionPill = Color(0xFF2F274A),
    textPrimary = Color(0xFFF1EEF7),
    textSecondary = Color(0xFFABA3C2),
    textTertiary = Color(0xFF837B9B),
    textDisabled = Color(0xFF5B5470),
    success = Color(0xFF8BC28B),
    successTint = Color(0x248BC28B),
    warning = Color(0xFFE5BF7A),
    warningTint = Color(0x24E5BF7A),
    danger = Color(0xFFE37487),
    dangerTint = Color(0x24E37487),
)

// 4. monochrome-ink — 纯墨极简 (Light)
val LightMonochromeInkPalette = NordFrostPalette(
    surface0 = Color(0xFFF4F4F5),
    surface1 = Color(0xFFEBEBED),
    surfaceLane = Color(0x7AFFFFFF),
    surface2 = Color(0xFFFFFFFF),
    surface3 = Color(0xFFF8F8F9),
    surface4 = Color(0xFFFFFFFF),
    borderSubtle = Color(0xFFE2E2E6),
    borderStrong = Color(0xFFC8C8CE),
    borderPopup = Color(0xFFC8C8CE),
    accent = Color(0xFF1D1F24),
    accentTint = Color(0x141D1F24),
    onAccent = Color(0xFFFFFFFF),
    selectionPill = Color(0xFFE3E4E8),
    textPrimary = Color(0xFF141518),
    textSecondary = Color(0xFF52545C),
    textTertiary = Color(0xFF757882),
    textDisabled = Color(0xFFA0A3AD),
    success = Color(0xFF3E8555),
    successTint = Color(0x1F3E8555),
    warning = Color(0xFFB57828),
    warningTint = Color(0x21B57828),
    danger = Color(0xFFBF4B55),
    dangerTint = Color(0x1FBF4B55),
)

// 4. monochrome-ink — 纯墨极简 (Dark)
val DarkMonochromeInkPalette = NordFrostPalette(
    isDark = true,
    surface0 = Color(0xFF111214),
    surface1 = Color(0xFF0C0D0F),
    surfaceLane = Color(0x7A1A1B1E),
    surface2 = Color(0xFF191A1D),
    surface3 = Color(0xFF222428),
    surface4 = Color(0xFF27292E),
    borderSubtle = Color(0xFF292B30),
    borderStrong = Color(0xFF3D4047),
    borderPopup = Color(0xFF3D4047),
    accent = Color(0xFFECEDF0),
    accentTint = Color(0x1FECEDF0),
    onAccent = Color(0xFF111214),
    selectionPill = Color(0xFF2C2E34),
    textPrimary = Color(0xFFF3F4F6),
    textSecondary = Color(0xFFA1A4AE),
    textTertiary = Color(0xFF787B85),
    textDisabled = Color(0xFF52555E),
    success = Color(0xFF7BB984),
    successTint = Color(0x247BB984),
    warning = Color(0xFFDFB96E),
    warningTint = Color(0x24DFB96E),
    danger = Color(0xFFDC6E77),
    dangerTint = Color(0x24DC6E77),
)

// 5. warm-paper — 暖纸苔绿 (LightOnly)
val WarmPaperPalette = NordFrostPalette(
    surface0 = Color(0xFFF5F1E8),
    surface1 = Color(0xFFEDE7DB),
    surfaceLane = Color(0x7AFDFBF7),
    surface2 = Color(0xFFFDFBF7),
    surface3 = Color(0xFFF1ECE1),
    surface4 = Color(0xFFFEFDF9),
    borderSubtle = Color(0xFFE2DACB),
    borderStrong = Color(0xFFCCC1AD),
    borderPopup = Color(0xFFCCC1AD),
    accent = Color(0xFF467353),
    accentTint = Color(0x1C467353),
    onAccent = Color(0xFFFFFFFF),
    selectionPill = Color(0xFFDCE8DE),
    textPrimary = Color(0xFF2A2721),
    textSecondary = Color(0xFF625B4F),
    textTertiary = Color(0xFF847C6E),
    textDisabled = Color(0xFFAEA698),
    success = Color(0xFF467D56),
    successTint = Color(0x1F467D56),
    warning = Color(0xFFB87A2B),
    warningTint = Color(0x21B87A2B),
    danger = Color(0xFFBD5350),
    dangerTint = Color(0x1FBD5350),
)

// 6. terracotta — 晚霞陶土 (LightOnly)
val TerracottaPalette = NordFrostPalette(
    surface0 = Color(0xFFF7F1EB),
    surface1 = Color(0xFFEFE6DD),
    surfaceLane = Color(0x7AFFFCFA),
    surface2 = Color(0xFFFFFCFA),
    surface3 = Color(0xFFF3EAE2),
    surface4 = Color(0xFFFFFDFA),
    borderSubtle = Color(0xFFE6D9CE),
    borderStrong = Color(0xFFD1BFB0),
    borderPopup = Color(0xFFD1BFB0),
    accent = Color(0xFFB85337),
    accentTint = Color(0x1CB85337),
    onAccent = Color(0xFFFFFFFF),
    selectionPill = Color(0xFFF3DFD7),
    textPrimary = Color(0xFF2C211C),
    textSecondary = Color(0xFF6B584E),
    textTertiary = Color(0xFF8C776C),
    textDisabled = Color(0xFFB5A399),
    success = Color(0xFF4A855C),
    successTint = Color(0x1F4A855C),
    warning = Color(0xFFBA7B2A),
    warningTint = Color(0x21BA7B2A),
    danger = Color(0xFFC04854),
    dangerTint = Color(0x1FC04854),
)

// 7. obsidian-graphite — 曜石石墨 (DarkOnly)
val ObsidianGraphitePalette = NordFrostPalette(
    isDark = true,
    surface0 = Color(0xFF0D0E11),
    surface1 = Color(0xFF0A0B0E),
    surfaceLane = Color(0x7A16181E),
    surface2 = Color(0xFF16181E),
    surface3 = Color(0xFF1E2129),
    surface4 = Color(0xFF232731),
    borderSubtle = Color(0xFF252933),
    borderStrong = Color(0xFF363C4A),
    borderPopup = Color(0xFF363C4A),
    accent = Color(0xFF7E8AF0),
    accentTint = Color(0x267E8AF0),
    onAccent = Color(0xFF0C0E1A),
    selectionPill = Color(0xFF22274A),
    textPrimary = Color(0xFFF0F2F7),
    textSecondary = Color(0xFF9BA2B2),
    textTertiary = Color(0xFF727989),
    textDisabled = Color(0xFF4E5462),
    success = Color(0xFF7AC493),
    successTint = Color(0x247AC493),
    warning = Color(0xFFE6BE73),
    warningTint = Color(0x24E6BE73),
    danger = Color(0xFFE36C7B),
    dangerTint = Color(0x24E36C7B),
)

enum class ThemeModeSupport {
    DUAL,
    LIGHT_ONLY,
    DARK_ONLY,
}

enum class AppThemePack(
    val id: String,
    val displayName: String,
    val subtitle: String,
    val modeSupport: ThemeModeSupport,
    val lightPalette: NordFrostPalette?,
    val darkPalette: NordFrostPalette?,
) {
    NORD_FROST(
        id = "nord-frost",
        displayName = "极地霜蓝",
        subtitle = "冷霜蓝灰，清透克制",
        modeSupport = ThemeModeSupport.DUAL,
        lightPalette = LightNordPalette,
        darkPalette = DarkNordPalette,
    ),
    SAGE_MIST(
        id = "sage-mist",
        displayName = "晨雾松青",
        subtitle = "雾灰松石，沉静舒缓",
        modeSupport = ThemeModeSupport.DUAL,
        lightPalette = LightSageMistPalette,
        darkPalette = DarkSageMistPalette,
    ),
    WISTERIA(
        id = "wisteria",
        displayName = "柔雾紫藤",
        subtitle = "淡紫云雾，温和优雅",
        modeSupport = ThemeModeSupport.DUAL,
        lightPalette = LightWisteriaPalette,
        darkPalette = DarkWisteriaPalette,
    ),
    MONOCHROME_INK(
        id = "monochrome-ink",
        displayName = "纯墨极简",
        subtitle = "纯黑白灰，高对比专注",
        modeSupport = ThemeModeSupport.DUAL,
        lightPalette = LightMonochromeInkPalette,
        darkPalette = DarkMonochromeInkPalette,
    ),
    WARM_PAPER(
        id = "warm-paper",
        displayName = "暖纸苔绿",
        subtitle = "宣纸米白，护眼柔和",
        modeSupport = ThemeModeSupport.LIGHT_ONLY,
        lightPalette = WarmPaperPalette,
        darkPalette = null,
    ),
    TERRACOTTA(
        id = "terracotta",
        displayName = "晚霞陶土",
        subtitle = "暖杏陶红，温润轻盈",
        modeSupport = ThemeModeSupport.LIGHT_ONLY,
        lightPalette = TerracottaPalette,
        darkPalette = null,
    ),
    OBSIDIAN_GRAPHITE(
        id = "obsidian-graphite",
        displayName = "曜石石墨",
        subtitle = "深邃曜黑，精密靛蓝",
        modeSupport = ThemeModeSupport.DARK_ONLY,
        lightPalette = null,
        darkPalette = ObsidianGraphitePalette,
    );

    val isDual: Boolean get() = modeSupport == ThemeModeSupport.DUAL

    val modeBadge: String
        get() = when (modeSupport) {
            ThemeModeSupport.DUAL -> "双态"
            ThemeModeSupport.LIGHT_ONLY -> "仅浅色"
            ThemeModeSupport.DARK_ONLY -> "仅深色"
        }

    val modeHint: String
        get() = when (modeSupport) {
            ThemeModeSupport.LIGHT_ONLY -> "当前主题固定浅色；点击顶栏明暗图标将自动切回双态主题"
            ThemeModeSupport.DARK_ONLY -> "当前主题固定深色；点击顶栏明暗图标将自动切回双态主题"
            ThemeModeSupport.DUAL -> "跟随系统深浅色实时同步，或手动固定外观"
        }

    val primaryPreviewPalette: NordFrostPalette
        get() = lightPalette ?: darkPalette!!

    fun resolveEffectiveDark(darkOverride: Boolean?, systemDark: Boolean): Boolean =
        when (modeSupport) {
            ThemeModeSupport.LIGHT_ONLY -> false
            ThemeModeSupport.DARK_ONLY -> true
            ThemeModeSupport.DUAL -> darkOverride ?: systemDark
        }

    fun paletteFor(effectiveDark: Boolean): NordFrostPalette =
        if (effectiveDark) (darkPalette ?: lightPalette!!) else (lightPalette ?: darkPalette!!)

    companion object {
        val DEFAULT: AppThemePack = NORD_FROST

        val dualPacks: List<AppThemePack> = entries.filter { it.isDual }

        val singlePacks: List<AppThemePack> = entries.filter { !it.isDual }

        fun fromId(raw: String?): AppThemePack {
            val normalized = raw?.trim()?.lowercase() ?: return DEFAULT
            return entries.firstOrNull { it.id.equals(normalized, ignoreCase = true) } ?: DEFAULT
        }

        fun normalizeDual(raw: String?): AppThemePack {
            val pack = fromId(raw)
            return if (pack.isDual) pack else DEFAULT
        }
    }
}

object NordMotion {
    val Standard = CubicBezierEasing(0.4f, 0.0f, 0.2f, 1.0f)
    val Enter = CubicBezierEasing(0.0f, 0.0f, 0.2f, 1.0f)
    val Leave = CubicBezierEasing(0.4f, 0.0f, 1.0f, 1.0f)
    const val Xs = 90
    const val S = 150
    const val M = 225
}

val LocalNordPalette = staticCompositionLocalOf { LightNordPalette }

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun NordFrostTheme(
    themePack: AppThemePack = AppThemePack.DEFAULT,
    darkTheme: Boolean = isSystemInDarkTheme(),
    content: @Composable () -> Unit,
) {
    val effectiveDark = when (themePack.modeSupport) {
        ThemeModeSupport.LIGHT_ONLY -> false
        ThemeModeSupport.DARK_ONLY -> true
        ThemeModeSupport.DUAL -> darkTheme
    }
    val palette = themePack.paletteFor(effectiveDark)
    val rippleConfiguration = remember(effectiveDark, palette) {
        RippleConfiguration(
            color = palette.textPrimary,
            rippleAlpha = if (effectiveDark) {
                RippleAlpha(
                    draggedAlpha = 0.10f,
                    focusedAlpha = 0.09f,
                    hoveredAlpha = 0.07f,
                    pressedAlpha = 0.12f,
                )
            } else {
                RippleAlpha(
                    draggedAlpha = 0.08f,
                    focusedAlpha = 0.07f,
                    hoveredAlpha = 0.05f,
                    pressedAlpha = 0.09f,
                )
            },
        )
    }
    val colorScheme = if (effectiveDark) {
        darkColorScheme(
            background = palette.surface0,
            surface = palette.surface2,
            surfaceVariant = palette.surface3,
            primary = palette.accent,
            onPrimary = palette.onAccent,
            primaryContainer = palette.selectionPill,
            outline = palette.borderStrong,
            outlineVariant = palette.borderSubtle,
            onBackground = palette.textPrimary,
            onSurface = palette.textPrimary,
            onSurfaceVariant = palette.textSecondary,
            error = palette.danger,
        )
    } else {
        lightColorScheme(
            background = palette.surface0,
            surface = palette.surface2,
            surfaceVariant = palette.surface3,
            primary = palette.accent,
            onPrimary = palette.onAccent,
            primaryContainer = palette.selectionPill,
            outline = palette.borderStrong,
            outlineVariant = palette.borderSubtle,
            onBackground = palette.textPrimary,
            onSurface = palette.textPrimary,
            onSurfaceVariant = palette.textSecondary,
            error = palette.danger,
        )
    }

    CompositionLocalProvider(
        LocalNordPalette provides palette,
        LocalRippleConfiguration provides rippleConfiguration,
    ) {
        MaterialTheme(
            colorScheme = colorScheme,
            typography = Typography,
            shapes = DayNewShapes.MaterialShapes,
            content = content,
        )
    }
}

@Composable
fun Modifier.nordPressScale(
    interactionSource: InteractionSource,
    pressedScale: Float = 0.98f,
): Modifier {
    val pressed by interactionSource.collectIsPressedAsState()
    val scale by animateFloatAsState(
        targetValue = if (pressed) pressedScale else 1f,
        animationSpec = tween(
            durationMillis = if (pressed) NordMotion.Xs else NordMotion.S,
            easing = NordMotion.Standard,
        ),
        label = "nordPressScale",
    )
    return this.graphicsLayer {
        scaleX = scale
        scaleY = scale
    }
}

fun Modifier.nordClickable(
    enabled: Boolean = true,
    pressedScale: Float = 0.98f,
    role: Role? = null,
    onClick: () -> Unit,
): Modifier = composed {
    val interactionSource = remember { MutableInteractionSource() }
    val indication: Indication = LocalIndication.current
    this
        .nordPressScale(
            interactionSource = interactionSource,
            pressedScale = pressedScale,
        )
        .clickable(
            interactionSource = interactionSource,
            indication = indication,
            enabled = enabled,
            role = role,
            onClick = onClick,
        )
}
