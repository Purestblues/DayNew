import { addDays, compareLocalDates, formatLocalDate, getDayOfWeekSun0 } from './dateUtils';
import { isDueOverdue, parseDue, type ParsedDue } from './deadlineRules';
import { isScheduleEnded, type ScheduleDto } from './types';

export type LaneKind = 'overdue' | 'today' | 'tomorrow' | 'thisWeek' | 'later';

export const LANE_ORDER: readonly LaneKind[] = ['overdue', 'today', 'tomorrow', 'thisWeek', 'later'];

export const LANE_LABELS: Record<LaneKind, string> = {
  overdue: '逾期',
  today: '今天',
  tomorrow: '明天',
  thisWeek: '本周',
  later: '之后',
};

/** Sunday of this week (if today is Sunday, returns next Sunday). */
export function endOfWeek(todayStr: string = formatLocalDate(new Date())): string {
  const dow = getDayOfWeekSun0(todayStr);
  const offset = (7 - dow) % 7;
  return addDays(todayStr, offset === 0 ? 7 : offset);
}

/** Next Monday (if today is Monday, returns next Monday +7). */
export function nextMonday(todayStr: string = formatLocalDate(new Date())): string {
  const dow = getDayOfWeekSun0(todayStr);
  const offset = (1 - dow + 7) % 7;
  return addDays(todayStr, offset === 0 ? 7 : offset);
}

export function laneFor(
  schedule: ScheduleDto,
  now: Date = new Date(),
  parsed: ParsedDue = parseDue(schedule.due),
): LaneKind | null {
  if (schedule.del) return null;
  const dueDate = parsed.date;
  if (!dueDate) return null;
  const todayStr = formatLocalDate(now);
  const cmp = compareLocalDates(dueDate, todayStr);

  if (cmp < 0) {
    return isScheduleEnded(schedule) ? null : 'overdue';
  }
  if (cmp === 0) {
    if (!isScheduleEnded(schedule) && isDueOverdue(dueDate, parsed.dueTimeMinutes, now)) {
      return 'overdue';
    }
    return 'today';
  }
  if (dueDate === addDays(todayStr, 1)) return 'tomorrow';
  if (compareLocalDates(dueDate, endOfWeek(todayStr)) <= 0) return 'thisWeek';
  return 'later';
}

export function dueForLane(kind: LaneKind, todayStr: string = formatLocalDate(new Date())): string {
  switch (kind) {
    case 'overdue':
      return addDays(todayStr, -1);
    case 'today':
      return todayStr;
    case 'tomorrow':
      return addDays(todayStr, 1);
    case 'thisWeek':
      return endOfWeek(todayStr);
    case 'later':
      return nextMonday(todayStr);
  }
}
