import { pad2 } from './dateUtils';
import type { WorkHourSegmentDto } from './types';

export interface WorkHourRange {
  startMinutes: number;
  endMinutes: number;
}

export function defaultWorkHourSegments(): WorkHourSegmentDto[] {
  return [
    { start: '08:00', end: '12:00' },
    { start: '14:00', end: '18:00' },
    { start: '20:00', end: '22:00' },
  ];
}

export function parseWorkHourMinutes(text: string | null | undefined, allow2400: boolean): number | null {
  if (!text || !text.trim()) return null;
  const normalized = text.trim().replace(/：/g, ':');
  const colon = normalized.indexOf(':');
  if (colon <= 0 || colon !== normalized.lastIndexOf(':') || colon >= normalized.length - 1) {
    return null;
  }
  const hStr = normalized.slice(0, colon).trim();
  const mStr = normalized.slice(colon + 1).trim();
  if (!/^\d+$/.test(hStr) || !/^\d+$/.test(mStr)) return null;
  const h = parseInt(hStr, 10);
  const m = parseInt(mStr, 10);
  if (m < 0 || m > 59) return null;
  if (h === 24 && m === 0 && allow2400) return 1440;
  if (h < 0 || h > 23) return null;
  return h * 60 + m;
}

export function formatWorkHourMinutes(minutes: number): string {
  const clamped = Math.max(0, Math.min(1440, Math.round(minutes)));
  return `${pad2(Math.floor(clamped / 60))}:${pad2(clamped % 60)}`;
}

export function parseWorkHourSegment(
  startText: string | null | undefined,
  endText: string | null | undefined,
): { ok: true; range: WorkHourRange } | { ok: false; error: string } {
  const startMinutes = parseWorkHourMinutes(startText, false);
  if (startMinutes === null) {
    return { ok: false, error: '开始时间格式应为 HH:mm（00:00–23:59）' };
  }
  const endMinutes = parseWorkHourMinutes(endText, true);
  if (endMinutes === null) {
    return { ok: false, error: '结束时间格式应为 HH:mm（00:00–24:00）' };
  }
  if (endMinutes <= startMinutes) {
    return { ok: false, error: '结束时间必须晚于开始时间（不支持跨零点）' };
  }
  return { ok: true, range: { startMinutes, endMinutes } };
}

export function toWorkHourMinuteRanges(segments: WorkHourSegmentDto[] | null | undefined): WorkHourRange[] {
  if (!segments || segments.length === 0) return [];
  const valid: WorkHourRange[] = [];
  for (const seg of segments) {
    const parsed = parseWorkHourSegment(seg.start, seg.end);
    if (parsed.ok) valid.push(parsed.range);
  }
  if (valid.length <= 1) return valid;
  valid.sort((a, b) => a.startMinutes - b.startMinutes || a.endMinutes - b.endMinutes);
  const merged: WorkHourRange[] = [valid[0]];
  for (let i = 1; i < valid.length; i++) {
    const cur = valid[i];
    const last = merged[merged.length - 1];
    if (cur.startMinutes <= last.endMinutes) {
      merged[merged.length - 1] = {
        startMinutes: last.startMinutes,
        endMinutes: Math.max(last.endMinutes, cur.endMinutes),
      };
    } else {
      merged.push(cur);
    }
  }
  return merged;
}

/** null = default 3 segments; [] = user explicitly cleared. */
export function normalizeWorkHourSegments(segments: WorkHourSegmentDto[] | null | undefined): WorkHourSegmentDto[] {
  if (segments === null || segments === undefined) return defaultWorkHourSegments();
  return toWorkHourMinuteRanges(segments).map((r) => ({
    start: formatWorkHourMinutes(r.startMinutes),
    end: formatWorkHourMinutes(r.endMinutes),
  }));
}
