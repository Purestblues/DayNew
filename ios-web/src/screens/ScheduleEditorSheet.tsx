import { useEffect, useMemo, useState } from 'react';
import { Bell, Calendar, Clock, Flame, Plus, Repeat, Star, Trash2 } from 'lucide-react';
import { addDays } from '../core/dateUtils';
import { formatClockMinutes, formatDue, parseDue, tryParseClockMinutes } from '../core/deadlineRules';
import {
  REMIND_END,
  REMIND_PRE15,
  REMIND_PRE1D,
  REMIND_PRE3D,
  REMIND_PRE5,
  REMIND_PRE7D,
  REMIND_START,
  hasRemindNode,
  toggleRemindNode,
} from '../core/remindRules';
import { REPEAT_DAILY, REPEAT_MONTHLY, REPEAT_WEEKLY } from '../core/repeatRules';
import { findFreeStart, getTimedBlocksForDate, hasTimeOverlap } from '../core/timelineLayout';
import { useAppStore, type EditorSeedDraft } from '../state/AppStoreContext';
import { hapticComplete, hapticSnap, hapticTap } from '../utils/haptics';
import { BottomSheet } from '../components/ui/BottomSheet';
import { ConfirmDialog } from '../components/ui/ConfirmDialog';

interface ScheduleEditorSheetProps {
  seed: EditorSeedDraft | null;
  onClose: () => void;
}

const TAG_COLORS = ['#527CE6', '#5C9A64', '#C98A3E', '#7D5B8C', '#4C8CA0', '#BF616A'];

