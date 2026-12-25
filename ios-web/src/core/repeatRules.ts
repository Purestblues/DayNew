import { addDays, addMonths, addWeeks, compareLocalDates, todayLocalDateStr } from './dateUtils';

export const REPEAT_DAILY = '每天';
export const REPEAT_WEEKLY = '每周';
export const REPEAT_MONTHLY = '每月';

export type RepeatRule = '' | typeof REPEAT_DAILY | typeof REPEAT_WEEKLY | typeof REPEAT_MONTHLY;

export function normalizeRepeat(value: string | null | undefined): RepeatRule {
  switch ((value ?? '').trim()) {
    case REPEAT_DAILY:
    case 'daily':
    case 'day':
      return REPEAT_DAILY;
    case REPEAT_WEEKLY:
    case 'weekly':
    case 'week':
      return REPEAT_WEEKLY;
    case REPEAT_MONTHLY:
    case 'monthly':
    case 'month':
      return REPEAT_MONTHLY;
    default:
      return '';
  }
}

export function hasRepeat(value: string | null | undefined): boolean {
  return normalizeRepeat(value) !== '';
}

function stepOnce(dateStr: string, rule: RepeatRule): string {
  switch (rule) {
    case REPEAT_DAILY:
      return addDays(dateStr, 1);
    case REPEAT_WEEKLY:
      return addWeeks(dateStr, 1);
    case REPEAT_MONTHLY:
      return addMonths(dateStr, 1);
    default:
      return dateStr;
  }
}

export function nextRepeatOccurrence(
  currentDueDate: string | null | undefined,
  repeat: string | null | undefined,
  todayOverride: string = todayLocalDateStr(),
): string | null {
  const rule = normalizeRepeat(repeat);
  if (!rule) return null;

  const baseDate = currentDueDate || todayOverride;
  let next = stepOnce(baseDate, rule);
  if (compareLocalDates(baseDate, todayOverride) < 0) {
    while (compareLocalDates(next, todayOverride) <= 0) {
      next = stepOnce(next, rule);
    }
  }
  return next;
}
