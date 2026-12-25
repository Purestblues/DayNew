import { useMemo, useState } from 'react';
import { motion } from 'framer-motion';
import { Check, Pause, Play, Plus, Square, Timer, Volume2, VolumeX, Zap } from 'lucide-react';
import { formatFocusClock, formatFocusDisplay, splitFocusSpan, type FocusMode } from '../core/focusRules';
import { parseDue, tryParseClockMinutes } from '../core/deadlineRules';
import { isScheduleEnded, type ScheduleDto } from '../core/types';
import { useAppStore, type EditorSeedDraft } from '../state/AppStoreContext';
import { hapticComplete, hapticSnap, hapticTap } from '../utils/haptics';
import { GlassHeader } from '../components/ui/GlassHeader';
import { BottomSheet } from '../components/ui/BottomSheet';

interface FocusScreenProps {
  onOpenSearch: () => void;
  onOpenSettings: () => void;
  onOpenEditor: (seed: EditorSeedDraft) => void;
}

export function FocusScreen({ onOpenSearch, onOpenSettings, onOpenEditor }: FocusScreenProps) {
  const {
    activeSchedules,
    preferences,
    todayStr,
    isDark,
    syncing,
    hasCloudConfig,
    focusSession,
    focusNowMs,
    activeFollowCandidate,
    pendingIntervalSummary,
    clearIntervalSummary,
    cycleThemeQuick,
    triggerSyncNow,
    updatePreferences,
    startTaskFocus,
    startFreeFocus,
    startIntervalFocus,
    toggleFocusPause,
    addFocusMinutes,
    stopFocusSession,
  } = useAppStore();

  const [selectedMode, setSelectedMode] = useState<FocusMode>('task');
  const [intervalWork, setIntervalWork] = useState(preferences.focusIntervalWorkMinutes || 45);
  const [intervalBreak, setIntervalBreak] = useState(preferences.focusIntervalBreakMinutes || 15);
  const [scrollTop, setScrollTop] = useState(0);

  const todayCandidates = useMemo(() => {
    return activeSchedules
      .filter((s) => !isScheduleEnded(s) && parseDue(s.due).date === todayStr)
      .sort((a, b) => {
        const as = tryParseClockMinutes(a.start);
        const bs = tryParseClockMinutes(b.start);
        if (as !== null && bs !== null) return as - bs;
        if (as !== null) return -1;
        if (bs !== null) return 1;
        return a.order - b.order;
      });
  }, [activeSchedules, todayStr]);

  const activeMode: FocusMode = focusSession?.mode ?? selectedMode;
  const display = focusSession ? formatFocusDisplay(focusSession, focusNowMs) : null;

  const isBreak = focusSession?.intervalPhase === 'break';
  const ringColor = isBreak
    ? 'var(--success)'
    : display?.overtime
      ? 'var(--warning)'
      : 'var(--accent)';

  const ringRadius = 114;
  const ringCirc = 2 * Math.PI * ringRadius;
  const progress = display?.progress ?? (focusSession ? 0.04 : 0);
  const dashOffset = ringCirc * (1 - (focusSession?.durationMs ? progress : focusSession ? (Math.sin(focusNowMs / 1000) * 0.08 + 0.35) : 0));

  const statusText = useMemo(() => {
    if (!focusSession) {
      if (selectedMode === 'free') return '先开始专注，结束后再补记日程';
      if (selectedMode === 'interval') return `每轮 ${intervalWork} 分专注 / ${intervalBreak} 分休息`;
      return activeFollowCandidate ? `当前进行中：${activeFollowCandidate.title}` : '选择今日任务或开启自由专注';
    }
    if (!focusSession.running) return display?.overtime ? '已超时 · 已暂停' : '已暂停';
    if (focusSession.mode === 'interval') {
      return isBreak
        ? `自动间歇 · 第 ${focusSession.intervalRound} 轮休息`
        : `自动间歇 · 第 ${focusSession.intervalRound} 轮专注`;
    }
    if (display?.overtime) return `已超时 +${display.overtimeText}`;
    if (focusSession.mode === 'free') return '自由专注 · 正计时中';
    return focusSession.scheduleTimeRange ? `跟随日程 · ${focusSession.scheduleTimeRange}` : '任务倒计时专注中';
  }, [focusSession, selectedMode, intervalWork, intervalBreak, activeFollowCandidate, display, isBreak]);

  const handleStopFree = () => {
    stopFocusSession({
      onFreeEnded: (startedAt, endedAt) => {
        const segs = splitFocusSpan(startedAt, endedAt);
        const first = segs[0];
        onOpenEditor({
          mode: 'schedule',
          title: '',
          note: segs.length > 1 ? `跨日自由专注，已拆分首段（共 ${segs.length} 段）：${segs.map((x) => x.rangeLabel).join(' / ')}` : '自由专注记录',
          due: first.date,
          start: first.startText,
          end: first.endText,
          done: true,
        });
      },
    });
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="scroll-pane" onScroll={(e) => setScrollTop(e.currentTarget.scrollTop)}>
        <GlassHeader
          title="专注"
          subtitle="沉浸计时"
          scrollTop={scrollTop}
          isDark={isDark}
          syncing={syncing}
          hasCloudSync={hasCloudConfig}
          onSearch={onOpenSearch}
          onToggleTheme={cycleThemeQuick}
          onSync={() => void triggerSyncNow()}
          onSettings={onOpenSettings}
        />

        <div style={{ padding: '4px 16px var(--content-bottom-pad)', display: 'flex', flexDirection: 'column', gap: 18 }}>
          {/* 3-Mode Glass Segmented Switcher */}
          <div
            className="glass-surface"
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(3, 1fr)',
              padding: 4,
              borderRadius: 9999,
            }}
          >
            {([
              { id: 'task', label: '任务专注' },
              { id: 'free', label: '自由专注' },
              { id: 'interval', label: '自动间歇' },
            ] as const).map((m) => {
              const active = activeMode === m.id;
              return (
                <button
                  key={m.id}
                  disabled={Boolean(focusSession && focusSession.mode !== m.id)}
                  onClick={() => {
                    hapticTap();
                    setSelectedMode(m.id);
                  }}
                  style={{
                    position: 'relative',
                    height: 36,
                    borderRadius: 999,
                    fontSize: 13,
                    fontWeight: active ? 660 : 540,
                    color: active ? 'var(--accent)' : 'var(--text-secondary)',
                    opacity: focusSession && focusSession.mode !== m.id ? 0.45 : 1,
                  }}
                >
                  {active && (
                    <motion.span
                      layoutId="focusModePill"
                      transition={{ type: 'spring', stiffness: 460, damping: 36 }}
                      style={{
                        position: 'absolute',
                        inset: 0,
                        borderRadius: 999,
                        background: 'var(--selection-pill)',
                        boxShadow: 'inset 0 1px 0 rgba(255,255,255,0.55), 0 2px 8px -2px rgba(20,26,38,0.12)',
                      }}
                    />
                  )}
                  <span style={{ position: 'relative', zIndex: 1 }}>{m.label}</span>
                </button>
              );
            })}
          </div>

          {/* Nordic Aurora Hero Ring */}
          <div
            className="glass-surface"
            style={{
              borderRadius: 30,
              padding: '28px 18px 24px',
              display: 'flex',
              flexDirection: 'column',
              alignItems: 'center',
              position: 'relative',
              overflow: 'hidden',
            }}
          >
            {/* Ambient breathing aurora behind dial */}
            <div
              className={focusSession?.running ? 'breathe' : undefined}
              style={{
                position: 'absolute',
                top: 30,
                width: 240,
                height: 240,
                borderRadius: '50%',
                background: `radial-gradient(circle, ${isBreak ? 'rgba(92,154,100,0.22)' : display?.overtime ? 'rgba(201,138,62,0.24)' : 'var(--accent-tint-strong)'} 0%, transparent 70%)`,
                pointerEvents: 'none',
              }}
            />

            <div style={{ position: 'relative', width: 256, height: 256, display: 'flex', alignItems: 'center', justifyContent: 'center' }}>
              <svg width={256} height={256} viewBox="0 0 256 256" style={{ transform: 'rotate(-90deg)' }}>
                <defs>
                  <linearGradient id="focusRingGrad" x1="0%" y1="0%" x2="100%" y2="100%">
                    <stop offset="0%" stopColor={isBreak ? '#6BB074' : display?.overtime ? '#D99A4E' : '#527CE6'} />
                    <stop offset="100%" stopColor={isBreak ? '#A3BE8C' : display?.overtime ? '#EBCB8B' : '#88C0D0'} />
                  </linearGradient>
                </defs>
                <circle cx={128} cy={128} r={ringRadius} fill="none" stroke="var(--divider)" strokeWidth={12} />
                <circle
                  cx={128}
                  cy={128}
                  r={ringRadius}
                  fill="none"
                  stroke="url(#focusRingGrad)"
                  strokeWidth={12}
                  strokeLinecap="round"
                  strokeDasharray={ringCirc}
                  strokeDashoffset={dashOffset}
                  style={{ transition: 'stroke-dashoffset 280ms linear' }}
                />
              </svg>

              <div
                style={{
                  position: 'absolute',
                  inset: 0,
                  display: 'flex',
                  flexDirection: 'column',
                  alignItems: 'center',
                  justifyContent: 'center',
                  padding: '0 24px',
                  textAlign: 'center',
                }}
              >
                <span
                  style={{
                    fontSize: 11.5,
                    fontWeight: 640,
                    color: ringColor,
                    letterSpacing: '0.04em',
                    marginBottom: 4,
                  }}
                >
                  {focusSession ? (isBreak ? 'REST' : 'FOCUS') : 'READY'}
                </span>
                <div
                  className="tnum"
                  style={{
                    fontSize: 52,
                    fontWeight: 320,
                    letterSpacing: '-0.03em',
                    lineHeight: 1.05,
                    color: display?.overtime ? 'var(--warning)' : 'var(--text-primary)',
                  }}
                >
                  {focusSession
                    ? display?.clockText
                    : selectedMode === 'interval'
                      ? `${String(intervalWork).padStart(2, '0')}:00`
                      : selectedMode === 'free'
                        ? '00:00'
                        : '25:00'}
                </div>
                <div
                  style={{
                    fontSize: 13.5,
                    fontWeight: 560,
                    color: 'var(--text-primary)',
                    marginTop: 8,
                    maxWidth: 180,
                    overflow: 'hidden',
                    textOverflow: 'ellipsis',
                    whiteSpace: 'nowrap',
                  }}
                >
                  {focusSession ? focusSession.taskTitle : selectedMode === 'free' ? '自由正计时' : selectedMode === 'interval' ? '自动间歇循环' : activeFollowCandidate?.title || '今日专注'}
                </div>
              </div>
            </div>

            <div style={{ fontSize: 12.5, color: 'var(--text-secondary)', marginTop: 6, textAlign: 'center' }}>
              {statusText}
            </div>

            {/* Interval minute configurator when idle */}
            {!focusSession && selectedMode === 'interval' && (
              <div style={{ display: 'flex', gap: 10, marginTop: 14 }}>
                {[
                  { w: 25, b: 5 },
                  { w: 45, b: 15 },
                  { w: 50, b: 10 },
                  { w: 60, b: 15 },
                ].map((preset) => {
                  const active = intervalWork === preset.w && intervalBreak === preset.b;
                  return (
                    <button
                      key={`${preset.w}-${preset.b}`}
                      className={`pill-btn tnum ${active ? 'active' : ''}`}
                      style={{ height: 32, padding: '0 11px', fontSize: 12 }}
                      onClick={() => {
                        hapticTap();
                        setIntervalWork(preset.w);
                        setIntervalBreak(preset.b);
                      }}
                    >
                      {preset.w}/{preset.b}
                    </button>
                  );
                })}
              </div>
            )}

            {/* Primary Controls */}
            <div style={{ display: 'flex', alignItems: 'center', gap: 12, marginTop: 20 }}>
              {!focusSession ? (
                <button
                  className="primary-cta"
                  style={{ padding: '0 32px', height: 50, fontSize: 16 }}
                  onClick={() => {
                    if (selectedMode === 'free') {
                      startFreeFocus();
                    } else if (selectedMode === 'interval') {
                      startIntervalFocus(intervalWork, intervalBreak);
                    } else if (activeFollowCandidate) {
                      startTaskFocus(activeFollowCandidate, undefined, true);
                    } else if (todayCandidates[0]) {
                      startTaskFocus(todayCandidates[0], 25, false);
                    } else {
                      startFreeFocus();
                    }
                  }}
                >
                  <Play size={18} fill="currentColor" />
                  {selectedMode === 'free'
                    ? '开始自由专注'
                    : selectedMode === 'interval'
                      ? '开始自动间歇'
                      : activeFollowCandidate
                        ? '跟随当前日程'
                        : '开始专注'}
                </button>
              ) : (
                <>
                  <button
                    className="icon-circle-btn"
                    style={{
                      width: 52,
                      height: 52,
                      flexDirection: 'column',
                      gap: 1,
                      lineHeight: 1,
                    }}
                    title="延长 5 分钟"
                    onClick={() => {
                      hapticSnap();
                      addFocusMinutes(5);
                    }}
                  >
                    <Plus size={14} strokeWidth={2.5} />
                    <span className="tnum" style={{ fontSize: 10.5, fontWeight: 700 }}>5m</span>
                  </button>

                  <button
                    className="primary-cta"
                    style={{ width: 68, height: 68, padding: 0, borderRadius: 999 }}
                    aria-label={focusSession.running ? '暂停' : '继续'}
                    onClick={() => {
                      hapticTap();
                      toggleFocusPause();
                    }}
                  >
                    {focusSession.running ? <Pause size={26} fill="currentColor" /> : <Play size={26} fill="currentColor" style={{ marginLeft: 2 }} />}
                  </button>

                  {focusSession.taskId ? (
                    <button
                      className="icon-circle-btn"
                      style={{ width: 48, height: 48, color: 'var(--success)', borderColor: 'rgba(92,154,100,0.35)' }}
                      title="完成并结束"
                      onClick={() => {
                        hapticComplete();
                        stopFocusSession({ completeTask: true });
                      }}
                    >
                      <Check size={20} strokeWidth={2.6} />
                    </button>
                  ) : (
                    <button
                      className="icon-circle-btn"
                      style={{ width: 48, height: 48, color: 'var(--danger)' }}
                      title="结束计时"
                      onClick={() => {
                        hapticSnap();
                        handleStopFree();
                      }}
                    >
                      <Square size={17} fill="currentColor" />
                    </button>
                  )}
                </>
              )}
            </div>

            {focusSession && focusSession.taskId && (
              <button
                onClick={() => {
                  hapticTap();
                  stopFocusSession({ completeTask: false });
                }}
                style={{ marginTop: 12, fontSize: 12.5, color: 'var(--text-tertiary)', fontWeight: 540 }}
              >
                仅结束计时（保留为待办）
              </button>
            )}

            {/* Sound toggle pill */}
            <button
              onClick={() => {
                updatePreferences({ focusSoundEnabled: !preferences.focusSoundEnabled });
              }}
              style={{
                position: 'absolute',
                top: 14,
                right: 14,
                width: 34,
                height: 34,
                borderRadius: 999,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                background: 'var(--surface-3)',
                color: preferences.focusSoundEnabled ? 'var(--accent)' : 'var(--text-disabled)',
              }}
              title="提示音"
            >
              {preferences.focusSoundEnabled ? <Volume2 size={15} /> : <VolumeX size={15} />}
            </button>
          </div>

          {/* Today focus candidates list */}
          <section>
            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', padding: '0 4px 8px' }}>
              <span style={{ fontSize: 14, fontWeight: 680, color: 'var(--text-primary)' }}>
                今日待专注日程
              </span>
              <span className="tnum" style={{ fontSize: 12, color: 'var(--text-tertiary)' }}>
                {todayCandidates.length}
              </span>
            </div>

            <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
              {todayCandidates.length === 0 ? (
                <div className="glass-card" style={{ padding: 18, textAlign: 'center', fontSize: 13, color: 'var(--text-tertiary)' }}>
                  今日暂无未完成日程，可以直接开启自由专注
                </div>
              ) : (
                todayCandidates.map((task: ScheduleDto) => {
                  const isCurrent = focusSession?.taskId === task.id;
                  const hasRange = Boolean(task.start && task.end);
                  return (
                    <div
                      key={task.id}
                      className="glass-card"
                      style={{
                        padding: '12px 13px',
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'space-between',
                        gap: 10,
                        borderColor: isCurrent ? 'var(--accent)' : undefined,
                      }}
                    >
                      <div style={{ minWidth: 0, flex: '1 1 auto' }}>
                        <div style={{ fontSize: 14.5, fontWeight: 580, color: 'var(--text-primary)', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                          {task.title}
                        </div>
                        <div className="tnum" style={{ fontSize: 11.5, color: 'var(--text-tertiary)', marginTop: 3, display: 'flex', alignItems: 'center', gap: 6 }}>
                          {hasRange ? (
                            <span style={{ color: 'var(--accent)' }}>{task.start}–{task.end}</span>
                          ) : (
                            <span>默认 25 分钟</span>
                          )}
                          {activeFollowCandidate?.id === task.id && (
                            <span style={{ display: 'inline-flex', alignItems: 'center', gap: 2, color: 'var(--success)', fontWeight: 620 }}>
                              <Zap size={10.5} /> 进行中
                            </span>
                          )}
                        </div>
                      </div>
                      <button
                        className={`pill-btn ${isCurrent ? 'active' : 'accent-soft'}`}
                        style={{ height: 32, padding: '0 12px', fontSize: 12 }}
                        onClick={() => {
                          hapticTap();
                          if (isCurrent) toggleFocusPause();
                          else startTaskFocus(task);
                        }}
                      >
                        <Timer size={12.5} />
                        {isCurrent ? (focusSession?.running ? '暂停' : '继续') : '开始'}
                      </button>
                    </div>
                  );
                })
              )}
            </div>
          </section>
        </div>
      </div>

      {/* Auto-interval session summary sheet */}
      <BottomSheet
        open={Boolean(pendingIntervalSummary)}
        onClose={clearIntervalSummary}
        title="间歇专注总结"
        height="auto"
      >
        {pendingIntervalSummary && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 8 }}>
              <div className="glass-card" style={{ padding: 12, textAlign: 'center' }}>
                <div className="tnum" style={{ fontSize: 19, fontWeight: 720, color: 'var(--accent)' }}>
                  {pendingIntervalSummary.focusRoundsCompleted}
                </div>
                <div style={{ fontSize: 11, color: 'var(--text-tertiary)', marginTop: 2 }}>专注段数</div>
              </div>
              <div className="glass-card" style={{ padding: 12, textAlign: 'center' }}>
                <div className="tnum" style={{ fontSize: 19, fontWeight: 720, color: 'var(--text-primary)' }}>
                  {formatFocusClock(pendingIntervalSummary.totalFocusMs)}
                </div>
                <div style={{ fontSize: 11, color: 'var(--text-tertiary)', marginTop: 2 }}>专注时长</div>
              </div>
              <div className="glass-card" style={{ padding: 12, textAlign: 'center' }}>
                <div className="tnum" style={{ fontSize: 19, fontWeight: 720, color: 'var(--success)' }}>
                  {formatFocusClock(pendingIntervalSummary.totalBreakMs)}
                </div>
                <div style={{ fontSize: 11, color: 'var(--text-tertiary)', marginTop: 2 }}>休息时长</div>
              </div>
            </div>

            <button
              className="primary-cta"
              onClick={() => {
                const s = pendingIntervalSummary;
                clearIntervalSummary();
                const segs = splitFocusSpan(new Date(s.startedEpochMs), new Date(s.endedEpochMs));
                onOpenEditor({
                  mode: 'schedule',
                  title: `间歇专注 · ${s.focusRoundsCompleted} 轮`,
                  note: `专注 ${formatFocusClock(s.totalFocusMs)} / 休息 ${formatFocusClock(s.totalBreakMs)}`,
                  due: segs[0].date,
                  start: segs[0].startText,
                  end: segs[0].endText,
                  done: true,
                });
              }}
            >
              记录为已完成日程
            </button>
          </div>
        )}
      </BottomSheet>
    </div>
  );
}
