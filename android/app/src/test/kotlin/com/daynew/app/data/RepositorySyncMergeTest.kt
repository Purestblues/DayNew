package com.daynew.app.data

import com.daynew.sync.CompletionEntry
import com.daynew.sync.LocationDto
import com.daynew.sync.PersonDto
import com.daynew.sync.ScheduleDto
import com.daynew.sync.StoreDto
import com.daynew.sync.TagDto
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.time.LocalDateTime

class RepositorySyncMergeTest {
    @get:Rule
    val tempFolder = TemporaryFolder()

    @Test
    fun `merges remote field updates and deduplicates completions log`() {
        val dataDir = tempFolder.newFolder("daynew-sync-test")
        val now = LocalDateTime.of(2026, 11, 27, 9, 0)
        val callbackEvents = mutableListOf<Boolean>()
        val repo = DayNewRepository(
            dataDir = dataDir,
            nowProvider = { now },
            debounceMs = 50L,
            scope = CoroutineScope(SupervisorJob() + Dispatchers.IO),
            onStoreChanged = { _, fromLocal -> callbackEvents += fromLocal },
        )

        val localCreated = repo.upsertSchedule(
            ScheduleDraft(
                title = "本地草稿",
                note = "本地备注",
                lane = LaneKind.TODAY,
                dueDate = now.toLocalDate(),
            ),
            now = now,
        )
        repo.toggleDone(localCreated.id, now)
        val existingCompletion = repo.readCompletions().first()

        // 构造远端设备同 ID 但修改了 title 且 HLC 更新的条目，以及另一条远端新建日程
        val remoteNewerTitleHlc = "9999999999990001win-peer1"
        val remoteStore = StoreDto(
            schedules = listOf(
                localCreated.copy(
                    title = "Windows 端改过标题",
                    hlc = remoteNewerTitleHlc,
                    fieldHlcs = localCreated.fieldHlcs.orEmpty() + ("title" to remoteNewerTitleHlc),
                ),
                ScheduleDto(
                    id = "remote_99",
                    title = "远端同步日程",
                    due = "2026-11-28",
                    hlc = remoteNewerTitleHlc,
                ),
            ),
        )

        val remoteCompletions = listOf(
            existingCompletion, // 重复记录应被去重忽略
            CompletionEntry(id = "remote_99", forDate = "2026-11-28", at = "2026-11-27 09:05:00", done = true),
        )

        val report = repo.applyRemoteSnapshot(
            remoteStore = remoteStore,
            remoteCompletions = remoteCompletions,
            lastSyncedRemoteHlc = null,
        )

        assertTrue(report.updatedCount >= 2)
        assertEquals(0, report.conflictCopiesCount)

        val mergedLocal = repo.getScheduleById(localCreated.id)!!
        assertEquals("Windows 端改过标题", mergedLocal.title)
        assertEquals("本地备注", mergedLocal.note)
        assertEquals("远端同步日程", repo.getScheduleById("remote_99")?.title)

        // 原 1 条 + 新增 1 条 = 2 条（重复条目未写入）
        assertEquals(2, repo.readCompletions().size)
        // onStoreChanged 最后一次应为远端合并 (fromLocalMutation = false)
        assertEquals(false, callbackEvents.last())
    }

