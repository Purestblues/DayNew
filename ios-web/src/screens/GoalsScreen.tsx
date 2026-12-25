import { useMemo, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Calendar, Check, ChevronDown, ChevronRight, Edit3, GitBranch, Plus, Trash2 } from 'lucide-react';
import { formatShortDateZh } from '../core/dateUtils';
import { parseDue } from '../core/deadlineRules';
import type { GoalDto, ScheduleDto } from '../core/types';
import { useAppStore, type EditorSeedDraft } from '../state/AppStoreContext';
import { hapticComplete, hapticSnap, hapticTap } from '../utils/haptics';
import { GlassHeader } from '../components/ui/GlassHeader';
import { BottomSheet } from '../components/ui/BottomSheet';
import { ConfirmDialog } from '../components/ui/ConfirmDialog';
import { GoalTreeModal } from './GoalTreeModal';

const GOAL_PALETTE = ['#527CE6', '#5C9A64', '#C98A3E', '#7D5B8C', '#4C8CA0', '#BF616A', '#6D7BE8'];

interface GoalsScreenProps {
  focusGoalId?: string | null;
  onClearFocusGoal?: () => void;
  onOpenSearch: () => void;
  onOpenSettings: () => void;
  onOpenEditor: (seed: EditorSeedDraft) => void;
}

