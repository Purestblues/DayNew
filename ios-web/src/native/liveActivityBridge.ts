import { Capacitor, registerPlugin } from '@capacitor/core';
import { formatLocalDate, parseLocalDate } from '../core/dateUtils';
import { formatClockMinutes } from '../core/deadlineRules';
import { formatFocusDisplay, type FocusSession } from '../core/focusRules';
import { buildDynamicIslandSnapshot, formatMinutesDeltaZh } from '../core/islandRules';
import type { GoalDto, ScheduleDto } from '../core/types';

export type LiveActivityAccent = 'blue' | 'teal' | 'green' | 'gold' | 'red';

export interface LiveActivityPayload {
  mode: 'focus' | 'timeline' | 'goals';
  title: string;
  subtitle: string;
  accentKey: LiveActivityAccent;
  timerStartEpochSec: number | null;
  timerEndEpochSec: number | null;
  timerCountsDown: boolean;
  timerRunning: boolean;
  progress: number;
  compactBadge: string;
  todayDone: number;
  todayTotal: number;
  overdueCount: number;
  nextTimelineLabel: string;
  topGoalTitle: string;
  topGoalPct: number;
}

interface DayNewIslandNativePlugin {
  isSupported(): Promise<{ supported: boolean; enabled: boolean }>;
  syncActivity(payload: LiveActivityPayload): Promise<{ active: boolean; id?: string }>;
  endActivity(): Promise<{ ended: boolean }>;
}

const DayNewIsland = registerPlugin<DayNewIslandNativePlugin>('DayNewIsland');

export function isNativeIosApp(): boolean {
  try {
    return Capacitor.isNativePlatform() && Capacitor.getPlatform() === 'ios';
  } catch {
    return false;
  }
}

function localDateTimeEpochSec(dateStr: string, minutesOfDay: number): number {
  const parts = parseLocalDate(dateStr);
  if (!parts) return Math.floor(Date.now() / 1000);
  const h = Math.floor(minutesOfDay / 60);
  const m = minutesOfDay % 60;
  return Math.floor(new Date(parts.year, parts.month - 1, parts.day, h, m, 0, 0).getTime() / 1000);
}

/**
 * Pure builder converting current DayNew runtime state into an ActivityKit-ready
 * Dynamic Island / Lock Screen Live Activity payload.
 */
