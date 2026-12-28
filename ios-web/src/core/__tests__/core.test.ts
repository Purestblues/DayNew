import { readFileSync } from 'node:fs';
import path from 'node:path';
import { describe, expect, it } from 'vitest';
import { encodeBackupZipBytes, inspectBackupZipBytes } from '../backupCodec';
import { formatCompletionLines, mergeCompletionEntries, parseCompletionLines } from '../completionLog';
import { parseDue, isDueOverdue, tryParseClock } from '../deadlineRules';
import { splitFocusSpan } from '../focusRules';
import { HlcClock } from '../hlc';
import { laneFor } from '../laneRules';
import { formatRemindLabel, normalizeRemind, toggleRemindNode } from '../remindRules';
import { nextRepeatOccurrence } from '../repeatRules';
import { mergeStore } from '../syncMergeEngine';
import { computeResizedRange, computeTimelineOverlapLayout, findFreeStart } from '../timelineLayout';
import { buildDynamicIslandSnapshot, formatMinutesDeltaZh } from '../islandRules';
import { buildLiveActivityPayload } from '../../native/liveActivityBridge';
import type { FocusSession } from '../focusRules';
import type { GoalDto, ScheduleDto, StoreDto } from '../types';

const REPO_ROOT = path.resolve(import.meta.dirname, '..', '..', '..', '..');

interface GoldenVectors {
  hlcCompareCases: Array<{ name: string; a: string; b: string; expectedSign: number }>;
  mergeCases: Array<{
    name: string;
    lastSyncedRemoteHlc?: string | null;
    conflictId: string;
    conflictHlc: string;
    local: StoreDto;
    remote: StoreDto;
    expected: {
      updatedCount: number;
      conflictCopiesCount: number;
      maxRemoteHlc: string;
      presetsIsNull: boolean;
      goalTitle?: string;
      scheduleCount: number;
      scheduleTitle: string;
      scheduleRemind?: string;
      scheduleTagIds?: string[];
      schedulePersonIds?: string[];
      scheduleLocationIds?: string[];
      scheduleDel: boolean;
      conflictCopyTitle?: string;
      conflictCopyStart?: string;
      activeTagIds?: string[];
      deletedTagIds?: string[];
      activePersonIds?: string[];
      deletedPersonIds?: string[];
      activeLocationIds?: string[];
      deletedLocationIds?: string[];
      secondScheduleTagIds?: string[];
      secondSchedulePersonIds?: string[];
      secondScheduleLocationIds?: string[];
    };
  }>;
  completionLogCases?: Array<{
    name: string;
    current: Array<{ id: string; for: string | null; at: string; done: boolean }>;
    incoming: Array<{ id: string; for: string | null; at: string; done: boolean }>;
    expectedAdded: number;
    expectedCount: number;
  }>;
}