export function GoalsScreen({
  focusGoalId,
  onClearFocusGoal,
  onOpenSearch,
  onOpenSettings,
  onOpenEditor,
}: GoalsScreenProps) {
  const {
    activeGoals,
    activeSchedules,
    todayStr,
    isDark,
    syncing,
    hasCloudConfig,
    cycleThemeQuick,
    triggerSyncNow,
    upsertGoal,
    deleteGoal,
    toggleGoalCompleted,
    toggleGoalNodeCompleted,
    updateGoalTree,
    toggleScheduleDone,
  } = useAppStore();

  const [scrollTop, setScrollTop] = useState(0);
  const [expandedId, setExpandedId] = useState<string | null>(focusGoalId ?? activeGoals[0]?.id ?? null);
  const [treeGoalId, setTreeGoalId] = useState<string | null>(null);
  const [editorGoal, setEditorGoal] = useState<{ id?: string; title: string; color: string; due: string } | null>(null);
  const [goalDirty, setGoalDirty] = useState(false);
  const [confirmDiscardGoal, setConfirmDiscardGoal] = useState(false);

  const handleRequestCloseGoal = () => {
    if (goalDirty) {
      setConfirmDiscardGoal(true);
    } else {
      setEditorGoal(null);
    }
  };

  // Sync external focus goal jump
  if (focusGoalId && expandedId !== focusGoalId) {
    setExpandedId(focusGoalId);
    onClearFocusGoal?.();
  }

  const treeGoal = useMemo(() => activeGoals.find((g) => g.id === treeGoalId) ?? null, [activeGoals, treeGoalId]);

  const linkedTasksMap = useMemo(() => {
    const map = new Map<string, ScheduleDto[]>();
    for (const g of activeGoals) map.set(g.id, []);
    for (const s of activeSchedules) {
      const ids = new Set<string>();
      if (s.goalId) ids.add(s.goalId);
      for (const r of s.goalRefs) if (r.goalId) ids.add(r.goalId);
      for (const id of ids) {
        map.get(id)?.push(s);
      }
    }
    return map;
  }, [activeGoals, activeSchedules]);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
      <div className="scroll-pane" onScroll={(e) => setScrollTop(e.currentTarget.scrollTop)}>
        <GlassHeader
          title="目标"
          subtitle={`${activeGoals.length} 个长期目标`}
          scrollTop={scrollTop}
          isDark={isDark}
          syncing={syncing}
          hasCloudSync={hasCloudConfig}
          onSearch={onOpenSearch}
          onToggleTheme={cycleThemeQuick}
          onSync={() => void triggerSyncNow()}
          onSettings={onOpenSettings}
        />

        <div style={{ padding: '4px 16px var(--content-bottom-pad)', display: 'flex', flexDirection: 'column', gap: 12 }}>
          {/* Quick add goal bar */}
          <button
            className="glass-surface"
            onClick={() => {
              hapticTap();
              setGoalDirty(false);
              setEditorGoal({
                title: '',
                color: GOAL_PALETTE[activeGoals.length % GOAL_PALETTE.length],
                due: '',
              });
            }}
            style={{
              height: 44,
              borderRadius: 'var(--radius-md)',
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'center',
              gap: 6,
              fontSize: 14,
              fontWeight: 620,
              color: 'var(--accent)',
            }}
          >
            <Plus size={16} strokeWidth={2.5} /> 新建长期目标
          </button>

          {activeGoals.length === 0 ? (
            <div className="glass-card" style={{ padding: 28, textAlign: 'center', color: 'var(--text-tertiary)', fontSize: 13.5 }}>
              还没有创建长期目标，拆解目标能让每天的行动更有方向
            </div>
          ) : (
            activeGoals.map((goal: GoalDto) => {
              const linked = linkedTasksMap.get(goal.id) ?? [];
              const doneTasks = linked.filter((s) => s.done).length;
              const doneNodes = goal.nodes.filter((n) => n.isCompleted).length;
              const total = linked.length + goal.nodes.length;
              const pct = total === 0 ? (goal.isCompleted ? 100 : 0) : Math.round(((doneTasks + doneNodes) / total) * 100);
              const expanded = expandedId === goal.id;
              const dueDate = parseDue(goal.due).date;
              const color = goal.color || '#527CE6';
              const r = 20;
              const circ = 2 * Math.PI * r;

              return (
                <section key={goal.id} className="glass-card" style={{ overflow: 'hidden' }}>
                  {/* Goal header */}
                  <div
                    onClick={() => {
                      hapticTap();
                      setExpandedId(expanded ? null : goal.id);
                    }}
                    style={{
                      display: 'flex',
                      alignItems: 'center',
                      gap: 12,
                      padding: '14px 14px',
                      cursor: 'pointer',
                    }}
                  >
                    {/* Mini progress ring */}
                    <div style={{ position: 'relative', width: 48, height: 48, flexShrink: 0 }}>
                      <svg width={48} height={48} viewBox="0 0 48 48" style={{ transform: 'rotate(-90deg)' }}>
                        <circle cx={24} cy={24} r={r} fill="none" stroke="var(--divider)" strokeWidth={4.5} />
                        <circle
                          cx={24}
                          cy={24}
                          r={r}
                          fill="none"
                          stroke={color}
                          strokeWidth={4.5}
                          strokeLinecap="round"
                          strokeDasharray={circ}
                          strokeDashoffset={circ * (1 - pct / 100)}
                          style={{ transition: 'stroke-dashoffset 400ms ease' }}
                        />
                      </svg>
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
                          color,
                        }}
                      >
                        {pct}%
                      </span>
                    </div>

                    <div style={{ flex: '1 1 auto', minWidth: 0 }}>
                      <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                        <span
                          style={{
                            fontSize: 15.5,
                            fontWeight: 660,
                            color: goal.isCompleted ? 'var(--text-tertiary)' : 'var(--text-primary)',
                            textDecoration: goal.isCompleted ? 'line-through' : 'none',
                            overflow: 'hidden',
                            textOverflow: 'ellipsis',
                            whiteSpace: 'nowrap',
                          }}
                        >
                          {goal.title}
                        </span>
                      </div>
                      <div className="tnum" style={{ display: 'flex', flexWrap: 'wrap', gap: 8, marginTop: 4, fontSize: 11.5, color: 'var(--text-tertiary)' }}>
                        <span>子目标 {doneNodes}/{goal.nodes.length}</span>
                        <span>关联日程 {doneTasks}/{linked.length}</span>
                        {dueDate && (
                          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 3 }}>
                            <Calendar size={10.5} /> {formatShortDateZh(dueDate, todayStr)}
                          </span>
                        )}
                      </div>
                    </div>

                    <span style={{ color: 'var(--text-disabled)' }}>
                      {expanded ? <ChevronDown size={17} /> : <ChevronRight size={17} />}
                    </span>
                  </div>

                  {/* Expanded Details */}
                  <AnimatePresence initial={false}>
                    {expanded && (
                      <motion.div
                        initial={{ height: 0, opacity: 0 }}
                        animate={{ height: 'auto', opacity: 1 }}
                        exit={{ height: 0, opacity: 0 }}
                        transition={{ duration: 0.22 }}
                        style={{ overflow: 'hidden' }}
                      >
                        <div style={{ borderTop: '1px solid var(--divider)', padding: '11px 14px 14px', display: 'flex', flexDirection: 'column', gap: 11 }}>
                          {/* Toolbar */}
                          <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                            <button
                              className="pill-btn accent-soft"
                              style={{ height: 30, fontSize: 12, padding: '0 10px' }}
                              onClick={() => {
                                hapticTap();
                                setTreeGoalId(goal.id);
                              }}
                            >
                              <GitBranch size={12} /> 目标树
                            </button>
                            <button
                              className="pill-btn"
                              style={{ height: 30, fontSize: 12, padding: '0 10px' }}
                              onClick={() => {
                                hapticTap();
                                onOpenEditor({
                                  mode: 'schedule',
                                  due: todayStr,
                                  goalId: goal.id,
                                  goalRefs: [{ goalId: goal.id, nodeId: null }],
                                });
                              }}
                            >
                              <Plus size={12} /> 加任务
                            </button>
                            <button
                              className="pill-btn"
                              style={{ height: 30, fontSize: 12, padding: '0 10px' }}
                              onClick={() => {
                                hapticTap();
                                setGoalDirty(false);
                                setEditorGoal({
                                  id: goal.id,
                                  title: goal.title,
                                  color: goal.color,
                                  due: dueDate ?? '',
                                });
                              }}
                            >
                              <Edit3 size={11.5} /> 编辑
                            </button>
                            <button
                              className="pill-btn"
                              style={{ height: 30, fontSize: 12, padding: '0 10px', color: goal.isCompleted ? 'var(--warning)' : 'var(--success)' }}
                              onClick={() => {
                                hapticComplete();
                                toggleGoalCompleted(goal.id);
                              }}
                            >
                              {goal.isCompleted ? '重开' : '完成'}
                            </button>
                          </div>

                          {/* Subgoals checklist */}
                          {goal.nodes.length > 0 && (
                            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                              <div style={{ fontSize: 11.5, fontWeight: 640, color: 'var(--text-tertiary)' }}>子目标进度</div>
                              {goal.nodes.map((node) => (
                                <button
                                  key={node.id}
                                  onClick={() => {
                                    hapticTap();
                                    toggleGoalNodeCompleted(goal.id, node.id);
                                  }}
                                  style={{
                                    display: 'flex',
                                    alignItems: 'center',
                                    gap: 8,
                                    padding: '7px 10px',
                                    borderRadius: 10,
                                    background: 'var(--surface-3)',
                                    textAlign: 'left',
                                  }}
                                >
                                  <span
                                    style={{
                                      width: 17,
                                      height: 17,
                                      borderRadius: 6,
                                      border: node.isCompleted ? 'none' : '1.6px solid var(--border-strong)',
                                      background: node.isCompleted ? color : 'transparent',
                                      color: '#fff',
                                      display: 'flex',
                                      alignItems: 'center',
                                      justifyContent: 'center',
                                      flexShrink: 0,
                                    }}
                                  >
                                    {node.isCompleted && <Check size={11} strokeWidth={3} />}
                                  </span>
                                  <span
                                    style={{
                                      flex: '1 1 auto',
                                      fontSize: 13,
                                      color: node.isCompleted ? 'var(--text-tertiary)' : 'var(--text-primary)',
                                      textDecoration: node.isCompleted ? 'line-through' : 'none',
                                    }}
                                  >
                                    {node.title}
                                  </span>
                                  {node.due && (
                                    <span className="tnum" style={{ fontSize: 11, color: 'var(--text-tertiary)' }}>
                                      {formatShortDateZh(parseDue(node.due).date ?? node.due, todayStr)}
                                    </span>
                                  )}
                                </button>
                              ))}
                            </div>
                          )}

                          {/* Linked tasks */}
                          {linked.length > 0 && (
                            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                              <div style={{ fontSize: 11.5, fontWeight: 640, color: 'var(--text-tertiary)' }}>关联日程</div>
                              {linked.map((s) => (
                                <div
                                  key={s.id}
                                  style={{
                                    display: 'flex',
                                    alignItems: 'center',
                                    gap: 8,
                                    padding: '6px 10px',
                                    borderRadius: 10,
                                    background: 'var(--surface-3)',
                                  }}
                                >
                                  <button
                                    onClick={() => {
                                      hapticComplete();
                                      toggleScheduleDone(s.id);
                                    }}
                                    style={{
                                      width: 17,
                                      height: 17,
                                      borderRadius: 99,
                                      border: s.done ? 'none' : '1.6px solid var(--border-strong)',
                                      background: s.done ? 'var(--success)' : 'transparent',
                                      color: '#fff',
                                      display: 'flex',
                                      alignItems: 'center',
                                      justifyContent: 'center',
                                      flexShrink: 0,
                                    }}
                                  >
                                    {s.done && <Check size={10.5} strokeWidth={3} />}
                                  </button>
                                  <span
                                    onClick={() => onOpenEditor({ mode: 'edit', id: s.id })}
                                    style={{
                                      flex: '1 1 auto',
                                      fontSize: 13,
                                      color: s.done ? 'var(--text-tertiary)' : 'var(--text-primary)',
                                      textDecoration: s.done ? 'line-through' : 'none',
                                      overflow: 'hidden',
                                      textOverflow: 'ellipsis',
                                      whiteSpace: 'nowrap',
                                      cursor: 'pointer',
                                    }}
                                  >
                                    {s.title}
                                  </span>
                                  {s.due && (
                                    <span className="tnum" style={{ fontSize: 11, color: 'var(--text-tertiary)' }}>
                                      {formatShortDateZh(parseDue(s.due).date ?? '', todayStr)}
                                    </span>
                                  )}
                                </div>
                              ))}
                            </div>
                          )}
                        </div>
                      </motion.div>
                    )}
                  </AnimatePresence>
                </section>
              );
            })
          )}
        </div>
      </div>

      {/* Interactive Goal Tree Viewer / Editor Modal */}
      <GoalTreeModal
        goal={treeGoal}
        onClose={() => setTreeGoalId(null)}
        onToggleNode={toggleGoalNodeCompleted}
        onSaveTree={(gId, nodes, edges) => updateGoalTree(gId, nodes, edges)}
      />

      {/* Goal Create / Edit Sheet */}
      <BottomSheet
        open={Boolean(editorGoal)}
        onClose={handleRequestCloseGoal}
        title={editorGoal?.id ? '编辑目标' : '新建目标'}
        height="auto"
        preventAccidentalDismiss
        leftAction={
          <button
            onClick={handleRequestCloseGoal}
            style={{ fontSize: 15, fontWeight: 520, color: 'var(--text-secondary)', padding: '4px 6px', minHeight: 34 }}
          >
            取消
          </button>
        }
        rightAction={
          <button
            disabled={!editorGoal?.title.trim()}
            style={{
              fontSize: 15,
              fontWeight: 680,
              color: 'var(--accent)',
              padding: '4px 10px',
              borderRadius: 99,
              background: 'var(--accent-tint)',
              opacity: editorGoal?.title.trim() ? 1 : 0.42,
              cursor: editorGoal?.title.trim() ? 'pointer' : 'not-allowed',
            }}
            onClick={() => {
              if (!editorGoal?.title.trim()) return;
              hapticSnap();
              upsertGoal(
                {
                  title: editorGoal.title.trim(),
                  color: editorGoal.color,
                  due: editorGoal.due || null,
                },
                editorGoal.id,
              );
              setGoalDirty(false);
              setEditorGoal(null);
            }}
          >
            保存
          </button>
        }
      >
        {editorGoal && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <div className="ios-group">
              <div className="ios-group-row">
                <input
                  type="text"
                  value={editorGoal.title}
                  onChange={(e) => {
                    setGoalDirty(true);
                    setEditorGoal({ ...editorGoal, title: e.target.value });
                  }}
                  placeholder="目标名称（例如：发表年度研究论文）"
                  style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                />
              </div>
              <div className="ios-group-row">
                <span style={{ fontSize: 14, color: 'var(--text-secondary)' }}>截止日期（可选）</span>
                <input
                  type="date"
                  value={editorGoal.due}
                  onChange={(e) => {
                    setGoalDirty(true);
                    setEditorGoal({ ...editorGoal, due: e.target.value });
                  }}
                  style={{ background: 'var(--surface-3)', border: '1px solid var(--border-subtle)', borderRadius: 8, padding: '4px 8px' }}
                />
              </div>
            </div>

            <div>
              <div className="ios-group-label">主题色</div>
              <div style={{ display: 'flex', gap: 10, padding: '4px 4px' }}>
                {GOAL_PALETTE.map((c) => (
                  <button
                    key={c}
                    onClick={() => {
                      setGoalDirty(true);
                      setEditorGoal({ ...editorGoal, color: c });
                    }}
                    style={{
                      width: 32,
                      height: 32,
                      borderRadius: 99,
                      background: c,
                      border: editorGoal.color === c ? '3px solid var(--text-primary)' : '2px solid transparent',
                      boxShadow: editorGoal.color === c ? `0 0 0 2px var(--bg-canvas)` : 'none',
                    }}
                  />
                ))}
              </div>
            </div>

            {editorGoal.id && (
              <button
                onClick={() => {
                  hapticSnap();
                  deleteGoal(editorGoal.id!);
                  setGoalDirty(false);
                  setEditorGoal(null);
                }}
                style={{
                  height: 44,
                  borderRadius: 14,
                  background: 'var(--danger-tint)',
                  color: 'var(--danger)',
                  fontSize: 14.5,
                  fontWeight: 620,
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  gap: 6,
                }}
              >
                <Trash2 size={15} /> 删除此目标（保留关联任务）
              </button>
            )}
          </div>
        )}
      </BottomSheet>

      <ConfirmDialog
        open={confirmDiscardGoal}
        title="放弃未保存的目标？"
        description="返回后当前填写的目标信息将不会保存。"
        confirmLabel="放弃"
        cancelLabel="继续编辑"
        danger
        onConfirm={() => {
          setConfirmDiscardGoal(false);
          setGoalDirty(false);
          setEditorGoal(null);
        }}
        onCancel={() => setConfirmDiscardGoal(false)}
      />
    </div>
  );
}
