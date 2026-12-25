package com.daynew.sync

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.io.ByteArrayOutputStream
import java.io.File
import java.nio.charset.StandardCharsets
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

class BackupPackageCodecTest {
    private val fixturePassword = "日新Test#2026"
    private val fixedSalt = ByteArray(16) { (it + 1).toByte() }
    private val fixedNonce = ByteArray(12) { (it + 101).toByte() }
    private val goldenIterations = 1000

    private fun resolveFixture(name: String): File {
        val candidates = listOf(
            File("../tests/fixtures/$name"),
            File("../../tests/fixtures/$name"),
            File("tests/fixtures/$name"),
        )
        return candidates.firstOrNull { it.exists() }
            ?: error("找不到跨端测试夹具 $name，当前工作目录：${File(".").absolutePath}")
    }

    @Test
    fun `encrypt and decrypt golden vector works with utf8 password`() {
        val plain = "daynew-v2-golden-payload-你好".toByteArray(StandardCharsets.UTF_8)
        val (cipher, meta) = BackupPackageCodec.encryptAes256Gcm(
            plaintext = plain,
            password = fixturePassword,
            salt = fixedSalt,
            nonce = fixedNonce,
            iterations = goldenIterations,
        )
        val decrypted = BackupPackageCodec.decryptAes256Gcm(cipher, fixturePassword, meta)
        assertEquals(String(plain, StandardCharsets.UTF_8), String(decrypted, StandardCharsets.UTF_8))

        assertThrows(IllegalArgumentException::class.java) {
            BackupPackageCodec.decryptAes256Gcm(cipher, "wrong-password-1", meta)
        }
    }

    @Test
    fun `reads windows plain v2 fixture and roundtrips cleanly`() {
        val file = resolveFixture("win-v2-plain.daynew.zip")
        val raw = file.readBytes()

        val result = BackupPackageCodec.inspectZipBytes(file.name, raw)
        assertTrue(result is BackupInspectResult.Ready)
        val ready = result as BackupInspectResult.Ready
        assertEquals(2, ready.manifest?.schemaVersion)
        assertEquals("windows", ready.manifest?.platform)
        assertEquals(2, ready.dto.schedules.size)
        assertEquals(1, ready.dto.goals.size)
        assertEquals(1, ready.dto.tags.size)
        assertEquals(1, ready.dto.persons.size)
        assertEquals(1, ready.dto.locations.size)
        assertEquals(1, ready.dto.presets?.size)
        assertEquals(1, ready.completions.size)
        assertEquals("light", ready.preferences?.themeMode)
        assertEquals(true, ready.preferences?.workHoursEnabled)
        assertEquals(
            listOf(
                WorkHourSegmentDto("09:00", "12:00"),
                WorkHourSegmentDto("13:30", "18:00"),
            ),
            ready.preferences?.workHoursSegments,
        )
        assertEquals(50, ready.preferences?.focusIntervalWorkMinutes)
        assertEquals(10, ready.preferences?.focusIntervalBreakMinutes)
        assertEquals(null, ready.cloudSync)

        val timed = ready.dto.schedules.first { it.id == "s_timed" }
        assertEquals("带时段跨端日程 🚀", timed.title)
        assertEquals("包含中文、多行\n与 Emoji 🎯", timed.note)
        assertEquals("09:30", timed.start)
        assertEquals("11:00", timed.end)
        assertEquals("pre15,start", timed.remind)
        assertEquals("weekly", timed.repeat)

        // Android 再导出后字段与数量仍保持等价
        val reexported = BackupPackageCodec.encodeToZipBytes(
            content = BackupPackageContent(ready.dto, ready.completions, ready.preferences, null),
            includeCloudSync = false,
            password = null,
            appVersion = "1.3.1",
            platform = "android",
            exportedAt = "2026-12-24T01:35:00+08:00",
        )
        val roundtrip = BackupPackageCodec.inspectZipBytes("roundtrip.daynew.zip", reexported) as BackupInspectResult.Ready
        assertEquals("android", roundtrip.manifest?.platform)
        assertEquals(ready.dto.schedules.size, roundtrip.dto.schedules.size)
        assertEquals(timed.title, roundtrip.dto.schedules.first { it.id == "s_timed" }.title)
        assertEquals(ready.completions.size, roundtrip.completions.size)
        assertEquals(ready.preferences?.themeMode, roundtrip.preferences?.themeMode)
        assertEquals(ready.preferences?.workHoursEnabled, roundtrip.preferences?.workHoursEnabled)
        assertEquals(ready.preferences?.workHoursSegments, roundtrip.preferences?.workHoursSegments)
        assertEquals(50, roundtrip.preferences?.focusIntervalWorkMinutes)
        assertEquals(10, roundtrip.preferences?.focusIntervalBreakMinutes)
    }

