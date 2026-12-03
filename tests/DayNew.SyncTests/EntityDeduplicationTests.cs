using System.IO;
using DayNew.Core;
using DayNew.Services;
using DayNew.ViewModels;
using Xunit;

namespace DayNew.SyncTests;

public sealed class EntityDeduplicationTests
{
    [Fact]
    public void DeduplicateStore_MergesTagsPersonsLocationsAndRewritesSchedulesAndPresets()
    {
        var dto = new StoreDto
        {
            Version = 1,
            Tags =
            {
                new TagDto { Id = "202e021b", Name = "工作", Color = "#64748B", Hlc = "01a213583d32-0000-win-48b029" },
                new TagDto { Id = "tag_work001", Name = " #工作 ", Color = "#527CE6", Hlc = "01a21c02544a-0002-android-9194c7" },
                new TagDto { Id = "d0b7a05c", Name = "学习", Color = "#9D7298", Hlc = "" },
                new TagDto { Id = "tag_study01", Name = "学习", Color = "#9D7298", Hlc = "01a21c02544a-0006-android-9194c7" }
            },
            Persons =
            {
                new PersonDto { Id = "p1", Name = "Alice", Hlc = "01a213000001-0000-win-1" },
                new PersonDto { Id = "p2", Name = "@alice", Hlc = "01a213000002-0000-android-2" }
            },
            Locations =
            {
                new LocationDto { Id = "l1", Name = "实验室", Hlc = "01a213000001-0000-win-1" },
                new LocationDto { Id = "l2", Name = " 实验室 ", Hlc = "01a213000002-0000-android-2" }
            },
            Schedules =
            {
                new ScheduleDto
                {
                    Id = "s1",
                    Title = "跨端日程",
                    TagIds = { "tag_work001", "202e021b", "tag_study01" },
                    PersonIds = { "p2", "p1" },
                    LocationIds = { "l2" },
                    Hlc = "01a21c02544a-0010-android-9194c7"
                }
            },
            Presets = new List<PresetDto>
            {
                new PresetDto
                {
                    Id = "pr1",
                    Title = "快捷预设",
                    TagIds = { "tag_study01" },
                    PersonIds = { "p2" },
                    LocationIds = { "l2" },
                    Hlc = "01a21c02544a-0011-android-9194c7"
                }
            }
        };

        var changes = SyncMergeEngine.DeduplicateStore(dto, () => "01a21c02544a-0099-win-test");
        Assert.Equal(10, changes); // 4 tombstones + 3 schedule fields + 3 preset fields

        Assert.Equal(new[] { "202e021b", "d0b7a05c" }, dto.Tags.Where(t => !t.Del).Select(t => t.Id).ToArray());
        Assert.Equal(new[] { "tag_work001", "tag_study01" }, dto.Tags.Where(t => t.Del).Select(t => t.Id).ToArray());
        Assert.Equal(new[] { "p1" }, dto.Persons.Where(p => !p.Del).Select(p => p.Id).ToArray());
        Assert.Equal(new[] { "l1" }, dto.Locations.Where(l => !l.Del).Select(l => l.Id).ToArray());

        Assert.Equal(new[] { "202e021b", "d0b7a05c" }, dto.Schedules[0].TagIds);
        Assert.Equal(new[] { "p1" }, dto.Schedules[0].PersonIds);
        Assert.Equal(new[] { "l1" }, dto.Schedules[0].LocationIds);

        Assert.Equal(new[] { "d0b7a05c" }, dto.Presets![0].TagIds);
        Assert.Equal(new[] { "p1" }, dto.Presets![0].PersonIds);
        Assert.Equal(new[] { "l1" }, dto.Presets![0].LocationIds);
    }

    [Fact]
    public void DayStore_FindMethods_NormalizeAndExcludeSelf()
    {
        var store = new DayStore();
        var t1 = store.GetOrCreateTag("工作");
        var t2 = store.GetOrCreateTag("学习");
        var p1 = store.GetOrCreatePerson("张三")!;
        var l1 = store.GetOrCreateLocation("图书馆")!;

        Assert.Same(t1, store.FindTag(" #工作 "));
        Assert.Null(store.FindTag("工作", t1.Id));
        Assert.Same(t1, store.FindTag("工作", t2.Id));

        Assert.Same(p1, store.FindPerson(" @张三 "));
        Assert.Null(store.FindPerson("张三", p1.Id));

        Assert.Same(l1, store.FindLocation(" 图书馆 "));
        Assert.Null(store.FindLocation("图书馆", l1.Id));
    }

    [Fact]
    public void StoreFile_TryLoad_SelfHealsDuplicateNamedEntities()
    {
        var prevDir = Environment.GetEnvironmentVariable("DAYNEW_DATA_DIR");
        var tempDir = Path.Combine(Path.GetTempPath(), "DayNewDedupLoad_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", tempDir);

            var brokenDto = new StoreDto
            {
                Version = 1,
                Tags =
                {
                    new TagDto { Id = "t_old", Name = "工作", Color = "#64748B", Hlc = "01a213583d32-0000-win-1" },
                    new TagDto { Id = "t_dup", Name = "工作", Color = "#527CE6", Hlc = "01a21c02544a-0002-android-2" }
                },
                Schedules =
                {
                    new ScheduleDto { Id = "s1", Title = "任务1", TagIds = { "t_old" }, Hlc = "01a213583d32-0000-win-1" },
                    new ScheduleDto { Id = "s2", Title = "任务2", TagIds = { "t_dup" }, Hlc = "01a21c02544a-0003-android-2" }
                }
            };
            File.WriteAllText(StoreFile.DataPath, StoreFile.SerializeDto(brokenDto));

            var storeFile = new StoreFile();
            var loadedStore = new DayStore();
            Assert.True(storeFile.TryLoad(loadedStore));

            Assert.Single(loadedStore.Tags);
            Assert.Equal("t_old", loadedStore.Tags[0].Id);
            Assert.Single(loadedStore.DeletedTags);
            Assert.Equal("t_dup", loadedStore.DeletedTags[0].Id);
            Assert.Equal(2, loadedStore.Schedules.Count(s => s.Tags.Contains(loadedStore.Tags[0])));

            // 确认落盘也已收敛
            var reloaded = StoreFile.DeserializeDto(File.ReadAllText(StoreFile.DataPath))!;
            Assert.Single(reloaded.Tags, t => !t.Del);
            Assert.Single(reloaded.Tags, t => t.Del && t.Id == "t_dup");
        }
        finally
        {
            Environment.SetEnvironmentVariable("DAYNEW_DATA_DIR", prevDir);
        }
    }
}
