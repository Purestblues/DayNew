using DayNew.Core;

namespace DayNew.Services;

/// <summary>
/// 多设备快照的 HLC 字段级合并引擎：
///   - 按实体 Id 对齐，互不丢弃各自新增条目；
///   - 支持 Del=true 墓碑删除语义（仅当非删除端 HLC 严格晚于删除端时才恢复）；
///   - 核心内容字段（title/note/due/time）在同一同步周期内被双端并发改动时，
///     主条目取 HLC 较新者，并将落败方克隆为 "[冲突] ..." 副本保留。
/// </summary>
public static class SyncMergeEngine
{
    public sealed record MergeReport(
        StoreDto MergedDto,
        int UpdatedCount,
        int ConflictCopiesCount,
        string MaxRemoteHlc);

    private static readonly HashSet<string> CoreScheduleFields = new(StringComparer.Ordinal)
    {
        "title", "note", "due", "time"
    };

    public static MergeReport MergeStore(
        StoreDto local,
        StoreDto remote,
        string? lastSyncedRemoteHlc,
        Func<string>? dedupHlcGenerator = null)
    {
        var updatedCount = 0;
        var conflictCopiesCount = 0;
        var maxRemoteHlc = "";

        void TrackRemote(string? hlc, Dictionary<string, string>? fieldHlcs)
        {
            if (!string.IsNullOrEmpty(hlc))
                maxRemoteHlc = HlcClock.Max(maxRemoteHlc, hlc);
            if (fieldHlcs is null) return;
            foreach (var v in fieldHlcs.Values)
                if (!string.IsNullOrEmpty(v))
                    maxRemoteHlc = HlcClock.Max(maxRemoteHlc, v);
        }

        foreach (var g in remote.Goals ?? Enumerable.Empty<GoalDto>()) TrackRemote(g.Hlc, g.FieldHlcs);
        foreach (var t in remote.Tags ?? Enumerable.Empty<TagDto>()) TrackRemote(t.Hlc, t.FieldHlcs);
        foreach (var p in remote.Persons ?? Enumerable.Empty<PersonDto>()) TrackRemote(p.Hlc, p.FieldHlcs);
        foreach (var l in remote.Locations ?? Enumerable.Empty<LocationDto>()) TrackRemote(l.Hlc, l.FieldHlcs);
        foreach (var s in remote.Schedules ?? Enumerable.Empty<ScheduleDto>()) TrackRemote(s.Hlc, s.FieldHlcs);
        if (remote.Presets is not null)
            foreach (var p in remote.Presets) TrackRemote(p.Hlc, p.FieldHlcs);

        var mergedGoals = MergeCollection(
            local.Goals,
            remote.Goals,
            g => g.Id,
            g => g.Del,
            g => g.Hlc,
            g => g.FieldHlcs,
            StoreFile.GoalFields,
            StoreFile.GoalFieldEquals,
            CopyGoalField,
            SetGoalHlc,
            StoreFile.CloneGoalDto,
            ref updatedCount);

        var mergedTags = MergeCollection(
            local.Tags,
            remote.Tags,
            t => t.Id,
            t => t.Del,
            t => t.Hlc,
            t => t.FieldHlcs,
            StoreFile.TagFields,
            StoreFile.TagFieldEquals,
            CopyTagField,
            SetTagHlc,
            StoreFile.CloneTagDto,
            ref updatedCount);

        var mergedPersons = MergeCollection(
            local.Persons,
            remote.Persons,
            p => p.Id,
            p => p.Del,
            p => p.Hlc,
            p => p.FieldHlcs,
            StoreFile.PersonFields,
            StoreFile.PersonFieldEquals,
            CopyPersonField,
            SetPersonHlc,
            StoreFile.ClonePersonDto,
            ref updatedCount);

        var mergedLocations = MergeCollection(
            local.Locations,
            remote.Locations,
            l => l.Id,
            l => l.Del,
            l => l.Hlc,
            l => l.FieldHlcs,
            StoreFile.LocationFields,
            StoreFile.LocationFieldEquals,
            CopyLocationField,
            SetLocationHlc,
            StoreFile.CloneLocationDto,
            ref updatedCount);

        var mergedSchedules = MergeSchedules(
            local.Schedules,
            remote.Schedules,
            lastSyncedRemoteHlc,
            ref updatedCount,
            ref conflictCopiesCount);

        List<PresetDto>? mergedPresets = local.Presets is null && remote.Presets is null
            ? null
            : MergeCollection(
                local.Presets,
                remote.Presets,
                p => p.Id,
                p => p.Del,
                p => p.Hlc,
                p => p.FieldHlcs,
                StoreFile.PresetFields,
                StoreFile.PresetFieldEquals,
                CopyPresetField,
                SetPresetHlc,
                StoreFile.ClonePresetDto,
                ref updatedCount);

        var merged = new StoreDto
        {
            Version = Math.Max(local.Version, remote.Version),
            Goals = mergedGoals,
            Tags = mergedTags,
            Persons = mergedPersons,
            Locations = mergedLocations,
            Schedules = mergedSchedules,
            Presets = mergedPresets
        };

        updatedCount += DeduplicateStore(merged, dedupHlcGenerator);

        return new MergeReport(merged, updatedCount, conflictCopiesCount, maxRemoteHlc);
    }

