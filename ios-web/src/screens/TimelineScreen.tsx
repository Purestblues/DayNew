import { useEffect, useMemo, useRef, useState } from 'react';
import { Check, LocateFixed, Plus, Settings2, Sparkles } from 'lucide-react';
import {
  addDays,
  currentMinutesOfDay,
  parseLocalDate,
  weekdayShortZh,
} from '../core/dateUtils';
import { formatClockMinutes, parseDue, tryParseClockMinutes } from '../core/deadlineRules';
import {
  computeResizedRange,
  computeTimelineOverlapLayout,
  findFreeStart,
  getTimedBlocksForDate,
} from '../core/timelineLayout';
import { toWorkHourMinuteRanges, normalizeWorkHourSegments } from '../core/workHoursRules';
import type { PresetDto, ScheduleDto } from '../core/types';
import { useAppStore, type EditorSeedDraft } from '../state/AppStoreContext';
import { hapticSnap, hapticTap } from '../utils/haptics';
import { GlassHeader } from '../components/ui/GlassHeader';

interface TimelineScreenProps {
  onOpenSearch: () => void;
  onOpenSettings: () => void;
  onOpenEditor: (seed: EditorSeedDraft) => void;
  onOpenPresetsManager: () => void;
}

type ZoomMode = 'compact' | 'standard' | 'fine';
const PX_PER_HOUR: Record<ZoomMode, number> = {
  compact: 48,
  standard: 68,
  fine: 100,
};
const HOURS = Array.from({ length: 24 }, (_, i) => i);

