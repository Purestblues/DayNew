import { useRef, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import {
  AlertCircle,
  Bell,
  CalendarArrowUp,
  Check,
  Clock,
  Edit3,
  Flame,
  GripVertical,
  MapPin,
  Repeat,
  Star,
  Timer,
  Trash2,
  User,
  X,
} from 'lucide-react';
import { formatShortDateZh, todayLocalDateStr } from '../../core/dateUtils';
import { isDueOverdue, parseDue } from '../../core/deadlineRules';
import { formatRemindLabel } from '../../core/remindRules';
import { normalizeRepeat } from '../../core/repeatRules';
import {
  isScheduleEnded,
  type GoalDto,
  type LocationDto,
  type PersonDto,
  type ScheduleDto,
  type TagDto,
} from '../../core/types';
import { hapticComplete, hapticSnap, hapticTap } from '../../utils/haptics';

interface SwipeableTaskCardProps {
  schedule: ScheduleDto;
  goal?: GoalDto;
  subgoalTitle?: string;
  tags: TagDto[];
  persons: PersonDto[];
  locations: LocationDto[];
  todayStr?: string;
  showDateBadge?: boolean;
  expanded: boolean;
  onToggleExpand: () => void;
  onToggleDone: () => void;
  onToggleFailed: () => void;
  onMoveToDate: (date: string | null) => void;
  onStartFocus: () => void;
  onEdit: () => void;
  onDelete: () => void;
  /** Optional drag handle callback for long-press / handle reordering & lane dragging */
  onDragHandleStart?: (e: React.PointerEvent<HTMLElement>, schedule: ScheduleDto) => void;
  isDragging?: boolean;
}

const SWIPE_ACTION_WIDTH = 136;
const SWIPE_TRIGGER_RIGHT = 92;
const SWIPE_TRIGGER_LEFT = -112;

export function SwipeableTaskCard({
  schedule,
  goal,
  subgoalTitle,
  tags,
  persons,
  locations,
  todayStr = todayLocalDateStr(),
  showDateBadge = true,
  expanded,
  onToggleExpand,
  onToggleDone,
  onToggleFailed,
  onMoveToDate,
  onStartFocus,
  onEdit,
  onDelete,
  onDragHandleStart,
  isDragging = false,
}: SwipeableTaskCardProps) {
  const [offsetX, setOffsetX] = useState(0);
  const [swiping, setSwiping] = useState(false);
  const startRef = useRef<{ x: number; y: number; locked: 'none' | 'h' | 'v'; baseOffset: number } | null>(null);

  const ended = isScheduleEnded(schedule);
  const parsed = parseDue(schedule.due);
  const overdue = !ended && isDueOverdue(parsed.date, parsed.dueTimeMinutes);
  const hasTimeRange = Boolean(schedule.start && schedule.end);
  const repeatLabel = normalizeRepeat(schedule.repeat);
  const remindText = schedule.remind
    ? formatRemindLabel(schedule.remind, {
        isDeadlineOnly: !hasTimeRange && Boolean(parsed.dueTimeText),
        isDateOnly: !hasTimeRange && !parsed.dueTimeText,
      })
    : '';

  const onTouchStart = (e: React.TouchEvent<HTMLDivElement>) => {
    if (isDragging) return;
    const t = e.touches[0];
    startRef.current = { x: t.clientX, y: t.clientY, locked: 'none', baseOffset: offsetX };
  };

  const onTouchMove = (e: React.TouchEvent<HTMLDivElement>) => {
    const st = startRef.current;
    if (!st) return;
    const t = e.touches[0];
    const dx = t.clientX - st.x;
    const dy = t.clientY - st.y;

    if (st.locked === 'none') {
      if (Math.abs(dx) > 9 && Math.abs(dx) > Math.abs(dy) * 1.25) {
        st.locked = 'h';
        setSwiping(true);
      } else if (Math.abs(dy) > 9) {
        st.locked = 'v';
        return;
      } else {
        return;
      }
    }

    if (st.locked !== 'h') return;
    const next = Math.max(-SWIPE_ACTION_WIDTH - 28, Math.min(118, st.baseOffset + dx));
    setOffsetX(next);
  };

  const onTouchEnd = () => {
    const st = startRef.current;
    startRef.current = null;
    if (!st || st.locked !== 'h') return;
    setSwiping(false);

    if (offsetX >= SWIPE_TRIGGER_RIGHT) {
      hapticComplete();
      setOffsetX(0);
      onToggleDone();
      return;
    }
    if (offsetX <= SWIPE_TRIGGER_LEFT) {
      hapticSnap();
      setOffsetX(0);
      onDelete();
      return;
    }
    if (offsetX < -44) {
      setOffsetX(-SWIPE_ACTION_WIDTH);
      return;
    }
    setOffsetX(0);
  };

  const dateText = (() => {
    if (!parsed.date) return '未定日期';
    const dLabel = formatShortDateZh(parsed.date, todayStr);
    if (hasTimeRange) return `${showDateBadge ? dLabel + ' · ' : ''}${schedule.start}–${schedule.end}`;
    if (parsed.dueTimeText) return `${dLabel} ${parsed.dueTimeText} 截止`;
    return showDateBadge ? dLabel : '';
  })();

  const isRightRevealed = offsetX > 10;
  const isLeftRevealed = offsetX < -10;

  return (
    <motion.div
      layout="position"
      initial={{ opacity: 0, y: 8, scale: 0.985 }}
      animate={{ opacity: isDragging ? 0.35 : 1, y: 0, scale: isDragging ? 0.97 : 1 }}
      exit={{ opacity: 0, height: 0, marginBottom: 0, scale: 0.96, overflow: 'hidden' }}
      transition={{ duration: 0.2, ease: [0.22, 1, 0.36, 1] }}
      style={{
        position: 'relative',
        borderRadius: 'var(--radius-md)',
        overflow: 'hidden',
        marginBottom: 9,
      }}
    >
      {/* Background swipe actions */}
      {isRightRevealed && (
        <div
          style={{
            position: 'absolute',
            inset: 0,
            background: schedule.done ? 'var(--warning)' : 'var(--success)',
            display: 'flex',
            alignItems: 'center',
            paddingLeft: 18,
            gap: 6,
            color: '#fff',
            fontSize: 13.5,
            fontWeight: 640,
            borderRadius: 'var(--radius-md)',
          }}
        >
          <Check size={18} strokeWidth={2.6} />
          <span>{offsetX >= SWIPE_TRIGGER_RIGHT ? '松手完成' : schedule.done ? '标为待办' : '完成'}</span>
        </div>
      )}

      {isLeftRevealed && (
        <div
          style={{
            position: 'absolute',
            inset: 0,
            display: 'flex',
            alignItems: 'stretch',
            justifyContent: 'flex-end',
            borderRadius: 'var(--radius-md)',
            overflow: 'hidden',
          }}
        >
          <button
            onClick={() => {
              hapticTap();
              setOffsetX(0);
              onStartFocus();
            }}
            style={{
              width: 46,
              background: 'var(--accent)',
              color: '#fff',
              display: 'flex',
              flexDirection: 'column',
              alignItems: 'center',
              justifyContent: 'center',
              gap: 3,
              fontSize: 10.5,
              fontWeight: 600,
            }}
          >
            <Timer size={15} />
            专注
          </button>
          <button
            onClick={() => {
              hapticSnap();
              setOffsetX(0);
              const tomorrow = new Date();
              tomorrow.setDate(tomorrow.getDate() + 1);
              const str = `${tomorrow.getFullYear()}-${String(tomorrow.getMonth() + 1).padStart(2, '0')}-${String(tomorrow.getDate()).padStart(2, '0')}`;
              onMoveToDate(str);
            }}
            style={{
              width: 45,
              background: 'var(--warning)',
              color: '#fff',
              display: 'flex',
              flexDirection: 'column',
              alignItems: 'center',
              justifyContent: 'center',
              gap: 3,
              fontSize: 10.5,
              fontWeight: 600,
            }}
          >
            <CalendarArrowUp size={15} />
            明天
          </button>
          <button
            onClick={() => {
              hapticSnap();
              setOffsetX(0);
              onDelete();
            }}
            style={{
              width: 45,
              background: 'var(--danger)',
              color: '#fff',
              display: 'flex',
              flexDirection: 'column',
              alignItems: 'center',
              justifyContent: 'center',
              gap: 3,
              fontSize: 10.5,
              fontWeight: 600,
            }}
          >
            <Trash2 size={15} />
            删除
          </button>
        </div>
      )}

      {/* Main Glass Card */}
      <div
        className="glass-card"
        onTouchStart={onTouchStart}
        onTouchMove={onTouchMove}
        onTouchEnd={onTouchEnd}
        style={{
          position: 'relative',
          zIndex: 1,
          transform: `translate3d(${offsetX}px, 0, 0)`,
          transition: swiping ? 'none' : 'transform 260ms cubic-bezier(0.22, 1.05, 0.36, 1)',
          opacity: ended ? 0.66 : 1,
          borderColor: overdue ? 'rgba(191, 97, 106, 0.38)' : undefined,
        }}
      >
        <div
          style={{
            display: 'flex',
            alignItems: 'flex-start',
            gap: 10,
            padding: '12px 12px 12px 12px',
          }}
        >
          {/* Check / Fail circle */}
          <button
            aria-label={schedule.done ? '标为待办' : '标为完成'}
            onClick={(e) => {
              e.stopPropagation();
              if (schedule.done || schedule.failed) {
                hapticTap();
              } else {
                hapticComplete();
              }
              onToggleDone();
            }}
            style={{
              width: 28,
              height: 28,
              margin: '-3px 0 -3px -3px',
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'center',
              flexShrink: 0,
            }}
          >
            <span
              style={{
                width: 21,
                height: 21,
                borderRadius: 999,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                border: schedule.done
                  ? 'none'
                  : schedule.failed
                    ? 'none'
                    : overdue
                      ? '2px solid var(--danger)'
                      : schedule.urgent
                        ? '2px solid var(--warning)'
                        : '1.8px solid var(--border-strong)',
                background: schedule.done
                  ? 'var(--success)'
                  : schedule.failed
                    ? 'var(--danger)'
                    : 'transparent',
                color: '#fff',
                transition: 'all 180ms cubic-bezier(0.22, 1.2, 0.36, 1)',
              }}
            >
              {schedule.done && <Check size={13} strokeWidth={3} />}
              {schedule.failed && !schedule.done && <X size={13} strokeWidth={3} />}
            </span>
          </button>

          {/* Content area (tap to expand) */}
          <div
            onClick={() => {
              if (offsetX !== 0) {
                setOffsetX(0);
                return;
              }
              hapticTap();
              onToggleExpand();
            }}
            style={{
              flex: '1 1 auto',
              minWidth: 0,
              cursor: 'pointer',
            }}
          >
            {/* Title row */}
            <div style={{ display: 'flex', alignItems: 'center', gap: 6, minWidth: 0 }}>
              {goal && (
                <span
                  title={goal.title}
                  style={{
                    width: 6.5,
                    height: 6.5,
                    borderRadius: 999,
                    background: goal.color || 'var(--accent)',
                    flexShrink: 0,
                    boxShadow: `0 0 6px ${goal.color || 'var(--accent)'}66`,
                  }}
                />
              )}
              <span
                style={{
                  fontSize: 15,
                  fontWeight: 560,
                  lineHeight: 1.32,
                  color: ended ? 'var(--text-tertiary)' : 'var(--text-primary)',
                  textDecoration: schedule.done ? 'line-through' : 'none',
                  overflow: 'hidden',
                  textOverflow: 'ellipsis',
                  whiteSpace: expanded ? 'normal' : 'nowrap',
                  flex: '1 1 auto',
                }}
              >
                {schedule.title || '未命名日程'}
              </span>
              {schedule.urgent && !ended && (
                <Flame size={13} style={{ color: 'var(--danger)', flexShrink: 0 }} />
              )}
              {schedule.important && !ended && (
                <Star size={12.5} fill="currentColor" style={{ color: 'var(--warning)', flexShrink: 0 }} />
              )}
            </div>

            {/* Meta badges row */}
            {(dateText || repeatLabel || remindText || tags.length > 0 || persons.length > 0 || locations.length > 0 || schedule.failed) && (
              <div
                style={{
                  display: 'flex',
                  flexWrap: 'wrap',
                  alignItems: 'center',
                  gap: 6,
                  marginTop: 5,
                }}
              >
                {schedule.failed && (
                  <span
                    style={{
                      display: 'inline-flex',
                      alignItems: 'center',
                      gap: 3,
                      padding: '1.5px 6px',
                      borderRadius: 6,
                      fontSize: 11,
                      fontWeight: 600,
                      background: 'var(--danger-tint)',
                      color: 'var(--danger)',
                    }}
                  >
                    <AlertCircle size={10.5} /> 已失败
                  </span>
                )}
                {dateText && (
                  <span
                    className="tnum"
                    style={{
                      display: 'inline-flex',
                      alignItems: 'center',
                      gap: 3,
                      fontSize: 11.5,
                      fontWeight: overdue ? 620 : 500,
                      color: overdue ? 'var(--danger)' : hasTimeRange ? 'var(--accent)' : 'var(--text-tertiary)',
                      background: overdue ? 'var(--danger-tint)' : hasTimeRange ? 'var(--accent-tint)' : 'transparent',
                      padding: overdue || hasTimeRange ? '1.5px 6.5px' : 0,
                      borderRadius: 6,
                    }}
                  >
                    {hasTimeRange && <Clock size={10.5} />}
                    {dateText}
                  </span>
                )}
                {repeatLabel && (
                  <span
                    style={{
                      display: 'inline-flex',
                      alignItems: 'center',
                      gap: 2.5,
                      fontSize: 11,
                      color: 'var(--frost-teal)',
                      fontWeight: 540,
                    }}
                  >
                    <Repeat size={10.5} />
                    {repeatLabel}
                  </span>
                )}
                {remindText && remindText !== '不提醒' && !ended && (
                  <span
                    style={{
                      display: 'inline-flex',
                      alignItems: 'center',
                      gap: 2,
                      fontSize: 11,
                      color: 'var(--text-tertiary)',
                    }}
                  >
                    <Bell size={10} />
                  </span>
                )}
                {tags.slice(0, 3).map((tag) => (
                  <span
                    key={tag.id}
                    style={{
                      display: 'inline-flex',
                      alignItems: 'center',
                      gap: 4,
                      padding: '1.5px 6.5px',
                      borderRadius: 6,
                      fontSize: 11,
                      fontWeight: 560,
                      background: `${tag.color || '#527CE6'}1E`,
                      color: tag.color || 'var(--accent)',
                    }}
                  >
                    {tag.name}
                  </span>
                ))}
                {persons.slice(0, 2).map((p) => (
                  <span
                    key={p.id}
                    style={{
                      display: 'inline-flex',
                      alignItems: 'center',
                      gap: 2,
                      fontSize: 11,
                      color: 'var(--text-tertiary)',
                    }}
                  >
                    <User size={10} />
                    {p.name}
                  </span>
                ))}
                {locations.slice(0, 1).map((l) => (
                  <span
                    key={l.id}
                    style={{
                      display: 'inline-flex',
                      alignItems: 'center',
                      gap: 2,
                      fontSize: 11,
                      color: 'var(--text-tertiary)',
                    }}
                  >
                    <MapPin size={10} />
                    {l.name}
                  </span>
                ))}
              </div>
            )}
          </div>

          {/* Drag handle for lane/order drag */}
          {onDragHandleStart && (
            <div
              onPointerDown={(e) => onDragHandleStart(e, schedule)}
              title="按住拖动改档位或排序"
              style={{
                touchAction: 'none',
                width: 26,
                height: 28,
                marginRight: -6,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                color: 'var(--text-disabled)',
                cursor: 'grab',
                flexShrink: 0,
              }}
            >
              <GripVertical size={15} />
            </div>
          )}
        </div>

        {/* Expanded accordion details & quick actions */}
        <AnimatePresence initial={false}>
          {expanded && (
            <motion.div
              initial={{ height: 0, opacity: 0 }}
              animate={{ height: 'auto', opacity: 1 }}
              exit={{ height: 0, opacity: 0 }}
              transition={{ duration: 0.22, ease: [0.22, 1, 0.36, 1] }}
              style={{ overflow: 'hidden' }}
            >
              <div
                style={{
                  borderTop: '1px solid var(--divider)',
                  padding: '10px 12px 11px 46px',
                  display: 'flex',
                  flexDirection: 'column',
                  gap: 9,
                }}
              >
                {(schedule.note || goal) && (
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
                    {goal && (
                      <div style={{ fontSize: 12, color: 'var(--text-secondary)', display: 'flex', alignItems: 'center', gap: 5 }}>
                        <span style={{ width: 6, height: 6, borderRadius: 99, background: goal.color || 'var(--accent)' }} />
                        <span>
                          目标：{goal.title}
                          {subgoalTitle ? ` / ${subgoalTitle}` : ''}
                        </span>
                      </div>
                    )}
                    {schedule.note && (
                      <div style={{ fontSize: 12.5, lineHeight: 1.5, color: 'var(--text-secondary)', whiteSpace: 'pre-wrap' }}>
                        {schedule.note}
                      </div>
                    )}
                    {remindText && remindText !== '不提醒' && (
                      <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)', display: 'flex', alignItems: 'center', gap: 4 }}>
                        <Bell size={11} /> 提醒：{remindText}
                      </div>
                    )}
                  </div>
                )}

                <div className="no-scrollbar" style={{ display: 'flex', gap: 6, overflowX: 'auto', paddingBottom: 2 }}>
                  <button
                    className="pill-btn accent-soft"
                    style={{ height: 29, padding: '0 10px', fontSize: 12 }}
                    onClick={() => {
                      hapticTap();
                      onStartFocus();
                    }}
                  >
                    <Timer size={12} /> 专注
                  </button>
                  <button
                    className="pill-btn"
                    style={{ height: 29, padding: '0 10px', fontSize: 12 }}
                    onClick={() => {
                      hapticTap();
                      onEdit();
                    }}
                  >
                    <Edit3 size={12} /> 编辑
                  </button>
                  <button
                    className="pill-btn"
                    style={{ height: 29, padding: '0 10px', fontSize: 12 }}
                    onClick={() => {
                      hapticSnap();
                      onMoveToDate(todayStr);
                    }}
                  >
                    今天
                  </button>
                  <button
                    className="pill-btn"
                    style={{ height: 29, padding: '0 10px', fontSize: 12 }}
                    onClick={() => {
                      hapticSnap();
                      const d = new Date();
                      d.setDate(d.getDate() + 1);
                      onMoveToDate(`${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`);
                    }}
                  >
                    明天
                  </button>
                  <button
                    className="pill-btn"
                    style={{ height: 29, padding: '0 10px', fontSize: 12 }}
                    onClick={() => {
                      hapticSnap();
                      onMoveToDate(null);
                    }}
                  >
                    未来
                  </button>
                  <button
                    className="pill-btn"
                    style={{
                      height: 29,
                      padding: '0 10px',
                      fontSize: 12,
                      color: schedule.failed ? 'var(--danger)' : 'var(--text-secondary)',
                      borderColor: schedule.failed ? 'rgba(191,97,106,0.35)' : undefined,
                    }}
                    onClick={() => {
                      hapticSnap();
                      onToggleFailed();
                    }}
                  >
                    {schedule.failed ? '取消失败' : '标为失败'}
                  </button>
                  <button
                    className="pill-btn"
                    style={{ height: 29, padding: '0 10px', fontSize: 12, color: 'var(--danger)' }}
                    onClick={() => {
                      hapticSnap();
                      onDelete();
                    }}
                  >
                    <Trash2 size={12} /> 删除
                  </button>
                </div>
              </div>
            </motion.div>
          )}
        </AnimatePresence>
      </div>
    </motion.div>
  );
}