    /// <summary>
    /// 确定性归并同名活跃实体（标签 / 人物 / 地点）：
    /// 双端按「MaxEntityHlc 升序、Id 字典序升序」选出同一主实体，
    /// 其余副本标为 Del=true 墓碑，并将日程与快捷预设的引用迁移去重。
    /// </summary>
    public static int DeduplicateStore(StoreDto dto, Func<string>? hlcGenerator = null)
    {
        ObserveStoreHlcs(dto);
        var gen = hlcGenerator ?? (() => HlcClock.Tick());
        var changes = 0;

        var tagRemap = CollectDuplicatesAndTombstone(
            dto.Tags,
            t => t.Id,
            t => t.Del,
            t => NormalizeTagName(t.Name),
            t => MaxEntityHlc(t.Hlc, t.FieldHlcs),
            (t, hlc) =>
            {
                t.Del = true;
                t.Hlc = hlc;
            },
            gen,
            ref changes);

        var personRemap = CollectDuplicatesAndTombstone(
            dto.Persons,
            p => p.Id,
            p => p.Del,
            p => NormalizePersonName(p.Name),
            p => MaxEntityHlc(p.Hlc, p.FieldHlcs),
            (p, hlc) =>
            {
                p.Del = true;
                p.Hlc = hlc;
            },
            gen,
            ref changes);

        var locationRemap = CollectDuplicatesAndTombstone(
            dto.Locations,
            l => l.Id,
            l => l.Del,
            l => NormalizeLocationName(l.Name),
            l => MaxEntityHlc(l.Hlc, l.FieldHlcs),
            (l, hlc) =>
            {
                l.Del = true;
                l.Hlc = hlc;
            },
            gen,
            ref changes);

        if (tagRemap.Count == 0 && personRemap.Count == 0 && locationRemap.Count == 0)
            return changes;

        if (dto.Schedules is not null)
        {
            foreach (var s in dto.Schedules)
            {
                if (s.Del) continue;
                var touched = false;
                s.FieldHlcs ??= new Dictionary<string, string>(StringComparer.Ordinal);

                if (tagRemap.Count > 0 && RemapIdList(s.TagIds, tagRemap, out var nextTags))
                {
                    s.TagIds = nextTags;
                    var t = gen();
                    var fh = GetFieldHlc(s.Hlc, s.FieldHlcs, "tags");
                    var maxF = HlcClock.Max(fh, t);
                    s.FieldHlcs["tags"] = maxF;
                    s.Hlc = HlcClock.Max(s.Hlc, maxF);
                    changes++;
                    touched = true;
                }

                if (personRemap.Count > 0 && RemapIdList(s.PersonIds, personRemap, out var nextPersons))
                {
                    s.PersonIds = nextPersons;
                    var t = gen();
                    var fh = GetFieldHlc(s.Hlc, s.FieldHlcs, "persons");
                    var maxF = HlcClock.Max(fh, t);
                    s.FieldHlcs["persons"] = maxF;
                    s.Hlc = HlcClock.Max(s.Hlc, maxF);
                    changes++;
                    touched = true;
                }

                if (locationRemap.Count > 0 && RemapIdList(s.LocationIds, locationRemap, out var nextLocations))
                {
                    s.LocationIds = nextLocations;
                    var t = gen();
                    var fh = GetFieldHlc(s.Hlc, s.FieldHlcs, "locations");
                    var maxF = HlcClock.Max(fh, t);
                    s.FieldHlcs["locations"] = maxF;
                    s.Hlc = HlcClock.Max(s.Hlc, maxF);
                    changes++;
                    touched = true;
                }

                _ = touched;
            }
        }

        if (dto.Presets is not null)
        {
            foreach (var p in dto.Presets)
            {
                if (p.Del) continue;
                p.FieldHlcs ??= new Dictionary<string, string>(StringComparer.Ordinal);

                if (tagRemap.Count > 0 && RemapIdList(p.TagIds, tagRemap, out var nextTags))
                {
                    p.TagIds = nextTags;
                    var t = gen();
                    var fh = GetFieldHlc(p.Hlc, p.FieldHlcs, "tags");
                    var maxF = HlcClock.Max(fh, t);
                    p.FieldHlcs["tags"] = maxF;
                    p.Hlc = HlcClock.Max(p.Hlc, maxF);
                    changes++;
                }

                if (personRemap.Count > 0 && RemapIdList(p.PersonIds, personRemap, out var nextPersons))
                {
                    p.PersonIds = nextPersons;
                    var t = gen();
                    var fh = GetFieldHlc(p.Hlc, p.FieldHlcs, "persons");
                    var maxF = HlcClock.Max(fh, t);
                    p.FieldHlcs["persons"] = maxF;
                    p.Hlc = HlcClock.Max(p.Hlc, maxF);
                    changes++;
                }

                if (locationRemap.Count > 0 && RemapIdList(p.LocationIds, locationRemap, out var nextLocations))
                {
                    p.LocationIds = nextLocations;
                    var t = gen();
                    var fh = GetFieldHlc(p.Hlc, p.FieldHlcs, "locations");
                    var maxF = HlcClock.Max(fh, t);
                    p.FieldHlcs["locations"] = maxF;
                    p.Hlc = HlcClock.Max(p.Hlc, maxF);
                    changes++;
                }
            }
        }

        return changes;
    }

