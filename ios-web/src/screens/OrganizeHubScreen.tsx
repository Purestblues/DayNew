import { useMemo, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import {
  AlertTriangle,
  ArrowLeft,
  CalendarClock,
  Check,
  ChevronRight,
  Clock,
  Inbox,
  LayoutGrid,
  MapPin,
  Plus,
  Sparkles,
  Tag,
  Trash2,
  User,
} from 'lucide-react';
import { addDays, compareLocalDates, formatDateWithWeekdayZh, formatShortDateZh } from '../core/dateUtils';
import { isDueOverdue, parseDue } from '../core/deadlineRules';
import { laneFor } from '../core/laneRules';
import { isScheduleEnded, type PresetDto, type ScheduleDto } from '../core/types';
import { useAppStore, type EditorSeedDraft } from '../state/AppStoreContext';
import { hapticComplete, hapticSnap, hapticTap } from '../utils/haptics';
import { GlassHeader } from '../components/ui/GlassHeader';
import { SwipeableTaskCard } from '../components/ui/SwipeableTaskCard';
import { BottomSheet } from '../components/ui/BottomSheet';

export type OrganizeSubPage = 'hub' | 'deadlines' | 'future' | 'overdue' | 'eisenhower' | 'categories' | 'presets';

interface OrganizeHubScreenProps {
  initialSubPage?: OrganizeSubPage;
  onClearSubPage?: () => void;
  onOpenSearch: () => void;
  onOpenSettings: () => void;
  onOpenEditor: (seed: EditorSeedDraft) => void;
  onStartFocusTask: (task: ScheduleDto) => void;
  onGoToGoal: (goalId: string) => void;
}

const CAT_COLORS = ['#527CE6', '#5C9A64', '#C98A3E', '#7D5B8C', '#4C8CA0', '#BF616A', '#7B6CF6'];

export function OrganizeHubScreen({
  initialSubPage,
  onClearSubPage,
  onOpenSearch,
  onOpenSettings,
  onOpenEditor,
  onStartFocusTask,
  onGoToGoal,
}: OrganizeHubScreenProps) {
  const store = useAppStore();
  const [subPage, setSubPage] = useState<OrganizeSubPage>(initialSubPage ?? 'hub');
  const [scrollTop, setScrollTop] = useState(0);
  const [expandedId, setExpandedId] = useState<string | null>(null);

  // Eisenhower filter (default: only next 3 days, matching DayNew)
  const [only3Days, setOnly3Days] = useState(true);

  // Categories state
  const [catTab, setCatTab] = useState<'tags' | 'persons' | 'locations'>('tags');
  const [selectedCat, setSelectedCat] = useState<{ type: 'tags' | 'persons' | 'locations'; id: string; name: string } | null>(null);
  const [newCatOpen, setNewCatOpen] = useState(false);
  const [newCatName, setNewCatName] = useState('');
  const [newCatColor, setNewCatColor] = useState(CAT_COLORS[0]);

  // Preset editor state
  const [presetDraft, setPresetDraft] = useState<{ id?: string; title: string; duration: number; note: string; important: boolean; urgent: boolean } | null>(null);

  if (initialSubPage && initialSubPage !== subPage) {
    setSubPage(initialSubPage);
    onClearSubPage?.();
  }

  const tagMap = useMemo(() => new Map(store.activeTags.map((t) => [t.id, t])), [store.activeTags]);
  const personMap = useMemo(() => new Map(store.activePersons.map((p) => [p.id, p])), [store.activePersons]);
  const locationMap = useMemo(() => new Map(store.activeLocations.map((l) => [l.id, l])), [store.activeLocations]);
  const goalMap = useMemo(() => new Map(store.activeGoals.map((g) => [g.id, g])), [store.activeGoals]);

  const counts = useMemo(() => {
    const now = new Date();
    let overdue = 0;
    let future = 0;
    let deadlines = 0;
    let eisenhower = 0;
    for (const s of store.activeSchedules) {
      const p = parseDue(s.due);
      if (laneFor(s, now, p) === 'overdue') overdue++;
      if (!p.date) future++;
      if (p.date && (!s.start || !s.end) && !isScheduleEnded(s)) deadlines++;
      if (!isScheduleEnded(s)) eisenhower++;
    }
    const goalDeadlines = store.activeGoals.filter((g) => !g.isCompleted && parseDue(g.due).date).length;
    return { overdue, future, deadlines: deadlines + goalDeadlines, eisenhower };
  }, [store.activeSchedules, store.activeGoals, store.todayStr]);

  const renderTaskCard = (task: ScheduleDto, showDateBadge = true) => (
    <SwipeableTaskCard
      key={task.id}
      schedule={task}
      goal={goalMap.get(task.goalRefs?.[0]?.goalId ?? task.goalId ?? '')}
      tags={task.tagIds.map((id) => tagMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
      persons={task.personIds.map((id) => personMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
      locations={task.locationIds.map((id) => locationMap.get(id)).filter((x): x is NonNullable<typeof x> => Boolean(x))}
      todayStr={store.todayStr}
      showDateBadge={showDateBadge}
      expanded={expandedId === task.id}
      onToggleExpand={() => setExpandedId((p) => (p === task.id ? null : task.id))}
      onToggleDone={() => store.toggleScheduleDone(task.id)}
      onToggleFailed={() => store.toggleScheduleFailed(task.id)}
      onMoveToDate={(d) => store.moveScheduleDue(task.id, d, true)}
      onStartFocus={() => onStartFocusTask(task)}
      onEdit={() => onOpenEditor({ mode: 'edit', id: task.id })}
      onDelete={() => store.deleteSchedule(task.id)}
    />
  );

  // ================= Subpage Data Computations =================

  const overdueList = useMemo(() => {
    const now = new Date();
    return store.activeSchedules
      .filter((s) => laneFor(s, now) === 'overdue')
      .sort((a, b) => compareLocalDates(parseDue(a.due).date ?? '', parseDue(b.due).date ?? ''));
  }, [store.activeSchedules, store.todayStr]);

  const futureLists = useMemo(() => {
    const all = store.activeSchedules.filter((s) => !parseDue(s.due).date);
    const active = all.filter((s) => !isScheduleEnded(s)).sort((a, b) => a.order - b.order);
    const ended = all.filter((s) => isScheduleEnded(s)).sort((a, b) => a.order - b.order);
    return { active, ended };
  }, [store.activeSchedules]);

  const deadlineGroups = useMemo(() => {
    type Item =
      | { kind: 'task'; task: ScheduleDto; timeText: string | null }
      | { kind: 'goal'; goalId: string; title: string; color: string; isSubgoal: boolean };
    const map = new Map<string, Item[]>();
    const add = (d: string, item: Item) => {
      const list = map.get(d) ?? [];
      list.push(item);
      map.set(d, list);
    };
    for (const s of store.activeSchedules) {
      if (isScheduleEnded(s) || (s.start && s.end)) continue;
      const p = parseDue(s.due);
      if (p.date) add(p.date, { kind: 'task', task: s, timeText: p.dueTimeText });
    }
    for (const g of store.activeGoals) {
      if (g.isCompleted) continue;
      const gp = parseDue(g.due);
      if (gp.date) add(gp.date, { kind: 'goal', goalId: g.id, title: g.title, color: g.color, isSubgoal: false });
      for (const n of g.nodes) {
        if (n.isCompleted) continue;
        const np = parseDue(n.due);
        if (np.date) add(np.date, { kind: 'goal', goalId: g.id, title: `${g.title} · ${n.title}`, color: g.color, isSubgoal: true });
      }
    }
    return Array.from(map.entries()).sort((a, b) => compareLocalDates(a[0], b[0]));
  }, [store.activeSchedules, store.activeGoals]);

  const eisenhowerBuckets = useMemo(() => {
    const maxDate = addDays(store.todayStr, 2);
    const filtered = store.activeSchedules.filter((s) => {
      if (isScheduleEnded(s)) return false;
      if (!only3Days) return true;
      const d = parseDue(s.due).date;
      if (!d) return false;
      return compareLocalDates(d, maxDate) <= 0;
    });
    return {
      ui: filtered.filter((s) => s.urgent && s.important),
      ni: filtered.filter((s) => !s.urgent && s.important),
      un: filtered.filter((s) => s.urgent && !s.important),
      nn: filtered.filter((s) => !s.urgent && !s.important),
    };
  }, [store.activeSchedules, only3Days, store.todayStr]);

  const subPageTitle: Record<OrganizeSubPage, string> = {
    hub: '整理',
    deadlines: '截止日期',
    future: '未来事项',
    overdue: '逾期事项',
    eisenhower: '四象限',
    categories: selectedCat ? selectedCat.name : '标签与分类',
    presets: '快捷卡片',
  };

  const goBack = () => {
    hapticTap();
    if (subPage === 'categories' && selectedCat) {
      setSelectedCat(null);
    } else {
      setSubPage('hub');
      setExpandedId(null);
    }
  };

  const backButton = subPage !== 'hub' ? (
    <button
      onClick={goBack}
      style={{
        display: 'inline-flex',
        alignItems: 'center',
        gap: 3,
        fontSize: 15,
        fontWeight: 560,
        color: 'var(--accent)',
      }}
    >
      <ArrowLeft size={18} strokeWidth={2.2} />
      <span>{selectedCat ? '分类' : '整理'}</span>
    </button>
  ) : undefined;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="scroll-pane" onScroll={(e) => setScrollTop(e.currentTarget.scrollTop)}>
        <GlassHeader
          title={subPageTitle[subPage]}
          subtitle={subPage === 'hub' ? '收纳 · 象限 · 分类' : undefined}
          scrollTop={scrollTop}
          isDark={store.isDark}
          syncing={store.syncing}
          hasCloudSync={store.hasCloudConfig}
          onSearch={onOpenSearch}
          onToggleTheme={store.cycleThemeQuick}
          onSync={() => void store.triggerSyncNow()}
          onSettings={onOpenSettings}
          leftAction={backButton}
        />

        <div style={{ padding: '4px 16px var(--content-bottom-pad)' }}>
          <AnimatePresence mode="wait" initial={false}>
            {/* ================= HUB ================= */}
            {subPage === 'hub' && (
              <motion.div
                key="hub"
                initial={{ opacity: 0, x: -12 }}
                animate={{ opacity: 1, x: 0 }}
                exit={{ opacity: 0, x: -12 }}
                transition={{ duration: 0.16 }}
                style={{ display: 'flex', flexDirection: 'column', gap: 14 }}
              >
                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10 }}>
                  {[
                    { id: 'overdue' as const, title: '逾期事项', desc: '集中清理过期任务', count: counts.overdue, color: 'var(--danger)', icon: AlertTriangle, bg: 'var(--danger-tint)' },
                    { id: 'deadlines' as const, title: '截止日期', desc: '不占时段与目标 DDL', count: counts.deadlines, color: 'var(--warning)', icon: CalendarClock, bg: 'var(--warning-tint)' },
                    { id: 'future' as const, title: '未来事项', desc: '还没决定哪天做的事', count: counts.future, color: 'var(--frost-teal)', icon: Inbox, bg: 'rgba(76,140,160,0.14)' },
                    { id: 'eisenhower' as const, title: '四象限', desc: '紧急与重要优先级', count: counts.eisenhower, color: 'var(--accent)', icon: LayoutGrid, bg: 'var(--accent-tint)' },
                  ].map((card) => {
                    const Icon = card.icon;
                    return (
                      <button
                        key={card.id}
                        className="glass-card"
                        onClick={() => {
                          hapticTap();
                          setSubPage(card.id);
                          setScrollTop(0);
                        }}
                        style={{
                          padding: '15px 14px',
                          textAlign: 'left',
                          display: 'flex',
                          flexDirection: 'column',
                          gap: 10,
                          minHeight: 114,
                        }}
                      >
                        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', width: '100%' }}>
                          <span
                            style={{
                              width: 34,
                              height: 34,
                              borderRadius: 11,
                              background: card.bg,
                              color: card.color,
                              display: 'flex',
                              alignItems: 'center',
                              justifyContent: 'center',
                            }}
                          >
                            <Icon size={17} strokeWidth={2.2} />
                          </span>
                          <span className="tnum" style={{ fontSize: 22, fontWeight: 730, color: card.id === 'overdue' && card.count > 0 ? 'var(--danger)' : 'var(--text-primary)' }}>
                            {card.count}
                          </span>
                        </div>
                        <div>
                          <div style={{ fontSize: 15, fontWeight: 660, color: 'var(--text-primary)' }}>{card.title}</div>
                          <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)', marginTop: 2 }}>{card.desc}</div>
                        </div>
                      </button>
                    );
                  })}
                </div>

                {/* Grouped directory links */}
                <div className="ios-group">
                  <button
                    className="ios-group-row"
                    style={{ width: '100%', textAlign: 'left' }}
                    onClick={() => {
                      hapticTap();
                      setSelectedCat(null);
                      setSubPage('categories');
                    }}
                  >
                    <div style={{ display: 'flex', alignItems: 'center', gap: 11 }}>
                      <span style={{ width: 32, height: 32, borderRadius: 10, background: 'rgba(125,91,140,0.16)', color: 'var(--frost-purple)', display: 'flex', alignItems: 'center', justifyContent: 'center' }}>
                        <Tag size={16} />
                      </span>
                      <div>
                        <div style={{ fontSize: 15, fontWeight: 600 }}>标签 · 人物 · 地点</div>
                        <div className="tnum" style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>
                          {store.activeTags.length} 标签 · {store.activePersons.length} 人物 · {store.activeLocations.length} 地点
                        </div>
                      </div>
                    </div>
                    <ChevronRight size={17} style={{ color: 'var(--text-disabled)' }} />
                  </button>

                  <button
                    className="ios-group-row"
                    style={{ width: '100%', textAlign: 'left' }}
                    onClick={() => {
                      hapticTap();
                      setSubPage('presets');
                    }}
                  >
                    <div style={{ display: 'flex', alignItems: 'center', gap: 11 }}>
                      <span style={{ width: 32, height: 32, borderRadius: 10, background: 'var(--accent-tint)', color: 'var(--accent)', display: 'flex', alignItems: 'center', justifyContent: 'center' }}>
                        <Sparkles size={16} />
                      </span>
                      <div>
                        <div style={{ fontSize: 15, fontWeight: 600 }}>快捷日程预设</div>
                        <div className="tnum" style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>
                          {store.activePresets.length} 张可一键排期模板
                        </div>
                      </div>
                    </div>
                    <ChevronRight size={17} style={{ color: 'var(--text-disabled)' }} />
                  </button>
                </div>
              </motion.div>
            )}

            {/* ================= OVERDUE ================= */}
            {subPage === 'overdue' && (
              <motion.div
                key="overdue"
                initial={{ opacity: 0, x: 14 }}
                animate={{ opacity: 1, x: 0 }}
                exit={{ opacity: 0, x: 14 }}
                transition={{ duration: 0.16 }}
              >
                {overdueList.length > 0 && (
                  <button
                    className="glass-surface"
                    onClick={() => {
                      hapticSnap();
                      store.postponeAllOverdueToToday(overdueList.map((s) => s.id));
                    }}
                    style={{
                      width: '100%',
                      height: 44,
                      borderRadius: 14,
                      marginBottom: 12,
                      fontSize: 13.5,
                      fontWeight: 640,
                      color: 'var(--accent)',
                    }}
                  >
                    一键将全部 {overdueList.length} 项顺延至今天
                  </button>
                )}
                {overdueList.length === 0 ? (
                  <div className="glass-card" style={{ padding: 28, textAlign: 'center', color: 'var(--text-tertiary)', fontSize: 13.5 }}>
                    没有逾期事项，保持得很好 ✨
                  </div>
                ) : (
                  overdueList.map((t) => renderTaskCard(t, true))
                )}
              </motion.div>
            )}

            {/* ================= FUTURE ================= */}
            {subPage === 'future' && (
              <motion.div
                key="future"
                initial={{ opacity: 0, x: 14 }}
                animate={{ opacity: 1, x: 0 }}
                exit={{ opacity: 0, x: 14 }}
                transition={{ duration: 0.16 }}
              >
                <button
                  className="glass-surface"
                  onClick={() => {
                    hapticTap();
                    onOpenEditor({ mode: 'future', due: null });
                  }}
                  style={{
                    width: '100%',
                    height: 42,
                    borderRadius: 14,
                    marginBottom: 12,
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    gap: 6,
                    fontSize: 13.5,
                    fontWeight: 620,
                    color: 'var(--accent)',
                  }}
                >
                  <Plus size={15} /> 新建未来事项（不设日期）
                </button>
                {futureLists.active.length === 0 && futureLists.ended.length === 0 ? (
                  <div className="glass-card" style={{ padding: 28, textAlign: 'center', color: 'var(--text-tertiary)', fontSize: 13.5 }}>
                    暂无未定日期的想法，随时记在这里
                  </div>
                ) : (
                  <>
                    {futureLists.active.map((t) => renderTaskCard(t, false))}
                    {futureLists.ended.length > 0 && (
                      <div style={{ marginTop: 14 }}>
                        <div className="ios-group-label">已结束（{futureLists.ended.length}）</div>
                        {futureLists.ended.map((t) => renderTaskCard(t, false))}
                      </div>
                    )}
                  </>
                )}
              </motion.div>
            )}

            {/* ================= DEADLINES ================= */}
            {subPage === 'deadlines' && (
              <motion.div
                key="deadlines"
                initial={{ opacity: 0, x: 14 }}
                animate={{ opacity: 1, x: 0 }}
                exit={{ opacity: 0, x: 14 }}
                transition={{ duration: 0.16 }}
                style={{ display: 'flex', flexDirection: 'column', gap: 16 }}
              >
                <button
                  className="glass-surface"
                  onClick={() => {
                    hapticTap();
                    onOpenEditor({ mode: 'deadline', due: store.todayStr });
                  }}
                  style={{
                    height: 42,
                    borderRadius: 14,
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    gap: 6,
                    fontSize: 13.5,
                    fontWeight: 620,
                    color: 'var(--accent)',
                  }}
                >
                  <Plus size={15} /> 新建截止事项
                </button>

                {deadlineGroups.length === 0 ? (
                  <div className="glass-card" style={{ padding: 28, textAlign: 'center', color: 'var(--text-tertiary)', fontSize: 13.5 }}>
                    暂无待处理的截止事项
                  </div>
                ) : (
                  deadlineGroups.map(([dateStr, items]) => {
                    const isOver = compareLocalDates(dateStr, store.todayStr) < 0;
                    const isToday = dateStr === store.todayStr;
                    return (
                      <div key={dateStr}>
                        <div
                          className="tnum"
                          style={{
                            fontSize: 13,
                            fontWeight: 680,
                            padding: '0 4px 7px',
                            color: isOver ? 'var(--danger)' : isToday ? 'var(--accent)' : 'var(--text-secondary)',
                          }}
                        >
                          {formatDateWithWeekdayZh(dateStr, store.todayStr)}
                        </div>
                        <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                          {items.map((item, idx) =>
                            item.kind === 'task' ? (
                              renderTaskCard(item.task, false)
                            ) : (
                              <button
                                key={`g-${item.goalId}-${idx}`}
                                className="glass-card"
                                onClick={() => onGoToGoal(item.goalId)}
                                style={{
                                  padding: '11px 13px',
                                  display: 'flex',
                                  alignItems: 'center',
                                  gap: 9,
                                  textAlign: 'left',
                                  borderLeft: `3px solid ${item.color}`,
                                }}
                              >
                                <span style={{ fontSize: 10.5, fontWeight: 660, padding: '2px 6px', borderRadius: 6, background: `${item.color}22`, color: item.color }}>
                                  {item.isSubgoal ? '子目标' : '目标'}
                                </span>
                                <span style={{ flex: '1 1 auto', fontSize: 14, fontWeight: 580 }}>{item.title}</span>
                                <ChevronRight size={15} style={{ color: 'var(--text-disabled)' }} />
                              </button>
                            ),
                          )}
                        </div>
                      </div>
                    );
                  })
                )}
              </motion.div>
            )}

            {/* ================= EISENHOWER ================= */}
            {subPage === 'eisenhower' && (
              <motion.div
                key="eisenhower"
                initial={{ opacity: 0, x: 14 }}
                animate={{ opacity: 1, x: 0 }}
                exit={{ opacity: 0, x: 14 }}
                transition={{ duration: 0.16 }}
                style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
              >
                <div className="ios-group">
                  <div className="ios-group-row">
                    <div>
                      <div style={{ fontSize: 14.5, fontWeight: 600 }}>仅显示未来 3 天</div>
                      <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>关闭后包含更远排期与未来事项</div>
                    </div>
                    <button
                      role="switch"
                      aria-checked={only3Days}
                      className={`ios-switch ${only3Days ? 'on' : ''}`}
                      onClick={() => {
                        hapticTap();
                        setOnly3Days((v) => !v);
                      }}
                    >
                      <span className="ios-switch-thumb" />
                    </button>
                  </div>
                </div>

                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 9 }}>
                  {([
                    { key: 'ui', title: '紧急且重要', color: 'var(--danger)', tint: 'var(--danger-tint)', list: eisenhowerBuckets.ui, urgent: true, important: true },
                    { key: 'ni', title: '重要不紧急', color: 'var(--accent)', tint: 'var(--accent-tint)', list: eisenhowerBuckets.ni, urgent: false, important: true },
                    { key: 'un', title: '紧急不重要', color: 'var(--warning)', tint: 'var(--warning-tint)', list: eisenhowerBuckets.un, urgent: true, important: false },
                    { key: 'nn', title: '未标记', color: 'var(--text-tertiary)', tint: 'var(--surface-3)', list: eisenhowerBuckets.nn, urgent: false, important: false },
                  ] as const).map((q) => (
                    <div
                      key={q.key}
                      className="glass-card"
                      style={{ padding: 11, minHeight: 164, display: 'flex', flexDirection: 'column', gap: 7 }}
                    >
                      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}>
                        <span style={{ fontSize: 12, fontWeight: 680, color: q.color, background: q.tint, padding: '2px 7px', borderRadius: 7 }}>
                          {q.title}
                        </span>
                        <span className="tnum" style={{ fontSize: 11.5, fontWeight: 640, color: 'var(--text-tertiary)' }}>
                          {q.list.length}
                        </span>
                      </div>

                      {q.list.length === 0 ? (
                        <div style={{ flex: 1, display: 'flex', alignItems: 'center', justifyContent: 'center', fontSize: 11.5, color: 'var(--text-disabled)' }}>
                          暂无事项
                        </div>
                      ) : (
                        <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                          {q.list.map((s) => (
                            <div
                              key={s.id}
                              onClick={() => onOpenEditor({ mode: 'edit', id: s.id })}
                              style={{
                                padding: '7px 8px',
                                borderRadius: 9,
                                background: 'var(--surface-3)',
                                border: '1px solid var(--divider)',
                                cursor: 'pointer',
                              }}
                            >
                              <div style={{ display: 'flex', alignItems: 'flex-start', gap: 6 }}>
                                <button
                                  onClick={(e) => {
                                    e.stopPropagation();
                                    hapticComplete();
                                    store.toggleScheduleDone(s.id);
                                  }}
                                  style={{
                                    width: 15,
                                    height: 15,
                                    marginTop: 1,
                                    borderRadius: 99,
                                    border: `1.5px solid ${q.color}`,
                                    flexShrink: 0,
                                  }}
                                />
                                <span style={{ fontSize: 12.2, fontWeight: 560, lineHeight: 1.3, color: 'var(--text-primary)' }}>
                                  {s.title}
                                </span>
                              </div>
                              {s.due && (
                                <div className="tnum" style={{ fontSize: 10.5, color: isDueOverdue(parseDue(s.due).date, parseDue(s.due).dueTimeMinutes) ? 'var(--danger)' : 'var(--text-tertiary)', marginTop: 3, paddingLeft: 21 }}>
                                  {formatShortDateZh(parseDue(s.due).date ?? '', store.todayStr)}
                                </div>
                              )}
                            </div>
                          ))}
                        </div>
                      )}
                    </div>
                  ))}
                </div>
              </motion.div>
            )}

            {/* ================= CATEGORIES ================= */}
            {subPage === 'categories' && !selectedCat && (
              <motion.div
                key="categories"
                initial={{ opacity: 0, x: 14 }}
                animate={{ opacity: 1, x: 0 }}
                exit={{ opacity: 0, x: 14 }}
                transition={{ duration: 0.16 }}
                style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
              >
                <div className="glass-surface" style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', padding: 4, borderRadius: 999 }}>
                  {([
                    { id: 'tags', label: '标签' },
                    { id: 'persons', label: '人物' },
                    { id: 'locations', label: '地点' },
                  ] as const).map((tab) => (
                    <button
                      key={tab.id}
                      onClick={() => {
                        hapticTap();
                        setCatTab(tab.id);
                      }}
                      style={{
                        height: 33,
                        borderRadius: 999,
                        fontSize: 13,
                        fontWeight: catTab === tab.id ? 660 : 540,
                        background: catTab === tab.id ? 'var(--selection-pill)' : 'transparent',
                        color: catTab === tab.id ? 'var(--accent)' : 'var(--text-secondary)',
                      }}
                    >
                      {tab.label}
                    </button>
                  ))}
                </div>

                <button
                  className="glass-surface"
                  onClick={() => {
                    hapticTap();
                    setNewCatName('');
                    setNewCatColor(CAT_COLORS[store.activeTags.length % CAT_COLORS.length]);
                    setNewCatOpen(true);
                  }}
                  style={{ height: 42, borderRadius: 14, fontSize: 13.5, fontWeight: 620, color: 'var(--accent)', display: 'flex', alignItems: 'center', justifyContent: 'center', gap: 5 }}
                >
                  <Plus size={15} /> 新建{catTab === 'tags' ? '标签' : catTab === 'persons' ? '人物' : '地点'}
                </button>

                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 9 }}>
                  {catTab === 'tags' &&
                    store.activeTags.map((tag) => {
                      const count = store.activeSchedules.filter((s) => s.tagIds.includes(tag.id)).length;
                      return (
                        <button
                          key={tag.id}
                          className="glass-card"
                          onClick={() => setSelectedCat({ type: 'tags', id: tag.id, name: tag.name })}
                          style={{ padding: '13px 13px', textAlign: 'left', display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}
                        >
                          <div style={{ display: 'flex', alignItems: 'center', gap: 8, minWidth: 0 }}>
                            <span style={{ width: 10, height: 10, borderRadius: 99, background: tag.color, flexShrink: 0 }} />
                            <span style={{ fontSize: 14.5, fontWeight: 620, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{tag.name}</span>
                          </div>
                          <span className="tnum" style={{ fontSize: 13, fontWeight: 660, color: 'var(--text-tertiary)' }}>{count}</span>
                        </button>
                      );
                    })}
                  {catTab === 'persons' &&
                    store.activePersons.map((p) => {
                      const count = store.activeSchedules.filter((s) => s.personIds.includes(p.id)).length;
                      return (
                        <button
                          key={p.id}
                          className="glass-card"
                          onClick={() => setSelectedCat({ type: 'persons', id: p.id, name: p.name })}
                          style={{ padding: '13px 13px', textAlign: 'left', display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}
                        >
                          <div style={{ display: 'flex', alignItems: 'center', gap: 7, minWidth: 0 }}>
                            <User size={15} style={{ color: 'var(--accent)' }} />
                            <span style={{ fontSize: 14.5, fontWeight: 620, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{p.name}</span>
                          </div>
                          <span className="tnum" style={{ fontSize: 13, fontWeight: 660, color: 'var(--text-tertiary)' }}>{count}</span>
                        </button>
                      );
                    })}
                  {catTab === 'locations' &&
                    store.activeLocations.map((l) => {
                      const count = store.activeSchedules.filter((s) => s.locationIds.includes(l.id)).length;
                      return (
                        <button
                          key={l.id}
                          className="glass-card"
                          onClick={() => setSelectedCat({ type: 'locations', id: l.id, name: l.name })}
                          style={{ padding: '13px 13px', textAlign: 'left', display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}
                        >
                          <div style={{ display: 'flex', alignItems: 'center', gap: 7, minWidth: 0 }}>
                            <MapPin size={15} style={{ color: 'var(--frost-teal)' }} />
                            <span style={{ fontSize: 14.5, fontWeight: 620, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{l.name}</span>
                          </div>
                          <span className="tnum" style={{ fontSize: 13, fontWeight: 660, color: 'var(--text-tertiary)' }}>{count}</span>
                        </button>
                      );
                    })}
                </div>
              </motion.div>
            )}

            {/* Category Detail View */}
            {subPage === 'categories' && selectedCat && (
              <motion.div
                key={`cat-${selectedCat.id}`}
                initial={{ opacity: 0, x: 14 }}
                animate={{ opacity: 1, x: 0 }}
                exit={{ opacity: 0, x: 14 }}
                transition={{ duration: 0.16 }}
              >
                <div style={{ display: 'flex', justifyContent: 'flex-end', marginBottom: 10 }}>
                  <button
                    className="pill-btn"
                    style={{ color: 'var(--danger)', height: 30, fontSize: 12 }}
                    onClick={() => {
                      hapticSnap();
                      if (selectedCat.type === 'tags') store.deleteTag(selectedCat.id);
                      else if (selectedCat.type === 'persons') store.deletePerson(selectedCat.id);
                      else store.deleteLocation(selectedCat.id);
                      setSelectedCat(null);
                    }}
                  >
                    <Trash2 size={12} /> 删除此分类
                  </button>
                </div>
                {(() => {
                  const list = store.activeSchedules
                    .filter((s) =>
                      selectedCat.type === 'tags'
                        ? s.tagIds.includes(selectedCat.id)
                        : selectedCat.type === 'persons'
                          ? s.personIds.includes(selectedCat.id)
                          : s.locationIds.includes(selectedCat.id),
                    )
                    .sort((a, b) => compareLocalDates(parseDue(b.due).date ?? '0000', parseDue(a.due).date ?? '0000'));
                  if (list.length === 0) {
                    return <div className="glass-card" style={{ padding: 28, textAlign: 'center', color: 'var(--text-tertiary)', fontSize: 13.5 }}>暂无关联日程</div>;
                  }
                  return list.map((s) => renderTaskCard(s, true));
                })()}
              </motion.div>
            )}

            {/* ================= PRESETS ================= */}
            {subPage === 'presets' && (
              <motion.div
                key="presets"
                initial={{ opacity: 0, x: 14 }}
                animate={{ opacity: 1, x: 0 }}
                exit={{ opacity: 0, x: 14 }}
                transition={{ duration: 0.16 }}
                style={{ display: 'flex', flexDirection: 'column', gap: 10 }}
              >
                <button
                  className="glass-surface"
                  onClick={() => {
                    hapticTap();
                    setPresetDraft({ title: '', duration: 45, note: '', important: false, urgent: false });
                  }}
                  style={{ height: 42, borderRadius: 14, fontSize: 13.5, fontWeight: 620, color: 'var(--accent)', display: 'flex', alignItems: 'center', justifyContent: 'center', gap: 5 }}
                >
                  <Plus size={15} /> 新建快捷日程卡片
                </button>
                {store.activePresets.map((p: PresetDto) => (
                  <div
                    key={p.id}
                    className="glass-card"
                    onClick={() =>
                      setPresetDraft({
                        id: p.id,
                        title: p.title,
                        duration: p.durationMinutes,
                        note: p.note,
                        important: p.important,
                        urgent: p.urgent,
                      })
                    }
                    style={{ padding: '13px 14px', display: 'flex', alignItems: 'center', justifyContent: 'space-between', cursor: 'pointer' }}
                  >
                    <div>
                      <div style={{ fontSize: 15, fontWeight: 620 }}>{p.title}</div>
                      <div className="tnum" style={{ fontSize: 12, color: 'var(--text-tertiary)', marginTop: 3, display: 'flex', alignItems: 'center', gap: 6 }}>
                        <Clock size={11.5} /> {p.durationMinutes} 分钟
                        {p.note && <span>· {p.note}</span>}
                      </div>
                    </div>
                    <ChevronRight size={16} style={{ color: 'var(--text-disabled)' }} />
                  </div>
                ))}
              </motion.div>
            )}
          </AnimatePresence>
        </div>
      </div>

      {/* New Category Sheet */}
      <BottomSheet
        open={newCatOpen}
        onClose={() => setNewCatOpen(false)}
        title={`新建${catTab === 'tags' ? '标签' : catTab === 'persons' ? '人物' : '地点'}`}
        height="auto"
        preventAccidentalDismiss
        leftAction={
          <button
            onClick={() => setNewCatOpen(false)}
            style={{ fontSize: 15, fontWeight: 520, color: 'var(--text-secondary)', padding: '4px 6px', minHeight: 34 }}
          >
            取消
          </button>
        }
        rightAction={
          <button
            disabled={!newCatName.trim()}
            style={{
              fontSize: 15,
              fontWeight: 680,
              color: 'var(--accent)',
              padding: '4px 10px',
              borderRadius: 99,
              background: 'var(--accent-tint)',
              opacity: newCatName.trim() ? 1 : 0.42,
              cursor: newCatName.trim() ? 'pointer' : 'not-allowed',
            }}
            onClick={() => {
              if (!newCatName.trim()) return;
              hapticSnap();
              if (catTab === 'tags') store.upsertTag(newCatName, newCatColor);
              else if (catTab === 'persons') store.upsertPerson(newCatName);
              else store.upsertLocation(newCatName);
              setNewCatOpen(false);
            }}
          >
            保存
          </button>
        }
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
          <div className="ios-group">
            <div className="ios-group-row">
              <input
                type="text"
                value={newCatName}
                onChange={(e) => setNewCatName(e.target.value)}
                placeholder="输入名称"
                style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
              />
            </div>
          </div>
          {catTab === 'tags' && (
            <div style={{ display: 'flex', gap: 10 }}>
              {CAT_COLORS.map((c) => (
                <button
                  key={c}
                  onClick={() => setNewCatColor(c)}
                  style={{
                    width: 30,
                    height: 30,
                    borderRadius: 99,
                    background: c,
                    border: newCatColor === c ? '3px solid var(--text-primary)' : '2px solid transparent',
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    color: '#fff',
                  }}
                >
                  {newCatColor === c && <Check size={14} strokeWidth={3} />}
                </button>
              ))}
            </div>
          )}
        </div>
      </BottomSheet>

      {/* Preset Editor Sheet */}
      <BottomSheet
        open={Boolean(presetDraft)}
        onClose={() => setPresetDraft(null)}
        title={presetDraft?.id ? '编辑快捷卡片' : '新建快捷卡片'}
        height="auto"
        preventAccidentalDismiss
        leftAction={
          <button
            onClick={() => setPresetDraft(null)}
            style={{ fontSize: 15, fontWeight: 520, color: 'var(--text-secondary)', padding: '4px 6px', minHeight: 34 }}
          >
            取消
          </button>
        }
        rightAction={
          <button
            disabled={!presetDraft?.title.trim()}
            style={{
              fontSize: 15,
              fontWeight: 680,
              color: 'var(--accent)',
              padding: '4px 10px',
              borderRadius: 99,
              background: 'var(--accent-tint)',
              opacity: presetDraft?.title.trim() ? 1 : 0.42,
              cursor: presetDraft?.title.trim() ? 'pointer' : 'not-allowed',
            }}
            onClick={() => {
              if (!presetDraft?.title.trim()) return;
              hapticSnap();
              store.upsertPreset(
                {
                  title: presetDraft.title.trim(),
                  durationMinutes: presetDraft.duration,
                  note: presetDraft.note,
                  important: presetDraft.important,
                  urgent: presetDraft.urgent,
                },
                presetDraft.id,
              );
              setPresetDraft(null);
            }}
          >
            保存
          </button>
        }
      >
        {presetDraft && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <div className="ios-group">
              <div className="ios-group-row">
                <input
                  type="text"
                  value={presetDraft.title}
                  onChange={(e) => setPresetDraft({ ...presetDraft, title: e.target.value })}
                  placeholder="预设名称（如：深度阅读）"
                  style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                />
              </div>
              <div className="ios-group-row">
                <span style={{ fontSize: 14, color: 'var(--text-secondary)' }}>时长（分钟）</span>
                <div style={{ display: 'flex', gap: 6 }}>
                  {[15, 30, 45, 60, 90].map((m) => (
                    <button
                      key={m}
                      className={`pill-btn tnum ${presetDraft.duration === m ? 'active' : ''}`}
                      style={{ height: 28, padding: '0 9px', fontSize: 12 }}
                      onClick={() => setPresetDraft({ ...presetDraft, duration: m })}
                    >
                      {m}
                    </button>
                  ))}
                </div>
              </div>
              <div className="ios-group-row">
                <input
                  type="text"
                  value={presetDraft.note}
                  onChange={(e) => setPresetDraft({ ...presetDraft, note: e.target.value })}
                  placeholder="备注模板（可选）"
                  style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                />
              </div>
            </div>
            {presetDraft.id && (
              <button
                onClick={() => {
                  hapticSnap();
                  store.deletePreset(presetDraft.id!);
                  setPresetDraft(null);
                }}
                style={{ height: 42, borderRadius: 14, background: 'var(--danger-tint)', color: 'var(--danger)', fontSize: 14, fontWeight: 620 }}
              >
                删除此预设
              </button>
            )}
          </div>
        )}
      </BottomSheet>
    </div>
  );
}