describe('Golden cross-platform sync vectors', () => {
  const vectorsPath = path.join(REPO_ROOT, 'tests', 'golden-sync-vectors.json');
  const vectors = JSON.parse(readFileSync(vectorsPath, 'utf-8')) as GoldenVectors;

  it('matches all HLC compare vectors', () => {
    for (const c of vectors.hlcCompareCases) {
      const cmp = Math.sign(HlcClock.compare(c.a, c.b));
      expect(cmp, `case ${c.name}`).toBe(Math.sign(c.expectedSign));
    }
  });

  it('matches all merge vectors and preserves presets null vs [] semantics', () => {
    for (const c of vectors.mergeCases) {
      const report = mergeStore(c.local, c.remote, {
        lastSyncedRemoteHlc: c.lastSyncedRemoteHlc ?? null,
        conflictIdGenerator: () => c.conflictId,
        conflictHlcGenerator: () => c.conflictHlc,
      });
      const dto = report.mergedDto;
      const exp = c.expected;
      expect(report.updatedCount, `${c.name} updatedCount`).toBe(exp.updatedCount);
      expect(report.conflictCopiesCount, `${c.name} conflictCopiesCount`).toBe(exp.conflictCopiesCount);
      expect(report.maxRemoteHlc, `${c.name} maxRemoteHlc`).toBe(exp.maxRemoteHlc);
      expect(dto.presets === null, `${c.name} presetsIsNull`).toBe(exp.presetsIsNull);
      if (exp.goalTitle !== undefined) {
        expect(dto.goals[0]?.title, `${c.name} goalTitle`).toBe(exp.goalTitle);
      }
      expect(dto.schedules.length, `${c.name} scheduleCount`).toBe(exp.scheduleCount);
      expect(dto.schedules[0]?.title, `${c.name} scheduleTitle`).toBe(exp.scheduleTitle);
      expect(dto.schedules[0]?.del, `${c.name} scheduleDel`).toBe(exp.scheduleDel);
      if (exp.scheduleRemind !== undefined) {
        expect(dto.schedules[0]?.remind, `${c.name} scheduleRemind`).toBe(exp.scheduleRemind);
      }
      if (exp.scheduleTagIds !== undefined) {
        expect(dto.schedules[0]?.tagIds, `${c.name} scheduleTagIds`).toEqual(exp.scheduleTagIds);
      }
      if (exp.schedulePersonIds !== undefined) {
        expect(dto.schedules[0]?.personIds, `${c.name} schedulePersonIds`).toEqual(exp.schedulePersonIds);
      }
      if (exp.scheduleLocationIds !== undefined) {
        expect(dto.schedules[0]?.locationIds, `${c.name} scheduleLocationIds`).toEqual(exp.scheduleLocationIds);
      }
      if (exp.conflictCopyTitle !== undefined) {
        const copy = dto.schedules[1];
        expect(copy?.title, `${c.name} conflictCopyTitle`).toBe(exp.conflictCopyTitle);
        if (exp.conflictCopyStart !== undefined) {
          expect(copy?.start, `${c.name} conflictCopyStart`).toBe(exp.conflictCopyStart);
        }
      }
      if (exp.activeTagIds !== undefined) {
        expect(dto.tags.filter((t) => !t.del).map((t) => t.id), `${c.name} activeTagIds`).toEqual(exp.activeTagIds);
      }
      if (exp.deletedTagIds !== undefined) {
        expect(dto.tags.filter((t) => t.del).map((t) => t.id), `${c.name} deletedTagIds`).toEqual(exp.deletedTagIds);
      }
      if (exp.activePersonIds !== undefined) {
        expect(dto.persons.filter((p) => !p.del).map((p) => p.id), `${c.name} activePersonIds`).toEqual(exp.activePersonIds);
      }
      if (exp.deletedPersonIds !== undefined) {
        expect(dto.persons.filter((p) => p.del).map((p) => p.id), `${c.name} deletedPersonIds`).toEqual(exp.deletedPersonIds);
      }
      if (exp.activeLocationIds !== undefined) {
        expect(dto.locations.filter((l) => !l.del).map((l) => l.id), `${c.name} activeLocationIds`).toEqual(exp.activeLocationIds);
      }
      if (exp.deletedLocationIds !== undefined) {
        expect(dto.locations.filter((l) => l.del).map((l) => l.id), `${c.name} deletedLocationIds`).toEqual(exp.deletedLocationIds);
      }
      if (exp.secondScheduleTagIds !== undefined) {
        expect(dto.schedules[1]?.tagIds, `${c.name} secondScheduleTagIds`).toEqual(exp.secondScheduleTagIds);
      }
      if (exp.secondSchedulePersonIds !== undefined) {
        expect(dto.schedules[1]?.personIds, `${c.name} secondSchedulePersonIds`).toEqual(exp.secondSchedulePersonIds);
      }
      if (exp.secondScheduleLocationIds !== undefined) {
        expect(dto.schedules[1]?.locationIds, `${c.name} secondScheduleLocationIds`).toEqual(exp.secondScheduleLocationIds);
      }
    }
  });

  it('merges completion logs deterministically', () => {
    const a = [{ id: 's1', for: '2026-12-24', at: '2026-12-24T09:00:00Z', done: true }];
    const b = [
      { id: 's1', for: '2026-12-24', at: '2026-12-24T09:00:00Z', done: true },
      { id: 's2', for: null, at: '2026-12-24T10:00:00Z', done: true },
    ];
    const merged = mergeCompletionEntries(a, b);
    expect(merged.addedCount).toBe(1);
    expect(merged.entries.length).toBe(2);
    const roundtrip = parseCompletionLines(formatCompletionLines(merged.entries));
    expect(roundtrip).toEqual(merged.entries);
  });
});