    internal static string NormalizeTagName(string? name)
        => (name ?? "").Trim().TrimStart('#').Trim().ToLowerInvariant();

    internal static string NormalizePersonName(string? name)
        => (name ?? "").Trim().TrimStart('@').Trim().ToLowerInvariant();

    internal static string NormalizeLocationName(string? name)
        => (name ?? "").Trim().ToLowerInvariant();

    private static void ObserveStoreHlcs(StoreDto dto)
    {
        void Observe(string? hlc, Dictionary<string, string>? fieldHlcs)
        {
            HlcClock.Observe(hlc);
            if (fieldHlcs is null) return;
            foreach (var v in fieldHlcs.Values)
                HlcClock.Observe(v);
        }

        foreach (var g in dto.Goals ?? Enumerable.Empty<GoalDto>()) Observe(g.Hlc, g.FieldHlcs);
        foreach (var t in dto.Tags ?? Enumerable.Empty<TagDto>()) Observe(t.Hlc, t.FieldHlcs);
        foreach (var p in dto.Persons ?? Enumerable.Empty<PersonDto>()) Observe(p.Hlc, p.FieldHlcs);
        foreach (var l in dto.Locations ?? Enumerable.Empty<LocationDto>()) Observe(l.Hlc, l.FieldHlcs);
        foreach (var s in dto.Schedules ?? Enumerable.Empty<ScheduleDto>()) Observe(s.Hlc, s.FieldHlcs);
        if (dto.Presets is not null)
            foreach (var p in dto.Presets) Observe(p.Hlc, p.FieldHlcs);
    }

