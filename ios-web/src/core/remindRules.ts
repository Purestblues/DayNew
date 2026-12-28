import { tryParseClockMinutes } from './deadlineRules';

export const REMIND_PRE7D = 'pre7d';
export const REMIND_PRE3D = 'pre3d';
export const REMIND_PRE1D = 'pre1d';
export const REMIND_PRE15 = 'pre15';
export const REMIND_PRE5 = 'pre5';
export const REMIND_START = 'start';
export const REMIND_END = 'end';
export const REMIND_NONE = 'none';
export const REMIND_DEFAULT = 'pre5,start';

export const ORDERED_REMIND_NODES = [
  REMIND_PRE7D,
  REMIND_PRE3D,
  REMIND_PRE1D,
  REMIND_PRE15,
  REMIND_PRE5,
  REMIND_START,
  REMIND_END,
] as const;

export const DATE_ONLY_REMIND_NODES = new Set<string>([
  REMIND_PRE7D,
  REMIND_PRE3D,
  REMIND_PRE1D,
  REMIND_END,
]);

function parseValidSet(raw: string): Set<string> {
  const set = new Set<string>();
  const valid = new Set<string>(ORDERED_REMIND_NODES);
  for (const token of raw.split(',')) {
    const lower = token.trim().toLowerCase();
    if (lower && valid.has(lower)) set.add(lower);
  }
  return set;
}

function joinOrdered(active: Set<string>): string {
  if (active.size === 0) return '';
  return ORDERED_REMIND_NODES.filter((n) => active.has(n)).join(',');
}

function isLegacyClock(text: string): boolean {
  if (text.includes(':')) return true;
  return tryParseClockMinutes(text) !== null;
}

export function normalizeRemind(raw: string | null | undefined, legacyFallback: string = REMIND_DEFAULT): string {
  if (!raw || !raw.trim()) return '';
  const trimmed = raw.trim();
  if (trimmed.toLowerCase() === REMIND_NONE) return '';
  const active = parseValidSet(trimmed);
  if (active.size > 0) return joinOrdered(active);
  if (isLegacyClock(trimmed)) {
    return !legacyFallback ? '' : joinOrdered(parseValidSet(legacyFallback));
  }
  return '';
}

export function hasRemindNode(remind: string | null | undefined, node: string): boolean {
  const normalized = normalizeRemind(remind);
  if (!normalized || !node.trim()) return false;
  const target = node.trim().toLowerCase();
  return normalized.split(',').includes(target);
}

export function toggleRemindNode(current: string | null | undefined, node: string): string {
  if (!node.trim()) return '';
  const target = node.trim().toLowerCase();
  if (target === REMIND_NONE) return '';
  const active = parseValidSet(normalizeRemind(current));
  if (!(ORDERED_REMIND_NODES as readonly string[]).includes(target)) {
    return joinOrdered(active);
  }
  if (active.has(target)) active.delete(target);
  else active.add(target);
  return joinOrdered(active);
}

export function formatRemindLabel(
  remind: string | null | undefined,
  opts?: { isDeadlineOnly?: boolean; isDateOnly?: boolean },
): string {
  const normalized = normalizeRemind(remind);
  if (!normalized) return '不提醒';
  const isDeadlineOnly = opts?.isDeadlineOnly ?? false;
  const isDateOnly = opts?.isDateOnly ?? false;

  const parts: string[] = [];
  for (const node of normalized.split(',')) {
    if (isDateOnly && !DATE_ONLY_REMIND_NODES.has(node)) continue;
    if (isDeadlineOnly && node === REMIND_START) continue;
    switch (node) {
      case REMIND_PRE7D:
        parts.push('提前1周');
        break;
      case REMIND_PRE3D:
        parts.push('提前3天');
        break;
      case REMIND_PRE1D:
        parts.push('提前1天');
        break;
      case REMIND_PRE15:
        parts.push('提前15分');
        break;
      case REMIND_PRE5:
        parts.push('提前5分');
        break;
      case REMIND_START:
        parts.push('开始时');
        break;
      case REMIND_END:
        parts.push(isDateOnly ? '截止日09:00' : isDeadlineOnly ? '截止时' : '结束时');
        break;
      default:
        parts.push(node);
    }
  }
  return parts.length === 0 ? '不提醒' : parts.join(' · ');
}