describe('Cross-platform v2 .daynew.zip fixtures', () => {
  it('reads Windows plain v2 fixture cleanly', async () => {
    const raw = new Uint8Array(readFileSync(path.join(REPO_ROOT, 'tests', 'fixtures', 'win-v2-plain.daynew.zip')));
    const res = await inspectBackupZipBytes('win-v2-plain.daynew.zip', raw);
    expect(res.kind).toBe('ready');
    if (res.kind !== 'ready') return;
    expect(res.manifest?.schemaVersion).toBe(2);
    expect(res.manifest?.encrypted).toBe(false);
    expect(res.cloudSync).toBeNull();
    expect(res.dto.schedules.length).toBeGreaterThanOrEqual(2);
    expect(res.dto.goals.some((g) => g.id === 'g_b2')).toBe(true);
    expect(res.dto.schedules.find((s) => s.id === 's_future')?.due).toBeNull();
  });

  it('decrypts Windows encrypted v2 fixture with password and rejects wrong password', async () => {
    const raw = new Uint8Array(readFileSync(path.join(REPO_ROOT, 'tests', 'fixtures', 'win-v2-encrypted.daynew.zip')));
    const promptRes = await inspectBackupZipBytes('win-v2-encrypted.daynew.zip', raw);
    expect(promptRes.kind).toBe('needs-password');

    await expect(inspectBackupZipBytes('win-v2-encrypted.daynew.zip', raw, 'wrong-password-1')).rejects.toThrow(/密码错误/);

    const okRes = await inspectBackupZipBytes('win-v2-encrypted.daynew.zip', raw, '日新Test#2026');
    expect(okRes.kind).toBe('ready');
    if (okRes.kind !== 'ready') return;
    expect(okRes.dto.goals.some((g) => g.id === 'g_b2')).toBe(true);
    expect(okRes.cloudSync?.webDavUser).toBe('fixture_user');
  });

  it('roundtrips encrypted export/import via Web Crypto', async () => {
    const dto: StoreDto = {
      version: 1,
      goals: [],
      tags: [],
      persons: [],
      locations: [],
      schedules: [],
      presets: [],
    };
    const zipBytes = await encodeBackupZipBytes(
      { dto, completions: [{ id: 's1', for: '2026-12-25', at: '2026-12-25T08:00:00Z', done: true }] },
      {
        includeCloudSync: true,
        password: 'MyStrongPassword#1',
        fixedIterations: 1000,
      },
    );
    const inspected = await inspectBackupZipBytes('test.daynew.zip', zipBytes, 'MyStrongPassword#1');
    expect(inspected.kind).toBe('ready');
    if (inspected.kind !== 'ready') return;
    expect(inspected.completions.length).toBe(1);
    expect(inspected.dto.presets).toEqual([]);
  });
});

