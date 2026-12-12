package com.daynew.app.update

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Test

class AppUpdateManagerTest {
    @Test
    fun compareSemVer_handlesPrefixAndNumericComparison() {
        assertEquals(1, AppUpdateManager.compareSemVer("v1.2.0", "1.1.2").coerceIn(-1, 1))
        assertEquals(0, AppUpdateManager.compareSemVer("1.2.0", "v1.2.0").coerceIn(-1, 1))
        assertEquals(-1, AppUpdateManager.compareSemVer("v1.1.9", "v1.2.0").coerceIn(-1, 1))
        assertEquals(1, AppUpdateManager.compareSemVer("v1.10.0", "v1.2.0").coerceIn(-1, 1))
    }

    @Test
    fun applyMirrorPrefix_onlyRewritesGithubDownloadUrls() {
        val assetUrl = "https://github.com/Purestblues/DayNew/releases/download/v1.2.0/DayNew-Android-v1.2.0.apk"
        val cdnUrl = "https://objects.githubusercontent.com/github-production-release-asset/123/app.apk"
        val apiUrl = "https://api.github.com/repos/Purestblues/DayNew/releases/latest"

        assertEquals(assetUrl, AppUpdateManager.applyMirrorPrefix(assetUrl, ""))
        assertEquals("https://gh-proxy.com/$assetUrl", AppUpdateManager.applyMirrorPrefix(assetUrl, "https://gh-proxy.com"))
        assertEquals("https://gh-proxy.com/$cdnUrl", AppUpdateManager.applyMirrorPrefix(cdnUrl, "https://gh-proxy.com/"))
        assertEquals(apiUrl, AppUpdateManager.applyMirrorPrefix(apiUrl, "https://gh-proxy.com/"))
    }

    @Test
    fun parseLatestAndroidRelease_selectsApkAsset() {
        val json = """
            {
              "tag_name": "v1.2.0",
              "body": "Android 更新说明",
              "assets": [
                {
                  "name": "DayNew.App-win-Setup.exe",
                  "browser_download_url": "https://github.com/Purestblues/DayNew/releases/download/v1.2.0/DayNew.App-win-Setup.exe"
                },
                {
                  "name": "DayNew-Android-v1.2.0.apk",
                  "browser_download_url": "https://github.com/Purestblues/DayNew/releases/download/v1.2.0/DayNew-Android-v1.2.0.apk"
                }
              ]
            }
        """.trimIndent()

        val parsed = AppUpdateManager.parseLatestAndroidRelease(json)
        assertNotNull(parsed)
        assertEquals("1.2.0", parsed!!.version)
        assertEquals("Android 更新说明", parsed.notes)
        assertEquals("DayNew-Android-v1.2.0.apk", parsed.apkAsset?.name)

        assertNull(AppUpdateManager.parseLatestAndroidRelease("{}"))
    }
}