export function ScheduleEditorSheet({ seed, onClose }: ScheduleEditorSheetProps) {
  const store = useAppStore();

  const [title, setTitle] = useState('');
  const [note, setNote] = useState('');
  const [dueDate, setDueDate] = useState('');
  const [dueTime, setDueTime] = useState('');
  const [hasRange, setHasRange] = useState(false);
  const [start, setStart] = useState('09:00');
  const [end, setEnd] = useState('10:00');
  const [repeat, setRepeat] = useState('');
  const [remind, setRemind] = useState('');
  const [urgent, setUrgent] = useState(false);
  const [important, setImportant] = useState(false);
  const [status, setStatus] = useState<'todo' | 'done' | 'failed'>('todo');
  const [goalId, setGoalId] = useState<string>('');
  const [subNodeId, setSubNodeId] = useState<string>('');
  const [tagIds, setTagIds] = useState<string[]>([]);
  const [personIds, setPersonIds] = useState<string[]>([]);
  const [locationIds, setLocationIds] = useState<string[]>([]);
  const [dirty, setDirty] = useState(false);
  const [confirmDiscard, setConfirmDiscard] = useState(false);

  // Quick inline category creator
  const [quickTag, setQuickTag] = useState('');
  const [quickPerson, setQuickPerson] = useState('');
  const [quickLocation, setQuickLocation] = useState('');

  useEffect(() => {
    if (!seed) return;
    setDirty(false);
    setQuickTag('');
    setQuickPerson('');
    setQuickLocation('');
    if (seed.mode === 'edit' && seed.id) {
      const existing = store.activeSchedules.find((s) => s.id === seed.id);
      if (existing) {
        const parsed = parseDue(existing.due);
        setTitle(existing.title);
        setNote(existing.note);
        setDueDate(parsed.date ?? '');
        setDueTime(parsed.dueTimeText ?? '');
        const hr = Boolean(existing.start && existing.end);
        setHasRange(hr);
        setStart(existing.start ?? '09:00');
        setEnd(existing.end ?? '10:00');
        setRepeat(existing.repeat);
        setRemind(existing.remind);
        setUrgent(existing.urgent);
        setImportant(existing.important);
        setStatus(existing.done ? 'done' : existing.failed ? 'failed' : 'todo');
        const firstRef = existing.goalRefs?.[0];
        setGoalId(firstRef?.goalId ?? existing.goalId ?? '');
        setSubNodeId(firstRef?.nodeId ?? '');
        setTagIds(existing.tagIds);
        setPersonIds(existing.personIds);
        setLocationIds(existing.locationIds);
        return;
      }
    }
    const parsedSeed = parseDue(seed.due ?? null);
    setTitle(seed.title ?? '');
    setNote(seed.note ?? '');
    setDueDate(parsedSeed.date ?? (seed.mode === 'future' ? '' : store.todayStr));
    setDueTime(parsedSeed.dueTimeText ?? '');
    const hr = Boolean(seed.start && seed.end);
    setHasRange(hr);
    setStart(seed.start ?? '09:00');
    setEnd(seed.end ?? '10:00');
    setRepeat('');
    setRemind(seed.mode === 'future' ? '' : store.preferences.defaultRemind);
    setUrgent(false);
    setImportant(false);
    setStatus(seed.done ? 'done' : 'todo');
    setGoalId(seed.goalRefs?.[0]?.goalId ?? seed.goalId ?? '');
    setSubNodeId(seed.goalRefs?.[0]?.nodeId ?? '');
    setTagIds(seed.tagIds ?? []);
    setPersonIds(seed.personIds ?? []);
    setLocationIds(seed.locationIds ?? []);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [seed]);

  const mark = <T,>(setter: (v: T) => void) => (val: T) => {
    setter(val);
    setDirty(true);
  };

  const selectedGoal = useMemo(() => store.activeGoals.find((g) => g.id === goalId), [store.activeGoals, goalId]);

  const overlapDetected = useMemo(() => {
    if (!hasRange || !dueDate) return false;
    const sm = tryParseClockMinutes(start);
    const em = tryParseClockMinutes(end);
    if (sm === null || em === null || em <= sm) return false;
    return hasTimeOverlap(store.activeSchedules, dueDate, sm, em, seed?.id);
  }, [hasRange, dueDate, start, end, store.activeSchedules, seed?.id]);

  const fixOverlap = () => {
    const sm = tryParseClockMinutes(start) ?? 540;
    const em = tryParseClockMinutes(end) ?? 600;
    const dur = Math.max(15, em - sm);
    const slot = findFreeStart(getTimedBlocksForDate(store.activeSchedules, dueDate, seed?.id), sm, dur, 15);
    setStart(formatClockMinutes(slot.startMinutes));
    setEnd(formatClockMinutes(slot.endMinutes));
    setDirty(true);
    hapticSnap();
  };

  const applyDurationPreset = (mins: number) => {
    const sm = tryParseClockMinutes(start) ?? 540;
    const em = Math.min(23 * 60 + 59, sm + mins);
    setEnd(formatClockMinutes(em));
    setDirty(true);
    hapticTap();
  };

  const handleRequestClose = () => {
    if (dirty) {
      setConfirmDiscard(true);
    } else {
      onClose();
    }
  };

  const handleSave = () => {
    const cleanTitle = title.trim() || '未命名日程';
    const dueVal = dueDate ? formatDue(dueDate, hasRange ? null : dueTime || null) : null;
    const sm = hasRange ? tryParseClockMinutes(start) : null;
    const em = hasRange ? tryParseClockMinutes(end) : null;
    const validRange = hasRange && sm !== null && em !== null && em > sm;

    hapticComplete();
    store.upsertSchedule(
      {
        title: cleanTitle,
        note,
        due: dueVal,
        start: validRange ? formatClockMinutes(sm!) : null,
        end: validRange ? formatClockMinutes(em!) : null,
        repeat,
        remind,
        urgent,
        important,
        done: status === 'done',
        failed: status === 'failed',
        goalId: goalId || null,
        goalRefs: goalId ? [{ goalId, nodeId: subNodeId || null }] : [],
        tagIds,
        personIds,
        locationIds,
      },
      seed?.mode === 'edit' ? seed.id : undefined,
    );
    setDirty(false);
    onClose();
  };

  const sheetTitle = !seed
    ? ''
    : seed.mode === 'edit'
      ? '编辑日程'
      : seed.mode === 'future'
        ? '新建未来事项'
        : seed.mode === 'deadline'
          ? '新建截止事项'
          : '新建日程';

  const remindOptions = hasRange
    ? [
        { key: REMIND_PRE15, label: '提前15分' },
        { key: REMIND_PRE5, label: '提前5分' },
        { key: REMIND_START, label: '开始时' },
        { key: REMIND_END, label: '结束时' },
      ]
    : [
        { key: REMIND_PRE7D, label: '提前1周' },
        { key: REMIND_PRE3D, label: '提前3天' },
        { key: REMIND_PRE1D, label: '提前1天' },
        { key: REMIND_END, label: dueTime ? '截止时' : '当天09:00' },
      ];

  const toggleId = (list: string[], id: string, setter: (next: string[]) => void) => {
    hapticTap();
    setDirty(true);
    setter(list.includes(id) ? list.filter((x) => x !== id) : [...list, id]);
  };

  return (
    <>
      <BottomSheet
        open={Boolean(seed)}
        onClose={handleRequestClose}
        title={sheetTitle}
        height="91dvh"
        preventAccidentalDismiss
        leftAction={
          <button
            onClick={handleRequestClose}
            style={{
              fontSize: 15,
              fontWeight: 520,
              color: 'var(--text-secondary)',
              minHeight: 34,
              padding: '4px 6px',
            }}
          >
            取消
          </button>
        }
        rightAction={
          <button
            onClick={handleSave}
            style={{
              fontSize: 15,
              fontWeight: 680,
              color: 'var(--accent)',
              padding: '4px 10px',
              borderRadius: 99,
              background: 'var(--accent-tint)',
            }}
          >
            保存
          </button>
        }
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          {/* Title & Note */}
          <div className="ios-group">
            <div className="ios-group-row">
              <input
                type="text"
                value={title}
                onChange={(e) => mark(setTitle)(e.target.value)}
                placeholder="准备做什么？"
                style={{ width: '100%', background: 'none', border: 'none', outline: 'none', fontWeight: 600 }}
              />
            </div>
            <div className="ios-group-row" style={{ alignItems: 'flex-start' }}>
              <textarea
                rows={2}
                value={note}
                onChange={(e) => mark(setNote)(e.target.value)}
                placeholder="添加备注、链接或检查要点…"
                style={{ width: '100%', background: 'none', border: 'none', outline: 'none', resize: 'none', lineHeight: 1.45 }}
              />
            </div>
          </div>

          {/* Date & Time */}
          <div>
            <div className="ios-group-label" style={{ display: 'flex', alignItems: 'center', gap: 5 }}>
              <Calendar size={12} /> 日期与时间
            </div>
            <div className="ios-group">
              {/* Quick date pills */}
              <div className="ios-group-row" style={{ flexWrap: 'wrap', gap: 7 }}>
                {[
                  { label: '今天', val: store.todayStr },
                  { label: '明天', val: addDays(store.todayStr, 1) },
                  { label: '后天', val: addDays(store.todayStr, 2) },
                  { label: '未定日期', val: '' },
                ].map((opt) => (
                  <button
                    key={opt.label}
                    className={`pill-btn ${dueDate === opt.val ? 'active' : ''}`}
                    style={{ height: 30, fontSize: 12.5, padding: '0 11px' }}
                    onClick={() => {
                      hapticTap();
                      mark(setDueDate)(opt.val);
                      if (!opt.val) setHasRange(false);
                    }}
                  >
                    {opt.label}
                  </button>
                ))}
                <input
                  type="date"
                  value={dueDate}
                  onChange={(e) => mark(setDueDate)(e.target.value)}
                  style={{
                    marginLeft: 'auto',
                    background: 'var(--surface-3)',
                    border: '1px solid var(--border-subtle)',
                    borderRadius: 9,
                    padding: '4px 8px',
                    fontSize: 14,
                  }}
                />
              </div>

              {/* Time range switch */}
              {dueDate && (
                <div className="ios-group-row">
                  <div style={{ display: 'flex', alignItems: 'center', gap: 7, fontSize: 14.5, fontWeight: 540 }}>
                    <Clock size={15} style={{ color: 'var(--accent)' }} /> 安排具体时段
                  </div>
                  <button
                    role="switch"
                    aria-checked={hasRange}
                    className={`ios-switch ${hasRange ? 'on' : ''}`}
                    onClick={() => {
                      hapticTap();
                      mark(setHasRange)(!hasRange);
                    }}
                  >
                    <span className="ios-switch-thumb" />
                  </button>
                </div>
              )}

              {/* Start / End pickers */}
              {dueDate && hasRange && (
                <div className="ios-group-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 10 }}>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                    <input
                      type="time"
                      value={start}
                      onChange={(e) => mark(setStart)(e.target.value)}
                      style={{ flex: 1, height: 38, padding: '0 10px', borderRadius: 10, background: 'var(--surface-3)', border: '1px solid var(--border-subtle)' }}
                    />
                    <span style={{ color: 'var(--text-tertiary)', fontWeight: 600 }}>至</span>
                    <input
                      type="time"
                      value={end}
                      onChange={(e) => mark(setEnd)(e.target.value)}
                      style={{ flex: 1, height: 38, padding: '0 10px', borderRadius: 10, background: 'var(--surface-3)', border: '1px solid var(--border-subtle)' }}
                    />
                  </div>
                  <div style={{ display: 'flex', gap: 6, alignItems: 'center', flexWrap: 'wrap' }}>
                    {[30, 45, 60, 90, 120].map((m) => (
                      <button
                        key={m}
                        className="pill-btn tnum"
                        style={{ height: 28, fontSize: 11.5, padding: '0 10px' }}
                        onClick={() => applyDurationPreset(m)}
                      >
                        {m >= 60 ? `${m / 60}时` : `${m}分`}
                      </button>
                    ))}
                  </div>
                  {overlapDetected && (
                    <div
                      style={{
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'space-between',
                        padding: '8px 10px',
                        borderRadius: 10,
                        background: 'var(--warning-tint)',
                        color: 'var(--warning)',
                        fontSize: 12.5,
                        fontWeight: 580,
                      }}
                    >
                      <span>该时段与已有日程重叠</span>
                      <button onClick={fixOverlap} style={{ fontWeight: 700, color: 'var(--accent)' }}>
                        自动找空档
                      </button>
                    </div>
                  )}
                </div>
              )}

              {/* Optional deadline clock when date-only */}
              {dueDate && !hasRange && (
                <div className="ios-group-row">
                  <span style={{ fontSize: 14, color: 'var(--text-secondary)' }}>具体截止时刻（可选）</span>
                  <input
                    type="time"
                    value={dueTime}
                    onChange={(e) => mark(setDueTime)(e.target.value)}
                    style={{ background: 'var(--surface-3)', border: '1px solid var(--border-subtle)', borderRadius: 8, padding: '4px 8px', fontSize: 14 }}
                  />
                </div>
              )}
            </div>
          </div>

          {/* Priority & Status */}
          <div className="ios-group">
            <div className="ios-group-row">
              <div style={{ display: 'flex', gap: 8, width: '100%' }}>
                <button
                  className="pill-btn"
                  onClick={() => {
                    hapticTap();
                    mark(setUrgent)(!urgent);
                  }}
                  style={{
                    flex: 1,
                    height: 36,
                    background: urgent ? 'var(--danger-tint)' : 'var(--surface-3)',
                    color: urgent ? 'var(--danger)' : 'var(--text-secondary)',
                    borderColor: urgent ? 'rgba(191,97,106,0.4)' : undefined,
                  }}
                >
                  <Flame size={14} /> 紧急
                </button>
                <button
                  className="pill-btn"
                  onClick={() => {
                    hapticTap();
                    mark(setImportant)(!important);
                  }}
                  style={{
                    flex: 1,
                    height: 36,
                    background: important ? 'var(--warning-tint)' : 'var(--surface-3)',
                    color: important ? 'var(--warning)' : 'var(--text-secondary)',
                    borderColor: important ? 'rgba(201,138,62,0.4)' : undefined,
                  }}
                >
                  <Star size={14} fill={important ? 'currentColor' : 'none'} /> 重要
                </button>
              </div>
            </div>
            <div className="ios-group-row">
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, width: '100%', padding: 3, borderRadius: 12, background: 'var(--surface-3)' }}>
                {([
                  { id: 'todo', label: '待办' },
                  { id: 'done', label: '已完成' },
                  { id: 'failed', label: '已失败' },
                ] as const).map((st) => (
                  <button
                    key={st.id}
                    onClick={() => {
                      hapticTap();
                      mark(setStatus)(st.id);
                    }}
                    style={{
                      height: 32,
                      borderRadius: 9,
                      fontSize: 13,
                      fontWeight: status === st.id ? 660 : 520,
                      background: status === st.id ? 'var(--surface-2-solid)' : 'transparent',
                      color: status === st.id ? (st.id === 'done' ? 'var(--success)' : st.id === 'failed' ? 'var(--danger)' : 'var(--text-primary)') : 'var(--text-secondary)',
                      boxShadow: status === st.id ? '0 1px 4px rgba(0,0,0,0.08)' : 'none',
                    }}
                  >
                    {st.label}
                  </button>
                ))}
              </div>
            </div>
          </div>

          {/* Repeat & Remind */}
          <div className="ios-group">
            <div className="ios-group-row" style={{ flexWrap: 'wrap', gap: 7 }}>
              <span style={{ display: 'inline-flex', alignItems: 'center', gap: 5, fontSize: 13.5, color: 'var(--text-secondary)', marginRight: 6 }}>
                <Repeat size={13.5} /> 重复
              </span>
              {[
                { val: '', label: '不重复' },
                { val: REPEAT_DAILY, label: '每天' },
                { val: REPEAT_WEEKLY, label: '每周' },
                { val: REPEAT_MONTHLY, label: '每月' },
              ].map((opt) => (
                <button
                  key={opt.label}
                  className={`pill-btn ${repeat === opt.val ? 'active' : ''}`}
                  style={{ height: 29, fontSize: 12, padding: '0 10px' }}
                  onClick={() => {
                    hapticTap();
                    mark(setRepeat)(opt.val);
                  }}
                >
                  {opt.label}
                </button>
              ))}
            </div>
            {dueDate && (
              <div className="ios-group-row" style={{ flexWrap: 'wrap', gap: 7 }}>
                <span style={{ display: 'inline-flex', alignItems: 'center', gap: 5, fontSize: 13.5, color: 'var(--text-secondary)', marginRight: 6 }}>
                  <Bell size={13.5} /> 提醒
                </span>
                {remindOptions.map((opt) => {
                  const active = hasRemindNode(remind, opt.key);
                  return (
                    <button
                      key={opt.key}
                      className={`pill-btn ${active ? 'active' : ''}`}
                      style={{ height: 29, fontSize: 12, padding: '0 10px' }}
                      onClick={() => {
                        hapticTap();
                        mark(setRemind)(toggleRemindNode(remind, opt.key));
                      }}
                    >
                      {opt.label}
                    </button>
                  );
                })}
              </div>
            )}
          </div>

          {/* Goal & Subgoal */}
          {store.activeGoals.length > 0 && (
            <div className="ios-group">
              <div className="ios-group-row">
                <span style={{ fontSize: 14, color: 'var(--text-secondary)' }}>关联目标</span>
                <select
                  value={goalId}
                  onChange={(e) => {
                    mark(setGoalId)(e.target.value);
                    setSubNodeId('');
                  }}
                  style={{ maxWidth: 210, background: 'var(--surface-3)', border: '1px solid var(--border-subtle)', borderRadius: 9, padding: '5px 8px', fontSize: 14 }}
                >
                  <option value="">不关联</option>
                  {store.activeGoals.map((g) => (
                    <option key={g.id} value={g.id}>{g.title}</option>
                  ))}
                </select>
              </div>
              {selectedGoal && selectedGoal.nodes.length > 0 && (
                <div className="ios-group-row">
                  <span style={{ fontSize: 14, color: 'var(--text-secondary)' }}>子目标节点</span>
                  <select
                    value={subNodeId}
                    onChange={(e) => mark(setSubNodeId)(e.target.value)}
                    style={{ maxWidth: 210, background: 'var(--surface-3)', border: '1px solid var(--border-subtle)', borderRadius: 9, padding: '5px 8px', fontSize: 14 }}
                  >
                    <option value="">挂在根目标</option>
                    {selectedGoal.nodes.map((n) => (
                      <option key={n.id} value={n.id}>{n.title}</option>
                    ))}
                  </select>
                </div>
              )}
            </div>
          )}

          {/* Tags / Persons / Locations with inline creation */}
          <div className="ios-group">
            <div className="ios-group-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 8 }}>
              <div style={{ fontSize: 13, fontWeight: 600, color: 'var(--text-secondary)' }}>标签</div>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6 }}>
                {store.activeTags.map((t) => (
                  <button
                    key={t.id}
                    className={`pill-btn ${tagIds.includes(t.id) ? 'active' : ''}`}
                    style={{
                      height: 28,
                      fontSize: 12,
                      padding: '0 10px',
                      background: tagIds.includes(t.id) ? t.color : `${t.color}1C`,
                      color: tagIds.includes(t.id) ? '#fff' : t.color,
                      borderColor: 'transparent',
                    }}
                    onClick={() => toggleId(tagIds, t.id, setTagIds)}
                  >
                    {t.name}
                  </button>
                ))}
                <div style={{ display: 'flex', gap: 4 }}>
                  <input
                    type="text"
                    value={quickTag}
                    onChange={(e) => setQuickTag(e.target.value)}
                    placeholder="+ 新标签"
                    style={{ width: 92, height: 28, padding: '0 8px', borderRadius: 99, background: 'var(--surface-3)', border: '1px solid var(--border-subtle)', fontSize: 12 }}
                  />
                  {quickTag.trim() && (
                    <button
                      onClick={() => {
                        const created = store.upsertTag(quickTag, TAG_COLORS[store.activeTags.length % TAG_COLORS.length]);
                        setTagIds((prev) => [...prev, created.id]);
                        setQuickTag('');
                        setDirty(true);
                      }}
                      className="pill-btn active"
                      style={{ height: 28, width: 28, padding: 0 }}
                    >
                      <Plus size={13} />
                    </button>
                  )}
                </div>
              </div>
            </div>

            <div className="ios-group-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 8 }}>
              <div style={{ fontSize: 13, fontWeight: 600, color: 'var(--text-secondary)' }}>人物</div>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6 }}>
                {store.activePersons.map((p) => (
                  <button
                    key={p.id}
                    className={`pill-btn ${personIds.includes(p.id) ? 'active' : ''}`}
                    style={{ height: 28, fontSize: 12, padding: '0 10px' }}
                    onClick={() => toggleId(personIds, p.id, setPersonIds)}
                  >
                    @{p.name}
                  </button>
                ))}
                <input
                  type="text"
                  value={quickPerson}
                  onChange={(e) => setQuickPerson(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter' && quickPerson.trim()) {
                      const created = store.upsertPerson(quickPerson);
                      setPersonIds((prev) => [...prev, created.id]);
                      setQuickPerson('');
                      setDirty(true);
                    }
                  }}
                  placeholder="+ 新人物"
                  style={{ width: 92, height: 28, padding: '0 8px', borderRadius: 99, background: 'var(--surface-3)', border: '1px solid var(--border-subtle)', fontSize: 12 }}
                />
                {quickPerson.trim() && (
                  <button
                    onClick={() => {
                      const created = store.upsertPerson(quickPerson);
                      setPersonIds((prev) => [...prev, created.id]);
                      setQuickPerson('');
                      setDirty(true);
                    }}
                    className="pill-btn active"
                    style={{ height: 28, width: 28, padding: 0 }}
                  >
                    <Plus size={13} />
                  </button>
                )}
              </div>
            </div>

            <div className="ios-group-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 8 }}>
              <div style={{ fontSize: 13, fontWeight: 600, color: 'var(--text-secondary)' }}>地点</div>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6 }}>
                {store.activeLocations.map((l) => (
                  <button
                    key={l.id}
                    className={`pill-btn ${locationIds.includes(l.id) ? 'active' : ''}`}
                    style={{ height: 28, fontSize: 12, padding: '0 10px' }}
                    onClick={() => toggleId(locationIds, l.id, setLocationIds)}
                  >
                    {l.name}
                  </button>
                ))}
                <input
                  type="text"
                  value={quickLocation}
                  onChange={(e) => setQuickLocation(e.target.value)}
                  placeholder="+ 新地点"
                  style={{ width: 92, height: 28, padding: '0 8px', borderRadius: 99, background: 'var(--surface-3)', border: '1px solid var(--border-subtle)', fontSize: 12 }}
                />
                {quickLocation.trim() && (
                  <button
                    onClick={() => {
                      const created = store.upsertLocation(quickLocation);
                      setLocationIds((prev) => [...prev, created.id]);
                      setQuickLocation('');
                      setDirty(true);
                    }}
                    className="pill-btn active"
                    style={{ height: 28, width: 28, padding: 0 }}
                  >
                    <Plus size={13} />
                  </button>
                )}
              </div>
            </div>
          </div>

          {seed?.mode === 'edit' && seed.id && (
            <button
              onClick={() => {
                hapticSnap();
                store.deleteSchedule(seed.id!);
                onClose();
              }}
              style={{
                height: 46,
                borderRadius: 16,
                background: 'var(--danger-tint)',
                color: 'var(--danger)',
                fontSize: 15,
                fontWeight: 640,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                gap: 6,
              }}
            >
              <Trash2 size={16} /> 删除日程
            </button>
          )}
        </div>
      </BottomSheet>

      <ConfirmDialog
        open={confirmDiscard}
        title="放弃未保存的修改？"
        description="返回后当前填写的草稿内容将不会保存。"
        confirmLabel="放弃"
        cancelLabel="继续编辑"
        danger
        onConfirm={() => {
          setConfirmDiscard(false);
          setDirty(false);
          onClose();
        }}
        onCancel={() => setConfirmDiscard(false)}
      />
    </>
  );
}