    @Test
    fun `rejects duplicate entity names on create and rename`() {
        val dataDir = tempFolder.newFolder("daynew-dup-guard-test")
        val repo = DayNewRepository(
            dataDir = dataDir,
            nowProvider = { LocalDateTime.of(2026, 12, 3, 10, 0) },
            debounceMs = 50L,
            scope = CoroutineScope(SupervisorJob() + Dispatchers.IO),
        )

        val work = repo.upsertTag(TagDraft(name = "研发"))
        val study = repo.upsertTag(TagDraft(name = "复盘"))
        assertThrows(DuplicateEntityNameException::class.java) {
            repo.upsertTag(TagDraft(name = " #研发 "))
        }
        assertThrows(DuplicateEntityNameException::class.java) {
            repo.upsertTag(TagDraft(id = study.id, name = "研发"))
        }
        // 编辑自身颜色不触发误报
        val updatedWork = repo.upsertTag(TagDraft(id = work.id, name = "研发", color = "#3B82F6"))
        assertEquals("#3B82F6", updatedWork.color)

        val alice = repo.upsertPerson(PersonDraft(name = "Alice"))
        val bob = repo.upsertPerson(PersonDraft(name = "Bob"))
        assertThrows(DuplicateEntityNameException::class.java) {
            repo.upsertPerson(PersonDraft(name = "@alice"))
        }
        assertThrows(DuplicateEntityNameException::class.java) {
            repo.upsertPerson(PersonDraft(id = bob.id, name = "alice"))
        }
        assertEquals(alice.id, repo.currentStore().persons.first { !it.del && it.name == "Alice" }.id)

        val lab = repo.upsertLocation(LocationDraft(name = "实验室"))
        val gym = repo.upsertLocation(LocationDraft(name = "操场"))
        assertThrows(DuplicateEntityNameException::class.java) {
            repo.upsertLocation(LocationDraft(name = " 实验室 "))
        }
        assertThrows(DuplicateEntityNameException::class.java) {
            repo.upsertLocation(LocationDraft(id = gym.id, name = "实验室"))
        }
        assertEquals(lab.id, repo.currentStore().locations.first { !it.del && it.name == "实验室" }.id)
    }

    @Test
    fun `self heals duplicate tags on initial load and rewrites schedule references`() {
        val dataDir = tempFolder.newFolder("daynew-self-heal-test")
        val localStoreFile = LocalStoreFile(dataDir)
        localStoreFile.writeAtomic(
            StoreDto(
                tags = listOf(
                    TagDto(id = "202e021b", name = "工作", hlc = "01a213583d32-0000-win-48b029"),
                    TagDto(id = "tag_work001", name = "工作", hlc = "01a21c02544a-0002-android-9194c7"),
                ),
                persons = listOf(
                    PersonDto(id = "p_old", name = "张三", hlc = "01a213583d32-0000-win-48b029"),
                    PersonDto(id = "p_dup", name = "@张三", hlc = "01a21c02544a-0003-android-9194c7"),
                ),
                locations = listOf(
                    LocationDto(id = "l_old", name = "图书馆", hlc = "01a213583d32-0000-win-48b029"),
                    LocationDto(id = "l_dup", name = " 图书馆 ", hlc = "01a21c02544a-0004-android-9194c7"),
                ),
                schedules = listOf(
                    ScheduleDto(
                        id = "s1",
                        title = "日程1",
                        tagIds = listOf("tag_work001"),
                        personIds = listOf("p_dup"),
                        locationIds = listOf("l_dup"),
                        hlc = "01a21c02544a-0005-android-9194c7",
                    ),
                ),
            )
        )

        val repo = DayNewRepository(
            dataDir = dataDir,
            nowProvider = { LocalDateTime.of(2026, 12, 3, 10, 0) },
            debounceMs = 50L,
            scope = CoroutineScope(SupervisorJob() + Dispatchers.IO),
        )

        val store = repo.currentStore()
        assertEquals(listOf("202e021b"), store.tags.filter { !it.del }.map { it.id })
        assertEquals(listOf("tag_work001"), store.tags.filter { it.del }.map { it.id })
        assertEquals(listOf("202e021b"), store.schedules.single().tagIds)
        assertEquals(listOf("p_old"), store.schedules.single().personIds)
        assertEquals(listOf("l_old"), store.schedules.single().locationIds)

        val persisted = (localStoreFile.load() as StoreLoadResult.Loaded).store
        assertEquals(listOf("202e021b"), persisted.tags.filter { !it.del }.map { it.id })
        assertTrue(persisted.tags.first { it.id == "tag_work001" }.del)
    }
}
