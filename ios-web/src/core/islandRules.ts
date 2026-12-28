import { compareLocalDates, formatLocalDate } from './dateUtils';
import { formatClockMinutes, parseDue, tryParseClockMinutes } from './deadlineRules';
import type { FocusSession } from './focusRules';
import { laneFor } from './laneRules';
import { isScheduleEnded, type GoalDto, type ScheduleDto } from './types';

export type IslandChannel = 'focus' | 'timeline' | 'goals';

export interface IslandTimedItem {
  schedule: ScheduleDto;
  startMin: number;
  endMin: number;
  status: 'done' | 'past' | 'active' | 'upcoming';
  progress: number;
  remainingMin: number;
  minutesUntil: number;
}

export interface IslandGoalSummary {
  goal: GoalDto;
  pct: number;
  doneCount: number;
  totalCount: number;
  todayPendingCount: number;
  nearestDue: string | null;
}

export interface DynamicIslandSnapshot {
  recommendedChannel: IslandChannel;
  nowMin: number;
  nowClockText: string;
  timedBlocks: IslandTimedItem[];
  currentBlock: IslandTimedItem | null;
  nextBlock: IslandTimedItem | null;
  completedTimedCount: number;
  totalTimedCount: number;
  todayTotal: number;
  todayDone: number;
  todayPct: number;
  overdueCount: number;
  todayPendingTasks: ScheduleDto[];
  activeGoals: IslandGoalSummary[];
}

export function formatMinutesDeltaZh(minutes: number): string {
  const safe = Math.max(0, Math.round(minutes));
  if (safe < 60) return `${safe}m`;
  const h = Math.floor(safe / 60);
  const m = safe % 60;
  return m === 0 ? `${h}h` : `${h}h${m}m`;
}

export function buildDynamicIslandSnapshot(params: {
  schedules: ScheduleDto[];
  goals: GoalDto[];
  focusSession: FocusSession | null;
  now?: Date;
  todayStr?: string;
}): DynamicIslandSnapshot {
  const now = params.now ?? new Date();
  const todayStr = params.todayStr ?? formatLocalDate(now);
  const nowMin = now.getHours() * 60 + now.getMinutes();
  const nowClockText = formatClockMinutes(nowMin);

  const liveSchedules = params.schedules.filter((s) => !s.del);
  const liveGoals = params.goals.filter((g) => !g.del);

  let overdueCount = 0;
  const todaySchedules: ScheduleDto[] = [];

  for (const s of liveSchedules) {
    if (laneFor(s, now) === 'overdue') overdueCount++;
    if (parseDue(s.due).date === todayStr) todaySchedules.push(s);
  }

  const todayTotal = todaySchedules.length;
  const todayDone = todaySchedules.filter((s) => s.done).length;
  const todayPct = todayTotal === 0 ? 0 : Math.round((todayDone / todayTotal) * 100);

  // Build sorted today timed blocks
  const timedBlocks: IslandTimedItem[] = [];
  for (const s of todaySchedules) {
    const startMin = tryParseClockMinutes(s.start);
    const endMin = tryParseClockMinutes(s.end);
    if (startMin === null || endMin === null || endMin <= startMin) continue;

    const ended = isScheduleEnded(s);
    const duration = endMin - startMin;
    let status: IslandTimedItem['status'];
    let progress = 0;
    let remainingMin = 0;
    let minutesUntil = 0;

    if (ended) {
      status = 'done';
      progress = 1;
    } else if (nowMin >= startMin && nowMin < endMin) {
      status = 'active';
      progress = Math.max(0, Math.min(1, (nowMin - startMin) / duration));
      remainingMin = Math.max(1, endMin - nowMin);
    } else if (startMin > nowMin) {
      status = 'upcoming';
      minutesUntil = startMin - nowMin;
    } else {
      status = 'past';
      progress = 1;
    }

    timedBlocks.push({
      schedule: s,
      startMin,
      endMin,
      status,
      progress,
      remainingMin,
      minutesUntil,
    });
  }
  timedBlocks.sort((a, b) => a.startMin - b.startMin || a.endMin - b.endMin);

  const currentBlock = timedBlocks.find((b) => b.status === 'active') ?? null;
  const nextBlock = timedBlocks.find((b) => b.status === 'upcoming') ?? null;
  const completedTimedCount = timedBlocks.filter((b) => b.schedule.done).length;
  const totalTimedCount = timedBlocks.length;

  // Priority-sorted pending today tasks
  const todayPendingTasks = todaySchedules
    .filter((s) => !isScheduleEnded(s))
    .sort((a, b) => {
      const aScore = (a.urgent ? 2 : 0) + (a.important ? 1 : 0);
      const bScore = (b.urgent ? 2 : 0) + (b.important ? 1 : 0);
      if (aScore !== bScore) return bScore - aScore;
      const aStart = tryParseClockMinutes(a.start);
      const bStart = tryParseClockMinutes(b.start);
      if (aStart !== null && bStart !== null) return aStart - bStart;
      if (aStart !== null) return -1;
      if (bStart !== null) return 1;
      return (a.order ?? 0) - (b.order ?? 0);
    });

  // Active non-completed goals summary
  const activeGoals: IslandGoalSummary[] = liveGoals
    .filter((g) => !g.isCompleted)
    .map((goal) => {
      const linked = liveSchedules.filter(
        (s) => s.goalId === goal.id || s.goalRefs.some((r) => r.goalId === goal.id),
      );
      const doneTasks = linked.filter((s) => s.done).length;
      const doneNodes = goal.nodes.filter((n) => n.isCompleted).length;
      const totalCount = linked.length + goal.nodes.length;
      const doneCount = doneTasks + doneNodes;
      const pct = totalCount === 0 ? 0 : Math.round((doneCount / totalCount) * 100);
      const todayPendingCount = linked.filter(
        (s) => !isScheduleEnded(s) && parseDue(s.due).date === todayStr,
      ).length;

      // Nearest due date across goal and incomplete nodes
      const dueCandidates: string[] = [];
      const goalDue = parseDue(goal.due).date;
      if (goalDue) dueCandidates.push(goalDue);
      for (const n of goal.nodes) {
        if (n.isCompleted) continue;
        const nd = parseDue(n.due).date;
        if (nd) dueCandidates.push(nd);
      }
      dueCandidates.sort((a, b) => compareLocalDates(a, b));

      return {
        goal,
        pct,
        doneCount,
        totalCount,
        todayPendingCount,
        nearestDue: dueCandidates[0] ?? null,
      };
    })
    .sort((a, b) => {
      const aHasToday = a.todayPendingCount > 0 ? 1 : 0;
      const bHasToday = b.todayPendingCount > 0 ? 1 : 0;
      if (aHasToday !== bHasToday) return bHasToday - aHasToday;
      if (a.nearestDue && b.nearestDue) {
        const cmp = compareLocalDates(a.nearestDue, b.nearestDue);
        if (cmp !== 0) return cmp;
      } else if (a.nearestDue) {
        return -1;
      } else if (b.nearestDue) {
        return 1;
      }
      return b.pct - a.pct;
    });

  const recommendedChannel: IslandChannel = params.focusSession
    ? 'focus'
    : currentBlock || nextBlock
      ? 'timeline'
      : 'goals';

  return {
    recommendedChannel,
    nowMin,
    nowClockText,
    timedBlocks,
    currentBlock,
    nextBlock,
    completedTimedCount,
    totalTimedCount,
    todayTotal,
    todayDone,
    todayPct,
    overdueCount,
    todayPendingTasks,
    activeGoals,
  };
}