export function buildLiveActivityPayload(params: {
  schedules: ScheduleDto[];
  goals: GoalDto[];
  focusSession: FocusSession | null;
  now?: Date;
  todayStr?: string;
}): LiveActivityPayload {
  const now = params.now ?? new Date();
  const todayStr = params.todayStr ?? formatLocalDate(now);
  const snap = buildDynamicIslandSnapshot({
    schedules: params.schedules,
    goals: params.goals,
    focusSession: params.focusSession,
    now,
    todayStr,
  });

  const topGoal = snap.activeGoals[0] ?? null;
  const topGoalTitle = topGoal?.goal.title ?? '';
  const topGoalPct = topGoal?.pct ?? snap.todayPct;

  let nextTimelineLabel = `今日时段 ${snap.completedTimedCount}/${snap.totalTimedCount}`;
  if (snap.currentBlock && snap.nextBlock) {
    nextTimelineLabel = `下段 ${formatClockMinutes(snap.nextBlock.startMin)} ${snap.nextBlock.schedule.title}`;
  } else if (snap.nextBlock) {
    nextTimelineLabel = `${formatClockMinutes(snap.nextBlock.startMin)} ${snap.nextBlock.schedule.title}`;
  } else if (snap.currentBlock) {
    nextTimelineLabel = `当前 ${formatClockMinutes(snap.currentBlock.startMin)}–${formatClockMinutes(snap.currentBlock.endMin)}`;
  }

  const shared = {
    todayDone: snap.todayDone,
    todayTotal: snap.todayTotal,
    overdueCount: snap.overdueCount,
    nextTimelineLabel,
    topGoalTitle,
    topGoalPct,
  };

  if (params.focusSession) {
    const fs = params.focusSession;
    const isBreak = fs.intervalPhase === 'break';
    const display = formatFocusDisplay(fs, now.getTime());
    const accentKey: LiveActivityAccent = isBreak
      ? 'green'
      : display.overtime
        ? 'gold'
        : 'blue';
    const title = isBreak ? '休息中' : fs.taskTitle || '自由专注';

    let subtitle = '任务倒计时专注';
    if (!fs.running) {
      subtitle = fs.scheduleTimeRange ? `已暂停 · ${fs.scheduleTimeRange}` : '已暂停';
    } else if (isBreak) {
      subtitle = `自动间歇 · 第 ${fs.intervalRound} 轮休息`;
    } else if (display.overtime) {
      subtitle = '已超时 · 正计时中';
    } else if (fs.mode === 'free') {
      subtitle = '自由专注 · 正计时中';
    } else if (fs.mode === 'interval') {
      subtitle = `自动间歇 · 第 ${fs.intervalRound} 轮专注`;
    } else if (fs.scheduleTimeRange) {
      subtitle = `跟随日程 · ${fs.scheduleTimeRange}`;
    }

    let timerStartEpochSec: number | null = null;
    let timerEndEpochSec: number | null = null;
    let timerCountsDown = false;

    if (fs.running) {
      const nowSec = Math.floor(now.getTime() / 1000);
      if (fs.durationMs && fs.durationMs > 0 && !display.overtime) {
        const remainingSec = Math.max(1, Math.ceil((fs.durationMs - display.elapsedMs) / 1000));
        timerStartEpochSec = nowSec;
        timerEndEpochSec = nowSec + remainingSec;
        timerCountsDown = true;
      } else {
        timerStartEpochSec = Math.floor((now.getTime() - display.elapsedMs) / 1000);
        timerEndEpochSec = null;
        timerCountsDown = false;
      }
    }

    return {
      mode: 'focus',
      title,
      subtitle,
      accentKey,
      timerStartEpochSec,
      timerEndEpochSec,
      timerCountsDown,
      timerRunning: fs.running,
      progress: fs.durationMs ? display.progress : 0.35,
      compactBadge: display.overtime ? `+${display.clockText}` : display.clockText,
      ...shared,
    };
  }

  if (snap.currentBlock) {
    const cb = snap.currentBlock;
    return {
      mode: 'timeline',
      title: cb.schedule.title,
      subtitle: `${formatClockMinutes(cb.startMin)}–${formatClockMinutes(cb.endMin)} · 进行中`,
      accentKey: 'blue',
      timerStartEpochSec: localDateTimeEpochSec(todayStr, cb.startMin),
      timerEndEpochSec: localDateTimeEpochSec(todayStr, cb.endMin),
      timerCountsDown: true,
      timerRunning: true,
      progress: cb.progress,
      compactBadge: `余${formatMinutesDeltaZh(cb.remainingMin)}`,
      ...shared,
    };
  }

  if (snap.nextBlock) {
    const nb = snap.nextBlock;
    return {
      mode: 'timeline',
      title: nb.schedule.title,
      subtitle: `${formatClockMinutes(nb.startMin)}–${formatClockMinutes(nb.endMin)} · ${formatMinutesDeltaZh(nb.minutesUntil)}后`,
      accentKey: 'teal',
      timerStartEpochSec: null,
      timerEndEpochSec: null,
      timerCountsDown: false,
      timerRunning: false,
      progress: snap.totalTimedCount > 0 ? snap.completedTimedCount / snap.totalTimedCount : 0,
      compactBadge: formatClockMinutes(nb.startMin),
      ...shared,
    };
  }

  const goalAccent: LiveActivityAccent =
    snap.overdueCount > 0 ? 'red' : snap.todayPct === 100 && snap.todayTotal > 0 ? 'green' : 'blue';

  return {
    mode: 'goals',
    title: topGoal ? topGoal.goal.title : '今日目标进度',
    subtitle:
      snap.overdueCount > 0
        ? `已完成 ${snap.todayDone}/${snap.todayTotal} · 逾期 ${snap.overdueCount} 项`
        : `今日完成 ${snap.todayDone}/${snap.todayTotal} 项`,
    accentKey: goalAccent,
    timerStartEpochSec: null,
    timerEndEpochSec: null,
    timerCountsDown: false,
    timerRunning: false,
    progress: snap.todayPct / 100,
    compactBadge: `${snap.todayDone}/${snap.todayTotal}`,
    ...shared,
  };
}

export async function syncNativeDynamicIsland(payload: LiveActivityPayload): Promise<void> {
  if (!isNativeIosApp()) return;
  try {
    await DayNewIsland.syncActivity(payload);
  } catch {
    // Safe fallback if Live Activities are disabled by user in iOS Settings
  }
}

export async function endNativeDynamicIsland(): Promise<void> {
  if (!isNativeIosApp()) return;
  try {
    await DayNewIsland.endActivity();
  } catch {
    // ignore cleanup failures
  }
}
