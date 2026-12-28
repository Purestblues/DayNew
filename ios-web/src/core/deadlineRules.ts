import { compareLocalDates, currentMinutesOfDay, formatLocalDate, pad2, parseLocalDate } from './dateUtils';

export interface ParsedDue {
  date: string | null; // YYYY-MM-DD
  dueTimeMinutes: number | null; // 0..1439
  dueTimeText: string | null; // HH:mm
}

export function formatClockMinutes(totalMinutes: number): string {
  const clamped = Math.max(0, Math.min(23 * 60 + 59, Math.round(totalMinutes)));
  const h = Math.floor(clamped / 60);
  const m = clamped % 60;
  return `${pad2(h)}:${pad2(m)}`;
}

/**
 * Supports "9", "18", "9:30", "18:00" and full-width colon "18：30", range 00:00..23:59.
 */
export function tryParseClockMinutes(text: string | null | undefined): number | null {
  const trimmed = (text ?? '').trim().replace(/：/g, ':');
  if (!trimmed) return null;

  if (trimmed.includes(':')) {
    const parts = trimmed.split(':');
    if (parts.length !== 2) return null;
    if (!/^\d+$/.test(parts[0].trim()) || !/^\d+$/.test(parts[1].trim())) return null;
    const hour = parseInt(parts[0].trim(), 10);
    const minute = parseInt(parts[1].trim(), 10);
    if (hour < 0 || hour > 23 || minute < 0 || minute > 59) return null;
    return hour * 60 + minute;
  }

  if (!/^\d+$/.test(trimmed)) return null;
  const wholeHour = parseInt(trimmed, 10);
  if (wholeHour < 0 || wholeHour > 23) return null;
  return wholeHour * 60;
}

export function tryParseClock(text: string | null | undefined): string | null {
  const mins = tryParseClockMinutes(text);
  return mins === null ? null : formatClockMinutes(mins);
}

export function formatDue(date: string | null | undefined, dueTime?: string | number | null): string | null {
  if (!date || !parseLocalDate(date)) return null;
  const trimmedDate = date.trim();
  if (dueTime === null || dueTime === undefined || dueTime === '') return trimmedDate;
  if (typeof dueTime === 'number') {
    return `${trimmedDate} ${formatClockMinutes(dueTime)}`;
  }
  const normalizedClock = tryParseClock(dueTime);
  return normalizedClock ? `${trimmedDate} ${normalizedClock}` : trimmedDate;
}

export function parseDue(raw: string | null | undefined): ParsedDue {
  if (!raw || !raw.trim()) return { date: null, dueTimeMinutes: null, dueTimeText: null };

  const trimmed = raw.trim();
  let sepIdx = -1;
  for (let i = 0; i < trimmed.length; i++) {
    const ch = trimmed[i];
    if (ch === ' ' || ch === 'T') {
      sepIdx = i;
      break;
    }
  }

  if (sepIdx > 0) {
    const datePart = trimmed.slice(0, sepIdx).trim();
    const timePart = trimmed.slice(sepIdx + 1).trim();
    if (parseLocalDate(datePart)) {
      if (!timePart) {
        return { date: datePart, dueTimeMinutes: null, dueTimeText: null };
      }
      const mins = tryParseClockMinutes(timePart);
      if (mins !== null) {
        return { date: datePart, dueTimeMinutes: mins, dueTimeText: formatClockMinutes(mins) };
      }
      return { date: null, dueTimeMinutes: null, dueTimeText: null };
    }
  }

  if (parseLocalDate(trimmed)) {
    return { date: trimmed, dueTimeMinutes: null, dueTimeText: null };
  }

  return { date: null, dueTimeMinutes: null, dueTimeText: null };
}

export function isDueOverdue(
  dueDate: string | null,
  dueTimeMinutes: number | null,
  now: Date = new Date(),
): boolean {
  if (!dueDate) return false;
  const todayStr = formatLocalDate(now);
  const cmp = compareLocalDates(dueDate, todayStr);
  if (cmp < 0) return true;
  if (cmp === 0 && dueTimeMinutes !== null) {
    return currentMinutesOfDay(now) >= dueTimeMinutes;
  }
  return false;
}
