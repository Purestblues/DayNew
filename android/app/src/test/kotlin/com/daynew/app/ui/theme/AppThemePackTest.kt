package com.daynew.app.ui.theme

import com.daynew.app.data.DayNewRepository
import com.daynew.app.ui.main.MainScreenViewModel
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.StandardTestDispatcher
import kotlinx.coroutines.test.resetMain
import kotlinx.coroutines.test.setMain
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.time.LocalDateTime

@OptIn(ExperimentalCoroutinesApi::class)
class AppThemePackTest {

    @get:Rule
    val tempFolder = TemporaryFolder()

    private val testDispatcher = StandardTestDispatcher()
    private val fixedNow = LocalDateTime.of(2026, 11, 27, 15, 0)

    @Before
    fun setup() {
        Dispatchers.setMain(testDispatcher)
    }

    @After
    fun tearDown() {
        Dispatchers.resetMain()
    }

    @Test
    fun themeCatalogHasSevenUniquePacksWithExpectedPolarityCounts() {
        val all = AppThemePack.entries
        assertEquals(7, all.size)
        assertEquals(7, all.map { it.id.lowercase() }.distinct().size)
        assertEquals(4, AppThemePack.dualPacks.size)
        assertEquals(3, AppThemePack.singlePacks.size)
        assertEquals(2, all.count { it.modeSupport == ThemeModeSupport.LIGHT_ONLY })
        assertEquals(1, all.count { it.modeSupport == ThemeModeSupport.DARK_ONLY })

        all.forEach { pack ->
            when (pack.modeSupport) {
                ThemeModeSupport.DUAL -> {
                    assertNotNull("${pack.id} missing light palette", pack.lightPalette)
                    assertNotNull("${pack.id} missing dark palette", pack.darkPalette)
                }
                ThemeModeSupport.LIGHT_ONLY -> assertNotNull(pack.lightPalette)
                ThemeModeSupport.DARK_ONLY -> assertNotNull(pack.darkPalette)
            }
        }
    }

    @Test
    fun resolveEffectiveDarkLocksSingleModeThemes() {
        assertFalse(AppThemePack.WARM_PAPER.resolveEffectiveDark(darkOverride = true, systemDark = true))
        assertFalse(AppThemePack.TERRACOTTA.resolveEffectiveDark(darkOverride = true, systemDark = true))
        assertTrue(AppThemePack.OBSIDIAN_GRAPHITE.resolveEffectiveDark(darkOverride = false, systemDark = false))

        assertTrue(AppThemePack.NORD_FROST.resolveEffectiveDark(darkOverride = null, systemDark = true))
        assertTrue(AppThemePack.NORD_FROST.resolveEffectiveDark(darkOverride = true, systemDark = false))
        assertFalse(AppThemePack.NORD_FROST.resolveEffectiveDark(darkOverride = false, systemDark = true))
    }

    @Test
    fun viewModelToggleOnSingleModeThemeReturnsToLastDualThemeAndFlipsPolarity() {
        val dir = tempFolder.newFolder("vm-theme")
        val repo = DayNewRepository(dir, nowProvider = { fixedNow }, debounceMs = 10L)
        val vm = MainScreenViewModel(repo, nowProvider = { fixedNow })

        vm.selectThemePack(AppThemePack.SAGE_MIST)
        vm.selectThemePack(AppThemePack.OBSIDIAN_GRAPHITE)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(AppThemePack.OBSIDIAN_GRAPHITE, vm.uiState.value.themePack)
        assertEquals(AppThemePack.SAGE_MIST, vm.uiState.value.lastDualThemePack)

        // 单态主题下忽略手动浅/深色覆写
        val overrideBefore = vm.uiState.value.isDarkThemeOverride
        vm.setThemeOverride(false)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(overrideBefore, vm.uiState.value.isDarkThemeOverride)

        // 固定深色下点击顶栏切换：回到晨雾松青浅色
        vm.toggleTheme(currentlyDark = true)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(AppThemePack.SAGE_MIST, vm.uiState.value.themePack)
        assertEquals(false, vm.uiState.value.isDarkThemeOverride)
        assertTrue(vm.uiState.value.toast?.message?.contains("晨雾松青") == true)

        // 再切换到柔雾紫藤 -> 暖纸苔绿（固定浅色） -> 顶栏切换回到柔雾紫藤深色
        vm.selectThemePack(AppThemePack.WISTERIA)
        vm.selectThemePack(AppThemePack.WARM_PAPER)
        vm.toggleTheme(currentlyDark = false)
        testDispatcher.scheduler.advanceUntilIdle()
        assertEquals(AppThemePack.WISTERIA, vm.uiState.value.themePack)
        assertEquals(true, vm.uiState.value.isDarkThemeOverride)
        assertTrue(vm.uiState.value.toast?.message?.contains("柔雾紫藤") == true)
    }
}
