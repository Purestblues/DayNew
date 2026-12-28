import { addDays, formatLocalDate, pad2 } from './dateUtils';
import { formatClockMinutes, parseDue, tryParseClockMinutes } from './deadlineRules';
import { isScheduleEnded, type ScheduleDto } from './types';

export interface FocusDaySegment {
  date: string; // YYYY-MM-DD
  startMinutes: number; // 0..1438
  endMinutes: number; // 1..1439
  startText: string;
  endText: string;
  rangeLabel: string;
}

const MAX_SPLIT_DAYS = 7;
const MAX_MINUTE_OF_DAY = 24 * 60 - 1; // 1439 (23:59)

function ceilMinutesOfDate(d: Date): number {
  let mins = d.getHours() * 60 + d.getMinutes();
  if (d.getSeconds() > 0 || d.getMilliseconds() > 0) mins++;
  return mins;
}

function makeSegment(date: string, startMinutes: number, endMinutes: number): FocusDaySegment {
  const startText = formatClockMinutes(startMinutes);
  const endText = formatClockMinutes(endMinutes);
  const mm = date.slice(5, 7);
  const dd = date.slice(8, 10);
  return {
    date,
    startMinutes,
    endMinutes,
    startText,
    endText,
    rangeLabel: `${mm}-${dd} ${startText}–${endText}`,
  };
}

/**
 * Splits a focus span across local midnight boundaries into segments within 00:00..23:59.
 * Caps at 7 days max, strictly matching Android FocusSpanSplitter.kt.
 */
export function splitFocusSpan(startedAt: Date, rawEndedAt: Date): FocusDaySegment[] {
  const endedAt =
    rawEndedAt.getTime() <= startedAt.getTime()
      ? new Date(startedAt.getTime() + 60_000)
      : new Date(rawEndedAt.getTime());

  const startDate = formatLocalDate(startedAt);
  let endDate = formatLocalDate(endedAt);
  let clampedEnd = endedAt;

  const maxEndDate = addDays(startDate, MAX_SPLIT_DAYS - 1);
  if (endDate > maxEndDate) {
    endDate = maxEndDate;
    const [y, m, d] = maxEndDate.split('-').map(Number);
    clampedEnd = new Date(y, m - 1, d, 23, 59, 0, 0);
  }

  if (startDate === endDate) {
    const startMin = Math.max(0, Math.min(MAX_MINUTE_OF_DAY - 1, startedAt.getHours() * 60 + startedAt.getMinutes()));
    const endMin = Math.max(startMin + 1, Math.min(MAX_MINUTE_OF_DAY, ceilMinutesOfDate(clampedEnd)));
    return [makeSegment(startDate, startMin, endMin)];
  }

  const result: FocusDaySegment[] = [];
  const firstStart = Math.max(0, Math.min(MAX_MINUTE_OF_DAY - 1, startedAt.getHours() * 60 + startedAt.getMinutes()));
  result.push(makeSegment(startDate, firstStart, MAX_MINUTE_OF_DAY));

  let day = addDays(startDate, 1);
  while (day < endDate) {
    result.push(makeSegment(day, 0, MAX_MINUTE_OF_DAY));
    day = addDays(day, 1);
  }

  const lastEnd = ceilMinutesOfDate(clampedEnd);
  if (lastEnd > 0) {
    result.push(makeSegment(endDate, 0, Math.max(1, Math.min(MAX_MINUTE_OF_DAY, lastEnd))));
  }

  return result;
}

export type FocusMode = 'task' | 'free' | 'interval';
export type IntervalPhase = 'focus' | 'break';

export interface FocusIntervalSegment {
  phase: IntervalPhase;
  round: number;
  startedEpochMs: number;
  endedEpochMs: number;
  durationMs: number;
}

export interface FocusSession {
  id: string;
  mode: FocusMode;
  taskId: string | null;
  taskTitle: string;
  scheduleTimeRange: string | null;
  autoFollow: boolean;
  /** Target duration in ms (null = count up / stopwatch) */
  durationMs: number | null;
  running: boolean;
  startedEpochMs: number;
  /** Accumulated ms before the latest resume */
  accumulatedMs: number;
  /** Wall-clock timestamp when the current running stretch began */
  anchorEpochMs: number;
  /** Interval mode metadata */
  intervalWorkMinutes: number;
  intervalBreakMinutes: number;
  intervalRound: number;
  intervalPhase: IntervalPhase;
  intervalSegments: FocusIntervalSegment[];
}

export interface FocusIntervalSummary {
  workMinutes: number;
  breakMinutes: number;
  totalFocusMs: number;
  totalBreakMs: number;
  focusRoundsCompleted: number;
  startedEpochMs: number;
  endedEpochMs: number;
  segments: FocusIntervalSegment[];
}

export function computeElapsedMs(session: FocusSession, nowEpochMs: number = Date.now()): number {
  if (!session.running) return Math.max(0, session.accumulatedMs);
  return Math.max(0, session.accumulatedMs + Math.max(0, nowEpochMs - session.anchorEpochMs));
}

export function formatFocusClock(millis: number): string {
  const totalSec = Math.max(0, Math.floor(millis / 1000));
  const h = Math.floor(totalSec / 3600);
  const m = Math.floor((totalSec % 3600) / 60);
  const s = totalSec % 60;
  if (h > 0) return `${h}:${pad2(m)}:${pad2(s)}`;
  return `${pad2(m)}:${pad2(s)}`;
}

export function formatFocusDisplay(session: FocusSession, nowEpochMs: number = Date.now()): {
  elapsedMs: number;
  overtime: boolean;
  progress: number;
  clockText: string;
  overtimeText: string | null;
} {
  const elapsedMs = computeElapsedMs(session, nowEpochMs);
  const duration = session.durationMs;
  if (duration === null || duration <= 0) {
    return {
      elapsedMs,
      overtime: false,
      progress: 0,
      clockText: formatFocusClock(elapsedMs),
      overtimeText: null,
    };
  }
  const overtime = session.mode !== 'interval' && elapsedMs >= duration;
  const displayMs = overtime ? elapsedMs - duration : Math.max(0, duration - elapsedMs);
  const roundedMs = !overtime ? displayMs + 999 : displayMs;
  return {
    elapsedMs,
    overtime,
    progress: Math.max(0, Math.min(1, elapsedMs / duration)),
    clockText: formatFocusClock(roundedMs),
    overtimeText: overtime ? formatFocusClock(elapsedMs - duration) : null,
  };
}

export function findActiveTimedSchedule(schedules: ScheduleDto[], now: Date = new Date()): ScheduleDto | null {
  const todayStr = formatLocalDate(now);
  const nowMin = now.getHours() * 60 + now.getMinutes();
  for (const s of schedules) {
    if (s.del || isScheduleEnded(s)) continue;
    const dueDate = parseDue(s.due).date;
    if (dueDate !== todayStr) continue;
    const st = tryParseClockMinutes(s.start);
    const en = tryParseClockMinutes(s.end);
    if (st === null || en === null || en <= st) continue;
    if (nowMin >= st && nowMin < en) return s;
  }
  return null;
}
