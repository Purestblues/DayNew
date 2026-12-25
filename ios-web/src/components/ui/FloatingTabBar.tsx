import { motion } from 'framer-motion';
import { CalendarDays, LayoutGrid, Plus, SunMedium, Target, Timer } from 'lucide-react';
import { hapticTap } from '../../utils/haptics';

export type MainTab = 'overview' | 'timeline' | 'focus' | 'goals' | 'organize';

interface FloatingTabBarProps {
  activeTab: MainTab;
  overdueCount: number;
  isFocusRunning: boolean;
  isEditorOpen: boolean;
  onSelectTab: (tab: MainTab) => void;
  onQuickAdd: () => void;
}

const TABS: Array<{ id: MainTab; label: string; icon: typeof CalendarDays }> = [
  { id: 'overview', label: '概览', icon: SunMedium },
  { id: 'timeline', label: '时间轴', icon: CalendarDays },
  { id: 'focus', label: '专注', icon: Timer },
  { id: 'goals', label: '目标', icon: Target },
  { id: 'organize', label: '整理', icon: LayoutGrid },
];

export function FloatingTabBar({
  activeTab,
  overdueCount,
  isFocusRunning,
  isEditorOpen,
  onSelectTab,
  onQuickAdd,
}: FloatingTabBarProps) {
  return (
    <div
      style={{
        position: 'fixed',
        left: 0,
        right: 0,
        bottom: 'var(--dock-bottom-gap)',
        zIndex: 40,
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        gap: 10,
        padding: '0 14px',
        pointerEvents: 'none',
      }}
    >
      {/* Main liquid glass tab capsule */}
      <nav
        className="glass-dock"
        aria-label="主导航"
        style={{
          pointerEvents: 'auto',
          flex: '1 1 auto',
          maxWidth: 348,
          height: 'var(--dock-height)',
          borderRadius: 'var(--radius-pill)',
          padding: 5,
          display: 'grid',
          gridTemplateColumns: 'repeat(5, 1fr)',
          alignItems: 'stretch',
        }}
      >
        {TABS.map((tab) => {
          const Icon = tab.icon;
          const active = activeTab === tab.id;
          const showOverdueBadge = tab.id === 'organize' && overdueCount > 0;
          const showFocusDot = tab.id === 'focus' && isFocusRunning && !active;

          return (
            <button
              key={tab.id}
              onClick={() => {
                hapticTap();
                onSelectTab(tab.id);
              }}
              aria-current={active ? 'page' : undefined}
              style={{
                position: 'relative',
                borderRadius: 'var(--radius-pill)',
                display: 'flex',
                flexDirection: 'column',
                alignItems: 'center',
                justifyContent: 'center',
                gap: 2,
                color: active ? 'var(--accent)' : 'var(--text-secondary)',
                transition: 'color 180ms ease',
              }}
            >
              {active && (
                <motion.span
                  layoutId="activeTabGlass"
                  transition={{ type: 'spring', stiffness: 460, damping: 36, mass: 0.7 }}
                  style={{
                    position: 'absolute',
                    inset: 0,
                    borderRadius: 'var(--radius-pill)',
                    background: 'var(--selection-pill)',
                    boxShadow: 'inset 0 1px 0 rgba(255,255,255,0.6), 0 2px 10px -4px rgba(46,52,64,0.16)',
                  }}
                />
              )}
              <span style={{ position: 'relative', zIndex: 1, display: 'inline-flex' }}>
                <Icon size={20} strokeWidth={active ? 2.3 : 1.85} />
                {showOverdueBadge && (
                  <span
                    className="tnum"
                    style={{
                      position: 'absolute',
                      top: -5,
                      right: -9,
                      minWidth: 16,
                      height: 16,
                      padding: '0 4px',
                      borderRadius: 999,
                      background: 'var(--danger)',
                      color: '#fff',
                      fontSize: 10,
                      fontWeight: 700,
                      display: 'flex',
                      alignItems: 'center',
                      justifyContent: 'center',
                      boxShadow: '0 2px 6px rgba(191,97,106,0.45)',
                    }}
                  >
                    {overdueCount > 99 ? '99+' : overdueCount}
                  </span>
                )}
                {showFocusDot && (
                  <span
                    className="breathe"
                    style={{
                      position: 'absolute',
                      top: -2,
                      right: -3,
                      width: 7,
                      height: 7,
                      borderRadius: 999,
                      background: 'var(--accent)',
                      boxShadow: '0 0 8px var(--accent-glow)',
                    }}
                  />
                )}
              </span>
              <span
                style={{
                  position: 'relative',
                  zIndex: 1,
                  fontSize: 10.5,
                  fontWeight: active ? 660 : 520,
                  letterSpacing: '0.01em',
                  lineHeight: 1.1,
                }}
              >
                {tab.label}
              </span>
            </button>
          );
        })}
      </nav>

      {/* Detached Frost Blue Liquid Glass Quick Add FAB */}
      <motion.button
        aria-label="新建日程"
        onClick={() => {
          hapticTap();
          onQuickAdd();
        }}
        whileTap={{ scale: 0.9 }}
        animate={{
          rotate: isEditorOpen ? 45 : 0,
          scale: isEditorOpen ? 1.05 : 1,
        }}
        transition={{ type: 'spring', stiffness: 420, damping: 28 }}
        style={{
          pointerEvents: 'auto',
          width: 58,
          height: 58,
          borderRadius: 'var(--radius-pill)',
          flexShrink: 0,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'center',
          color: '#ffffff',
          background: 'linear-gradient(145deg, #648EF2 0%, #3E67D8 100%)',
          border: '1px solid rgba(255, 255, 255, 0.36)',
          boxShadow:
            'inset 0 1px 1px rgba(255, 255, 255, 0.45), 0 14px 28px -8px rgba(62, 103, 216, 0.52), 0 4px 10px -2px rgba(0, 0, 0, 0.14)',
        }}
      >
        <Plus size={26} strokeWidth={2.5} />
      </motion.button>
    </div>
  );
}
