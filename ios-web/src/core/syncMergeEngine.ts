import { HlcClock, generateId } from './hlc';
import type {
  GoalDto,
  GoalEdgeDto,
  GoalNodeDto,
  GoalRefDto,
  LocationDto,
  PersonDto,
  PresetDto,
  ScheduleDto,
  StoreDto,
  TagDto,
} from './types';

export const GOAL_FIELDS = ['title', 'color', 'isCompleted', 'due', 'tree'] as const;
export const TAG_FIELDS = ['name', 'color'] as const;
export const PERSON_FIELDS = ['name'] as const;
export const LOCATION_FIELDS = ['name'] as const;
export const SCHEDULE_FIELDS = [
  'title',
  'note',
  'due',
  'time',
  'repeat',
  'remind',
  'done',
  'failed',
  'flags',
  'goals',
  'tags',
  'persons',
  'locations',
  'order',
] as const;
export const PRESET_FIELDS = [
  'title',
  'duration',
  'remind',
  'note',
  'flags',
  'goals',
  'tags',
  'persons',
  'locations',
] as const;

const CORE_SCHEDULE_FIELDS = new Set(['title', 'note', 'due', 'time']);

export interface MergeReport {
  mergedDto: StoreDto;
  updatedCount: number;
  conflictCopiesCount: number;
  maxRemoteHlc: string;
}

export interface MergeOptions {
  lastSyncedRemoteHlc?: string | null;
  conflictIdGenerator?: () => string;
  conflictHlcGenerator?: () => string;
}

function getFieldHlc(entityHlc: string, fieldHlcs: Record<string, string> | null | undefined, field: string): string {
  const fh = fieldHlcs?.[field];
  return fh && fh.length > 0 ? fh : entityHlc;
}

function maxEntityHlc(baseHlc: string | null | undefined, fieldHlcs: Record<string, string> | null | undefined): string {
  let max = baseHlc ?? '';
  if (fieldHlcs) {
    for (const v of Object.values(fieldHlcs)) {
      if (v) max = HlcClock.max(max, v);
    }
  }
  return max;
}

function nullableDoubleEqual(a: number | null | undefined, b: number | null | undefined): boolean {
  const an = a === null || a === undefined;
  const bn = b === null || b === undefined;
  if (an && bn) return true;
  if (an || bn) return false;
  return Math.abs(a! - b!) < 0.01;
}

function stringListEqual(a: string[] | undefined, b: string[] | undefined): boolean {
  const la = a ?? [];
  const lb = b ?? [];
  if (la.length !== lb.length) return false;
  for (let i = 0; i < la.length; i++) if (la[i] !== lb[i]) return false;
  return true;
}

function goalRefsEqual(a: GoalRefDto[] | undefined, b: GoalRefDto[] | undefined): boolean {
  const la = a ?? [];
  const lb = b ?? [];
  if (la.length !== lb.length) return false;
  for (let i = 0; i < la.length; i++) {
    if (la[i].goalId !== lb[i].goalId || (la[i].nodeId ?? null) !== (lb[i].nodeId ?? null)) return false;
  }
  return true;
}

function goalNodesEqual(a: GoalNodeDto[] | undefined, b: GoalNodeDto[] | undefined): boolean {
  const la = a ?? [];
  const lb = b ?? [];
  if (la.length !== lb.length) return false;
  for (let i = 0; i < la.length; i++) {
    const na = la[i];
    const nb = lb[i];
    if (
      na.id !== nb.id ||
      na.title !== nb.title ||
      Boolean(na.isCompleted) !== Boolean(nb.isCompleted) ||
      (na.due ?? null) !== (nb.due ?? null) ||
      Math.abs((na.x ?? 0) - (nb.x ?? 0)) >= 0.01 ||
      Math.abs((na.y ?? 0) - (nb.y ?? 0)) >= 0.01
    ) {
      return false;
    }
  }
  return true;
}

