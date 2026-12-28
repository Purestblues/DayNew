import { useEffect, useMemo, useRef, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import {
  AlertTriangle,
  CalendarClock,
  Check,
  ChevronRight,
  Clock,
  Pause,
  Play,
  Plus,
  Square,
  Target,
  Timer,
  X,
  Zap,
} from 'lucide-react';
import { formatClockMinutes, parseDue } from '../../core/deadlineRules';
import { formatFocusDisplay, type FocusSession } from '../../core/focusRules';
import {
  buildDynamicIslandSnapshot,
  formatMinutesDeltaZh,
  type IslandChannel,
} from '../../core/islandRules';
import type { GoalDto, ScheduleDto, TagDto } from '../../core/types';
import { hapticComplete, hapticSnap, hapticTap } from '../../utils/haptics';
import type { MainTab } from './FloatingTabBar';

export interface DynamicIslandProps {
  schedules: ScheduleDto[];
  goals: GoalDto[];
  tags: TagDto[];
  todayStr: string;
  focusSession: FocusSession | null;
  focusNowMs: number;
  onTogglePause: () => void;
  onAddFocusMinutes: (minutes: number) => void;
  onStopFocus: () => void;
  onStartTaskFocus: (task: ScheduleDto) => void;
  onStartFreeFocus: () => void;
  onStartIntervalFocus: (workMin: number, breakMin: number) => void;
  onToggleTaskDone: (id: string) => void;
  onOpenTab: (tab: MainTab) => void;
  onGoToGoal: (goalId: string) => void;
  onOpenOverdue: () => void;
  onQuickScheduleFreeSlot: () => void;
}

const CHANNEL_ORDER: IslandChannel[] = ['timeline', 'focus', 'goals'];
const CHANNEL_LABELS: Record<IslandChannel, string> = {
  timeline: '时间轴',
  focus: '专注',
  goals: '今日目标',
};

const TEXT_PRIMARY = '#F5F7FB';
const TEXT_SECONDARY = 'rgba(245, 247, 251, 0.72)';
const TEXT_TERTIARY = 'rgba(245, 247, 251, 0.52)';
const FROST_BLUE = '#78A0F0';
const FROST_TEAL = '#88C0D0';
const AURORA_GREEN = '#9BC184';
const AURORA_GOLD = '#EBCB8B';
const AURORA_RED = '#E07B84';

/**
 * Always-on obsidian Liquid Glass Dynamic Island hub inspired by iOS Live Activities.
 * Lives in a dedicated top flex row above headers so it never overlaps buttons or titles,
 * works identically in iPhone Safari and standalone Home-Screen PWA mode, and surfaces
 * three swipeable/expandable live channels: Today's Timeline, Focus Timer, and Today's Goals.
 */
export function DynamicIsland({
  schedules,
  goals,
  tags,
  todayStr,
  focusSession,
  focusNowMs,
  onTogglePause,
  onAddFocusMinutes,
  onStopFocus,
  onStartTaskFocus,
  onStartFreeFocus,
  onStartIntervalFocus,
  onToggleTaskDone,
  onOpenTab,
  onGoToGoal,
  onOpenOverdue,
  onQuickScheduleFreeSlot,
}: DynamicIslandProps) {
  const [expanded, setExpanded] = useState(false);
  const [manualChannel, setManualChannel] = useState<IslandChannel | null>(null);
  const [nowDate, setNowDate] = useState(() => new Date());
  const prevFocusIdRef = useRef<string | null>(focusSession?.id ?? null);
  const touchStartXRef = useRef<number | null>(null);
  const swipedRef = useRef(false);

  // Refresh live clock every 15s for timeline progress & upcoming countdowns
  useEffect(() => {
    const id = window.setInterval(() => setNowDate(new Date()), 15_000);
    return () => window.clearInterval(id);
  }, []);

  // Also keep clock synced when schedules or focus tick updates
  useEffect(() => {
    setNowDate(new Date());
  }, [schedules, todayStr]);

  // Auto-surface Focus channel whenever a new focus session begins
  useEffect(() => {
    const curId = focusSession?.id ?? null;
    if (curId && curId !== prevFocusIdRef.current) {
      setManualChannel(null);
    }
    prevFocusIdRef.current = curId;
  }, [focusSession?.id]);

  // ESC collapses expanded island
  useEffect(() => {
    if (!expanded) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setExpanded(false);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [expanded]);

  const snapshot = useMemo(
    () =>
      buildDynamicIslandSnapshot({
        schedules,
        goals,
        focusSession,
        now: nowDate,
        todayStr,
      }),
    [schedules, goals, focusSession, nowDate, todayStr],
  );

  const tagMap = useMemo(() => new Map(tags.map((t) => [t.id, t])), [tags]);
  const goalMap = useMemo(() => new Map(goals.map((g) => [g.id, g])), [goals]);

  const activeChannel: IslandChannel = manualChannel ?? snapshot.recommendedChannel;
  const focusDisplay = focusSession ? formatFocusDisplay(focusSession, focusNowMs) : null;
  const isBreak = focusSession?.intervalPhase === 'break';

  const focusDotColor = isBreak
    ? AURORA_GREEN
    : focusDisplay?.overtime
      ? AURORA_GOLD
      : FROST_BLUE;

  // Compact bottom hairline progress
  const compactProgress = useMemo(() => {
    if (activeChannel === 'focus') {
      return focusDisplay?.progress ?? 0;
    }
    if (activeChannel === 'timeline') {
      if (snapshot.currentBlock) return snapshot.currentBlock.progress;
      return snapshot.totalTimedCount > 0 ? snapshot.completedTimedCount / snapshot.totalTimedCount : 0;
    }
    return snapshot.todayPct / 100;
  }, [activeChannel, focusDisplay, snapshot]);

  const compactProgressColor = useMemo(() => {
    if (activeChannel === 'focus') return focusDotColor;
    if (activeChannel === 'timeline') {
      return snapshot.currentBlock ? FROST_BLUE : snapshot.nextBlock ? FROST_TEAL : AURORA_GREEN;
    }
    return snapshot.overdueCount > 0 ? AURORA_RED : FROST_BLUE;
  }, [activeChannel, focusDotColor, snapshot]);

  const recommendedFocusTask =
    snapshot.currentBlock?.schedule ??
    snapshot.nextBlock?.schedule ??
    snapshot.todayPendingTasks[0] ??
    null;

  const topGoal = snapshot.activeGoals[0] ?? null;

  const cycleChannel = (dir: 1 | -1) => {
    const idx = CHANNEL_ORDER.indexOf(activeChannel);
    const next = CHANNEL_ORDER[(idx + dir + CHANNEL_ORDER.length) % CHANNEL_ORDER.length];
    hapticTap();
    setManualChannel(next);
  };

  const handlePillTouchStart = (e: React.TouchEvent<HTMLDivElement>) => {
    touchStartXRef.current = e.touches[0].clientX;
    swipedRef.current = false;
  };

  const handlePillTouchEnd = (e: React.TouchEvent<HTMLDivElement>) => {
    if (touchStartXRef.current === null) return;
    const dx = e.changedTouches[0].clientX - touchStartXRef.current;
    touchStartXRef.current = null;
    if (Math.abs(dx) >= 32) {
      swipedRef.current = true;
      cycleChannel(dx < 0 ? 1 : -1);
    }
  };

  const handlePillClick = () => {
    if (swipedRef.current) {
      swipedRef.current = false;
      return;
    }
    hapticTap();
    setExpanded(true);
  };

  const collapseAnd = (fn: () => void) => {
    setExpanded(false);
    fn();
  };

  const getItemAccent = (task: ScheduleDto): string => {
    const tag = task.tagIds.map((id) => tagMap.get(id)).find(Boolean);
    const goal = goalMap.get(task.goalRefs?.[0]?.goalId ?? task.goalId ?? '');
    return tag?.color || goal?.color || FROST_BLUE;
  };

  // Mini SVG ring helper for Goals channel
  const renderMiniRing = (pct: number, size: number, strokeWidth: number, color: string) => {
    const r = (size - strokeWidth) / 2;
    const circ = 2 * Math.PI * r;
    const offset = circ * (1 - Math.max(0, Math.min(100, pct)) / 100);
    return (
      <svg width={size} height={size} viewBox={`0 0 ${size} ${size}`} style={{ transform: 'rotate(-90deg)', flexShrink: 0 }}>
        <circle cx={size / 2} cy={size / 2} r={r} fill="none" stroke="rgba(255,255,255,0.16)" strokeWidth={strokeWidth} />
        <circle
          cx={size / 2}
          cy={size / 2}
          r={r}
          fill="none"
          stroke={color}
          strokeWidth={strokeWidth}
          strokeLinecap="round"
          strokeDasharray={circ}
          strokeDashoffset={offset}
          style={{ transition: 'stroke-dashoffset 360ms ease' }}
        />
      </svg>
    );
  };

  return (
    <>
      {/* Dedicated top flex row holding Compact Dynamic Island Pill */}
      <div
        style={{
          flexShrink: 0,
          zIndex: 45,
          paddingTop: 'max(6px, calc(var(--sat) + 2px))',
          paddingBottom: 4,
          paddingLeft: 14,
          paddingRight: 14,
          display: 'flex',
          justifyContent: 'center',
          pointerEvents: 'none',
        }}
      >
        <motion.div
          onTouchStart={handlePillTouchStart}
          onTouchEnd={handlePillTouchEnd}
          onClick={handlePillClick}
          role="button"
          tabIndex={0}
          aria-label="展开日新灵动岛"
          onKeyDown={(e) => {
            if (e.key === 'Enter' || e.key === ' ') {
              e.preventDefault();
              handlePillClick();
            }
          }}
          whileTap={{ scale: 0.96 }}
          transition={{ type: 'spring', stiffness: 480, damping: 32 }}
          style={{
            pointerEvents: 'auto',
            position: 'relative',
            overflow: 'hidden',
            height: 36,
            minWidth: 224,
            maxWidth: 'calc(100vw - 28px)',
            padding: '0 6px 0 11px',
            borderRadius: 9999,
            background: 'var(--island-bg)',
            color: TEXT_PRIMARY,
            border: '1px solid var(--island-border)',
            backdropFilter: 'saturate(190%) blur(26px)',
            WebkitBackdropFilter: 'saturate(190%) blur(26px)',
            boxShadow:
              '0 10px 26px -10px rgba(0, 0, 0, 0.50), 0 2px 6px rgba(0, 0, 0, 0.22), inset 0 1px 0 rgba(255, 255, 255, 0.18)',
            display: 'inline-flex',
            alignItems: 'center',
            gap: 8,
            cursor: 'pointer',
            opacity: expanded ? 0.25 : 1,
          }}
        >
          {/* Active channel live content */}
          <div style={{ flex: '1 1 auto', minWidth: 0, display: 'flex', alignItems: 'center' }}>
            <AnimatePresence mode="wait" initial={false}>
              {activeChannel === 'focus' && (
                <motion.div
                  key="pill-focus"
                  initial={{ opacity: 0, y: 5 }}
                  animate={{ opacity: 1, y: 0 }}
                  exit={{ opacity: 0, y: -5 }}
                  transition={{ duration: 0.16 }}
                  style={{ display: 'flex', alignItems: 'center', gap: 7, width: '100%', minWidth: 0 }}
                >
                  {focusSession?.running ? (
                    <div style={{ display: 'inline-flex', alignItems: 'flex-end', gap: 2, height: 13, flexShrink: 0 }}>
                      <span className="island-eq-bar" style={{ background: focusDotColor, animationDelay: '0ms' }} />
                      <span className="island-eq-bar" style={{ background: focusDotColor, animationDelay: '220ms' }} />
                      <span className="island-eq-bar" style={{ background: focusDotColor, animationDelay: '440ms' }} />
                    </div>
                  ) : (
                    <Timer size={13.5} style={{ color: focusSession ? focusDotColor : FROST_BLUE, flexShrink: 0 }} />
                  )}
                  <span
                    style={{
                      fontSize: 12.2,
                      fontWeight: 620,
                      maxWidth: 124,
                      overflow: 'hidden',
                      textOverflow: 'ellipsis',
                      whiteSpace: 'nowrap',
                      flex: '1 1 auto',
                    }}
                  >
                    {focusSession
                      ? isBreak
                        ? '休息中'
                        : focusSession.taskTitle || '自由专注'
                      : '随时专注 · 25m'}
                  </span>
                  {focusSession && focusDisplay ? (
                    <span
                      className="tnum"
                      style={{
                        fontSize: 12.5,
                        fontWeight: 720,
                        color: focusDisplay.overtime ? AURORA_GOLD : '#A9C4FA',
                        letterSpacing: '0.02em',
                        flexShrink: 0,
                      }}
                    >
                      {focusDisplay.overtime ? `+${focusDisplay.clockText}` : focusDisplay.clockText}
                    </span>
                  ) : (
                    <span
                      style={{
                        fontSize: 10.5,
                        fontWeight: 620,
                        color: '#A9C4FA',
                        padding: '2px 6px',
                        borderRadius: 99,
                        background: 'rgba(120,160,240,0.18)',
                        flexShrink: 0,
                      }}
                    >
                      开启
                    </span>
                  )}
                </motion.div>
              )}

              {activeChannel === 'timeline' && (
                <motion.div
                  key="pill-timeline"
                  initial={{ opacity: 0, y: 5 }}
                  animate={{ opacity: 1, y: 0 }}
                  exit={{ opacity: 0, y: -5 }}
                  transition={{ duration: 0.16 }}
                  style={{ display: 'flex', alignItems: 'center', gap: 7, width: '100%', minWidth: 0 }}
                >
                  {snapshot.currentBlock ? (
                    <>
                      <span
                        className="breathe"
                        style={{
                          width: 7.5,
                          height: 7.5,
                          borderRadius: 999,
                          background: getItemAccent(snapshot.currentBlock.schedule),
                          boxShadow: `0 0 8px ${getItemAccent(snapshot.currentBlock.schedule)}`,
                          flexShrink: 0,
                        }}
                      />
                      <span
                        style={{
                          fontSize: 9.5,
                          fontWeight: 700,
                          color: '#A9C4FA',
                          padding: '1.5px 5px',
                          borderRadius: 999,
                          background: 'rgba(120,160,240,0.2)',
                          flexShrink: 0,
                        }}
                      >
                        进行中
                      </span>
                      <span
                        style={{
                          fontSize: 12.2,
                          fontWeight: 600,
                          maxWidth: 112,
                          overflow: 'hidden',
                          textOverflow: 'ellipsis',
                          whiteSpace: 'nowrap',
                          flex: '1 1 auto',
                        }}
                      >
                        {snapshot.currentBlock.schedule.title}
                      </span>
                      <span className="tnum" style={{ fontSize: 11.5, fontWeight: 700, color: '#A9C4FA', flexShrink: 0 }}>
                        余{formatMinutesDeltaZh(snapshot.currentBlock.remainingMin)}
                      </span>
                    </>
                  ) : snapshot.nextBlock ? (
                    <>
                      <span
                        style={{
                          width: 7,
                          height: 7,
                          borderRadius: 999,
                          background: FROST_TEAL,
                          flexShrink: 0,
                        }}
                      />
                      <span className="tnum" style={{ fontSize: 11.5, fontWeight: 700, color: FROST_TEAL, flexShrink: 0 }}>
                        {formatClockMinutes(snapshot.nextBlock.startMin)}
                      </span>
                      <span
                        style={{
                          fontSize: 12.2,
                          fontWeight: 600,
                          maxWidth: 110,
                          overflow: 'hidden',
                          textOverflow: 'ellipsis',
                          whiteSpace: 'nowrap',
                          flex: '1 1 auto',
                        }}
                      >
                        {snapshot.nextBlock.schedule.title}
                      </span>
                      <span className="tnum" style={{ fontSize: 11, fontWeight: 620, color: TEXT_SECONDARY, flexShrink: 0 }}>
                        {formatMinutesDeltaZh(snapshot.nextBlock.minutesUntil)}后
                      </span>
                    </>
                  ) : (
                    <>
                      <span style={{ width: 7, height: 7, borderRadius: 999, background: AURORA_GREEN, flexShrink: 0 }} />
                      <span style={{ fontSize: 12.2, fontWeight: 600, flex: '1 1 auto', whiteSpace: 'nowrap' }}>
                        今日时间轴
                      </span>
                      <span className="tnum" style={{ fontSize: 11, fontWeight: 620, color: TEXT_SECONDARY, flexShrink: 0 }}>
                        {snapshot.totalTimedCount === 0
                          ? '已空档'
                          : `${snapshot.completedTimedCount}/${snapshot.totalTimedCount}`}
                      </span>
                    </>
                  )}
                </motion.div>
              )}

              {activeChannel === 'goals' && (
                <motion.div
                  key="pill-goals"
                  initial={{ opacity: 0, y: 5 }}
                  animate={{ opacity: 1, y: 0 }}
                  exit={{ opacity: 0, y: -5 }}
                  transition={{ duration: 0.16 }}
                  style={{ display: 'flex', alignItems: 'center', gap: 7, width: '100%', minWidth: 0 }}
                >
                  <div style={{ position: 'relative', display: 'flex', alignItems: 'center', flexShrink: 0 }}>
                    {renderMiniRing(snapshot.todayPct, 18, 2.4, snapshot.todayPct === 100 ? AURORA_GREEN : FROST_BLUE)}
                    {snapshot.overdueCount > 0 && (
                      <span
                        style={{
                          position: 'absolute',
                          top: -1,
                          right: -1,
                          width: 6,
                          height: 6,
                          borderRadius: 999,
                          background: AURORA_RED,
                          boxShadow: '0 0 6px rgba(224,123,132,0.8)',
                        }}
                      />
                    )}
                  </div>
                  <span
                    style={{
                      fontSize: 12.2,
                      fontWeight: 600,
                      maxWidth: 116,
                      overflow: 'hidden',
                      textOverflow: 'ellipsis',
                      whiteSpace: 'nowrap',
                      flex: '1 1 auto',
                    }}
                  >
                    {topGoal && topGoal.todayPendingCount > 0 ? topGoal.goal.title : '今日目标进度'}
                  </span>
                  <span className="tnum" style={{ fontSize: 11.5, fontWeight: 700, color: TEXT_PRIMARY, flexShrink: 0 }}>
                    {snapshot.todayDone}/{snapshot.todayTotal}
                  </span>
                  {snapshot.overdueCount > 0 && (
                    <span
                      className="tnum"
                      style={{
                        fontSize: 10,
                        fontWeight: 700,
                        color: AURORA_RED,
                        padding: '1.5px 5px',
                        borderRadius: 999,
                        background: 'rgba(224,123,132,0.18)',
                        flexShrink: 0,
                      }}
                    >
                      逾期{snapshot.overdueCount}
                    </span>
                  )}
                </motion.div>
              )}
            </AnimatePresence>
          </div>

          {/* Right action or subtle 3-dot channel indicator */}
          {activeChannel === 'focus' && focusSession ? (
            <button
              aria-label={focusSession.running ? '暂停计时' : '继续计时'}
              onClick={(e) => {
                e.stopPropagation();
                hapticTap();
                onTogglePause();
              }}
              style={{
                width: 24,
                height: 24,
                borderRadius: 999,
                background: 'rgba(255,255,255,0.16)',
                color: '#fff',
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                flexShrink: 0,
              }}
            >
              {focusSession.running ? <Pause size={11} fill="currentColor" /> : <Play size={11} fill="currentColor" style={{ marginLeft: 1 }} />}
            </button>
          ) : (
            <div style={{ display: 'inline-flex', alignItems: 'center', gap: 3, paddingRight: 4, flexShrink: 0 }}>
              {CHANNEL_ORDER.map((ch) => (
                <span
                  key={ch}
                  style={{
                    width: activeChannel === ch ? 9 : 4,
                    height: 4,
                    borderRadius: 999,
                    background: activeChannel === ch ? '#A9C4FA' : 'rgba(255,255,255,0.28)',
                    transition: 'width 180ms ease, background-color 180ms ease',
                  }}
                />
              ))}
            </div>
          )}

          {/* Hairline bottom live progress bar */}
          <div
            style={{
              position: 'absolute',
              left: 16,
              right: 16,
              bottom: 0,
              height: 2,
              background: 'rgba(255,255,255,0.08)',
              borderRadius: 999,
              overflow: 'hidden',
              pointerEvents: 'none',
            }}
          >
            <div
              style={{
                width: `${Math.round(Math.max(0, Math.min(1, compactProgress)) * 100)}%`,
                height: '100%',
                background: compactProgressColor,
                transition: 'width 320ms ease',
              }}
            />
          </div>
        </motion.div>
      </div>

      {/* Expanded Dynamic Island Live Activity Overlay */}
      <AnimatePresence>
        {expanded && (
          <>
            <motion.div
              key="island-scrim"
              initial={{ opacity: 0 }}
              animate={{ opacity: 1 }}
              exit={{ opacity: 0 }}
              transition={{ duration: 0.18 }}
              onClick={() => setExpanded(false)}
              style={{
                position: 'fixed',
                inset: 0,
                zIndex: 74,
                background: 'rgba(8, 11, 18, 0.38)',
                backdropFilter: 'blur(4px)',
                WebkitBackdropFilter: 'blur(4px)',
              }}
            />

            <motion.section
              key="island-expanded"
              initial={{ opacity: 0, scale: 0.78, y: -16 }}
              animate={{ opacity: 1, scale: 1, y: 0 }}
              exit={{ opacity: 0, scale: 0.82, y: -12 }}
              transition={{ type: 'spring', stiffness: 430, damping: 32, mass: 0.85 }}
              style={{
                position: 'fixed',
                top: 'max(6px, calc(var(--sat) + 2px))',
                left: 12,
                right: 12,
                maxWidth: 404,
                margin: '0 auto',
                zIndex: 75,
                transformOrigin: 'top center',
                borderRadius: 30,
                padding: '12px 14px 14px',
                background: 'var(--island-bg)',
                color: TEXT_PRIMARY,
                border: '1px solid var(--island-border)',
                backdropFilter: 'saturate(200%) blur(32px)',
                WebkitBackdropFilter: 'saturate(200%) blur(32px)',
                boxShadow:
                  '0 28px 64px -18px rgba(0, 0, 0, 0.65), 0 8px 20px -6px rgba(0, 0, 0, 0.38), inset 0 1px 0 rgba(255, 255, 255, 0.20)',
                overflow: 'hidden',
              }}
            >
              {/* Top 3-Channel Switcher + Close */}
              <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginBottom: 12 }}>
                <div
                  style={{
                    flex: '1 1 auto',
                    display: 'grid',
                    gridTemplateColumns: 'repeat(3, 1fr)',
                    padding: 3,
                    borderRadius: 999,
                    background: 'rgba(255, 255, 255, 0.08)',
                  }}
                >
                  {CHANNEL_ORDER.map((ch) => {
                    const selected = activeChannel === ch;
                    return (
                      <button
                        key={ch}
                        onClick={() => {
                          hapticTap();
                          setManualChannel(ch);
                        }}
                        style={{
                          position: 'relative',
                          height: 30,
                          borderRadius: 999,
                          fontSize: 12,
                          fontWeight: selected ? 680 : 540,
                          color: selected ? TEXT_PRIMARY : TEXT_SECONDARY,
                        }}
                      >
                        {selected && (
                          <motion.span
                            layoutId="islandTabPill"
                            transition={{ type: 'spring', stiffness: 480, damping: 36 }}
                            style={{
                              position: 'absolute',
                              inset: 0,
                              borderRadius: 999,
                              background: 'rgba(120, 160, 240, 0.28)',
                              boxShadow: 'inset 0 1px 0 rgba(255,255,255,0.22)',
                            }}
                          />
                        )}
                        <span style={{ position: 'relative', zIndex: 1 }}>{CHANNEL_LABELS[ch]}</span>
                      </button>
                    );
                  })}
                </div>
                <button
                  aria-label="收起灵动岛"
                  onClick={() => {
                    hapticTap();
                    setExpanded(false);
                  }}
                  style={{
                    width: 30,
                    height: 30,
                    borderRadius: 999,
                    background: 'rgba(255,255,255,0.12)',
                    color: TEXT_SECONDARY,
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    flexShrink: 0,
                  }}
                >
                  <X size={15} />
                </button>
              </div>

              {/* Tab Body */}
              <AnimatePresence mode="wait" initial={false}>
                {/* ===== CHANNEL 1: TIMELINE ===== */}
                {activeChannel === 'timeline' && (
                  <motion.div
                    key="exp-timeline"
                    initial={{ opacity: 0, y: 6 }}
                    animate={{ opacity: 1, y: 0 }}
                    exit={{ opacity: 0, y: -6 }}
                    transition={{ duration: 0.16 }}
                    style={{ display: 'flex', flexDirection: 'column', gap: 10 }}
                  >
                    <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', padding: '0 2px' }}>
                      <span className="tnum" style={{ fontSize: 12, fontWeight: 640, color: TEXT_SECONDARY, display: 'inline-flex', alignItems: 'center', gap: 5 }}>
                        <CalendarClock size={13} style={{ color: FROST_TEAL }} />
                        今日时间轴 · {snapshot.nowClockText}
                      </span>
                      <span className="tnum" style={{ fontSize: 11.5, color: TEXT_TERTIARY }}>
                        {snapshot.completedTimedCount}/{snapshot.totalTimedCount} 段完成
                      </span>
                    </div>

                    {/* Featured current / next / empty card */}
                    {snapshot.currentBlock ? (
                      <div
                        style={{
                          padding: '11px 12px',
                          borderRadius: 18,
                          background: 'rgba(120, 160, 240, 0.14)',
                          border: '1px solid rgba(120, 160, 240, 0.3)',
                        }}
                      >
                        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
                          <span style={{ fontSize: 10.5, fontWeight: 700, color: '#A9C4FA', display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                            <Zap size={11} /> 当前进行中
                          </span>
                          <span className="tnum" style={{ fontSize: 11.5, fontWeight: 680, color: '#A9C4FA' }}>
                            剩余 {formatMinutesDeltaZh(snapshot.currentBlock.remainingMin)}
                          </span>
                        </div>
                        <div style={{ fontSize: 15, fontWeight: 680, marginTop: 4, color: TEXT_PRIMARY }}>
                          {snapshot.currentBlock.schedule.title}
                        </div>
                        <div className="tnum" style={{ fontSize: 11.5, color: TEXT_SECONDARY, marginTop: 2 }}>
                          {formatClockMinutes(snapshot.currentBlock.startMin)}–{formatClockMinutes(snapshot.currentBlock.endMin)}
                        </div>
                        <div style={{ height: 4, borderRadius: 99, background: 'rgba(255,255,255,0.12)', overflow: 'hidden', marginTop: 8 }}>
                          <div
                            style={{
                              width: `${Math.round(snapshot.currentBlock.progress * 100)}%`,
                              height: '100%',
                              background: 'linear-gradient(90deg, #527CE6, #88C0D0)',
                              borderRadius: 99,
                            }}
                          />
                        </div>
                        <div style={{ display: 'flex', gap: 8, marginTop: 10 }}>
                          <button
                            onClick={() => {
                              const task = snapshot.currentBlock!.schedule;
                              hapticSnap();
                              collapseAnd(() => onStartTaskFocus(task));
                            }}
                            style={{
                              flex: 1,
                              height: 32,
                              borderRadius: 999,
                              background: 'var(--accent)',
                              color: '#fff',
                              fontSize: 12,
                              fontWeight: 660,
                              display: 'inline-flex',
                              alignItems: 'center',
                              justifyContent: 'center',
                              gap: 4,
                            }}
                          >
                            <Timer size={12.5} /> 开始专注
                          </button>
                          <button
                            onClick={() => {
                              hapticComplete();
                              onToggleTaskDone(snapshot.currentBlock!.schedule.id);
                            }}
                            style={{
                              flex: 1,
                              height: 32,
                              borderRadius: 999,
                              background: 'rgba(155, 193, 132, 0.2)',
                              color: AURORA_GREEN,
                              fontSize: 12,
                              fontWeight: 660,
                              display: 'inline-flex',
                              alignItems: 'center',
                              justifyContent: 'center',
                              gap: 4,
                            }}
                          >
                            <Check size={13} strokeWidth={2.5} /> 标为完成
                          </button>
                        </div>
                      </div>
                    ) : snapshot.nextBlock ? (
                      <div
                        style={{
                          padding: '11px 12px',
                          borderRadius: 18,
                          background: 'var(--island-surface)',
                          border: '1px solid rgba(255,255,255,0.1)',
                        }}
                      >
                        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
                          <span style={{ fontSize: 10.5, fontWeight: 700, color: FROST_TEAL }}>
                            即将开始 · {formatMinutesDeltaZh(snapshot.nextBlock.minutesUntil)}后
                          </span>
                          <span className="tnum" style={{ fontSize: 11.5, color: TEXT_SECONDARY }}>
                            {formatClockMinutes(snapshot.nextBlock.startMin)}–{formatClockMinutes(snapshot.nextBlock.endMin)}
                          </span>
                        </div>
                        <div style={{ fontSize: 15, fontWeight: 680, marginTop: 4, color: TEXT_PRIMARY }}>
                          {snapshot.nextBlock.schedule.title}
                        </div>
                        <div style={{ display: 'flex', gap: 8, marginTop: 9 }}>
                          <button
                            onClick={() => {
                              const task = snapshot.nextBlock!.schedule;
                              hapticSnap();
                              collapseAnd(() => onStartTaskFocus(task));
                            }}
                            style={{
                              flex: 1,
                              height: 31,
                              borderRadius: 999,
                              background: 'rgba(120, 160, 240, 0.24)',
                              color: '#A9C4FA',
                              fontSize: 12,
                              fontWeight: 650,
                              display: 'inline-flex',
                              alignItems: 'center',
                              justifyContent: 'center',
                              gap: 4,
                            }}
                          >
                            <Play size={11.5} fill="currentColor" /> 提前专注
                          </button>
                          <button
                            onClick={() => {
                              hapticTap();
                              collapseAnd(() => onOpenTab('timeline'));
                            }}
                            style={{
                              flex: 1,
                              height: 31,
                              borderRadius: 999,
                              background: 'rgba(255,255,255,0.1)',
                              color: TEXT_PRIMARY,
                              fontSize: 12,
                              fontWeight: 600,
                            }}
                          >
                            去时间轴
                          </button>
                        </div>
                      </div>
                    ) : (
                      <div
                        style={{
                          padding: '13px 12px',
                          borderRadius: 18,
                          background: 'var(--island-surface)',
                          textAlign: 'center',
                          display: 'flex',
                          flexDirection: 'column',
                          alignItems: 'center',
                          gap: 8,
                        }}
                      >
                        <div style={{ fontSize: 13, fontWeight: 580, color: TEXT_SECONDARY }}>
                          今日时段均已完成或当前空闲
                        </div>
                        <button
                          onClick={() => {
                            hapticTap();
                            collapseAnd(onQuickScheduleFreeSlot);
                          }}
                          style={{
                            height: 30,
                            padding: '0 13px',
                            borderRadius: 999,
                            background: 'rgba(120,160,240,0.24)',
                            color: '#A9C4FA',
                            fontSize: 12,
                            fontWeight: 650,
                            display: 'inline-flex',
                            alignItems: 'center',
                            gap: 4,
                          }}
                        >
                          <Plus size={13} /> 一键排空档
                        </button>
                      </div>
                    )}

                    {/* Mini Today Schedule List */}
                    {snapshot.timedBlocks.length > 0 && (
                      <div
                        className="no-scrollbar"
                        style={{
                          maxHeight: 164,
                          overflowY: 'auto',
                          display: 'flex',
                          flexDirection: 'column',
                          gap: 5,
                        }}
                      >
                        {snapshot.timedBlocks.map((item) => {
                          const accent = getItemAccent(item.schedule);
                          const isCurrent = item.status === 'active';
                          const done = item.schedule.done;
                          return (
                            <div
                              key={item.schedule.id}
                              style={{
                                display: 'flex',
                                alignItems: 'center',
                                gap: 8,
                                padding: '7px 10px',
                                borderRadius: 12,
                                background: isCurrent ? 'rgba(120, 160, 240, 0.16)' : 'rgba(255, 255, 255, 0.06)',
                                border: isCurrent ? '1px solid rgba(120, 160, 240, 0.3)' : '1px solid transparent',
                              }}
                            >
                              <button
                                aria-label={done ? '恢复待办' : '标为完成'}
                                onClick={() => {
                                  hapticComplete();
                                  onToggleTaskDone(item.schedule.id);
                                }}
                                style={{
                                  width: 17,
                                  height: 17,
                                  borderRadius: 999,
                                  border: done ? 'none' : `1.6px solid ${accent}`,
                                  background: done ? AURORA_GREEN : 'transparent',
                                  color: '#0D131D',
                                  display: 'flex',
                                  alignItems: 'center',
                                  justifyContent: 'center',
                                  flexShrink: 0,
                                }}
                              >
                                {done && <Check size={10.5} strokeWidth={3} />}
                              </button>
                              <span className="tnum" style={{ fontSize: 11, fontWeight: 620, color: isCurrent ? '#A9C4FA' : TEXT_TERTIARY, flexShrink: 0 }}>
                                {formatClockMinutes(item.startMin)}–{formatClockMinutes(item.endMin)}
                              </span>
                              <span
                                style={{
                                  flex: '1 1 auto',
                                  minWidth: 0,
                                  fontSize: 12.5,
                                  fontWeight: isCurrent ? 660 : 540,
                                  color: done ? TEXT_TERTIARY : TEXT_PRIMARY,
                                  textDecoration: done ? 'line-through' : 'none',
                                  overflow: 'hidden',
                                  textOverflow: 'ellipsis',
                                  whiteSpace: 'nowrap',
                                }}
                              >
                                {item.schedule.title}
                              </span>
                              {isCurrent && (
                                <span style={{ fontSize: 9.5, fontWeight: 700, color: '#A9C4FA', flexShrink: 0 }}>
                                  进行中
                                </span>
                              )}
                            </div>
                          );
                        })}
                      </div>
                    )}

                    {/* Footer links */}
                    <div style={{ display: 'flex', gap: 8, paddingTop: 2 }}>
                      <button
                        onClick={() => {
                          hapticTap();
                          collapseAnd(() => onOpenTab('timeline'));
                        }}
                        style={{
                          flex: 1,
                          height: 34,
                          borderRadius: 12,
                          background: 'rgba(255,255,255,0.08)',
                          color: TEXT_PRIMARY,
                          fontSize: 12.2,
                          fontWeight: 620,
                          display: 'inline-flex',
                          alignItems: 'center',
                          justifyContent: 'center',
                          gap: 3,
                        }}
                      >
                        查看完整时间轴 <ChevronRight size={13} />
                      </button>
                      <button
                        onClick={() => {
                          hapticTap();
                          collapseAnd(onQuickScheduleFreeSlot);
                        }}
                        style={{
                          height: 34,
                          padding: '0 13px',
                          borderRadius: 12,
                          background: 'rgba(120,160,240,0.2)',
                          color: '#A9C4FA',
                          fontSize: 12.2,
                          fontWeight: 650,
                          display: 'inline-flex',
                          alignItems: 'center',
                          gap: 4,
                        }}
                      >
                        <Plus size={13} /> 排空档
                      </button>
                    </div>
                  </motion.div>
                )}

                {/* ===== CHANNEL 2: FOCUS ===== */}
                {activeChannel === 'focus' && (
                  <motion.div
                    key="exp-focus"
                    initial={{ opacity: 0, y: 6 }}
                    animate={{ opacity: 1, y: 0 }}
                    exit={{ opacity: 0, y: -6 }}
                    transition={{ duration: 0.16 }}
                    style={{ display: 'flex', flexDirection: 'column', gap: 11 }}
                  >
                    {focusSession && focusDisplay ? (
                      <>
                        <div
                          style={{
                            padding: '14px 14px 12px',
                            borderRadius: 20,
                            background: 'var(--island-surface)',
                            display: 'flex',
                            flexDirection: 'column',
                            alignItems: 'center',
                            gap: 4,
                          }}
                        >
                          <span
                            style={{
                              fontSize: 10.5,
                              fontWeight: 700,
                              color: focusDotColor,
                              padding: '2px 8px',
                              borderRadius: 99,
                              background: 'rgba(255,255,255,0.08)',
                            }}
                          >
                            {isBreak
                              ? `休息中 · 第${focusSession.intervalRound}轮`
                              : focusDisplay.overtime
                                ? '已超时 · 正计时'
                                : focusSession.mode === 'free'
                                  ? '自由专注'
                                  : focusSession.mode === 'interval'
                                    ? `深度间歇 · 第${focusSession.intervalRound}轮`
                                    : '深度专注'}
                          </span>
                          <div
                            className="tnum"
                            style={{
                              fontSize: 36,
                              fontWeight: 340,
                              letterSpacing: '-0.02em',
                              color: focusDisplay.overtime ? AURORA_GOLD : TEXT_PRIMARY,
                              lineHeight: 1.15,
                              marginTop: 2,
                            }}
                          >
                            {focusDisplay.overtime ? `+${focusDisplay.clockText}` : focusDisplay.clockText}
                          </div>
                          <div style={{ fontSize: 13, fontWeight: 580, color: TEXT_SECONDARY, maxWidth: '100%', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                            {focusSession.taskTitle || '自由专注'}
                          </div>
                          {focusSession.durationMs && (
                            <div style={{ width: '100%', height: 4, borderRadius: 99, background: 'rgba(255,255,255,0.12)', overflow: 'hidden', marginTop: 8 }}>
                              <div
                                style={{
                                  width: `${Math.round(focusDisplay.progress * 100)}%`,
                                  height: '100%',
                                  background: focusDotColor,
                                  borderRadius: 99,
                                  transition: 'width 280ms linear',
                                }}
                              />
                            </div>
                          )}
                        </div>

                        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: 10 }}>
                          <button
                            onClick={() => {
                              hapticSnap();
                              onAddFocusMinutes(5);
                            }}
                            style={{
                              height: 38,
                              padding: '0 14px',
                              borderRadius: 999,
                              background: 'rgba(255,255,255,0.1)',
                              color: TEXT_PRIMARY,
                              fontSize: 12.5,
                              fontWeight: 650,
                            }}
                          >
                            +5分
                          </button>
                          <button
                            onClick={() => {
                              hapticTap();
                              onTogglePause();
                            }}
                            style={{
                              flex: 1,
                              height: 40,
                              borderRadius: 999,
                              background: focusDotColor,
                              color: '#0D131D',
                              fontSize: 13.5,
                              fontWeight: 700,
                              display: 'inline-flex',
                              alignItems: 'center',
                              justifyContent: 'center',
                              gap: 5,
                            }}
                          >
                            {focusSession.running ? <Pause size={15} fill="currentColor" /> : <Play size={15} fill="currentColor" />}
                            {focusSession.running ? '暂停' : '继续'}
                          </button>
                          <button
                            onClick={() => {
                              hapticSnap();
                              collapseAnd(onStopFocus);
                            }}
                            style={{
                              height: 38,
                              padding: '0 14px',
                              borderRadius: 999,
                              background: focusSession.taskId ? 'rgba(155,193,132,0.2)' : 'rgba(224,123,132,0.2)',
                              color: focusSession.taskId ? AURORA_GREEN : AURORA_RED,
                              fontSize: 12.5,
                              fontWeight: 660,
                              display: 'inline-flex',
                              alignItems: 'center',
                              gap: 4,
                            }}
                          >
                            {focusSession.taskId ? <Check size={14} strokeWidth={2.6} /> : <Square size={12} fill="currentColor" />}
                            {focusSession.taskId ? '完成' : '结束'}
                          </button>
                        </div>

                        <button
                          onClick={() => {
                            hapticTap();
                            collapseAnd(() => onOpenTab('focus'));
                          }}
                          style={{
                            height: 32,
                            borderRadius: 11,
                            background: 'rgba(255,255,255,0.06)',
                            color: TEXT_SECONDARY,
                            fontSize: 12,
                            fontWeight: 580,
                            display: 'inline-flex',
                            alignItems: 'center',
                            justifyContent: 'center',
                            gap: 3,
                          }}
                        >
                          进入沉浸专注页 <ChevronRight size={13} />
                        </button>
                      </>
                    ) : (
                      <>
                        {recommendedFocusTask && (
                          <div
                            style={{
                              padding: '12px 13px',
                              borderRadius: 18,
                              background: 'rgba(120, 160, 240, 0.14)',
                              border: '1px solid rgba(120, 160, 240, 0.28)',
                              display: 'flex',
                              flexDirection: 'column',
                              gap: 8,
                            }}
                          >
                            <div style={{ fontSize: 10.5, fontWeight: 700, color: '#A9C4FA' }}>
                              推荐专注
                            </div>
                            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 10 }}>
                              <div style={{ minWidth: 0, flex: 1 }}>
                                <div style={{ fontSize: 14.5, fontWeight: 660, color: TEXT_PRIMARY, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                                  {recommendedFocusTask.title}
                                </div>
                                <div className="tnum" style={{ fontSize: 11.5, color: TEXT_SECONDARY, marginTop: 2 }}>
                                  {recommendedFocusTask.start && recommendedFocusTask.end
                                    ? `${recommendedFocusTask.start}–${recommendedFocusTask.end}`
                                    : '默认 25 分钟倒计时'}
                                </div>
                              </div>
                              <button
                                onClick={() => {
                                  hapticSnap();
                                  collapseAnd(() => onStartTaskFocus(recommendedFocusTask));
                                }}
                                style={{
                                  height: 34,
                                  padding: '0 13px',
                                  borderRadius: 999,
                                  background: 'var(--accent)',
                                  color: '#fff',
                                  fontSize: 12,
                                  fontWeight: 680,
                                  flexShrink: 0,
                                  display: 'inline-flex',
                                  alignItems: 'center',
                                  gap: 4,
                                }}
                              >
                                <Play size={12} fill="currentColor" /> 开始
                              </button>
                            </div>
                          </div>
                        )}

                        <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8 }}>
                          <button
                            onClick={() => {
                              hapticSnap();
                              collapseAnd(onStartFreeFocus);
                            }}
                            style={{
                              padding: '12px 10px',
                              borderRadius: 16,
                              background: 'var(--island-surface)',
                              textAlign: 'left',
                              display: 'flex',
                              flexDirection: 'column',
                              gap: 4,
                            }}
                          >
                            <Clock size={16} style={{ color: FROST_TEAL }} />
                            <span style={{ fontSize: 13.5, fontWeight: 660, color: TEXT_PRIMARY }}>自由正计时</span>
                            <span style={{ fontSize: 11, color: TEXT_TERTIARY }}>先做完再补记</span>
                          </button>
                          <button
                            onClick={() => {
                              hapticSnap();
                              collapseAnd(() => onStartIntervalFocus(25, 5));
                            }}
                            style={{
                              padding: '12px 10px',
                              borderRadius: 16,
                              background: 'var(--island-surface)',
                              textAlign: 'left',
                              display: 'flex',
                              flexDirection: 'column',
                              gap: 4,
                            }}
                          >
                            <Timer size={16} style={{ color: AURORA_GREEN }} />
                            <span style={{ fontSize: 13.5, fontWeight: 660, color: TEXT_PRIMARY }}>番茄 25/5</span>
                            <span style={{ fontSize: 11, color: TEXT_TERTIARY }}>自动间歇循环</span>
                          </button>
                        </div>
                      </>
                    )}
                  </motion.div>
                )}

                {/* ===== CHANNEL 3: TODAY'S GOALS ===== */}
                {activeChannel === 'goals' && (
                  <motion.div
                    key="exp-goals"
                    initial={{ opacity: 0, y: 6 }}
                    animate={{ opacity: 1, y: 0 }}
                    exit={{ opacity: 0, y: -6 }}
                    transition={{ duration: 0.16 }}
                    style={{ display: 'flex', flexDirection: 'column', gap: 10 }}
                  >
                    {/* Hero completion ring strip */}
                    <div
                      style={{
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'space-between',
                        gap: 12,
                        padding: '10px 12px',
                        borderRadius: 18,
                        background: 'var(--island-surface)',
                      }}
                    >
                      <div style={{ display: 'flex', alignItems: 'center', gap: 11 }}>
                        <div style={{ position: 'relative', width: 44, height: 44, flexShrink: 0 }}>
                          {renderMiniRing(snapshot.todayPct, 44, 4.5, snapshot.todayPct === 100 ? AURORA_GREEN : FROST_BLUE)}
                          <span
                            className="tnum"
                            style={{
                              position: 'absolute',
                              inset: 0,
                              display: 'flex',
                              alignItems: 'center',
                              justifyContent: 'center',
                              fontSize: 11,
                              fontWeight: 720,
                              color: TEXT_PRIMARY,
                            }}
                          >
                            {snapshot.todayPct}%
                          </span>
                        </div>
                        <div>
                          <div style={{ fontSize: 13.5, fontWeight: 680, color: TEXT_PRIMARY }}>今日完成度</div>
                          <div className="tnum" style={{ fontSize: 11.5, color: TEXT_SECONDARY, marginTop: 2 }}>
                            {snapshot.todayDone}/{snapshot.todayTotal} 项日程已完成
                          </div>
                        </div>
                      </div>
                      {snapshot.overdueCount > 0 && (
                        <button
                          onClick={() => {
                            hapticTap();
                            collapseAnd(onOpenOverdue);
                          }}
                          className="tnum"
                          style={{
                            padding: '5px 9px',
                            borderRadius: 999,
                            background: 'rgba(224,123,132,0.2)',
                            color: AURORA_RED,
                            fontSize: 11,
                            fontWeight: 700,
                            display: 'inline-flex',
                            alignItems: 'center',
                            gap: 4,
                            flexShrink: 0,
                          }}
                        >
                          <AlertTriangle size={12} /> 逾期 {snapshot.overdueCount}
                        </button>
                      )}
                    </div>

                    {/* Top today pending todos */}
                    {snapshot.todayPendingTasks.length > 0 && (
                      <div style={{ display: 'flex', flexDirection: 'column', gap: 5 }}>
                        <div style={{ fontSize: 11, fontWeight: 650, color: TEXT_TERTIARY, paddingLeft: 2 }}>
                          今日待完成重点
                        </div>
                        {snapshot.todayPendingTasks.slice(0, 4).map((task) => {
                          const accent = getItemAccent(task);
                          const parsedDue = parseDue(task.due);
                          const badge = task.start && task.end ? `${task.start}–${task.end}` : parsedDue.dueTimeText ? `截止 ${parsedDue.dueTimeText}` : null;
                          return (
                            <div
                              key={task.id}
                              style={{
                                display: 'flex',
                                alignItems: 'center',
                                gap: 8,
                                padding: '7px 10px',
                                borderRadius: 12,
                                background: 'rgba(255,255,255,0.06)',
                              }}
                            >
                              <button
                                aria-label="标为完成"
                                onClick={() => {
                                  hapticComplete();
                                  onToggleTaskDone(task.id);
                                }}
                                style={{
                                  width: 17,
                                  height: 17,
                                  borderRadius: 999,
                                  border: `1.6px solid ${accent}`,
                                  background: 'transparent',
                                  flexShrink: 0,
                                }}
                              />
                              <span
                                style={{
                                  flex: '1 1 auto',
                                  minWidth: 0,
                                  fontSize: 12.5,
                                  fontWeight: 560,
                                  color: TEXT_PRIMARY,
                                  overflow: 'hidden',
                                  textOverflow: 'ellipsis',
                                  whiteSpace: 'nowrap',
                                }}
                              >
                                {task.title}
                              </span>
                              {badge && (
                                <span className="tnum" style={{ fontSize: 10.5, color: TEXT_TERTIARY, flexShrink: 0 }}>
                                  {badge}
                                </span>
                              )}
                            </div>
                          );
                        })}
                      </div>
                    )}

                    {/* Active Long-term Goals */}
                    {snapshot.activeGoals.length > 0 && (
                      <div style={{ display: 'flex', flexDirection: 'column', gap: 5 }}>
                        <div style={{ fontSize: 11, fontWeight: 650, color: TEXT_TERTIARY, paddingLeft: 2, display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                          <Target size={11} /> 活跃长期目标
                        </div>
                        {snapshot.activeGoals.slice(0, 3).map((g) => (
                          <button
                            key={g.goal.id}
                            onClick={() => {
                              hapticTap();
                              collapseAnd(() => onGoToGoal(g.goal.id));
                            }}
                            style={{
                              width: '100%',
                              textAlign: 'left',
                              padding: '8px 10px',
                              borderRadius: 12,
                              background: 'rgba(255,255,255,0.06)',
                              display: 'flex',
                              flexDirection: 'column',
                              gap: 5,
                            }}
                          >
                            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
                              <div style={{ display: 'flex', alignItems: 'center', gap: 6, minWidth: 0, flex: 1 }}>
                                <span style={{ width: 7, height: 7, borderRadius: 999, background: g.goal.color, flexShrink: 0 }} />
                                <span style={{ fontSize: 12.5, fontWeight: 620, color: TEXT_PRIMARY, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                                  {g.goal.title}
                                </span>
                              </div>
                              <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexShrink: 0 }}>
                                {g.todayPendingCount > 0 && (
                                  <span className="tnum" style={{ fontSize: 10, fontWeight: 680, color: '#A9C4FA', background: 'rgba(120,160,240,0.2)', padding: '1px 6px', borderRadius: 99 }}>
                                    今日{g.todayPendingCount}项
                                  </span>
                                )}
                                <span className="tnum" style={{ fontSize: 11.5, fontWeight: 700, color: g.goal.color }}>
                                  {g.pct}%
                                </span>
                              </div>
                            </div>
                            <div style={{ height: 3.5, borderRadius: 99, background: 'rgba(255,255,255,0.1)', overflow: 'hidden' }}>
                              <div
                                style={{
                                  width: `${g.pct}%`,
                                  height: '100%',
                                  background: g.goal.color,
                                  borderRadius: 99,
                                  transition: 'width 320ms ease',
                                }}
                              />
                            </div>
                          </button>
                        ))}
                      </div>
                    )}
                  </motion.div>
                )}
              </AnimatePresence>
            </motion.section>
          </>
        )}
      </AnimatePresence>
    </>
  );
}

/** @deprecated Kept as alias for backwards compatibility */
export const DynamicFocusIsland = DynamicIsland;