describe('Core rules parity', () => {
  it('parses deadlines and checks overdue accurately', () => {
    expect(tryParseClock('18：30')).toBe('18:30');
    expect(tryParseClock('9')).toBe('09:00');
    const parsed = parseDue('2026-12-25 14:30');
    expect(parsed.date).toBe('2026-12-25');
    expect(parsed.dueTimeText).toBe('14:30');
    expect(isDueOverdue(parsed.date, parsed.dueTimeMinutes, new Date(2026, 11, 25, 14, 29))).toBe(false);
    expect(isDueOverdue(parsed.date, parsed.dueTimeMinutes, new Date(2026, 11, 25, 14, 30))).toBe(true);
  });

  it('computes lanes with undated always null', () => {
    const now = new Date(2026, 11, 25, 12, 0); // Fri 2026-12-25
    const base: ScheduleDto = {
      id: 's1',
      title: 't',
      note: '',
      due: null,
      start: null,
      end: null,
      repeat: '',
      remind: '',
      done: false,
      failed: false,
      urgent: false,
      important: false,
      goalId: null,
      goalRefs: [],
      tagIds: [],
      personIds: [],
      locationIds: [],
      order: 0,
      hlc: '',
      del: false,
      fieldHlcs: null,
    };
    expect(laneFor(base, now)).toBeNull();
    expect(laneFor({ ...base, due: '2026-12-24' }, now)).toBe('overdue');
    expect(laneFor({ ...base, due: '2026-12-24', done: true }, now)).toBeNull();
    expect(laneFor({ ...base, due: '2026-12-25' }, now)).toBe('today');
    expect(laneFor({ ...base, due: '2026-12-25 11:00' }, now)).toBe('overdue');
    expect(laneFor({ ...base, due: '2026-12-26' }, now)).toBe('tomorrow');
    expect(laneFor({ ...base, due: '2026-12-27' }, now)).toBe('thisWeek');
    expect(laneFor({ ...base, due: '2026-12-28' }, now)).toBe('later');
  });

  it('advances repeating tasks skipping past cycles', () => {
    expect(nextRepeatOccurrence('2026-12-20', '每天', '2026-12-25')).toBe('2026-12-26');
    expect(nextRepeatOccurrence('2026-01-31', '每月', '2026-01-31')).toBe('2026-02-28');
  });

  it('normalizes and formats remind nodes', () => {
    expect(normalizeRemind('end,pre5,start')).toBe('pre5,start,end');
    expect(toggleRemindNode('pre5,start', 'pre15')).toBe('pre15,pre5,start');
    expect(formatRemindLabel('pre1d,end', { isDateOnly: true })).toBe('提前1天 · 截止日09:00');
  });

  it('packs overlapping timeline blocks and finds free slots', () => {
    const slots = computeTimelineOverlapLayout([
      { id: 'a', startMinutes: 540, endMinutes: 660 },
      { id: 'b', startMinutes: 570, endMinutes: 630 },
      { id: 'c', startMinutes: 720, endMinutes: 780 },
    ]);
    expect(slots.find((s) => s.id === 'a')?.columnCount).toBe(2);
    expect(slots.find((s) => s.id === 'b')?.columnIndex).toBe(1);
    expect(slots.find((s) => s.id === 'c')?.columnCount).toBe(1);

    const free = findFreeStart([{ startMinutes: 540, endMinutes: 600 }], 540, 45, 15);
    expect(free).toEqual({ startMinutes: 495, endMinutes: 540 });
  });

  it('resizes timeline blocks bidirectionally from top or bottom edges', () => {
    // Top edge upward (earlier start)
    expect(computeResizedRange(600, 660, -45, 'start', 15)).toEqual({ startMinutes: 555, endMinutes: 660 });
    // Top edge downward (later start) & min 15m clamp
    expect(computeResizedRange(600, 660, 30, 'start', 15)).toEqual({ startMinutes: 630, endMinutes: 660 });
    expect(computeResizedRange(600, 660, 90, 'start', 15)).toEqual({ startMinutes: 645, endMinutes: 660 });
    // Top edge clamped at 00:00
    expect(computeResizedRange(30, 90, -100, 'start', 15)).toEqual({ startMinutes: 0, endMinutes: 90 });

    // Bottom edge downward (later end)
    expect(computeResizedRange(600, 660, 45, 'end', 15)).toEqual({ startMinutes: 600, endMinutes: 705 });
    // Bottom edge upward (earlier end) & min 15m clamp
    expect(computeResizedRange(600, 660, -30, 'end', 15)).toEqual({ startMinutes: 600, endMinutes: 630 });
    expect(computeResizedRange(600, 660, -90, 'end', 15)).toEqual({ startMinutes: 600, endMinutes: 615 });
    // Bottom edge clamped at 23:59
    expect(computeResizedRange(1380, 1410, 120, 'end', 15)).toEqual({ startMinutes: 1380, endMinutes: 1439 });
  });

  it('splits cross-midnight focus spans properly', () => {
    const start = new Date(2026, 11, 24, 23, 30, 0);
    const end = new Date(2026, 11, 25, 0, 45, 0);
    const segs = splitFocusSpan(start, end);
    expect(segs.length).toBe(2);
    expect(segs[0].startText).toBe('23:30');
    expect(segs[0].endText).toBe('23:59');
    expect(segs[1].startText).toBe('00:00');
    expect(segs[1].endText).toBe('00:45');
  });
});