export function TimelineScreen({
  onOpenSearch,
  onOpenSettings,
  onOpenEditor,
  onOpenPresetsManager,
}: TimelineScreenProps) {
  const {
    activeSchedules,
    activeGoals,
    activeTags,
    activePresets,
    preferences,
    todayStr,
    isDark,
    syncing,
    hasCloudConfig,
    cycleThemeQuick,
    triggerSyncNow,
    upsertSchedule,
    moveScheduleTime,
    showToast,
  } = useAppStore();

  const [selectedDate, setSelectedDate] = useState(todayStr);
  const [zoom, setZoom] = useState<ZoomMode>('standard');
  const [scrollTop, setScrollTop] = useState(0);
  const [selectedBlockId, setSelectedBlockId] = useState<string | null>(null);
  const [nowMin, setNowMin] = useState(() => currentMinutesOfDay());

  // Gesture draft states
  const [createDraft, setCreateDraft] = useState<{ startMin: number; endMin: number } | null>(null);
  const [moveDraft, setMoveDraft] = useState<{
    id: string;
    startMin: number;
    endMin: number;
    kind: 'move' | 'resize-start' | 'resize-end';
  } | null>(null);

  const scrollRef = useRef<HTMLDivElement | null>(null);
  const canvasRef = useRef<HTMLDivElement | null>(null);
  const pxPerHour = PX_PER_HOUR[zoom];
  const pxPerMin = pxPerHour / 60;
  const totalHeight = pxPerHour * 24;

  const weekDates = useMemo(
    () => Array.from({ length: 10 }, (_, i) => addDays(todayStr, i - 2)),
    [todayStr],
  );

  const tagMap = useMemo(() => new Map(activeTags.map((t) => [t.id, t])), [activeTags]);
  const goalMap = useMemo(() => new Map(activeGoals.map((g) => [g.id, g])), [activeGoals]);

  const workRanges = useMemo(
    () => (preferences.workHoursEnabled ? toWorkHourMinuteRanges(normalizeWorkHourSegments(preferences.workHoursSegments)) : []),
    [preferences.workHoursEnabled, preferences.workHoursSegments],
  );

  // Update current time line every 30s
  useEffect(() => {
    const id = window.setInterval(() => setNowMin(currentMinutesOfDay()), 30_000);
    return () => window.clearInterval(id);
  }, []);

  const scrollToNow = (smooth = true) => {
    setSelectedDate(todayStr);
    const el = scrollRef.current;
    if (!el) return;
    const targetMin = Math.max(0, currentMinutesOfDay() - 90);
    el.scrollTo({ top: targetMin * pxPerMin, behavior: smooth ? 'smooth' : 'auto' });
  };

  // Auto scroll to ~1.5h before current time on first mount
  useEffect(() => {
    const id = window.setTimeout(() => scrollToNow(false), 40);
    return () => window.clearTimeout(id);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const daySchedules = useMemo(() => {
    const timed: ScheduleDto[] = [];
    const allDay: ScheduleDto[] = [];
    for (const s of activeSchedules) {
      if (parseDue(s.due).date !== selectedDate) continue;
      if (tryParseClockMinutes(s.start) !== null && tryParseClockMinutes(s.end) !== null) {
        timed.push(s);
      } else {
        allDay.push(s);
      }
    }
    return { timed, allDay };
  }, [activeSchedules, selectedDate]);

  const layoutSlots = useMemo(() => {
    const inputs = daySchedules.timed.map((s) => {
      if (moveDraft && moveDraft.id === s.id) {
        return { id: s.id, startMinutes: moveDraft.startMin, endMinutes: moveDraft.endMin };
      }
      return {
        id: s.id,
        startMinutes: tryParseClockMinutes(s.start) ?? 0,
        endMinutes: tryParseClockMinutes(s.end) ?? 60,
      };
    });
    return computeTimelineOverlapLayout(inputs);
  }, [daySchedules.timed, moveDraft]);

  const dateHasTasks = useMemo(() => {
    const set = new Set<string>();
    for (const s of activeSchedules) {
      if (s.done) continue;
      const d = parseDue(s.due).date;
      if (d) set.add(d);
    }
    return set;
  }, [activeSchedules]);

  const snap15 = (mins: number) => Math.max(0, Math.min(24 * 60 - 15, Math.round(mins / 15) * 15));

  const clientYToMinutes = (clientY: number): number => {
    const rect = canvasRef.current?.getBoundingClientRect();
    if (!rect) return 540;
    const relY = clientY - rect.top;
    return snap15(relY / pxPerMin);
  };

  // Drag on empty timeline area to create new block
  const onCanvasPointerDown = (e: React.PointerEvent<HTMLDivElement>) => {
    if ((e.target as HTMLElement).closest('[data-tl-block]')) return;
    setSelectedBlockId(null);
    const startClientY = e.clientY;
    let dragging = false;
    let anchorMin = clientYToMinutes(startClientY);
    let currentEndMin = Math.min(24 * 60, anchorMin + 45);

    const timer = window.setTimeout(() => {
      dragging = true;
      hapticSnap();
      setCreateDraft({ startMin: anchorMin, endMin: currentEndMin });
    }, 180);

    const onMove = (ev: PointerEvent) => {
      if (!dragging) {
        if (Math.abs(ev.clientY - startClientY) > 10) {
          window.clearTimeout(timer);
        }
        return;
      }
      const m = clientYToMinutes(ev.clientY);
      if (m >= anchorMin) {
        currentEndMin = Math.min(24 * 60, Math.max(anchorMin + 15, m + 15));
        setCreateDraft({ startMin: anchorMin, endMin: currentEndMin });
      } else {
        setCreateDraft({ startMin: m, endMin: Math.max(m + 15, anchorMin + 15) });
      }
    };

    const onTouchMove = (ev: TouchEvent) => {
      if (dragging) ev.preventDefault();
    };

    const onUp = () => {
      window.clearTimeout(timer);
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('touchmove', onTouchMove);
      window.removeEventListener('pointerup', onUp);
      window.removeEventListener('pointercancel', onUp);
      if (dragging) {
        setCreateDraft((draft) => {
          if (draft) {
            onOpenEditor({
              mode: 'schedule',
              due: selectedDate,
              start: formatClockMinutes(draft.startMin),
              end: formatClockMinutes(Math.min(23 * 60 + 59, draft.endMin)),
            });
          }
          return null;
        });
      }
    };

    window.addEventListener('pointermove', onMove, { passive: true });
    window.addEventListener('touchmove', onTouchMove, { passive: false });
    window.addEventListener('pointerup', onUp);
    window.addEventListener('pointercancel', onUp);
  };

  // Drag block to reschedule time (auto-avoid overlap on release)
  const onBlockPointerDown = (e: React.PointerEvent<HTMLDivElement>, task: ScheduleDto) => {
    if ((e.target as HTMLElement).closest('[data-tl-resize]')) return;
    e.stopPropagation();
    const startMin0 = tryParseClockMinutes(task.start) ?? 0;
    const endMin0 = tryParseClockMinutes(task.end) ?? startMin0 + 60;
    const duration = Math.max(15, endMin0 - startMin0);
    const startClientY = e.clientY;
    let moved = false;
    let activeDrag = false;
    let latestStart = startMin0;

    const timer = window.setTimeout(() => {
      activeDrag = true;
      hapticSnap();
      setMoveDraft({ id: task.id, startMin: startMin0, endMin: endMin0, kind: 'move' });
    }, 220);

    const onMove = (ev: PointerEvent) => {
      const dy = ev.clientY - startClientY;
      if (!activeDrag) {
        if (Math.abs(dy) > 10) window.clearTimeout(timer);
        return;
      }
      moved = true;
      const nextStart = snap15(startMin0 + dy / pxPerMin);
      const clampedStart = Math.max(0, Math.min(24 * 60 - 1 - duration, nextStart));
      latestStart = clampedStart;
      setMoveDraft({ id: task.id, startMin: clampedStart, endMin: clampedStart + duration, kind: 'move' });
    };

    const onTouchMove = (ev: TouchEvent) => {
      if (activeDrag) ev.preventDefault();
    };

    const onUp = () => {
      window.clearTimeout(timer);
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('touchmove', onTouchMove);
      window.removeEventListener('pointerup', onUp);
      window.removeEventListener('pointercancel', onUp);
      if (activeDrag) {
        setMoveDraft(null);
        const others = getTimedBlocksForDate(activeSchedules, selectedDate, task.id);
        const slot = findFreeStart(others, latestStart, duration, 15);
        moveScheduleTime(
          task.id,
          selectedDate,
          formatClockMinutes(slot.startMinutes),
          formatClockMinutes(slot.endMinutes),
        );
        hapticSnap();
        if (slot.startMinutes !== latestStart) {
          showToast(`已自动避让重叠至 ${formatClockMinutes(slot.startMinutes)}–${formatClockMinutes(slot.endMinutes)}`);
        }
      } else if (!moved) {
        hapticTap();
        if (selectedBlockId === task.id) {
          onOpenEditor({ mode: 'edit', id: task.id });
        } else {
          setSelectedBlockId(task.id);
        }
      }
    };

    window.addEventListener('pointermove', onMove, { passive: true });
    window.addEventListener('touchmove', onTouchMove, { passive: false });
    window.addEventListener('pointerup', onUp);
    window.addEventListener('pointercancel', onUp);
  };

  // Drag top ('start') or bottom ('end') resize handle to adjust start/end bidirectionally
  const onResizePointerDown = (
    e: React.PointerEvent<HTMLDivElement>,
    task: ScheduleDto,
    edge: 'start' | 'end',
  ) => {
    e.stopPropagation();
    e.preventDefault();
    (e.currentTarget as HTMLElement).setPointerCapture?.(e.pointerId);
    const startMin0 = tryParseClockMinutes(task.start) ?? 0;
    const endMin0 = tryParseClockMinutes(task.end) ?? startMin0 + 60;
    const startClientY = e.clientY;
    let latestStart = startMin0;
    let latestEnd = endMin0;
    hapticSnap();
    setMoveDraft({
      id: task.id,
      startMin: startMin0,
      endMin: endMin0,
      kind: edge === 'start' ? 'resize-start' : 'resize-end',
    });

    const onMove = (ev: PointerEvent) => {
      const deltaMin = (ev.clientY - startClientY) / pxPerMin;
      const next = computeResizedRange(startMin0, endMin0, deltaMin, edge, 15);
      if (next.startMinutes !== latestStart || next.endMinutes !== latestEnd) {
        hapticTap();
      }
      latestStart = next.startMinutes;
      latestEnd = next.endMinutes;
      setMoveDraft({
        id: task.id,
        startMin: latestStart,
        endMin: latestEnd,
        kind: edge === 'start' ? 'resize-start' : 'resize-end',
      });
    };

    const onTouchMove = (ev: TouchEvent) => {
      ev.preventDefault();
    };

    const onUp = () => {
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('touchmove', onTouchMove);
      window.removeEventListener('pointerup', onUp);
      window.removeEventListener('pointercancel', onUp);
      setMoveDraft(null);
      if (latestStart !== startMin0 || latestEnd !== endMin0) {
        moveScheduleTime(
          task.id,
          selectedDate,
          formatClockMinutes(latestStart),
          formatClockMinutes(latestEnd),
        );
        hapticSnap();
      }
    };

    window.addEventListener('pointermove', onMove, { passive: true });
    window.addEventListener('touchmove', onTouchMove, { passive: false });
    window.addEventListener('pointerup', onUp);
    window.addEventListener('pointercancel', onUp);
  };

  const applyQuickPreset = (preset: PresetDto) => {
    hapticSnap();
    const existing = getTimedBlocksForDate(activeSchedules, selectedDate);
    const preferred = selectedDate === todayStr ? Math.ceil(currentMinutesOfDay() / 15) * 15 : 9 * 60;
    const slot = findFreeStart(existing, preferred, preset.durationMinutes, 15);
    upsertSchedule({
      title: preset.title,
      note: preset.note,
      due: selectedDate,
      start: formatClockMinutes(slot.startMinutes),
      end: formatClockMinutes(slot.endMinutes),
      remind: preset.remind ?? preferences.defaultRemind,
      urgent: preset.urgent,
      important: preset.important,
      goalId: preset.goalId,
      goalRefs: preset.goalRefs,
      tagIds: preset.tagIds,
      personIds: preset.personIds,
      locationIds: preset.locationIds,
    });
    showToast(`已排入 ${formatClockMinutes(slot.startMinutes)}–${formatClockMinutes(slot.endMinutes)}`);
    scrollRef.current?.scrollTo({ top: Math.max(0, (slot.startMinutes - 60) * pxPerMin), behavior: 'smooth' });
  };

  const selectedParts = parseLocalDate(selectedDate);
  const subtitle = selectedParts ? `${selectedParts.year}年${selectedParts.month}月` : '';
  const showNowLine = selectedDate === todayStr;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      {/* Top fixed chrome */}
      <div style={{ flexShrink: 0 }}>
        <GlassHeader
          title="时间轴"
          subtitle={subtitle}
          scrollTop={scrollTop > 12 ? 50 : 0}
          isDark={isDark}
          syncing={syncing}
          hasCloudSync={hasCloudConfig}
          onSearch={onOpenSearch}
          onToggleTheme={cycleThemeQuick}
          onSync={() => void triggerSyncNow()}
          onSettings={onOpenSettings}
        />

        {/* 10-day horizontal strip */}
        <div
          className="no-scrollbar"
          style={{
            display: 'flex',
            gap: 6,
            overflowX: 'auto',
            padding: '2px 14px 8px',
          }}
        >
          {weekDates.map((dStr) => {
            const p = parseLocalDate(dStr)!;
            const active = dStr === selectedDate;
            const isToday = dStr === todayStr;
            const hasDot = dateHasTasks.has(dStr);
            return (
              <button
                key={dStr}
                onClick={() => {
                  hapticTap();
                  setSelectedDate(dStr);
                }}
                style={{
                  flex: '0 0 auto',
                  width: 46,
                  height: 58,
                  borderRadius: 15,
                  display: 'flex',
                  flexDirection: 'column',
                  alignItems: 'center',
                  justifyContent: 'center',
                  gap: 3,
                  background: active
                    ? 'linear-gradient(145deg, var(--accent) 0%, var(--accent-strong) 100%)'
                    : isToday
                      ? 'var(--accent-tint)'
                      : 'var(--glass-card)',
                  border: active
                    ? '1px solid rgba(255,255,255,0.3)'
                    : isToday
                      ? '1px solid rgba(82,124,230,0.36)'
                      : '1px solid var(--glass-border-subtle)',
                  color: active ? '#fff' : isToday ? 'var(--accent)' : 'var(--text-primary)',
                  boxShadow: active ? '0 8px 18px -6px var(--accent-glow)' : 'var(--card-shadow)',
                  transition: 'all 170ms cubic-bezier(0.2, 0.9, 0.3, 1)',
                }}
              >
                <span style={{ fontSize: 10.5, fontWeight: 540, opacity: active ? 0.88 : 0.65 }}>
                  {weekdayShortZh(dStr)}
                </span>
                <span className="tnum" style={{ fontSize: 15.5, fontWeight: 700, lineHeight: 1 }}>
                  {p.day}
                </span>
                <span
                  style={{
                    width: 4.5,
                    height: 4.5,
                    borderRadius: 99,
                    background: active ? '#fff' : 'var(--accent)',
                    opacity: hasDot ? 1 : 0,
                  }}
                />
              </button>
            );
          })}
        </div>

        {/* Action & quick preset strip */}
        <div
          className="no-scrollbar"
          style={{
            display: 'flex',
            alignItems: 'center',
            gap: 6,
            overflowX: 'auto',
            padding: '0 14px 9px',
            borderBottom: '1px solid var(--divider)',
          }}
        >
          <button
            className="pill-btn accent-soft"
            style={{ height: 30, fontSize: 11.5, padding: '0 10px' }}
            onClick={() => {
              hapticTap();
              scrollToNow(true);
            }}
          >
            <LocateFixed size={12.5} />
            今日今时
          </button>

          <button
            className="pill-btn"
            style={{ height: 30, fontSize: 11.5, padding: '0 10px' }}
            onClick={() => {
              hapticTap();
              const order: ZoomMode[] = ['compact', 'standard', 'fine'];
              setZoom(order[(order.indexOf(zoom) + 1) % order.length]);
            }}
          >
            {zoom === 'compact' ? '紧凑' : zoom === 'standard' ? '标准' : '精细'}
          </button>

          {activePresets.map((preset) => (
            <button
              key={preset.id}
              onClick={() => applyQuickPreset(preset)}
              className="pill-btn"
              style={{
                height: 30,
                fontSize: 11.5,
                padding: '0 10px',
                background: 'var(--glass-card)',
              }}
            >
              <Sparkles size={11} style={{ color: 'var(--accent)' }} />
              {preset.title}
              <span className="tnum" style={{ opacity: 0.65 }}>{preset.durationMinutes}m</span>
            </button>
          ))}

          <button
            className="pill-btn"
            style={{ height: 30, width: 30, padding: 0 }}
            aria-label="管理快捷卡片"
            onClick={() => {
              hapticTap();
              onOpenPresetsManager();
            }}
          >
            <Settings2 size={13} />
          </button>
        </div>

        {/* All-day chips row if any */}
        {daySchedules.allDay.length > 0 && (
          <div
            className="no-scrollbar"
            style={{
              display: 'flex',
              alignItems: 'center',
              gap: 6,
              overflowX: 'auto',
              padding: '7px 14px',
              background: 'var(--surface-3)',
              borderBottom: '1px solid var(--divider)',
            }}
          >
            <span style={{ fontSize: 10.5, fontWeight: 650, color: 'var(--text-tertiary)', flexShrink: 0 }}>全天</span>
            {daySchedules.allDay.map((s) => (
              <button
                key={s.id}
                onClick={() => onOpenEditor({ mode: 'edit', id: s.id })}
                style={{
                  flex: '0 0 auto',
                  padding: '3px 9px',
                  borderRadius: 8,
                  fontSize: 11.5,
                  fontWeight: 560,
                  background: 'var(--glass-card)',
                  border: '1px solid var(--glass-border-subtle)',
                  color: s.done ? 'var(--text-tertiary)' : 'var(--text-primary)',
                  textDecoration: s.done ? 'line-through' : 'none',
                }}
              >
                {s.title}
              </button>
            ))}
          </div>
        )}
      </div>

      {/* Scrollable 24-hour vertical timeline canvas */}
      <div
        ref={scrollRef}
        className="scroll-pane"
        onScroll={(e) => setScrollTop(e.currentTarget.scrollTop)}
        style={{ padding: '12px 14px var(--content-bottom-pad)' }}
      >
        <div
          ref={canvasRef}
          onPointerDown={onCanvasPointerDown}
          style={{
            position: 'relative',
            height: totalHeight,
            marginLeft: 48,
            touchAction: 'pan-y',
          }}
        >
          {/* Work hours subtle highlight bands */}
          {workRanges.map((r, i) => (
            <div
              key={i}
              style={{
                position: 'absolute',
                left: 0,
                right: 0,
                top: r.startMinutes * pxPerMin,
                height: (r.endMinutes - r.startMinutes) * pxPerMin,
                background: 'var(--work-hours-bg)',
                borderTop: '1px solid var(--work-hours-border)',
                borderBottom: '1px solid var(--work-hours-border)',
                borderRadius: 10,
                pointerEvents: 'none',
              }}
            />
          ))}

          {/* Hour gridlines & labels */}
          {HOURS.map((h) => (
            <div
              key={h}
              style={{
                position: 'absolute',
                left: 0,
                right: 0,
                top: h * pxPerHour,
                height: pxPerHour,
                borderTop: '1px solid var(--divider)',
                pointerEvents: 'none',
              }}
            >
              <span
                className="tnum"
                style={{
                  position: 'absolute',
                  left: -48,
                  top: -8,
                  width: 40,
                  textAlign: 'right',
                  fontSize: 11,
                  fontWeight: 540,
                  color: 'var(--text-tertiary)',
                }}
              >
                {String(h).padStart(2, '0')}:00
              </span>
            </div>
          ))}

          {/* Current time indicator */}
          {showNowLine && (
            <div
              style={{
                position: 'absolute',
                left: -6,
                right: 0,
                top: nowMin * pxPerMin,
                zIndex: 18,
                pointerEvents: 'none',
                display: 'flex',
                alignItems: 'center',
              }}
            >
              <span
                className="tnum"
                style={{
                  position: 'absolute',
                  left: -46,
                  padding: '1.5px 5px',
                  borderRadius: 999,
                  background: 'var(--accent)',
                  color: '#fff',
                  fontSize: 9.5,
                  fontWeight: 700,
                  boxShadow: '0 2px 8px var(--accent-glow)',
                }}
              >
                {formatClockMinutes(nowMin)}
              </span>
              <span
                style={{
                  width: 8,
                  height: 8,
                  borderRadius: 999,
                  background: 'var(--accent)',
                  boxShadow: '0 0 10px var(--accent-glow)',
                  flexShrink: 0,
                }}
              />
              <div
                style={{
                  flex: '1 1 auto',
                  height: 2,
                  background: 'var(--accent)',
                  boxShadow: '0 0 8px var(--accent-glow)',
                }}
              />
            </div>
          )}

          {/* Drag-to-create preview block */}
          {createDraft && (
            <div
              style={{
                position: 'absolute',
                left: 4,
                right: 4,
                top: createDraft.startMin * pxPerMin,
                height: Math.max(22, (createDraft.endMin - createDraft.startMin) * pxPerMin),
                borderRadius: 12,
                background: 'var(--accent-tint-strong)',
                border: '1.5px dashed var(--accent)',
                padding: '6px 10px',
                zIndex: 25,
                pointerEvents: 'none',
              }}
            >
              <span className="tnum" style={{ fontSize: 12, fontWeight: 680, color: 'var(--accent)' }}>
                新建 {formatClockMinutes(createDraft.startMin)}–{formatClockMinutes(Math.min(1439, createDraft.endMin))}
              </span>
            </div>
          )}

          {/* Scheduled time blocks */}
          {layoutSlots.map((slot) => {
            const task = daySchedules.timed.find((s) => s.id === slot.id);
            if (!task) return null;
            const firstTag = task.tagIds.map((id) => tagMap.get(id)).find(Boolean);
            const firstGoal = goalMap.get(task.goalRefs?.[0]?.goalId ?? task.goalId ?? '');
            const blockColor = firstTag?.color || firstGoal?.color || '#527CE6';
            const selected = selectedBlockId === task.id;
            const isBeingDragged = moveDraft?.id === task.id;
            const widthPct = 100 / slot.columnCount;
            const leftPct = widthPct * slot.columnIndex;
            const heightPx = Math.max(26, (slot.endMinutes - slot.startMinutes) * pxPerMin - 2);

            return (
              <div
                key={task.id}
                data-tl-block="1"
                onPointerDown={(e) => onBlockPointerDown(e, task)}
                style={{
                  position: 'absolute',
                  top: slot.startMinutes * pxPerMin + 1,
                  height: heightPx,
                  left: `calc(${leftPct}% + 2px)`,
                  width: `calc(${widthPct}% - 4px)`,
                  zIndex: isBeingDragged ? 30 : selected ? 20 : 10,
                  overflow: selected || isBeingDragged ? 'visible' : 'hidden',
                  cursor: 'grab',
                  userSelect: 'none',
                  transform: isBeingDragged && moveDraft?.kind === 'move' ? 'scale(1.02)' : 'scale(1)',
                  transition: isBeingDragged ? 'none' : 'transform 150ms ease',
                }}
              >
                {/* Clipped frosted block surface */}
                <div
                  style={{
                    position: 'absolute',
                    inset: 0,
                    borderRadius: 12,
                    overflow: 'hidden',
                    padding: heightPx < 36 ? '3px 8px' : '6px 10px',
                    background: task.done ? 'var(--surface-3)' : `${blockColor}22`,
                    backdropFilter: 'blur(12px)',
                    WebkitBackdropFilter: 'blur(12px)',
                    borderTop: selected
                      ? `1.5px solid ${blockColor}`
                      : `1px solid ${task.done ? 'var(--border-subtle)' : blockColor + '55'}`,
                    borderRight: selected
                      ? `1.5px solid ${blockColor}`
                      : `1px solid ${task.done ? 'var(--border-subtle)' : blockColor + '55'}`,
                    borderBottom: selected
                      ? `1.5px solid ${blockColor}`
                      : `1px solid ${task.done ? 'var(--border-subtle)' : blockColor + '55'}`,
                    borderLeft: `3.5px solid ${task.done ? 'var(--text-disabled)' : blockColor}`,
                    boxShadow: isBeingDragged ? 'var(--card-shadow-lift)' : '0 2px 10px -4px rgba(20,26,38,0.12)',
                    opacity: task.done ? 0.65 : 1,
                    transition: isBeingDragged ? 'none' : 'box-shadow 150ms ease',
                  }}
                >
                  <div style={{ display: 'flex', alignItems: 'center', gap: 5, minWidth: 0 }}>
                    {task.done && <Check size={11} style={{ color: 'var(--success)', flexShrink: 0 }} />}
                    <span
                      style={{
                        fontSize: 12.5,
                        fontWeight: 640,
                        color: 'var(--text-primary)',
                        textDecoration: task.done ? 'line-through' : 'none',
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap',
                      }}
                    >
                      {task.title}
                    </span>
                  </div>
                  {heightPx >= 42 && (
                    <div
                      className="tnum"
                      style={{
                        fontSize: 10.5,
                        fontWeight: 540,
                        color: 'var(--text-secondary)',
                        marginTop: 2,
                      }}
                    >
                      {formatClockMinutes(slot.startMinutes)}–{formatClockMinutes(slot.endMinutes)}
                      {selected && <span style={{ marginLeft: 6, color: blockColor }}>拖上下边调时长 · 再点编辑</span>}
                    </div>
                  )}
                </div>

                {/* Live floating time preview pill during drag or resize */}
                {isBeingDragged && moveDraft && (
                  <div
                    className="tnum"
                    style={{
                      position: 'absolute',
                      left: '50%',
                      transform: 'translateX(-50%)',
                      top: slot.startMinutes < 60 ? heightPx + 10 : -34,
                      zIndex: 40,
                      pointerEvents: 'none',
                      whiteSpace: 'nowrap',
                      padding: '4px 10px',
                      borderRadius: 999,
                      background: 'var(--island-bg)',
                      color: 'var(--island-text)',
                      border: '1px solid var(--island-border)',
                      boxShadow: '0 8px 20px -6px rgba(0, 0, 0, 0.45)',
                      fontSize: 11.5,
                      fontWeight: 680,
                    }}
                  >
                    {formatClockMinutes(moveDraft.startMin)}–{formatClockMinutes(moveDraft.endMin)} · {moveDraft.endMin - moveDraft.startMin}m
                  </div>
                )}

                {/* Bidirectional top ('start') & bottom ('end') resize handles when selected */}
                {selected && (
                  <>
                    <div
                      data-tl-resize="start"
                      aria-label="拖动调整开始时间"
                      onPointerDown={(e) => onResizePointerDown(e, task, 'start')}
                      style={{
                        position: 'absolute',
                        left: 0,
                        right: 0,
                        top: -13,
                        height: 26,
                        zIndex: 5,
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'center',
                        cursor: 'ns-resize',
                        touchAction: 'none',
                      }}
                    >
                      <span
                        style={{
                          width: 34,
                          height: 6,
                          borderRadius: 99,
                          background: '#ffffff',
                          border: `2px solid ${blockColor}`,
                          boxShadow: '0 2px 8px rgba(20,26,38,0.24)',
                        }}
                      />
                    </div>
                    <div
                      data-tl-resize="end"
                      aria-label="拖动调整结束时间"
                      onPointerDown={(e) => onResizePointerDown(e, task, 'end')}
                      style={{
                        position: 'absolute',
                        left: 0,
                        right: 0,
                        bottom: -13,
                        height: 26,
                        zIndex: 5,
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'center',
                        cursor: 'ns-resize',
                        touchAction: 'none',
                      }}
                    >
                      <span
                        style={{
                          width: 34,
                          height: 6,
                          borderRadius: 99,
                          background: '#ffffff',
                          border: `2px solid ${blockColor}`,
                          boxShadow: '0 2px 8px rgba(20,26,38,0.24)',
                        }}
                      />
                    </div>
                  </>
                )}
              </div>
            );
          })}

          {/* Empty hint helper */}
          {daySchedules.timed.length === 0 && (
            <div
              style={{
                position: 'absolute',
                top: 9.5 * pxPerHour,
                left: 12,
                right: 12,
                padding: '14px 16px',
                borderRadius: 14,
                border: '1px dashed var(--border-strong)',
                textAlign: 'center',
                fontSize: 12.5,
                color: 'var(--text-tertiary)',
                pointerEvents: 'none',
              }}
            >
              按住空白时间段拖出日程，或轻点上方快捷卡片一键排期
            </div>
          )}
        </div>
      </div>

      {/* Subtle floating add hint button inside timeline corner */}
      <button
        onClick={() => {
          hapticTap();
          const base = selectedDate === todayStr ? Math.ceil(currentMinutesOfDay() / 15) * 15 : 9 * 60;
          const free = findFreeStart(getTimedBlocksForDate(activeSchedules, selectedDate), base, 45, 15);
          onOpenEditor({
            mode: 'schedule',
            due: selectedDate,
            start: formatClockMinutes(free.startMinutes),
            end: formatClockMinutes(free.endMinutes),
          });
        }}
        className="glass-surface"
        aria-label="排入空档日程"
        style={{
          position: 'fixed',
          left: 16,
          bottom: 'calc(var(--dock-height) + var(--dock-bottom-gap) + 12px)',
          zIndex: 35,
          height: 34,
          padding: '0 11px',
          borderRadius: 999,
          display: 'inline-flex',
          alignItems: 'center',
          gap: 5,
          fontSize: 12,
          fontWeight: 600,
          color: 'var(--accent)',
        }}
      >
        <Plus size={14} /> 排空档
      </button>
    </div>
  );
}
