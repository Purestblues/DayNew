import { formatClockMinutes, parseDue, tryParseClockMinutes } from './deadlineRules';
import type { ScheduleDto } from './types';

export interface TimelineBlockInput {
  id: string;
  startMinutes: number;
  endMinutes: number;
}

export interface TimelineBlockSlot {
  id: string;
  startMinutes: number;
  endMinutes: number;
  columnIndex: number;
  columnCount: number;
}

/**
 * Single-day overlap clustering and greedy column packing, aligned with Windows LayoutOverlaps & Android TimelineLayout.kt.
 */
export function computeTimelineOverlapLayout(blocks: TimelineBlockInput[]): TimelineBlockSlot[] {
  if (blocks.length === 0) return [];

  const normalized = blocks
    .map((item) => {
      const start = Math.max(0, Math.min(24 * 60 - 1, Math.round(item.startMinutes)));
      const end = Math.min(24 * 60, Math.max(start + 15, Math.round(item.endMinutes)));
      return { id: item.id, startMinutes: start, endMinutes: end };
    })
    .sort((a, b) => a.startMinutes - b.startMinutes || b.endMinutes - a.endMinutes || (a.id < b.id ? -1 : a.id > b.id ? 1 : 0));

  const result: TimelineBlockSlot[] = [];
  let index = 0;

  while (index < normalized.length) {
    const cluster = [normalized[index]];
    let clusterMaxEnd = normalized[index].endMinutes;
    let cursor = index + 1;

    while (cursor < normalized.length && normalized[cursor].startMinutes < clusterMaxEnd) {
      cluster.push(normalized[cursor]);
      if (normalized[cursor].endMinutes > clusterMaxEnd) {
        clusterMaxEnd = normalized[cursor].endMinutes;
      }
      cursor++;
    }

    const colEnds: number[] = [];
    const assignedCols: number[] = new Array(cluster.length);

    for (let i = 0; i < cluster.length; i++) {
      const item = cluster[i];
      let placedCol = -1;
      for (let c = 0; c < colEnds.length; c++) {
        if (colEnds[c] <= item.startMinutes) {
          placedCol = c;
          colEnds[c] = item.endMinutes;
          break;
        }
      }
      if (placedCol < 0) {
        placedCol = colEnds.length;
        colEnds.push(item.endMinutes);
      }
      assignedCols[i] = placedCol;
    }

    const totalCols = Math.max(1, colEnds.length);
    for (let i = 0; i < cluster.length; i++) {
      const item = cluster[i];
      result.push({
        id: item.id,
        startMinutes: item.startMinutes,
        endMinutes: item.endMinutes,
        columnIndex: assignedCols[i],
        columnCount: totalCols,
      });
    }
    index = cursor;
  }

  return result;
}

export function getTimedBlocksForDate(
  schedules: ScheduleDto[],
  dateStr: string,
  excludeId?: string,
): TimelineBlockInput[] {
  const blocks: TimelineBlockInput[] = [];
  for (const s of schedules) {
    if (s.del || s.id === excludeId) continue;
    const dueDate = parseDue(s.due).date;
    if (dueDate !== dateStr) continue;
    const startMin = tryParseClockMinutes(s.start);
    const endMin = tryParseClockMinutes(s.end);
    if (startMin === null || endMin === null || endMin <= startMin) continue;
    blocks.push({ id: s.id, startMinutes: startMin, endMinutes: endMin });
  }
  return blocks;
}

export function hasTimeOverlap(
  schedules: ScheduleDto[],
  dateStr: string,
  startMinutes: number,
  endMinutes: number,
  excludeId?: string,
): boolean {
  const blocks = getTimedBlocksForDate(schedules, dateStr, excludeId);
  return blocks.some((b) => startMinutes < b.endMinutes && endMinutes > b.startMinutes);
}

/**
 * Finds the nearest non-overlapping slot starting from `preferredStartMinutes`,
 * searching forward first (then backward) in `stepMinutes` increments, clamping to 00:00..23:59.
 */
export function findFreeStart(
  existing: Array<{ startMinutes: number; endMinutes: number }>,
  preferredStartMinutes: number,
  durationMinutes: number,
  stepMinutes: number = 15,
): { startMinutes: number; endMinutes: number } {
  const dur = Math.max(15, Math.min(24 * 60 - 1, Math.round(durationMinutes)));
  const maxStart = Math.max(0, 24 * 60 - 1 - dur);
  const clampedPref = Math.max(0, Math.min(maxStart, Math.round(preferredStartMinutes / stepMinutes) * stepMinutes));

  const overlaps = (st: number) => {
    const en = st + dur;
    return existing.some((b) => st < b.endMinutes && en > b.startMinutes);
  };

  if (!overlaps(clampedPref)) {
    return { startMinutes: clampedPref, endMinutes: clampedPref + dur };
  }

  for (let delta = stepMinutes; delta <= 24 * 60; delta += stepMinutes) {
    const forward = clampedPref + delta;
    if (forward <= maxStart && !overlaps(forward)) {
      return { startMinutes: forward, endMinutes: forward + dur };
    }
    const backward = clampedPref - delta;
    if (backward >= 0 && !overlaps(backward)) {
      return { startMinutes: backward, endMinutes: backward + dur };
    }
  }

  return { startMinutes: clampedPref, endMinutes: Math.min(23 * 60 + 59, clampedPref + dur) };
}

export function formatSlotRange(startMinutes: number, endMinutes: number): string {
  return `${formatClockMinutes(startMinutes)}–${formatClockMinutes(endMinutes)}`;
}

/**
 * Computes a snapped [startMinutes, endMinutes] range when dragging either the
 * top ('start') or bottom ('end') edge of a timeline block.
 */
export function computeResizedRange(
  startMin0: number,
  endMin0: number,
  deltaMinutes: number,
  edge: 'start' | 'end',
  step: number = 15,
): { startMinutes: number; endMinutes: number } {
  const snap = (m: number) => Math.round(m / step) * step;
  if (edge === 'start') {
    const raw = snap(startMin0 + deltaMinutes);
    const clamped = Math.max(0, Math.min(endMin0 - step, raw));
    return { startMinutes: clamped, endMinutes: endMin0 };
  }
  const raw = snap(endMin0 + deltaMinutes);
  const clamped = Math.max(startMin0 + step, Math.min(24 * 60 - 1, raw));
  return { startMinutes: startMin0, endMinutes: clamped };
}