describe('Dynamic Island snapshot rules', () => {
  const mkSchedule = (partial: Partial<ScheduleDto> & { id: string; title: string }): ScheduleDto => ({
    note: '',
    due: null,
    start: null,
    end: null,
    repeat: '',
    remind: '',
    done: false,
    failed: false,
    urgent: false,
    important: false,
    goalId: null,
    goalRefs: [],
    tagIds: [],
    personIds: [],
    locationIds: [],
    order: 0,
    hlc: '',
    del: false,
    fieldHlcs: null,
    ...partial,
  });

  const mkGoal = (partial: Partial<GoalDto> & { id: string; title: string }): GoalDto => ({
    color: '#527CE6',
    isCompleted: false,
    due: null,
    rootX: null,
    rootY: null,
    nodes: [],
    edges: [],
    hlc: '',
    del: false,
    fieldHlcs: null,
    ...partial,
  });

  const fakeSession: FocusSession = {
    id: 'foc_1',
    mode: 'task',
    taskId: 's1',
    taskTitle: '深度写作',
    scheduleTimeRange: '10:00–11:00',
    autoFollow: false,
    durationMs: 3600_000,
    running: true,
    startedEpochMs: 1000,
    accumulatedMs: 0,
    anchorEpochMs: 1000,
    intervalWorkMinutes: 45,
    intervalBreakMinutes: 15,
    intervalRound: 1,
    intervalPhase: 'focus',
    intervalSegments: [],
  };

  it('recommends focus channel when a focus session is active', () => {
    const snap = buildDynamicIslandSnapshot({
      schedules: [mkSchedule({ id: 's1', title: '深度写作', due: '2026-12-25', start: '10:00', end: '11:00' })],
      goals: [],
      focusSession: fakeSession,
      now: new Date(2026, 11, 25, 10, 30, 0),
    });
    expect(snap.recommendedChannel).toBe('focus');
  });

  it('detects active timed block with exact progress and remaining minutes', () => {
    const snap = buildDynamicIslandSnapshot({
      schedules: [
        mkSchedule({ id: 's1', title: '方案评审', due: '2026-12-25', start: '10:00', end: '11:00' }),
        mkSchedule({ id: 's2', title: '已删日程', due: '2026-12-25', start: '10:15', end: '10:45', del: true }),
      ],
      goals: [],
      focusSession: null,
      now: new Date(2026, 11, 25, 10, 30, 0),
    });
    expect(snap.recommendedChannel).toBe('timeline');
    expect(snap.currentBlock?.schedule.id).toBe('s1');
    expect(snap.currentBlock?.progress).toBeCloseTo(0.5, 4);
    expect(snap.currentBlock?.remainingMin).toBe(30);
    expect(snap.totalTimedCount).toBe(1);
  });

  it('picks upcoming timed block between sessions and formats delta cleanly', () => {
    const snap = buildDynamicIslandSnapshot({
      schedules: [mkSchedule({ id: 's3', title: '下午同步', due: '2026-12-25', start: '14:30', end: '15:45' })],
      goals: [],
      focusSession: null,
      now: new Date(2026, 11, 25, 13, 15, 0),
    });
    expect(snap.recommendedChannel).toBe('timeline');
    expect(snap.currentBlock).toBeNull();
    expect(snap.nextBlock?.schedule.id).toBe('s3');
    expect(snap.nextBlock?.minutesUntil).toBe(75);
    expect(formatMinutesDeltaZh(75)).toBe('1h15m');
    expect(formatMinutesDeltaZh(60)).toBe('1h');
    expect(formatMinutesDeltaZh(28)).toBe('28m');
  });

  it('falls back to goals channel when no timed blocks remain and ranks today-linked goals first', () => {
    const snap = buildDynamicIslandSnapshot({
      schedules: [
        mkSchedule({ id: 'ov', title: '逾期任务', due: '2026-12-24' }),
        mkSchedule({ id: 'done1', title: '已完成晨会', due: '2026-12-25', start: '09:00', end: '09:30', done: true }),
        mkSchedule({ id: 'todo1', title: '推进目标B任务', due: '2026-12-25', goalId: 'gB', urgent: true, important: true }),
      ],
      goals: [
        mkGoal({ id: 'gA', title: '远期目标A', due: '2026-12-26' }),
        mkGoal({ id: 'gB', title: '今日关联目标B', due: '2027-01-20' }),
        mkGoal({ id: 'gDone', title: '已完成目标', isCompleted: true }),
      ],
      focusSession: null,
      now: new Date(2026, 11, 25, 12, 0, 0),
    });
    expect(snap.recommendedChannel).toBe('goals');
    expect(snap.todayDone).toBe(1);
    expect(snap.todayTotal).toBe(2);
    expect(snap.todayPct).toBe(50);
    expect(snap.overdueCount).toBe(1);
    expect(snap.activeGoals.map((g) => g.goal.id)).toEqual(['gB', 'gA']);
    expect(snap.activeGoals[0].todayPendingCount).toBe(1);
  });
});