    private static Dictionary<string, string> CollectDuplicatesAndTombstone<T>(
        List<T>? items,
        Func<T, string> getId,
        Func<T, bool> getDel,
        Func<T, string> getNormalizedName,
        Func<T, string> getMaxHlc,
        Action<T, string> markTombstone,
        Func<string> hlcGenerator,
        ref int changes)
    {
        var remap = new Dictionary<string, string>(StringComparer.Ordinal);
        if (items is null || items.Count < 2) return remap;

        var groups = new Dictionary<string, List<T>>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (getDel(item)) continue;
            var id = getId(item);
            if (string.IsNullOrWhiteSpace(id)) continue;
            var key = getNormalizedName(item);
            if (string.IsNullOrEmpty(key)) continue;

            if (!groups.TryGetValue(key, out var list))
            {
                list = new List<T>();
                groups[key] = list;
            }
            list.Add(item);
        }

        foreach (var list in groups.Values)
        {
            if (list.Count < 2) continue;
            list.Sort((a, b) =>
            {
                var hlcCmp = HlcClock.Compare(getMaxHlc(a), getMaxHlc(b));
                return hlcCmp != 0 ? hlcCmp : string.CompareOrdinal(getId(a), getId(b));
            });

            var winnerId = getId(list[0]);
            for (var i = 1; i < list.Count; i++)
            {
                var dup = list[i];
                var dupId = getId(dup);
                remap[dupId] = winnerId;
                var nextHlc = HlcClock.Max(getMaxHlc(dup), hlcGenerator());
                markTombstone(dup, nextHlc);
                changes++;
            }
        }

