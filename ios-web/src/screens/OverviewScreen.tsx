import { useMemo, useRef, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { ChevronDown, ChevronRight, Sparkles, Timer } from 'lucide-react';
import { formatHeaderDateZh } from '../core/dateUtils';
import { parseDue, tryParseClockMinutes } from '../core/deadlineRules';
import { dueForLane, LANE_LABELS, LANE_ORDER, laneFor, type LaneKind } from '../core/laneRules';
import { isScheduleEnded, type ScheduleDto } from '../core/types';
import { useAppStore, type EditorSeedDraft } from '../state/AppStoreContext';
import { hapticSnap, hapticTap } from '../utils/haptics';
import { GlassHeader } from '../components/ui/GlassHeader';
import { SwipeableTaskCard } from '../components/ui/SwipeableTaskCard';

interface OverviewScreenProps {
  onOpenSearch: () => void;
  onOpenSettings: () => void;
  onOpenEditor: (seed: EditorSeedDraft) => void;
  onStartFocusTask: (task: ScheduleDto) => void;
  onGoToGoal: (goalId: string) => void;
  onGoToFocus: () => void;
}

const LANE_COLORS: Record<LaneKind, string> = {
  overdue: 'var(--danger)',
  today: 'var(--accent)',
  tomorrow: 'var(--frost-teal)',
  thisWeek: 'var(--frost-purple)',
  later: 'var(--text-tertiary)',
};

function sortLaneTasks(tasks: ScheduleDto[]): { active: ScheduleDto[]; ended: ScheduleDto[] } {
  const active: ScheduleDto[] = [];
  const ended: ScheduleDto[] = [];
  for (const t of tasks) {
    if (isScheduleEnded(t)) ended.push(t);
    else active.push(t);
  }
  const sortFn = (a: ScheduleDto, b: ScheduleDto) => {
    const aStart = tryParseClockMinutes(a.start);
    const bStart = tryParseClockMinutes(b.start);
    if (aStart !== null && bStart !== null) return aStart - bStart;
    if (aStart !== null) return -1;
    if (bStart !== null) return 1;
    const ap = parseDue(a.due);
    const bp = parseDue(b.due);
    if (ap.dueTimeMinutes !== null && bp.dueTimeMinutes !== null) return ap.dueTimeMinutes - bp.dueTimeMinutes;
    return (a.order ?? 0) - (b.order ?? 0);
  };
  active.sort(sortFn);
  ended.sort(sortFn);
  return { active, ended };
}

export function OverviewScreen({
  onOpenSearch,
  onOpenSettings,
  onOpenEditor,
  onStartFocusTask,
  onGoToGoal,
  onGoToFocus,
}: OverviewScreenProps) {
  const {
    activeSchedules,
    activeGoals,
    activeTags,
    activePersons,
    activeLocations,
    todayStr,
    isDark,
    syncing,
    hasCloudConfig,
    focusSession,
    cycleThemeQuick,
    triggerSyncNow,
    toggleScheduleDone,
    toggleScheduleFailed,
    moveScheduleDue,
    reorderSchedules,
    deleteSchedule,
  } = useAppStore();

  const [scrollTop, setScrollTop] = useState(0);
  const [expandedId, setExpandedId] = useState<string | null>(null);
  const [selectedLaneFilter, setSelectedLaneFilter] = useState<LaneKind | 'all'>('all');
  const [showEndedLanes, setShowEndedLanes] = useState<Record<string, boolean>>({});
  const scrollRef = useRef<HTMLDivElement | null>(null);

  // Touch/Pointer drag-to-lane & drag-to-reorder state
  const [draggingTask, setDraggingTask] = useState<ScheduleDto | null>(null);
  const [dragPos, setDragPos] = useState<{ x: number; y: number }>({ x: 0, y: 0 });
  const [hoverLane, setHoverLane] = useState<LaneKind | null>(null);
  const lanePillRefs = useRef<Record<LaneKind, HTMLButtonElement | null>>({
    overdue: null,
    today: null,
    tomorrow: null,
    thisWeek: null,
    later: null,
  });

  const tagMap = useMemo(() => new Map(activeTags.map((t) => [t.id, t])), [activeTags]);
  const personMap = useMemo(() => new Map(activePersons.map((p) => [p.id, p])), [activePersons]);
  const locationMap = useMemo(() => new Map(activeLocations.map((l) => [l.id, l])), [activeLocations]);
  const goalMap = useMemo(() => new Map(activeGoals.map((g) => [g.id, g])), [activeGoals]);

  const buckets = useMemo(() => {
    const now = new Date();
    const map: Record<LaneKind, ScheduleDto[]> = {
      overdue: [],
      today: [],
      tomorrow: [],
      thisWeek: [],
      later: [],
    };
    for (const s of activeSchedules) {
      const lane = laneFor(s, now);
      if (lane) map[lane].push(s);
    }
    return map;
  }, [activeSchedules, todayStr]);

  const todayStats = useMemo(() => {
    const todayAll = activeSchedules.filter((s) => parseDue(s.due).date === todayStr);
    const doneCount = todayAll.filter((s) => s.done).length;
    const total = todayAll.length;
    const pct = total === 0 ? 0 : Math.round((doneCount / total) * 100);
    const overdueCount = buckets.overdue.length;
    const activeTotal = LANE_ORDER.reduce(
      (sum, l) => sum + buckets[l].filter((s) => !isScheduleEnded(s)).length,
      0,
    );
    return { total, doneCount, pct, overdueCount, activeTotal };
  }, [activeSchedules, buckets, todayStr]);

  const goalStats = useMemo(() => {
    return activeGoals
      .filter((g) => !g.isCompleted)
      .slice(0, 4)
      .map((g) => {
        const linked = activeSchedules.filter((s) => s.goalId === g.id || s.goalRefs.some((r) => r.goalId === g.id));
        const doneTasks = linked.filter((s) => s.done).length;
        const doneNodes = g.nodes.filter((n) => n.isCompleted).length;
        const total = linked.length + g.nodes.length;
        const pct = total === 0 ? 0 : Math.round(((doneTasks + doneNodes) / total) * 100);
        return { goal: g, pct, done: doneTasks + doneNodes, total };
      });
  }, [activeGoals, activeSchedules]);

  const handleDragStart = (e: React.PointerEvent<HTMLElement>, schedule: ScheduleDto) => {
    e.preventDefault();
    e.stopPropagation();
    hapticSnap();
    setDraggingTask(schedule);
    setDragPos({ x: e.clientX, y: e.clientY });
    setHoverLane(null);

    const onMove = (ev: PointerEvent) => {
      setDragPos({ x: ev.clientX, y: ev.clientY });
      let hit: LaneKind | null = null;
      for (const lane of LANE_ORDER) {
        const el = lanePillRefs.current[lane];
        if (!el) continue;
        const rect = el.getBoundingClientRect();
        if (ev.clientX >= rect.left - 8 && ev.clientX <= rect.right + 8 && ev.clientY >= rect.top - 12 && ev.clientY <= rect.bottom + 14) {
          hit = lane;
          break;
        }
      }
      setHoverLane((prev) => {
        if (prev !== hit && hit) hapticSnap();
        return hit;
      });
    };

    const onUp = (ev: PointerEvent) => {
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('pointerup', onUp);
      window.removeEventListener('pointercancel', onUp);

      let hitLane: LaneKind | null = null;
      for (const lane of LANE_ORDER) {
        const el = lanePillRefs.current[lane];
        if (!el) continue;
        const rect = el.getBoundingClientRect();
        if (ev.clientX >= rect.left - 8 && ev.clientX <= rect.right + 8 && ev.clientY >= rect.top - 12 && ev.clientY <= rect.bottom + 14) {
          hitLane = lane;
          break;
        }
      }

      if (hitLane) {
        hapticSnap();
        const nextDue = dueForLane(hitLane, todayStr);
        moveScheduleDue(schedule.id, nextDue, true);
      } else {
        // Check reorder inside same lane by vertical pointer position
        const elUnder = document.elementFromPoint(ev.clientX, ev.clientY);
        const cardEl = elUnder?.closest?.('[data-schedule-id]') as HTMLElement | null;
        const targetId = cardEl?.dataset?.scheduleId;
        if (targetId && targetId !== schedule.id) {
          const currentLane = laneFor(schedule);
          if (currentLane) {
            const laneList = sortLaneTasks(buckets[currentLane]).active;
            const fromIdx = laneList.findIndex((x) => x.id === schedule.id);
            const toIdx = laneList.findIndex((x) => x.id === targetId);
            if (fromIdx >= 0 && toIdx >= 0) {
              const reordered = [...laneList];
              const [moved] = reordered.splice(fromIdx, 1);
              reordered.splice(toIdx, 0, moved);
              reorderSchedules(reordered.map((x) => x.id));
              hapticSnap();
            }
          }
        }
      }

      setDraggingTask(null);
      setHoverLane(null);
    };

    window.addEventListener('pointermove', onMove, { passive: true });
    window.addEventListener('pointerup', onUp);
    window.addEventListener('pointercancel', onUp);
  };

  const visibleLanes = useMemo(() => {
    if (selectedLaneFilter !== 'all') return [selectedLaneFilter];
    return LANE_ORDER.filter((lane) => lane !== 'overdue' || buckets.overdue.length > 0);
  }, [selectedLaneFilter, buckets.overdue.length]);

  const ringRadius = 29;
  const ringCirc = 2 * Math.PI * ringRadius;
  const ringOffset = ringCirc * (1 - todayStats.pct / 100);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div
        ref={scrollRef}
        className="scroll-pane"
        onScroll={(e) => setScrollTop(e.currentTarget.scrollTop)}
      >
        <GlassHeader
          title="概览"
          subtitle={formatHeaderDateZh()}
          scrollTop={scrollTop}
          isDark={isDark}
          syncing={syncing}
          hasCloudSync={hasCloudConfig}
          onSearch={onOpenSearch}
          onToggleTheme={cycleThemeQuick}
          onSync={() => void triggerSyncNow()}
          onSettings={onOpenSettings}
        />

        <div style={{ padding: '4px 16px var(--content-bottom-pad)' }}>
          {/* Hero Bento Summary Card */}
          <motion.section
            initial={{ opacity: 0, y: 10 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.3, ease: [0.22, 1, 0.36, 1] }}
            className="glass-surface"
            style={{
              borderRadius: 'var(--radius-lg)',
              padding: '16px 16px 14px',
              marginBottom: 14,
              position: 'relative',
              overflow: 'hidden',
            }}
          >
            {/* Subtle corner aurora glow */}
            <div
              style={{
                position: 'absolute',
                top: -36,
                right: -28,
                width: 140,
                height: 140,
                borderRadius: '50%',
                background: 'radial-gradient(circle, var(--accent-tint-strong) 0%, transparent 70%)',
                pointerEvents: 'none',
              }}
            />

            <div style={{ display: 'flex', alignItems: 'center', gap: 16, position: 'relative' }}>
              {/* Progress ring */}
              <div style={{ position: 'relative', width: 72, height: 72, flexShrink: 0 }}>
                <svg width={72} height={72} viewBox="0 0 72 72" style={{ transform: 'rotate(-90deg)' }}>
                  <circle cx={36} cy={36} r={ringRadius} fill="none" stroke="var(--border-subtle)" strokeWidth={6.5} />
                  <circle
                    cx={36}
                    cy={36}
                    r={ringRadius}
                    fill="none"
                    stroke="url(#todayGrad)"
                    strokeWidth={6.5}
                    strokeLinecap="round"
                    strokeDasharray={ringCirc}
                    strokeDashoffset={ringOffset}
                    style={{ transition: 'stroke-dashoffset 450ms cubic-bezier(0.22, 1, 0.36, 1)' }}
                  />
                  <defs>
                    <linearGradient id="todayGrad" x1="0%" y1="0%" x2="100%" y2="100%">
                      <stop offset="0%" stopColor="#527CE6" />
                      <stop offset="100%" stopColor="#88C0D0" />
                    </linearGradient>
                  </defs>
                </svg>
                <div
                  style={{
                    position: 'absolute',
                    inset: 0,
                    display: 'flex',
                    flexDirection: 'column',
                    alignItems: 'center',
                    justifyContent: 'center',
                  }}
                >
                  <span className="tnum" style={{ fontSize: 16.5, fontWeight: 730, letterSpacing: '-0.02em', lineHeight: 1 }}>
                    {todayStats.pct}%
                  </span>
                  <span className="tnum" style={{ fontSize: 10, color: 'var(--text-tertiary)', marginTop: 2 }}>
                    {todayStats.doneCount}/{todayStats.total}
                  </span>
                </div>
              </div>

              {/* Right metrics */}
              <div style={{ flex: '1 1 auto', minWidth: 0 }}>
                <div style={{ fontSize: 14, fontWeight: 660, color: 'var(--text-primary)', marginBottom: 8, display: 'flex', alignItems: 'center', gap: 6 }}>
                  今日节奏
                  {todayStats.total > 0 && todayStats.doneCount === todayStats.total && (
                    <span style={{ display: 'inline-flex', alignItems: 'center', gap: 3, fontSize: 11, color: 'var(--success)', background: 'var(--success-tint)', padding: '1px 7px', borderRadius: 99 }}>
                      <Sparkles size={10} /> 全部完成
                    </span>
                  )}
                </div>

                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 8 }}>
                  <div style={{ padding: '7px 8px', borderRadius: 11, background: 'var(--surface-3)', border: '1px solid var(--divider)' }}>
                    <div className="tnum" style={{ fontSize: 16, fontWeight: 720, color: 'var(--text-primary)', lineHeight: 1.1 }}>
                      {todayStats.activeTotal}
                    </div>
                    <div style={{ fontSize: 10.5, color: 'var(--text-tertiary)', marginTop: 2 }}>排期待办</div>
                  </div>
                  <button
                    onClick={() => {
                      hapticTap();
                      setSelectedLaneFilter(selectedLaneFilter === 'overdue' ? 'all' : 'overdue');
                    }}
                    style={{
                      padding: '7px 8px',
                      borderRadius: 11,
                      background: todayStats.overdueCount > 0 ? 'var(--danger-tint)' : 'var(--surface-3)',
                      border: `1px solid ${todayStats.overdueCount > 0 ? 'rgba(191,97,106,0.28)' : 'var(--divider)'}`,
                      textAlign: 'left',
                    }}
                  >
                    <div
                      className="tnum"
                      style={{
                        fontSize: 16,
                        fontWeight: 720,
                        color: todayStats.overdueCount > 0 ? 'var(--danger)' : 'var(--text-primary)',
                        lineHeight: 1.1,
                      }}
                    >
                      {todayStats.overdueCount}
                    </div>
                    <div style={{ fontSize: 10.5, color: todayStats.overdueCount > 0 ? 'var(--danger)' : 'var(--text-tertiary)', marginTop: 2 }}>
                      逾期
                    </div>
                  </button>
                  <button
                    onClick={() => {
                      hapticTap();
                      onGoToFocus();
                    }}
                    style={{
                      padding: '7px 8px',
                      borderRadius: 11,
                      background: focusSession ? 'var(--accent-tint)' : 'var(--surface-3)',
                      border: `1px solid ${focusSession ? 'rgba(82,124,230,0.32)' : 'var(--divider)'}`,
                      textAlign: 'left',
                    }}
                  >
                    <div style={{ fontSize: 12.5, fontWeight: 680, color: focusSession ? 'var(--accent)' : 'var(--text-primary)', display: 'flex', alignItems: 'center', gap: 3, height: 18 }}>
                      <Timer size={13} />
                      {focusSession ? '专注中' : '去专注'}
                    </div>
                    <div style={{ fontSize: 10.5, color: 'var(--text-tertiary)', marginTop: 2 }}>沉浸计时</div>
                  </button>
                </div>
              </div>
            </div>

            {/* Compact Goal progress strip */}
            {goalStats.length > 0 && (
              <div
                className="no-scrollbar"
                style={{
                  display: 'flex',
                  gap: 7,
                  overflowX: 'auto',
                  marginTop: 12,
                  paddingTop: 11,
                  borderTop: '1px solid var(--divider)',
                }}
              >
                {goalStats.map(({ goal, pct }) => (
                  <button
                    key={goal.id}
                    onClick={() => {
                      hapticTap();
                      onGoToGoal(goal.id);
                    }}
                    style={{
                      flex: '0 0 auto',
                      display: 'inline-flex',
                      alignItems: 'center',
                      gap: 7,
                      padding: '5px 10px 5px 8px',
                      borderRadius: 999,
                      background: 'var(--surface-3)',
                      border: '1px solid var(--divider)',
                      maxWidth: 168,
                    }}
                  >
                    <span
                      style={{
                        width: 7,
                        height: 7,
                        borderRadius: 999,
                        background: goal.color,
                        flexShrink: 0,
                      }}
                    />
                    <span style={{ fontSize: 11.5, fontWeight: 560, color: 'var(--text-primary)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                      {goal.title}
                    </span>
                    <span className="tnum" style={{ fontSize: 11, fontWeight: 640, color: goal.color, flexShrink: 0 }}>
                      {pct}%
                    </span>
                  </button>
                ))}
              </div>
            )}
          </motion.section>

          {/* Sticky Lane Drop-Target Pill Strip */}
          <div
            style={{
              position: 'sticky',
              top: 'calc(var(--header-sat, var(--sat)) + 50px)',
              zIndex: 20,
              margin: '0 -16px 12px',
              padding: '6px 16px',
            }}
          >
            <div
              className="glass-surface no-scrollbar"
              style={{
                display: 'flex',
                gap: 3,
                overflowX: 'auto',
                padding: 4,
                borderRadius: 9999,
                justifyContent: 'space-between',
              }}
            >
              <button
                onClick={() => {
                  hapticTap();
                  setSelectedLaneFilter('all');
                }}
                style={{
                  flex: '1 0 auto',
                  height: 31,
                  padding: '0 9px',
                  borderRadius: 999,
                  fontSize: 12,
                  fontWeight: selectedLaneFilter === 'all' ? 660 : 540,
                  background: selectedLaneFilter === 'all' ? 'var(--accent)' : 'transparent',
                  color: selectedLaneFilter === 'all' ? 'var(--on-accent)' : 'var(--text-secondary)',
                  transition: 'all 160ms ease',
                  whiteSpace: 'nowrap',
                }}
              >
                全部
              </button>
              {LANE_ORDER.map((lane) => {
                const count = buckets[lane].filter((s) => !isScheduleEnded(s)).length;
                const isSelected = selectedLaneFilter === lane;
                const isDropTarget = hoverLane === lane;
                const isDraggingAny = draggingTask !== null;
                return (
                  <button
                    key={lane}
                    ref={(el) => {
                      lanePillRefs.current[lane] = el;
                    }}
                    onClick={() => {
                      hapticTap();
                      setSelectedLaneFilter(isSelected ? 'all' : lane);
                    }}
                    style={{
                      flex: '1 0 auto',
                      height: 31,
                      padding: '0 8.5px',
                      borderRadius: 999,
                      display: 'inline-flex',
                      alignItems: 'center',
                      justifyContent: 'center',
                      gap: 3.5,
                      fontSize: 12,
                      fontWeight: isSelected || isDropTarget ? 660 : 540,
                      background: isDropTarget
                        ? 'var(--accent)'
                        : isSelected
                          ? 'var(--accent)'
                          : isDraggingAny
                            ? 'var(--accent-tint)'
                            : 'transparent',
                      color: isDropTarget || isSelected
                        ? 'var(--on-accent)'
                        : lane === 'overdue' && count > 0
                          ? 'var(--danger)'
                          : 'var(--text-secondary)',
                      transform: isDropTarget ? 'scale(1.08)' : 'scale(1)',
                      boxShadow: isDropTarget ? '0 6px 18px -4px var(--accent-glow)' : 'none',
                      transition: 'all 150ms cubic-bezier(0.2, 0.9, 0.3, 1)',
                      whiteSpace: 'nowrap',
                    }}
                  >
                    <span>{LANE_LABELS[lane]}</span>
                    {count > 0 && (
                      <span
                        className="tnum"
                        style={{
                          fontSize: 10.5,
                          fontWeight: 680,
                          opacity: isSelected || isDropTarget ? 0.92 : 0.72,
                        }}
                      >
                        {count}
                      </span>
                    )}
                  </button>
                );
              })}
            </div>
          </div>

          {draggingTask && (
            <div
              style={{
                textAlign: 'center',
                fontSize: 12,
                fontWeight: 600,
                color: 'var(--accent)',
                marginBottom: 8,
              }}
            >
              拖到上方「今天 / 明天 / 本周 / 之后」胶囊即可直接改期
            </div>
          )}

          {/* Lane Sections */}
          <div style={{ display: 'flex', flexDirection: 'column', gap: 18 }}>
            {visibleLanes.map((lane) => {
              const { active, ended } = sortLaneTasks(buckets[lane]);
              const showEnded = Boolean(showEndedLanes[lane]);
              const laneColor = LANE_COLORS[lane];

              return (
                <section key={lane}>
                  {/* Section header */}
                  <div
                    style={{
                      display: 'flex',
                      alignItems: 'center',
                      justifyContent: 'space-between',
                      padding: '0 4px 8px',
                    }}
                  >
                    <div style={{ display: 'flex', alignItems: 'center', gap: 7 }}>
                      <span
                        style={{
                          width: 7,
                          height: 7,
                          borderRadius: 999,
                          background: laneColor,
                        }}
                      />
                      <span style={{ fontSize: 14.5, fontWeight: 680, color: 'var(--text-primary)', letterSpacing: '-0.01em' }}>
                        {LANE_LABELS[lane]}
                      </span>
                      <span className="tnum" style={{ fontSize: 12, fontWeight: 600, color: 'var(--text-tertiary)' }}>
                        {active.length}
                      </span>
                    </div>
                    <button
                      onClick={() => {
                        hapticTap();
                        onOpenEditor({
                          mode: 'schedule',
                          due: dueForLane(lane, todayStr),
                        });
                      }}
                      style={{
                        fontSize: 12,
                        fontWeight: 560,
                        color: 'var(--accent)',
                        padding: '2px 6px',
                      }}
                    >
                      + 添加
                    </button>
                  </div>

                  {/* Active cards */}
                  {active.length === 0 ? (
                    <div
                      style={{
                        padding: '16px 14px',
                        borderRadius: 'var(--radius-md)',
                        border: '1px dashed var(--border-strong)',
                        fontSize: 12.5,
                        color: 'var(--text-tertiary)',
                        textAlign: 'center',
                        background: 'rgba(255,255,255,0.12)',
                      }}
                    >
                      {lane === 'today' ? '今日待办已清空，享受轻盈时刻 ✨' : `「${LANE_LABELS[lane]}」暂无未完成事项`}
                    </div>
                  ) : (
                    <AnimatePresence initial={false}>
                      {active.map((task) => {
                        const firstRef = task.goalRefs?.[0];
                        const goal = goalMap.get(firstRef?.goalId ?? task.goalId ?? '');
                        const subgoalTitle = firstRef?.nodeId
                          ? goal?.nodes.find((n) => n.id === firstRef.nodeId)?.title
                          : undefined;
                        return (
                          <div key={task.id} data-schedule-id={task.id}>
                            <SwipeableTaskCard
                              schedule={task}
                              goal={goal}
                              subgoalTitle={subgoalTitle}
                              tags={task.tagIds.map((id) => tagMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
                              persons={task.personIds.map((id) => personMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
                              locations={task.locationIds.map((id) => locationMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
                              todayStr={todayStr}
                              showDateBadge={lane !== 'today' && lane !== 'tomorrow'}
                              expanded={expandedId === task.id}
                              isDragging={draggingTask?.id === task.id}
                              onToggleExpand={() => setExpandedId((prev) => (prev === task.id ? null : task.id))}
                              onToggleDone={() => toggleScheduleDone(task.id)}
                              onToggleFailed={() => toggleScheduleFailed(task.id)}
                              onMoveToDate={(d) => moveScheduleDue(task.id, d, true)}
                              onStartFocus={() => onStartFocusTask(task)}
                              onEdit={() => onOpenEditor({ mode: 'edit', id: task.id })}
                              onDelete={() => deleteSchedule(task.id)}
                              onDragHandleStart={handleDragStart}
                            />
                          </div>
                        );
                      })}
                    </AnimatePresence>
                  )}

                  {/* Collapsible ended group */}
                  {ended.length > 0 && (
                    <div style={{ marginTop: 6 }}>
                      <button
                        onClick={() => {
                          hapticTap();
                          setShowEndedLanes((prev) => ({ ...prev, [lane]: !prev[lane] }));
                        }}
                        style={{
                          display: 'inline-flex',
                          alignItems: 'center',
                          gap: 4,
                          fontSize: 12,
                          fontWeight: 560,
                          color: 'var(--text-tertiary)',
                          padding: '4px 6px',
                        }}
                      >
                        {showEnded ? <ChevronDown size={13} /> : <ChevronRight size={13} />}
                        <span className="tnum">已结束 ({ended.length})</span>
                      </button>

                      <AnimatePresence initial={false}>
                        {showEnded && (
                          <motion.div
                            initial={{ height: 0, opacity: 0 }}
                            animate={{ height: 'auto', opacity: 1 }}
                            exit={{ height: 0, opacity: 0 }}
                            transition={{ duration: 0.2 }}
                            style={{ overflow: 'hidden', marginTop: 4 }}
                          >
                            {ended.map((task) => {
                              const goal = goalMap.get(task.goalRefs?.[0]?.goalId ?? task.goalId ?? '');
                              return (
                                <SwipeableTaskCard
                                  key={task.id}
                                  schedule={task}
                                  goal={goal}
                                  tags={task.tagIds.map((id) => tagMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
                                  persons={task.personIds.map((id) => personMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
                                  locations={task.locationIds.map((id) => locationMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
                                  todayStr={todayStr}
                                  showDateBadge={false}
                                  expanded={expandedId === task.id}
                                  onToggleExpand={() => setExpandedId((prev) => (prev === task.id ? null : task.id))}
                                  onToggleDone={() => toggleScheduleDone(task.id)}
                                  onToggleFailed={() => toggleScheduleFailed(task.id)}
                                  onMoveToDate={(d) => moveScheduleDue(task.id, d, true)}
                                  onStartFocus={() => onStartFocusTask(task)}
                                  onEdit={() => onOpenEditor({ mode: 'edit', id: task.id })}
                                  onDelete={() => deleteSchedule(task.id)}
                                />
                              );
                            })}
                          </motion.div>
                        )}
                      </AnimatePresence>
                    </div>
                  )}
                </section>
              );
            })}
          </div>
        </div>
      </div>

      {/* Floating glass card ghost while dragging */}
      {draggingTask && (
        <div
          className="glass-heavy"
          style={{
            position: 'fixed',
            left: dragPos.x - 130,
            top: dragPos.y - 26,
            width: 260,
            padding: '10px 14px',
            borderRadius: 14,
            zIndex: 99,
            pointerEvents: 'none',
            boxShadow: 'var(--card-shadow-lift)',
            borderColor: 'var(--accent)',
            fontSize: 14,
            fontWeight: 620,
            color: 'var(--text-primary)',
            overflow: 'hidden',
            textOverflow: 'ellipsis',
            whiteSpace: 'nowrap',
            transform: 'scale(1.03) rotate(-1deg)',
          }}
        >
          {draggingTask.title}
        </div>
      )}
    </div>
  );
}
