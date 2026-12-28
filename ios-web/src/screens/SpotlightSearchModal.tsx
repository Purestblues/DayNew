import { useMemo, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Check, MapPin, Search, Tag, Target, User, X } from 'lucide-react';
import { formatShortDateZh } from '../core/dateUtils';
import { parseDue } from '../core/deadlineRules';
import { useAppStore } from '../state/AppStoreContext';
import { hapticTap } from '../utils/haptics';

interface SpotlightSearchModalProps {
  open: boolean;
  onClose: () => void;
  onOpenTask: (taskId: string) => void;
  onOpenGoal: (goalId: string) => void;
  onOpenCategories: () => void;
}

export function SpotlightSearchModal({
  open,
  onClose,
  onOpenTask,
  onOpenGoal,
  onOpenCategories,
}: SpotlightSearchModalProps) {
  const store = useAppStore();
  const [query, setQuery] = useState('');

  const tokens = useMemo(
    () => query.trim().toLowerCase().split(/\s+/).filter(Boolean),
    [query],
  );

  const matchAll = (haystack: string) => tokens.length === 0 || tokens.every((tk) => haystack.includes(tk));

  const results = useMemo(() => {
    const schedules = store.activeSchedules
      .filter((s) => {
        const tagNames = s.tagIds.map((id) => store.activeTags.find((t) => t.id === id)?.name ?? '').join(' ');
        const perNames = s.personIds.map((id) => store.activePersons.find((p) => p.id === id)?.name ?? '').join(' ');
        const locNames = s.locationIds.map((id) => store.activeLocations.find((l) => l.id === id)?.name ?? '').join(' ');
        const hay = `${s.title} ${s.note} ${tagNames} ${perNames} ${locNames}`.toLowerCase();
        return matchAll(hay);
      })
      .slice(0, 20);

    const goals = store.activeGoals.filter((g) => matchAll(`${g.title} ${g.nodes.map((n) => n.title).join(' ')}`.toLowerCase()));
    const tags = store.activeTags.filter((t) => matchAll(t.name.toLowerCase()));
    const persons = store.activePersons.filter((p) => matchAll(p.name.toLowerCase()));
    const locations = store.activeLocations.filter((l) => matchAll(l.name.toLowerCase()));
    return { schedules, goals, tags, persons, locations };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tokens, store.activeSchedules, store.activeGoals, store.activeTags, store.activePersons, store.activeLocations]);

  return (
    <AnimatePresence>
      {open && (
        <motion.div
          initial={{ opacity: 0 }}
          animate={{ opacity: 1 }}
          exit={{ opacity: 0 }}
          transition={{ duration: 0.18 }}
          style={{
            position: 'fixed',
            inset: 0,
            zIndex: 95,
            background: 'var(--glass-bg-heavy)',
            backdropFilter: 'saturate(200%) blur(32px)',
            WebkitBackdropFilter: 'saturate(200%) blur(32px)',
            display: 'flex',
            flexDirection: 'column',
            paddingTop: 'calc(var(--sat) + 12px)',
          }}
        >
          {/* Search Bar */}
          <div style={{ display: 'flex', alignItems: 'center', gap: 10, padding: '0 16px 12px', borderBottom: '1px solid var(--divider)' }}>
            <div
              className="glass-card"
              style={{
                flex: '1 1 auto',
                height: 44,
                borderRadius: 999,
                display: 'flex',
                alignItems: 'center',
                gap: 8,
                padding: '0 14px',
              }}
            >
              <Search size={17} style={{ color: 'var(--text-tertiary)', flexShrink: 0 }} />
              <input
                type="search"
                autoFocus
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                placeholder="搜索日程、目标、标签、人物或地点…"
                style={{ flex: 1, background: 'none', border: 'none', outline: 'none' }}
              />
              {query && (
                <button onClick={() => setQuery('')} style={{ color: 'var(--text-tertiary)' }}>
                  <X size={16} />
                </button>
              )}
            </div>
            <button
              onClick={() => {
                hapticTap();
                onClose();
              }}
              style={{ fontSize: 15, fontWeight: 600, color: 'var(--accent)', flexShrink: 0 }}
            >
              完成
            </button>
          </div>

          {/* Results */}
          <div className="scroll-pane" style={{ padding: '14px 16px calc(var(--sab) + 32px)', display: 'flex', flexDirection: 'column', gap: 16 }}>
            {results.goals.length > 0 && (
              <div>
                <div className="ios-group-label">目标 ({results.goals.length})</div>
                <div className="ios-group">
                  {results.goals.map((g) => (
                    <button
                      key={g.id}
                      className="ios-group-row"
                      style={{ width: '100%', textAlign: 'left' }}
                      onClick={() => {
                        onOpenGoal(g.id);
                        onClose();
                      }}
                    >
                      <div style={{ display: 'flex', alignItems: 'center', gap: 9 }}>
                        <Target size={16} style={{ color: g.color }} />
                        <span style={{ fontSize: 14.5, fontWeight: 580 }}>{g.title}</span>
                      </div>
                    </button>
                  ))}
                </div>
              </div>
            )}

            {results.schedules.length > 0 && (
              <div>
                <div className="ios-group-label">日程 ({results.schedules.length})</div>
                <div className="ios-group">
                  {results.schedules.map((s) => (
                    <button
                      key={s.id}
                      className="ios-group-row"
                      style={{ width: '100%', textAlign: 'left' }}
                      onClick={() => {
                        onOpenTask(s.id);
                        onClose();
                      }}
                    >
                      <div style={{ display: 'flex', alignItems: 'center', gap: 9, minWidth: 0, flex: 1 }}>
                        <span
                          style={{
                            width: 17,
                            height: 17,
                            borderRadius: 99,
                            background: s.done ? 'var(--success)' : 'transparent',
                            border: s.done ? 'none' : '1.6px solid var(--border-strong)',
                            display: 'flex',
                            alignItems: 'center',
                            justifyContent: 'center',
                            color: '#fff',
                            flexShrink: 0,
                          }}
                        >
                          {s.done && <Check size={10} strokeWidth={3} />}
                        </span>
                        <span style={{ fontSize: 14.5, fontWeight: 560, color: s.done ? 'var(--text-tertiary)' : 'var(--text-primary)', textDecoration: s.done ? 'line-through' : 'none', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                          {s.title}
                        </span>
                      </div>
                      <span className="tnum" style={{ fontSize: 11.5, color: 'var(--text-tertiary)', flexShrink: 0 }}>
                        {parseDue(s.due).date ? formatShortDateZh(parseDue(s.due).date!, store.todayStr) : '未来'}
                      </span>
                    </button>
                  ))}
                </div>
              </div>
            )}

            {(results.tags.length > 0 || results.persons.length > 0 || results.locations.length > 0) && (
              <div>
                <div className="ios-group-label">分类</div>
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 7 }}>
                  {results.tags.map((t) => (
                    <button key={t.id} className="pill-btn" onClick={() => { onOpenCategories(); onClose(); }}>
                      <Tag size={12} style={{ color: t.color }} /> {t.name}
                    </button>
                  ))}
                  {results.persons.map((p) => (
                    <button key={p.id} className="pill-btn" onClick={() => { onOpenCategories(); onClose(); }}>
                      <User size={12} /> {p.name}
                    </button>
                  ))}
                  {results.locations.map((l) => (
                    <button key={l.id} className="pill-btn" onClick={() => { onOpenCategories(); onClose(); }}>
                      <MapPin size={12} /> {l.name}
                    </button>
                  ))}
                </div>
              </div>
            )}
          </div>
        </motion.div>
      )}
    </AnimatePresence>
  );
}