    @Test
    fun `decrypts windows encrypted v2 fixture and verifies cloud credentials`() {
        val file = resolveFixture("win-v2-encrypted.daynew.zip")
        val raw = file.readBytes()

        val rawText = String(raw, StandardCharsets.UTF_8)
        assertFalse(rawText.contains("fixture_webdav_password_value"))
        assertFalse(rawText.contains("fixture_s3_secret_value"))

        val header = BackupPackageCodec.inspectZipBytes(file.name, raw, password = null)
        assertTrue(header is BackupInspectResult.NeedsPassword)

        assertThrows(IllegalArgumentException::class.java) {
            BackupPackageCodec.inspectZipBytes(file.name, raw, password = "WrongPassword#99")
        }

        val unlocked = BackupPackageCodec.inspectZipBytes(file.name, raw, password = fixturePassword) as BackupInspectResult.Ready
        assertEquals(2, unlocked.manifest?.schemaVersion)
        assertEquals("windows", unlocked.manifest?.platform)
        assertEquals("dark", unlocked.preferences?.themeMode)
        assertEquals(false, unlocked.preferences?.workHoursEnabled)
        assertEquals(
            listOf(
                WorkHourSegmentDto("08:30", "11:30"),
                WorkHourSegmentDto("14:00", "24:00"),
            ),
            unlocked.preferences?.workHoursSegments,
        )
        assertEquals("s3", unlocked.cloudSync?.syncProvider)
        assertEquals("fixture_webdav_password_value", unlocked.cloudSync?.webDavPassword)
        assertEquals("fixture_s3_secret_value", unlocked.cloudSync?.s3AccessKeySecret)
        assertEquals(true, unlocked.cloudSync?.s3ForcePathStyle)
    }

    @Test
    fun `rejects future schema version and checksum mismatch`() {
        val futureZip = ByteArrayOutputStream().use { out ->
            ZipOutputStream(out, StandardCharsets.UTF_8).use { zip ->
                zip.putNextEntry(ZipEntry("manifest.json"))
                zip.write("{\"schemaVersion\":99,\"format\":\"daynew-backup\",\"encrypted\":false}".toByteArray(StandardCharsets.UTF_8))
                zip.closeEntry()
            }
            out.toByteArray()
        }
        val futureEx = assertThrows(IllegalArgumentException::class.java) {
            BackupPackageCodec.inspectZipBytes("future.daynew.zip", futureZip)
        }
        assertTrue(futureEx.message!!.contains("v99"))

        val tamperedZip = ByteArrayOutputStream().use { out ->
            ZipOutputStream(out, StandardCharsets.UTF_8).use { zip ->
                zip.putNextEntry(ZipEntry("manifest.json"))
                zip.write("{\"schemaVersion\":2,\"format\":\"daynew-backup\",\"encrypted\":false,\"checksums\":{\"data.json\":\"0000\"}}".toByteArray(StandardCharsets.UTF_8))
                zip.closeEntry()
                zip.putNextEntry(ZipEntry("data.json"))
                zip.write("{\"schedules\":[],\"goals\":[],\"tags\":[],\"persons\":[],\"locations\":[]}".toByteArray(StandardCharsets.UTF_8))
                zip.closeEntry()
            }
            out.toByteArray()
        }
        val tamperEx = assertThrows(IllegalArgumentException::class.java) {
            BackupPackageCodec.inspectZipBytes("tampered.daynew.zip", tamperedZip)
        }
        assertTrue(tamperEx.message!!.contains("校验失败"))
    }
}
