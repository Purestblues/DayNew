/**
 * Pure local calendar date helpers (YYYY-MM-DD).
 * NEVER uses `new Date('YYYY-MM-DD')` to prevent UTC offset drift across timezones.
 */

export interface LocalDateParts {
  year: number;
  month: number; // 1..12
  day: number; // 1..31
}

const ISO_DATE_RE = /^(\d{4})-(\d{2})-(\d{2})$/;
const WEEKDAYS_ZH = ['周日', '周一', '周二', '周三', '周四', '周五', '周六'];
const WEEKDAYS_SHORT_ZH = ['日', '一', '二', '三', '四', '五', '六'];

export function pad2(n: number): string {
  return String(Math.floor(Math.abs(n))).padStart(2, '0');
}

export function formatLocalDateParts(p: LocalDateParts): string {
  return `${String(p.year).padStart(4, '0')}-${pad2(p.month)}-${pad2(p.day)}`;
}

export function formatLocalDate(d: Date): string {
  return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}`;
}

export function todayLocalDateStr(now: Date = new Date()): string {
  return formatLocalDate(now);
}

export function parseLocalDate(str: string | null | undefined): LocalDateParts | null {
  if (!str) return null;
  const m = ISO_DATE_RE.exec(str.trim());
  if (!m) return null;
  const year = Number(m[1]);
  const month = Number(m[2]);
  const day = Number(m[3]);
  if (month < 1 || month > 12 || day < 1 || day > 31) return null;
  const check = new Date(year, month - 1, day);
  if (
    check.getFullYear() !== year ||
    check.getMonth() + 1 !== month ||
    check.getDate() !== day
  ) {
    return null;
  }
  return { year, month, day };
}

export function toNativeLocalDate(str: string): Date {
  const p = parseLocalDate(str);
  if (!p) throw new Error(`Invalid local date: ${str}`);
  return new Date(p.year, p.month - 1, p.day, 0, 0, 0, 0);
}

export function compareLocalDates(a: string, b: string): number {
  if (a === b) return 0;
  return a < b ? -1 : 1;
}

export function addDays(dateStr: string, days: number): string {
  const d = toNativeLocalDate(dateStr);
  d.setDate(d.getDate() + days);
  return formatLocalDate(d);
}

export function addWeeks(dateStr: string, weeks: number): string {
  return addDays(dateStr, weeks * 7);
}

/**
 * Calendar month addition clamping day to month end (matching java.time.LocalDate.plusMonths).
 */
export function addMonths(dateStr: string, months: number): string {
  const p = parseLocalDate(dateStr);
  if (!p) throw new Error(`Invalid local date: ${dateStr}`);
  const totalMonths = p.year * 12 + (p.month - 1) + months;
  const targetYear = Math.floor(totalMonths / 12);
  const targetMonth = (totalMonths % 12 + 12) % 12 + 1;
  const maxDay = new Date(targetYear, targetMonth, 0).getDate();
  const targetDay = Math.min(p.day, maxDay);
  return formatLocalDateParts({ year: targetYear, month: targetMonth, day: targetDay });
}

/** 0 = Sunday, 1 = Monday, ..., 6 = Saturday */
export function getDayOfWeekSun0(dateStr: string): number {
  return toNativeLocalDate(dateStr).getDay();
}

export function diffDays(fromDate: string, toDate: string): number {
  const a = parseLocalDate(fromDate);
  const b = parseLocalDate(toDate);
  if (!a || !b) return 0;
  const utcA = Date.UTC(a.year, a.month - 1, a.day);
  const utcB = Date.UTC(b.year, b.month - 1, b.day);
  return Math.round((utcB - utcA) / 86_400_000);
}

export function weekdayLabelZh(dateStr: string): string {
  return WEEKDAYS_ZH[getDayOfWeekSun0(dateStr)] ?? '';
}

export function weekdayShortZh(dateStr: string): string {
  return WEEKDAYS_SHORT_ZH[getDayOfWeekSun0(dateStr)] ?? '';
}

export function formatShortDateZh(dateStr: string, todayStr: string = todayLocalDateStr()): string {
  const diff = diffDays(todayStr, dateStr);
  if (diff === 0) return '今天';
  if (diff === 1) return '明天';
  if (diff === 2) return '后天';
  if (diff === -1) return '昨天';
  const p = parseLocalDate(dateStr);
  if (!p) return dateStr;
  const thisYear = parseLocalDate(todayStr)?.year ?? p.year;
  if (p.year === thisYear) {
    return `${p.month}月${p.day}日`;
  }
  return `${p.year}/${p.month}/${p.day}`;
}

export function formatHeaderDateZh(now: Date = new Date()): string {
  const month = now.getMonth() + 1;
  const day = now.getDate();
  const wk = WEEKDAYS_ZH[now.getDay()];
  return `${month}月${day}日 · ${wk}`;
}

export function formatDateWithWeekdayZh(dateStr: string, todayStr: string = todayLocalDateStr()): string {
  const p = parseLocalDate(dateStr);
  if (!p) return dateStr;
  const wk = weekdayLabelZh(dateStr);
  const diff = diffDays(todayStr, dateStr);
  if (diff === 0) return `今天 · ${p.month}月${p.day}日 ${wk}`;
  if (diff === 1) return `明天 · ${p.month}月${p.day}日 ${wk}`;
  if (diff === -1) return `昨天 · ${p.month}月${p.day}日 ${wk}`;
  return `${p.month}月${p.day}日 · ${wk}`;
}

export function currentMinutesOfDay(now: Date = new Date()): number {
  return now.getHours() * 60 + now.getMinutes();
}