describe('Native ActivityKit Live Activity payload builder', () => {
  const mkSchedule = (partial: Partial<ScheduleDto> & { id: string; title: string }): ScheduleDto => ({
    note: '',
    due: null,
    start: null,
    end: null,
    repeat: '',
    remind: '',
    done: false,
    failed: false,
    urgent: false,
    important: false,
    goalId: null,
    goalRefs: [],
    tagIds: [],
    personIds: [],
    locationIds: [],
    order: 0,
    hlc: '',
    del: false,
    fieldHlcs: null,
    ...partial,
  });

  const mkGoal = (partial: Partial<GoalDto> & { id: string; title: string }): GoalDto => ({
    color: '#527CE6',
    isCompleted: false,
    due: null,
    rootX: null,
    rootY: null,
    nodes: [],
    edges: [],
    hlc: '',
    del: false,
    fieldHlcs: null,
    ...partial,
  });

  it('builds countdown payload for running timed focus session', () => {
    const now = new Date(2026, 11, 25, 10, 0, 0);
    const session: FocusSession = {
      id: 'foc_cd',
      mode: 'task',
      taskId: 's1',
      taskTitle: '核心方案撰写',
      scheduleTimeRange: '10:00–10:30',
      autoFollow: false,
      durationMs: 30 * 60_000,
      running: true,
      startedEpochMs: now.getTime() - 5 * 60_000,
      accumulatedMs: 0,
      anchorEpochMs: now.getTime() - 5 * 60_000,
      intervalWorkMinutes: 45,
      intervalBreakMinutes: 15,
      intervalRound: 1,
      intervalPhase: 'focus',
      intervalSegments: [],
    };
    const payload = buildLiveActivityPayload({
      schedules: [mkSchedule({ id: 's1', title: '核心方案撰写', due: '2026-12-25', start: '10:00', end: '10:30' })],
      goals: [],
      focusSession: session,
      now,
      todayStr: '2026-12-25',
    });
    expect(payload.mode).toBe('focus');
    expect(payload.timerCountsDown).toBe(true);
    expect(payload.timerRunning).toBe(true);
    expect(payload.timerEndEpochSec! - payload.timerStartEpochSec!).toBe(25 * 60);
    expect(payload.accentKey).toBe('blue');
  });

  it('builds stopwatch payload for free focus session', () => {
    const now = new Date(2026, 11, 25, 11, 0, 0);
    const session: FocusSession = {
      id: 'foc_free',
      mode: 'free',
      taskId: null,
      taskTitle: '自由专注',
      scheduleTimeRange: null,
      autoFollow: false,
      durationMs: null,
      running: true,
      startedEpochMs: now.getTime() - 120_000,
      accumulatedMs: 0,
      anchorEpochMs: now.getTime() - 120_000,
      intervalWorkMinutes: 45,
      intervalBreakMinutes: 15,
      intervalRound: 1,
      intervalPhase: 'focus',
      intervalSegments: [],
    };
    const payload = buildLiveActivityPayload({
      schedules: [],
      goals: [],
      focusSession: session,
      now,
      todayStr: '2026-12-25',
    });
    expect(payload.mode).toBe('focus');
    expect(payload.timerCountsDown).toBe(false);
    expect(payload.timerEndEpochSec).toBeNull();
    expect(payload.timerStartEpochSec).toBe(Math.floor((now.getTime() - 120_000) / 1000));
  });

  it('builds active timeline, upcoming timeline, and goals fallback payloads', () => {
    const active = buildLiveActivityPayload({
      schedules: [
        mkSchedule({ id: 'a', title: '评审会', due: '2026-12-25', start: '10:00', end: '11:00' }),
        mkSchedule({ id: 'b', title: '代码走查', due: '2026-12-25', start: '14:00', end: '15:00' }),
      ],
      goals: [mkGoal({ id: 'g1', title: '发布 iOS 版' })],
      focusSession: null,
      now: new Date(2026, 11, 25, 10, 30, 0),
      todayStr: '2026-12-25',
    });
    expect(active.mode).toBe('timeline');
    expect(active.timerRunning).toBe(true);
    expect(active.timerCountsDown).toBe(true);
    expect(active.compactBadge).toBe('余30m');
    expect(active.nextTimelineLabel).toBe('下段 14:00 代码走查');
    expect(active.topGoalTitle).toBe('发布 iOS 版');

    const upcoming = buildLiveActivityPayload({
      schedules: [mkSchedule({ id: 'b', title: '代码走查', due: '2026-12-25', start: '14:00', end: '15:00' })],
      goals: [],
      focusSession: null,
      now: new Date(2026, 11, 25, 12, 30, 0),
      todayStr: '2026-12-25',
    });
    expect(upcoming.mode).toBe('timeline');
    expect(upcoming.accentKey).toBe('teal');
    expect(upcoming.timerRunning).toBe(false);
    expect(upcoming.compactBadge).toBe('14:00');

    const fallback = buildLiveActivityPayload({
      schedules: [
        mkSchedule({ id: 'ov', title: '逾期任务', due: '2026-12-24' }),
        mkSchedule({ id: 'd1', title: '已完成', due: '2026-12-25', done: true }),
      ],
      goals: [mkGoal({ id: 'g1', title: '发布 iOS 版' })],
      focusSession: null,
      now: new Date(2026, 11, 25, 16, 0, 0),
      todayStr: '2026-12-25',
    });
    expect(fallback.mode).toBe('goals');
    expect(fallback.accentKey).toBe('red');
    expect(fallback.overdueCount).toBe(1);
    expect(fallback.compactBadge).toBe('1/1');
  });
});