        return remap;
    }

    private static bool RemapIdList(
        List<string>? ids,
        Dictionary<string, string> remap,
        out List<string> remapped)
    {
        if (ids is null || ids.Count == 0)
        {
            remapped = ids ?? new List<string>();
            return false;
        }

        var hit = false;
        foreach (var id in ids)
        {
            if (!string.IsNullOrWhiteSpace(id) && remap.ContainsKey(id))
            {
                hit = true;
                break;
            }
        }
        if (!hit)
        {
            remapped = ids;
            return false;
        }

        var result = new List<string>(ids.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            var target = remap.TryGetValue(id, out var winnerId) ? winnerId : id;
            if (seen.Add(target))
                result.Add(target);
        }

        remapped = result;
        return true;
    }

    private static List<ScheduleDto> MergeSchedules(
        List<ScheduleDto>? localList,
        List<ScheduleDto>? remoteList,
        string? lastSyncedRemoteHlc,
        ref int updatedCount,
        ref int conflictCopiesCount)
    {
        var lList = localList ?? new List<ScheduleDto>();
        var rList = remoteList ?? new List<ScheduleDto>();
        var localById = IndexById(lList, s => s.Id);
        var remoteById = IndexById(rList, s => s.Id);

        var result = new List<ScheduleDto>(lList.Count + rList.Count);
        var conflicts = new List<ScheduleDto>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var l in lList)
        {
            if (string.IsNullOrWhiteSpace(l.Id))
            {
                result.Add(StoreFile.CloneScheduleDto(l));
                continue;
            }

            if (!seenIds.Add(l.Id)) continue;

            if (!remoteById.TryGetValue(l.Id, out var r))
            {
                result.Add(StoreFile.CloneScheduleDto(l));
                continue;
            }

            if (l.Del || r.Del)
            {
                var winner = ResolveTombstone(
                    l, r, l.Del, r.Del,
                    MaxEntityHlc(l.Hlc, l.FieldHlcs),
                    MaxEntityHlc(r.Hlc, r.FieldHlcs),
                    out var remoteWon);
                result.Add(StoreFile.CloneScheduleDto(winner));
                if (remoteWon) updatedCount++;
                continue;
            }

            var merged = StoreFile.CloneScheduleDto(l);
            merged.FieldHlcs ??= new Dictionary<string, string>(StringComparer.Ordinal);

            var hasCoreConflict = false;
            var changedFromLocal = false;

            foreach (var field in StoreFile.ScheduleFields)
            {
                var lFieldHlc = GetFieldHlc(l.Hlc, l.FieldHlcs, field);
                var rFieldHlc = GetFieldHlc(r.Hlc, r.FieldHlcs, field);

                if (StoreFile.ScheduleFieldEquals(l, r, field))
                {
                    var maxF = HlcClock.Max(lFieldHlc, rFieldHlc);
                    if (!string.IsNullOrEmpty(maxF))
                        merged.FieldHlcs[field] = maxF;
                    continue;
                }

                if (CoreScheduleFields.Contains(field) &&
                    !string.IsNullOrEmpty(lastSyncedRemoteHlc) &&
                    HlcClock.Compare(lFieldHlc, lastSyncedRemoteHlc) > 0 &&
                    HlcClock.Compare(rFieldHlc, lastSyncedRemoteHlc) > 0)
                {
                    hasCoreConflict = true;
                }

                if (HlcClock.Compare(rFieldHlc, lFieldHlc) > 0)
                {
                    CopyScheduleField(r, merged, field);
                    if (!string.IsNullOrEmpty(rFieldHlc))
                        merged.FieldHlcs[field] = rFieldHlc;
                    changedFromLocal = true;
                }
                else
                {
                    if (!string.IsNullOrEmpty(lFieldHlc))
                        merged.FieldHlcs[field] = lFieldHlc;
                }
            }

            merged.Hlc = MaxEntityHlc(HlcClock.Max(l.Hlc, r.Hlc), merged.FieldHlcs);
            if (merged.Done && merged.Failed)
            {
                var doneHlc = GetFieldHlc(merged.Hlc, merged.FieldHlcs, "done");
                var failedHlc = GetFieldHlc(merged.Hlc, merged.FieldHlcs, "failed");
                if (HlcClock.Compare(failedHlc, doneHlc) > 0)
                    merged.Done = false;
                else
                    merged.Failed = false;
            }
            result.Add(merged);
            if (changedFromLocal) updatedCount++;

            if (hasCoreConflict)
            {
                var lMax = MaxEntityHlc(l.Hlc, l.FieldHlcs);
                var rMax = MaxEntityHlc(r.Hlc, r.FieldHlcs);
                var loser = HlcClock.Compare(rMax, lMax) > 0 ? l : r;
                var conflictTitle = loser.Title.StartsWith("[冲突]", StringComparison.Ordinal)
                    ? loser.Title
                    : $"[冲突] {loser.Title}";

                var alreadyExists = result.Concat(conflicts).Any(existing =>
                    !existing.Del &&
                    existing.Title == conflictTitle &&
                    existing.Due == loser.Due &&
                    existing.Start == loser.Start &&
                    existing.End == loser.End &&
                    existing.Note == loser.Note);

                if (!alreadyExists)
                {
                    var copy = StoreFile.CloneScheduleDto(loser);
                    copy.Id = Guid.NewGuid().ToString("N")[..10];
                    copy.Title = conflictTitle;
                    copy.Del = false;
                    copy.Hlc = HlcClock.Tick();
                    copy.FieldHlcs = StoreFile.ScheduleFields.ToDictionary(
                        f => f, _ => copy.Hlc, StringComparer.Ordinal);
                    conflicts.Add(copy);
                    conflictCopiesCount++;
                    updatedCount++;
                }
            }
        }

        foreach (var r in rList)
        {
            if (string.IsNullOrWhiteSpace(r.Id) || seenIds.Contains(r.Id)) continue;
            seenIds.Add(r.Id);
            result.Add(StoreFile.CloneScheduleDto(r));
            updatedCount++;
        }

        result.AddRange(conflicts);
        return result;
    }

    private static List<T> MergeCollection<T>(
        List<T>? localList,
        List<T>? remoteList,
        Func<T, string> getId,
        Func<T, bool> getDel,
        Func<T, string> getHlc,
        Func<T, Dictionary<string, string>?> getFieldHlcs,
        string[] fields,
        Func<T, T, string, bool> fieldEquals,
        Action<T, T, string> copyField,
        Action<T, string, Dictionary<string, string>> setHlc,
        Func<T, T> clone,
        ref int updatedCount) where T : class
    {
        var lList = localList ?? new List<T>();
        var rList = remoteList ?? new List<T>();
        var remoteById = IndexById(rList, getId);

        var result = new List<T>(lList.Count + rList.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var l in lList)
        {
            var id = getId(l);
            if (string.IsNullOrWhiteSpace(id))
            {
                result.Add(clone(l));
                continue;
            }

            if (!seenIds.Add(id)) continue;

            if (!remoteById.TryGetValue(id, out var r))
            {
                result.Add(clone(l));
                continue;
            }

            if (getDel(l) || getDel(r))
            {
                var winner = ResolveTombstone(
                    l, r, getDel(l), getDel(r),
                    MaxEntityHlc(getHlc(l), getFieldHlcs(l)),
                    MaxEntityHlc(getHlc(r), getFieldHlcs(r)),
                    out var remoteWon);
                result.Add(clone(winner));
                if (remoteWon) updatedCount++;
                continue;
            }

            var merged = clone(l);
            var mergedFieldHlcs = new Dictionary<string, string>(
                getFieldHlcs(merged) ?? new Dictionary<string, string>(), StringComparer.Ordinal);
            var changedFromLocal = false;

            foreach (var field in fields)
            {
                var lf = GetFieldHlc(getHlc(l), getFieldHlcs(l), field);
                var rf = GetFieldHlc(getHlc(r), getFieldHlcs(r), field);

                if (fieldEquals(l, r, field))
                {
                    var maxF = HlcClock.Max(lf, rf);
                    if (!string.IsNullOrEmpty(maxF))
                        mergedFieldHlcs[field] = maxF;
                    continue;
                }

                if (HlcClock.Compare(rf, lf) > 0)
                {
                    copyField(r, merged, field);
                    if (!string.IsNullOrEmpty(rf))
                        mergedFieldHlcs[field] = rf;
                    changedFromLocal = true;
                }
                else
                {
                    if (!string.IsNullOrEmpty(lf))
                        mergedFieldHlcs[field] = lf;
                }
            }

            var maxHlc = MaxEntityHlc(HlcClock.Max(getHlc(l), getHlc(r)), mergedFieldHlcs);
            setHlc(merged, maxHlc, mergedFieldHlcs);
            result.Add(merged);
            if (changedFromLocal) updatedCount++;
        }

        foreach (var r in rList)
        {
            var id = getId(r);
            if (string.IsNullOrWhiteSpace(id) || seenIds.Contains(id)) continue;
            seenIds.Add(id);
            result.Add(clone(r));
            updatedCount++;
        }

        return result;
    }

    private static T ResolveTombstone<T>(
        T local,
        T remote,
        bool localDel,
        bool remoteDel,
        string localHlc,
        string remoteHlc,
        out bool remoteWon)
    {
        var cmp = HlcClock.Compare(remoteHlc, localHlc);

        if (localDel && remoteDel)
        {
            remoteWon = cmp > 0;
            return cmp >= 0 ? remote : local;
        }

        if (remoteDel)
        {
            // 删除端 HLC 大于等于本地修改时删除生效；若本地修改严格更新则保留本地
            remoteWon = cmp >= 0;
            return remoteWon ? remote : local;
        }

        // localDel && !remoteDel: 仅当远端非删除端严格更新时才恢复
        remoteWon = cmp > 0;
        return remoteWon ? remote : local;
    }

    private static Dictionary<string, T> IndexById<T>(List<T> items, Func<T, string> getId)
    {
        var map = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var id = getId(item);
            if (!string.IsNullOrWhiteSpace(id))
                map[id] = item;
        }
        return map;
    }

    private static string GetFieldHlc(string entityHlc, Dictionary<string, string>? fieldHlcs, string field)
    {
        if (fieldHlcs is not null && fieldHlcs.TryGetValue(field, out var fh) && !string.IsNullOrEmpty(fh))
            return fh;
        return entityHlc ?? "";
    }

    private static string MaxEntityHlc(string? baseHlc, Dictionary<string, string>? fieldHlcs)
    {
        var max = baseHlc ?? "";
        if (fieldHlcs is null) return max;
        foreach (var v in fieldHlcs.Values)
            max = HlcClock.Max(max, v);
        return max;
    }

    private static void CopyScheduleField(ScheduleDto src, ScheduleDto dst, string field)
    {
        switch (field)
        {
            case "title": dst.Title = src.Title; break;
            case "note": dst.Note = src.Note; break;
            case "due": dst.Due = src.Due; break;
            case "time": dst.Start = src.Start; dst.End = src.End; break;
            case "repeat": dst.Repeat = src.Repeat; break;
            case "remind": dst.Remind = src.Remind; break;
            case "done": dst.Done = src.Done; break;
            case "failed": dst.Failed = src.Failed; break;
            case "flags": dst.Urgent = src.Urgent; dst.Important = src.Important; break;
            case "goals":
                dst.GoalId = src.GoalId;
                dst.GoalRefs = (src.GoalRefs ?? new()).Select(r => new GoalRefDto { GoalId = r.GoalId, NodeId = r.NodeId }).ToList();
                break;
            case "tags":
                dst.TagIds = (src.TagIds ?? new()).ToList();
                break;
            case "persons":
                dst.PersonIds = (src.PersonIds ?? new()).ToList();
                break;
            case "locations":
                dst.LocationIds = (src.LocationIds ?? new()).ToList();
                break;
            case "order": dst.Order = src.Order; break;
        }
    }

    private static void CopyGoalField(GoalDto src, GoalDto dst, string field)
    {
        switch (field)
        {
            case "title": dst.Title = src.Title; break;
            case "color": dst.Color = src.Color; break;
            case "isCompleted": dst.IsCompleted = src.IsCompleted; break;
            case "due": dst.Due = src.Due; break;
            case "tree":
                dst.RootX = src.RootX;
                dst.RootY = src.RootY;
                dst.Nodes = (src.Nodes ?? new()).Select(n => new GoalNodeDto
                {
                    Id = n.Id, Title = n.Title, IsCompleted = n.IsCompleted, Due = n.Due, X = n.X, Y = n.Y
                }).ToList();
                dst.Edges = (src.Edges ?? new()).Select(e => new GoalEdgeDto
                {
                    FromId = e.FromId, ToId = e.ToId, Kind = e.Kind, Label = e.Label, FromSide = e.FromSide, ToSide = e.ToSide
                }).ToList();
                break;
        }
    }

    private static void SetGoalHlc(GoalDto g, string hlc, Dictionary<string, string> fieldHlcs)
    {
        g.Hlc = hlc;
        g.FieldHlcs = fieldHlcs;
    }

    private static void CopyTagField(TagDto src, TagDto dst, string field)
    {
        switch (field)
        {
            case "name": dst.Name = src.Name; break;
            case "color": dst.Color = src.Color; break;
        }
    }

    private static void SetTagHlc(TagDto t, string hlc, Dictionary<string, string> fieldHlcs)
    {
        t.Hlc = hlc;
        t.FieldHlcs = fieldHlcs;
    }

    private static void CopyPersonField(PersonDto src, PersonDto dst, string field)
    {
        switch (field)
        {
            case "name": dst.Name = src.Name; break;
        }
    }

    private static void SetPersonHlc(PersonDto p, string hlc, Dictionary<string, string> fieldHlcs)
    {
        p.Hlc = hlc;
        p.FieldHlcs = fieldHlcs;
    }

    private static void CopyLocationField(LocationDto src, LocationDto dst, string field)
    {
        switch (field)
        {
            case "name": dst.Name = src.Name; break;
        }
    }

    private static void SetLocationHlc(LocationDto l, string hlc, Dictionary<string, string> fieldHlcs)
    {
        l.Hlc = hlc;
        l.FieldHlcs = fieldHlcs;
    }

    private static void CopyPresetField(PresetDto src, PresetDto dst, string field)
    {
        switch (field)
        {
            case "title": dst.Title = src.Title; break;
            case "duration": dst.DurationMinutes = src.DurationMinutes; break;
            case "remind": dst.Remind = src.Remind; break;
            case "note": dst.Note = src.Note; break;
            case "flags": dst.Urgent = src.Urgent; dst.Important = src.Important; break;
            case "goals":
                dst.GoalId = src.GoalId;
                dst.GoalRefs = (src.GoalRefs ?? new()).Select(r => new GoalRefDto { GoalId = r.GoalId, NodeId = r.NodeId }).ToList();
                break;
            case "tags":
                dst.TagIds = (src.TagIds ?? new()).ToList();
                break;
            case "persons":
                dst.PersonIds = (src.PersonIds ?? new()).ToList();
                break;
            case "locations":
                dst.LocationIds = (src.LocationIds ?? new()).ToList();
                break;
        }
    }

    private static void SetPresetHlc(PresetDto p, string hlc, Dictionary<string, string> fieldHlcs)
    {
        p.Hlc = hlc;
        p.FieldHlcs = fieldHlcs;
    }
}
