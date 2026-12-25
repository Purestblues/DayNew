import { useMemo, useState } from 'react';
import { Check, GitBranch, Minus, Plus, RotateCcw, Trash2 } from 'lucide-react';
import type { GoalDto, GoalEdgeDto, GoalNodeDto } from '../core/types';
import { generateId } from '../core/hlc';
import { hapticSnap, hapticTap } from '../utils/haptics';
import { BottomSheet } from '../components/ui/BottomSheet';

interface GoalTreeModalProps {
  goal: GoalDto | null;
  onClose: () => void;
  onToggleNode: (goalId: string, nodeId: string) => void;
  onSaveTree: (goalId: string, nodes: GoalNodeDto[], edges: GoalEdgeDto[]) => void;
}

const NODE_W = 152;
const NODE_H = 54;

export function GoalTreeModal({ goal, onClose, onToggleNode, onSaveTree }: GoalTreeModalProps) {
  const [scale, setScale] = useState(0.5);
  const [pan, setPan] = useState({ x: 8, y: 76 });
  const [newNodeTitle, setNewNodeTitle] = useState('');
  const [parentId, setParentId] = useState<string>('__root__');

  const nodeCoords = useMemo(() => {
    if (!goal) return new Map<string, { x: number; y: number }>();
    const map = new Map<string, { x: number; y: number }>();
    map.set('__root__', { x: goal.rootX ?? 40, y: goal.rootY ?? 150 });
    goal.nodes.forEach((n, idx) => {
      map.set(n.id, {
        x: typeof n.x === 'number' && !Number.isNaN(n.x) ? n.x : 280,
        y: typeof n.y === 'number' && !Number.isNaN(n.y) ? n.y : 60 + idx * 96,
      });
    });
    return map;
  }, [goal]);

  const handleAddNode = () => {
    if (!goal || !newNodeTitle.trim()) return;
    const id = generateId('node');
    const pCoord = nodeCoords.get(parentId) ?? { x: 40, y: 150 };
    const siblingCount = goal.edges.filter((e) => e.fromId === parentId).length;
    const nextNode: GoalNodeDto = {
      id,
      title: newNodeTitle.trim(),
      isCompleted: false,
      due: null,
      x: pCoord.x + 230,
      y: pCoord.y + (siblingCount - 0.5) * 90,
    };
    const nextEdge: GoalEdgeDto = {
      fromId: parentId,
      toId: id,
      kind: parentId === '__root__' ? 'belong' : 'sequence',
      label: null,
      fromSide: 'right',
      toSide: 'left',
    };
    hapticSnap();
    onSaveTree(goal.id, [...goal.nodes, nextNode], [...goal.edges, nextEdge]);
    setNewNodeTitle('');
  };

  const handleDeleteNode = (nodeId: string) => {
    if (!goal) return;
    hapticSnap();
    onSaveTree(
      goal.id,
      goal.nodes.filter((n) => n.id !== nodeId),
      goal.edges.filter((e) => e.fromId !== nodeId && e.toId !== nodeId),
    );
  };

  return (
    <BottomSheet
      open={Boolean(goal)}
      onClose={onClose}
      title={goal ? `目标树 · ${goal.title}` : '目标树'}
      height="88dvh"
      preventAccidentalDismiss
      leftAction={
        <button
          onClick={onClose}
          style={{ fontSize: 15, fontWeight: 600, color: 'var(--accent)', padding: '2px 4px' }}
        >
          完成
        </button>
      }
      rightAction={
        <div style={{ display: 'flex', gap: 4 }}>
          <button className="icon-circle-btn" style={{ width: 28, height: 28 }} onClick={() => setScale((s) => Math.max(0.38, Number((s - 0.12).toFixed(2))))}>
            <Minus size={13} />
          </button>
          <button className="icon-circle-btn" style={{ width: 28, height: 28 }} onClick={() => setScale((s) => Math.min(1.5, Number((s + 0.12).toFixed(2))))}>
            <Plus size={13} />
          </button>
          <button className="icon-circle-btn" style={{ width: 28, height: 28 }} onClick={() => { setScale(0.5); setPan({ x: 8, y: 76 }); }}>
            <RotateCcw size={12} />
          </button>
        </div>
      }
    >
      {goal && (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          {/* Interactive Pan/Zoom Canvas */}
          <div
            className="glass-card"
            onPointerDown={(e) => {
              if ((e.target as HTMLElement).closest('button')) return;
              const startX = e.clientX;
              const startY = e.clientY;
              const base = { ...pan };
              const onMove = (ev: PointerEvent) => {
                setPan({ x: base.x + (ev.clientX - startX), y: base.y + (ev.clientY - startY) });
              };
              const onUp = () => {
                window.removeEventListener('pointermove', onMove);
                window.removeEventListener('pointerup', onUp);
              };
              window.addEventListener('pointermove', onMove);
              window.addEventListener('pointerup', onUp);
            }}
            style={{
              position: 'relative',
              height: 360,
              overflow: 'hidden',
              cursor: 'grab',
              touchAction: 'none',
              backgroundImage:
                'radial-gradient(var(--border-strong) 1px, transparent 1px)',
              backgroundSize: '20px 20px',
            }}
          >
            <div
              style={{
                position: 'absolute',
                left: 0,
                top: 0,
                transform: `translate3d(${pan.x}px, ${pan.y}px, 0) scale(${scale})`,
                transformOrigin: '0 0',
                width: 920,
                height: 540,
              }}
            >
              {/* Curved SVG Edges */}
              <svg width={920} height={540} style={{ position: 'absolute', inset: 0, overflow: 'visible', pointerEvents: 'none' }}>
                {goal.edges.map((edge, idx) => {
                  const from = nodeCoords.get(edge.fromId);
                  const to = nodeCoords.get(edge.toId);
                  if (!from || !to) return null;
                  const x1 = from.x + NODE_W;
                  const y1 = from.y + NODE_H / 2;
                  const x2 = to.x;
                  const y2 = to.y + NODE_H / 2;
                  const mx = (x1 + x2) / 2;
                  const d = `M ${x1} ${y1} C ${mx} ${y1}, ${mx} ${y2}, ${x2} ${y2}`;
                  return (
                    <g key={idx}>
                      <path
                        d={d}
                        fill="none"
                        stroke={edge.kind === 'sequence' ? 'var(--accent)' : 'var(--border-strong)'}
                        strokeWidth={2}
                        strokeDasharray={edge.kind === 'parallel' ? '5 4' : undefined}
                      />
                      {edge.label && (
                        <text
                          x={mx}
                          y={(y1 + y2) / 2 - 5}
                          textAnchor="middle"
                          fill="var(--text-tertiary)"
                          fontSize={10.5}
                          fontWeight={600}
                        >
                          {edge.label}
                        </text>
                      )}
                    </g>
                  );
                })}
              </svg>

              {/* Root Goal Node */}
              <div
                style={{
                  position: 'absolute',
                  left: nodeCoords.get('__root__')!.x,
                  top: nodeCoords.get('__root__')!.y,
                  width: NODE_W,
                  minHeight: NODE_H,
                  padding: '10px 12px',
                  borderRadius: 14,
                  background: goal.color || 'var(--accent)',
                  color: '#fff',
                  boxShadow: '0 8px 22px -6px rgba(0,0,0,0.3)',
                  display: 'flex',
                  alignItems: 'center',
                  gap: 6,
                  fontSize: 13,
                  fontWeight: 680,
                }}
              >
                <GitBranch size={14} style={{ flexShrink: 0 }} />
                <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>{goal.title}</span>
              </div>

              {/* Subgoal Nodes */}
              {goal.nodes.map((node) => {
                const pos = nodeCoords.get(node.id)!;
                return (
                  <div
                    key={node.id}
                    className="glass-surface"
                    style={{
                      position: 'absolute',
                      left: pos.x,
                      top: pos.y,
                      width: NODE_W,
                      minHeight: NODE_H,
                      padding: '8px 10px',
                      borderRadius: 12,
                      display: 'flex',
                      alignItems: 'center',
                      gap: 7,
                      borderColor: node.isCompleted ? 'var(--success)' : undefined,
                    }}
                  >
                    <button
                      onClick={() => {
                        hapticTap();
                        onToggleNode(goal.id, node.id);
                      }}
                      style={{
                        width: 20,
                        height: 20,
                        borderRadius: 99,
                        border: node.isCompleted ? 'none' : '1.6px solid var(--border-strong)',
                        background: node.isCompleted ? 'var(--success)' : 'transparent',
                        color: '#fff',
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'center',
                        flexShrink: 0,
                      }}
                    >
                      {node.isCompleted && <Check size={11} strokeWidth={3} />}
                    </button>
                    <span
                      style={{
                        flex: '1 1 auto',
                        fontSize: 12,
                        fontWeight: 580,
                        color: node.isCompleted ? 'var(--text-tertiary)' : 'var(--text-primary)',
                        textDecoration: node.isCompleted ? 'line-through' : 'none',
                        lineHeight: 1.25,
                      }}
                    >
                      {node.title}
                    </span>
                    <button
                      onClick={() => handleDeleteNode(node.id)}
                      style={{ color: 'var(--text-disabled)', flexShrink: 0 }}
                    >
                      <Trash2 size={12} />
                    </button>
                  </div>
                );
              })}
            </div>
          </div>

          <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)', textAlign: 'center' }}>
            可拖动画布浏览与缩放，节点变更会随 WebDAV / S3 与 Windows 目标树双向同步
          </div>

          {/* Add child node form */}
          <div className="ios-group" style={{ padding: 12, display: 'flex', flexDirection: 'column', gap: 9 }}>
            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}>
              <span style={{ fontSize: 12, fontWeight: 640, color: 'var(--text-secondary)' }}>添加子目标节点</span>
              <select
                value={parentId}
                onChange={(e) => setParentId(e.target.value)}
                style={{
                  height: 30,
                  padding: '0 8px',
                  borderRadius: 8,
                  background: 'var(--surface-3)',
                  border: '1px solid var(--border-subtle)',
                  maxWidth: 160,
                  fontSize: 13,
                }}
              >
                <option value="__root__">挂到：根目标</option>
                {goal.nodes.map((n) => (
                  <option key={n.id} value={n.id}>挂到：{n.title}</option>
                ))}
              </select>
            </div>
            <div style={{ display: 'flex', gap: 8 }}>
              <input
                type="text"
                value={newNodeTitle}
                onChange={(e) => setNewNodeTitle(e.target.value)}
                placeholder="输入子目标名称"
                style={{
                  flex: '1 1 auto',
                  minWidth: 0,
                  height: 40,
                  padding: '0 12px',
                  borderRadius: 10,
                  background: 'var(--surface-3)',
                  border: '1px solid var(--border-subtle)',
                }}
              />
              <button
                className="primary-cta"
                style={{ height: 40, padding: '0 16px', fontSize: 13.5, borderRadius: 10, flexShrink: 0, whiteSpace: 'nowrap' }}
                onClick={handleAddNode}
              >
                添加
              </button>
            </div>
          </div>
        </div>
      )}
    </BottomSheet>
  );
}