function goalEdgesEqual(a: GoalEdgeDto[] | undefined, b: GoalEdgeDto[] | undefined): boolean {
  const la = a ?? [];
  const lb = b ?? [];
  if (la.length !== lb.length) return false;
  for (let i = 0; i < la.length; i++) {
    const ea = la[i];
    const eb = lb[i];
    if (
      ea.fromId !== eb.fromId ||
      ea.toId !== eb.toId ||
      ea.kind !== eb.kind ||
      (ea.label ?? null) !== (eb.label ?? null) ||
      (ea.fromSide ?? null) !== (eb.fromSide ?? null) ||
      (ea.toSide ?? null) !== (eb.toSide ?? null)
    ) {
      return false;
    }
  }
  return true;
}

function normalizeTagName(name: string | null | undefined): string {
  return (name ?? '').trim().replace(/^#+/, '').trim().toLowerCase();
}

function normalizePersonName(name: string | null | undefined): string {
  return (name ?? '').trim().replace(/^@+/, '').trim().toLowerCase();
}

function normalizeLocationName(name: string | null | undefined): string {
  return (name ?? '').trim().toLowerCase();
}

function remapIdList(ids: string[], remap: Map<string, string>): string[] | null {
  if (!ids || ids.length === 0) return null;
  if (!ids.some((id) => id && remap.has(id))) return null;
  const result: string[] = [];
  const seen = new Set<string>();
  for (const id of ids) {
    if (!id) continue;
    const target = remap.get(id) ?? id;
    if (!seen.has(target)) {
      seen.add(target);
      result.push(target);
    }
  }
  return result;
}

function resolveTombstone<T>(
  local: T,
  remote: T,
  localDel: boolean,
  remoteDel: boolean,
  localHlc: string,
  remoteHlc: string,
): { winner: T; remoteWon: boolean } {
  const cmp = HlcClock.compare(remoteHlc, localHlc);
  if (localDel && remoteDel) {
    const remoteWon = cmp > 0;
    return { winner: cmp >= 0 ? remote : local, remoteWon };
  }
  if (remoteDel) {
    const remoteWon = cmp >= 0;
    return { winner: remoteWon ? remote : local, remoteWon };
  }
  const remoteWon = cmp > 0;
  return { winner: remoteWon ? remote : local, remoteWon };
}

function indexById<T>(items: T[], getId: (item: T) => string): Map<string, T> {
  const map = new Map<string, T>();
  for (const item of items) {
    const id = getId(item);
    if (id && id.trim()) map.set(id, item);
  }
  return map;
}

function mergeCollection<T extends { id: string; del: boolean; hlc: string; fieldHlcs: Record<string, string> | null }>(
  localList: T[],
  remoteList: T[],
  fields: readonly string[],
  fieldEquals: (a: T, b: T, field: string) => boolean,
  copyField: (src: T, dst: T, field: string) => T,
  onUpdated: () => void,
): T[] {
  const remoteById = indexById(remoteList, (x) => x.id);
  const result: T[] = [];
  const seen = new Set<string>();

  for (const l of localList) {
    if (!l.id || !l.id.trim()) {
      result.push(l);
      continue;
    }
    if (seen.has(l.id)) continue;
    seen.add(l.id);

    const r = remoteById.get(l.id);
    if (!r) {
      result.push(l);
      continue;
    }

    if (l.del || r.del) {
      const tb = resolveTombstone(
        l,
        r,
        Boolean(l.del),
        Boolean(r.del),
        maxEntityHlc(l.hlc, l.fieldHlcs),
        maxEntityHlc(r.hlc, r.fieldHlcs),
      );
      result.push(tb.winner);
      if (tb.remoteWon) onUpdated();
      continue;
    }

    let merged: T = { ...l };
    const mergedFieldHlcs: Record<string, string> = { ...(l.fieldHlcs ?? {}) };
    let changedFromLocal = false;

    for (const field of fields) {
      const lf = getFieldHlc(l.hlc, l.fieldHlcs, field);
      const rf = getFieldHlc(r.hlc, r.fieldHlcs, field);

      if (fieldEquals(l, r, field)) {
        const maxF = HlcClock.max(lf, rf);
        if (maxF) mergedFieldHlcs[field] = maxF;
        continue;
      }

      if (HlcClock.compare(rf, lf) > 0) {
        merged = copyField(r, merged, field);
        if (rf) mergedFieldHlcs[field] = rf;
        changedFromLocal = true;
      } else {
        if (lf) mergedFieldHlcs[field] = lf;
      }
    }

    const maxHlc = maxEntityHlc(HlcClock.max(l.hlc, r.hlc), mergedFieldHlcs);
    merged = { ...merged, hlc: maxHlc, fieldHlcs: mergedFieldHlcs };
    result.push(merged);
    if (changedFromLocal) onUpdated();
  }

  for (const r of remoteList) {
    if (!r.id || !r.id.trim() || seen.has(r.id)) continue;
    seen.add(r.id);
    result.push(r);
    onUpdated();
  }

  return result;
}

function goalFieldEquals(a: GoalDto, b: GoalDto, field: string): boolean {
  switch (field) {
    case 'title':
      return a.title === b.title;
    case 'color':
      return a.color === b.color;
    case 'isCompleted':
      return Boolean(a.isCompleted) === Boolean(b.isCompleted);
    case 'due':
      return (a.due ?? null) === (b.due ?? null);
    case 'tree':
      return (
        nullableDoubleEqual(a.rootX, b.rootX) &&
        nullableDoubleEqual(a.rootY, b.rootY) &&
        goalNodesEqual(a.nodes, b.nodes) &&
        goalEdgesEqual(a.edges, b.edges)
      );
    default:
      return true;
  }
}

function copyGoalField(src: GoalDto, dst: GoalDto, field: string): GoalDto {
  switch (field) {
    case 'title':
      return { ...dst, title: src.title };
    case 'color':
      return { ...dst, color: src.color };
    case 'isCompleted':
      return { ...dst, isCompleted: Boolean(src.isCompleted) };
    case 'due':
      return { ...dst, due: src.due ?? null };
    case 'tree':
      return {
        ...dst,
        rootX: src.rootX ?? null,
        rootY: src.rootY ?? null,
        nodes: (src.nodes ?? []).map((n) => ({ ...n })),
        edges: (src.edges ?? []).map((e) => ({ ...e })),
      };
    default:
      return dst;
  }
}

function scheduleFieldEquals(a: ScheduleDto, b: ScheduleDto, field: string): boolean {
  switch (field) {
    case 'title':
      return a.title === b.title;
    case 'note':
      return a.note === b.note;
    case 'due':
      return (a.due ?? null) === (b.due ?? null);
    case 'time':
      return (a.start ?? null) === (b.start ?? null) && (a.end ?? null) === (b.end ?? null);
    case 'repeat':
      return (a.repeat ?? '') === (b.repeat ?? '');
    case 'remind':
      return (a.remind ?? '') === (b.remind ?? '');
    case 'done':
      return Boolean(a.done) === Boolean(b.done);
    case 'failed':
      return Boolean(a.failed) === Boolean(b.failed);
    case 'flags':
      return Boolean(a.urgent) === Boolean(b.urgent) && Boolean(a.important) === Boolean(b.important);
    case 'goals':
      return (a.goalId ?? null) === (b.goalId ?? null) && goalRefsEqual(a.goalRefs, b.goalRefs);
    case 'tags':
      return stringListEqual(a.tagIds, b.tagIds);
    case 'persons':
      return stringListEqual(a.personIds, b.personIds);
    case 'locations':
      return stringListEqual(a.locationIds, b.locationIds);
    case 'order':
      return (a.order ?? 0) === (b.order ?? 0);
    default:
      return true;
  }
}

function copyScheduleField(src: ScheduleDto, dst: ScheduleDto, field: string): ScheduleDto {
  switch (field) {
    case 'title':
      return { ...dst, title: src.title };
    case 'note':
      return { ...dst, note: src.note };
    case 'due':
      return { ...dst, due: src.due ?? null };
    case 'time':
      return { ...dst, start: src.start ?? null, end: src.end ?? null };
    case 'repeat':
      return { ...dst, repeat: src.repeat ?? '' };
    case 'remind':
      return { ...dst, remind: src.remind ?? '' };
    case 'done':
      return { ...dst, done: Boolean(src.done) };
    case 'failed':
      return { ...dst, failed: Boolean(src.failed) };
    case 'flags':
      return { ...dst, urgent: Boolean(src.urgent), important: Boolean(src.important) };
    case 'goals':
      return { ...dst, goalId: src.goalId ?? null, goalRefs: (src.goalRefs ?? []).map((g) => ({ ...g })) };
    case 'tags':
      return { ...dst, tagIds: [...(src.tagIds ?? [])] };
    case 'persons':
      return { ...dst, personIds: [...(src.personIds ?? [])] };
    case 'locations':
      return { ...dst, locationIds: [...(src.locationIds ?? [])] };
    case 'order':
      return { ...dst, order: src.order ?? 0 };
    default:
      return dst;
  }
}

function presetFieldEquals(a: PresetDto, b: PresetDto, field: string): boolean {
  switch (field) {
    case 'title':
      return a.title === b.title;
    case 'duration':
      return a.durationMinutes === b.durationMinutes;
    case 'remind':
      return (a.remind ?? null) === (b.remind ?? null);
    case 'note':
      return (a.note ?? '') === (b.note ?? '');
    case 'flags':
      return Boolean(a.urgent) === Boolean(b.urgent) && Boolean(a.important) === Boolean(b.important);
    case 'goals':
      return (a.goalId ?? null) === (b.goalId ?? null) && goalRefsEqual(a.goalRefs, b.goalRefs);
    case 'tags':
      return stringListEqual(a.tagIds, b.tagIds);
    case 'persons':
      return stringListEqual(a.personIds, b.personIds);
    case 'locations':
      return stringListEqual(a.locationIds, b.locationIds);
    default:
      return true;
  }
}

function copyPresetField(src: PresetDto, dst: PresetDto, field: string): PresetDto {
  switch (field) {
    case 'title':
      return { ...dst, title: src.title };
    case 'duration':
      return { ...dst, durationMinutes: src.durationMinutes };
    case 'remind':
      return { ...dst, remind: src.remind ?? null };
    case 'note':
      return { ...dst, note: src.note ?? '' };
    case 'flags':
      return { ...dst, urgent: Boolean(src.urgent), important: Boolean(src.important) };
    case 'goals':
      return { ...dst, goalId: src.goalId ?? null, goalRefs: (src.goalRefs ?? []).map((g) => ({ ...g })) };
    case 'tags':
      return { ...dst, tagIds: [...(src.tagIds ?? [])] };
    case 'persons':
      return { ...dst, personIds: [...(src.personIds ?? [])] };
    case 'locations':
      return { ...dst, locationIds: [...(src.locationIds ?? [])] };
    default:
      return dst;
  }
}

function deduplicateEntityList<T extends { id: string; del: boolean; hlc: string; fieldHlcs: Record<string, string> | null }>(
  items: T[],
  getNormalizedName: (item: T) => string,
  hlcGenerator: () => string,
): { items: T[]; remap: Map<string, string>; tombstones: number } {
  if (items.length < 2) return { items, remap: new Map(), tombstones: 0 };

  const groups = new Map<string, Array<{ idx: number; item: T }>>();
  for (let idx = 0; idx < items.length; idx++) {
    const item = items[idx];
    if (item.del || !item.id?.trim()) continue;
    const key = getNormalizedName(item);
    if (!key) continue;
    let group = groups.get(key);
    if (!group) {
      group = [];
      groups.set(key, group);
    }
    group.push({ idx, item });
  }

  const remap = new Map<string, string>();
  const replacements = new Map<number, T>();
  let tombstones = 0;

  for (const group of groups.values()) {
    if (group.length < 2) continue;
    const sorted = [...group].sort((a, b) => {
      const hlcCmp = HlcClock.compare(
        maxEntityHlc(a.item.hlc, a.item.fieldHlcs),
        maxEntityHlc(b.item.hlc, b.item.fieldHlcs),
      );
      if (hlcCmp !== 0) return hlcCmp;
      return a.item.id < b.item.id ? -1 : a.item.id > b.item.id ? 1 : 0;
    });
    const winnerId = sorted[0].item.id;
    for (let i = 1; i < sorted.length; i++) {
      const { idx, item } = sorted[i];
      remap.set(item.id, winnerId);
      const nextHlc = HlcClock.max(maxEntityHlc(item.hlc, item.fieldHlcs), hlcGenerator());
      replacements.set(idx, { ...item, del: true, hlc: nextHlc });
      tombstones++;
    }
  }

  if (replacements.size === 0) return { items, remap, tombstones: 0 };
  return {
    items: items.map((item, idx) => replacements.get(idx) ?? item),
    remap,
    tombstones,
  };
}

export function deduplicateStore(
  dto: StoreDto,
  hlcGenerator: () => string = () => new HlcClock().tick(),
): { dto: StoreDto; changes: number } {
  let changes = 0;

  const tagsRes = deduplicateEntityList<TagDto>(dto.tags, (t) => normalizeTagName(t.name), hlcGenerator);
  const personsRes = deduplicateEntityList<PersonDto>(dto.persons, (p) => normalizePersonName(p.name), hlcGenerator);
  const locsRes = deduplicateEntityList<LocationDto>(dto.locations, (l) => normalizeLocationName(l.name), hlcGenerator);
  changes += tagsRes.tombstones + personsRes.tombstones + locsRes.tombstones;

  if (tagsRes.remap.size === 0 && personsRes.remap.size === 0 && locsRes.remap.size === 0) {
    return { dto, changes };
  }

  const remapRefs = <T extends { del: boolean; hlc: string; fieldHlcs: Record<string, string> | null; tagIds: string[]; personIds: string[]; locationIds: string[] }>(item: T): T => {
    if (item.del) return item;
    let cur = item;
    let fieldMap: Record<string, string> | null = null;
    const ensureMap = () => {
      if (!fieldMap) fieldMap = { ...(cur.fieldHlcs ?? {}) };
      return fieldMap;
    };

    if (tagsRes.remap.size > 0) {
      const next = remapIdList(cur.tagIds ?? [], tagsRes.remap);
      if (next) {
        const fm = ensureMap();
        const maxF = HlcClock.max(getFieldHlc(cur.hlc, fm, 'tags'), hlcGenerator());
        fm.tags = maxF;
        cur = { ...cur, tagIds: next, hlc: HlcClock.max(cur.hlc, maxF), fieldHlcs: { ...fm } };
        changes++;
      }
    }
    if (personsRes.remap.size > 0) {
      const next = remapIdList(cur.personIds ?? [], personsRes.remap);
      if (next) {
        const fm = ensureMap();
        const maxF = HlcClock.max(getFieldHlc(cur.hlc, fm, 'persons'), hlcGenerator());
        fm.persons = maxF;
        cur = { ...cur, personIds: next, hlc: HlcClock.max(cur.hlc, maxF), fieldHlcs: { ...fm } };
        changes++;
      }
    }
    if (locsRes.remap.size > 0) {
      const next = remapIdList(cur.locationIds ?? [], locsRes.remap);
      if (next) {
        const fm = ensureMap();
        const maxF = HlcClock.max(getFieldHlc(cur.hlc, fm, 'locations'), hlcGenerator());
        fm.locations = maxF;
        cur = { ...cur, locationIds: next, hlc: HlcClock.max(cur.hlc, maxF), fieldHlcs: { ...fm } };
        changes++;
      }
    }
    return cur;
  };

  return {
    dto: {
      ...dto,
      tags: tagsRes.items,
      persons: personsRes.items,
      locations: locsRes.items,
      schedules: dto.schedules.map(remapRefs),
      presets: dto.presets === null ? null : dto.presets.map(remapRefs),
    },
    changes,
  };
}

export function mergeStore(local: StoreDto, remote: StoreDto, options: MergeOptions = {}): MergeReport {
  const lastSyncedRemoteHlc = options.lastSyncedRemoteHlc ?? null;
  const conflictIdGenerator = options.conflictIdGenerator ?? (() => generateId('c'));
  const conflictHlcGenerator = options.conflictHlcGenerator ?? (() => new HlcClock().tick());

  let updatedCount = 0;
  let conflictCopiesCount = 0;
  let maxRemoteHlc = '';

  const trackRemote = (hlc: string | null | undefined, fieldHlcs: Record<string, string> | null | undefined) => {
    if (hlc) maxRemoteHlc = HlcClock.max(maxRemoteHlc, hlc);
    if (fieldHlcs) {
      for (const v of Object.values(fieldHlcs)) {
        if (v) maxRemoteHlc = HlcClock.max(maxRemoteHlc, v);
      }
    }
  };

  remote.goals.forEach((x) => trackRemote(x.hlc, x.fieldHlcs));
  remote.tags.forEach((x) => trackRemote(x.hlc, x.fieldHlcs));
  remote.persons.forEach((x) => trackRemote(x.hlc, x.fieldHlcs));
  remote.locations.forEach((x) => trackRemote(x.hlc, x.fieldHlcs));
  remote.schedules.forEach((x) => trackRemote(x.hlc, x.fieldHlcs));
  remote.presets?.forEach((x) => trackRemote(x.hlc, x.fieldHlcs));

  const mergedGoals = mergeCollection<GoalDto>(
    local.goals,
    remote.goals,
    GOAL_FIELDS,
    goalFieldEquals,
    copyGoalField,
    () => {
      updatedCount++;
    },
  );

  const mergedTags = mergeCollection<TagDto>(
    local.tags,
    remote.tags,
    TAG_FIELDS,
    (a, b, f) => (f === 'name' ? a.name === b.name : f === 'color' ? a.color === b.color : true),
    (src, dst, f) => (f === 'name' ? { ...dst, name: src.name } : f === 'color' ? { ...dst, color: src.color } : dst),
    () => {
      updatedCount++;
    },
  );

  const mergedPersons = mergeCollection<PersonDto>(
    local.persons,
    remote.persons,
    PERSON_FIELDS,
    (a, b, f) => (f === 'name' ? a.name === b.name : true),
    (src, dst, f) => (f === 'name' ? { ...dst, name: src.name } : dst),
    () => {
      updatedCount++;
    },
  );

  const mergedLocations = mergeCollection<LocationDto>(
    local.locations,
    remote.locations,
    LOCATION_FIELDS,
    (a, b, f) => (f === 'name' ? a.name === b.name : true),
    (src, dst, f) => (f === 'name' ? { ...dst, name: src.name } : dst),
    () => {
      updatedCount++;
    },
  );

  // Merge schedules with conflict copy generation
  const remoteById = indexById(remote.schedules, (s) => s.id);
  const mergedSchedules: ScheduleDto[] = [];
  const conflicts: ScheduleDto[] = [];
  const seenIds = new Set<string>();

  for (const l of local.schedules) {
    if (!l.id || !l.id.trim()) {
      mergedSchedules.push(l);
      continue;
    }
    if (seenIds.has(l.id)) continue;
    seenIds.add(l.id);

    const r = remoteById.get(l.id);
    if (!r) {
      mergedSchedules.push(l);
      continue;
    }

    if (l.del || r.del) {
      const tb = resolveTombstone(
        l,
        r,
        Boolean(l.del),
        Boolean(r.del),
        maxEntityHlc(l.hlc, l.fieldHlcs),
        maxEntityHlc(r.hlc, r.fieldHlcs),
      );
      mergedSchedules.push(tb.winner);
      if (tb.remoteWon) updatedCount++;
      continue;
    }

    let merged: ScheduleDto = { ...l };
    const mergedFieldHlcs: Record<string, string> = { ...(l.fieldHlcs ?? {}) };
    let hasCoreConflict = false;
    let changedFromLocal = false;

    for (const field of SCHEDULE_FIELDS) {
      const lf = getFieldHlc(l.hlc, l.fieldHlcs, field);
      const rf = getFieldHlc(r.hlc, r.fieldHlcs, field);

      if (scheduleFieldEquals(l, r, field)) {
        const maxF = HlcClock.max(lf, rf);
        if (maxF) mergedFieldHlcs[field] = maxF;
        continue;
      }

      if (
        CORE_SCHEDULE_FIELDS.has(field) &&
        lastSyncedRemoteHlc &&
        HlcClock.compare(lf, lastSyncedRemoteHlc) > 0 &&
        HlcClock.compare(rf, lastSyncedRemoteHlc) > 0
      ) {
        hasCoreConflict = true;
      }

      if (HlcClock.compare(rf, lf) > 0) {
        merged = copyScheduleField(r, merged, field);
        if (rf) mergedFieldHlcs[field] = rf;
        changedFromLocal = true;
      } else {
        if (lf) mergedFieldHlcs[field] = lf;
      }
    }

    merged = {
      ...merged,
      hlc: maxEntityHlc(HlcClock.max(l.hlc, r.hlc), mergedFieldHlcs),
      fieldHlcs: mergedFieldHlcs,
    };
    if (merged.done && merged.failed) {
      const doneHlc = getFieldHlc(merged.hlc, mergedFieldHlcs, 'done');
      const failedHlc = getFieldHlc(merged.hlc, mergedFieldHlcs, 'failed');
      if (HlcClock.compare(failedHlc, doneHlc) > 0) {
        merged = { ...merged, done: false };
      } else {
        merged = { ...merged, failed: false };
      }
    }

    mergedSchedules.push(merged);
    if (changedFromLocal) updatedCount++;

    if (hasCoreConflict) {
      const lMax = maxEntityHlc(l.hlc, l.fieldHlcs);
      const rMax = maxEntityHlc(r.hlc, r.fieldHlcs);
      const loser = HlcClock.compare(rMax, lMax) > 0 ? l : r;
      const conflictTitle = loser.title.startsWith('[冲突]') ? loser.title : `[冲突] ${loser.title}`;

      const alreadyExists = [...mergedSchedules, ...conflicts].some(
        (ex) =>
          !ex.del &&
          ex.title === conflictTitle &&
          (ex.due ?? null) === (loser.due ?? null) &&
          (ex.start ?? null) === (loser.start ?? null) &&
          (ex.end ?? null) === (loser.end ?? null) &&
          (ex.note ?? '') === (loser.note ?? ''),
      );

      if (!alreadyExists) {
        const copyHlc = conflictHlcGenerator();
        const copyFieldHlcs: Record<string, string> = {};
        for (const f of SCHEDULE_FIELDS) copyFieldHlcs[f] = copyHlc;
        conflicts.push({
          ...loser,
          id: conflictIdGenerator(),
          title: conflictTitle,
          del: false,
          hlc: copyHlc,
          fieldHlcs: copyFieldHlcs,
        });
        conflictCopiesCount++;
        updatedCount++;
      }
    }
  }

  for (const r of remote.schedules) {
    if (!r.id || !r.id.trim() || seenIds.has(r.id)) continue;
    seenIds.add(r.id);
    mergedSchedules.push(r);
    updatedCount++;
  }
  mergedSchedules.push(...conflicts);

  const mergedPresets: PresetDto[] | null =
    local.presets === null && remote.presets === null
      ? null
      : mergeCollection<PresetDto>(
          local.presets ?? [],
          remote.presets ?? [],
          PRESET_FIELDS,
          presetFieldEquals,
          copyPresetField,
          () => {
            updatedCount++;
          },
        );

  const combined: StoreDto = {
    version: Math.max(local.version ?? 1, remote.version ?? 1),
    goals: mergedGoals,
    tags: mergedTags,
    persons: mergedPersons,
    locations: mergedLocations,
    schedules: mergedSchedules,
    presets: mergedPresets,
  };

  const deduped = deduplicateStore(combined, conflictHlcGenerator);
  updatedCount += deduped.changes;

  return {
    mergedDto: deduped.dto,
    updatedCount,
    conflictCopiesCount,
    maxRemoteHlc,
  };
}
