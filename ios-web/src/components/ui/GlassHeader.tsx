import type { ReactNode } from 'react';
import { Moon, RefreshCw, Search, Settings, Sun } from 'lucide-react';

interface GlassHeaderProps {
  title: string;
  subtitle?: string;
  scrollTop: number;
  isDark: boolean;
  syncing: boolean;
  hasCloudSync: boolean;
  onSearch: () => void;
  onToggleTheme: () => void;
  onSync: () => void;
  onSettings: () => void;
  leftAction?: ReactNode;
}

/**
 * Authentic iOS Large Title header that smoothly collapses into a frosted
 * top navigation bar as the user scrolls past 24px.
 */
export function GlassHeader({
  title,
  subtitle,
  scrollTop,
  isDark,
  syncing,
  hasCloudSync,
  onSearch,
  onToggleTheme,
  onSync,
  onSettings,
  leftAction,
}: GlassHeaderProps) {
  const progress = Math.max(0, Math.min(1, (scrollTop - 10) / 38));
  const showCompactTitle = scrollTop > 26;

  return (
    <header
      style={{
        position: 'sticky',
        top: 0,
        zIndex: 30,
        paddingTop: 'var(--header-sat, var(--sat))',
        background: progress > 0.04 ? `var(--glass-bg-heavy)` : 'transparent',
        backdropFilter: progress > 0.04 ? `saturate(200%) blur(${Math.round(progress * 26)}px)` : 'none',
        WebkitBackdropFilter: progress > 0.04 ? `saturate(200%) blur(${Math.round(progress * 26)}px)` : 'none',
        borderBottom: progress > 0.55 ? '1px solid var(--divider)' : '1px solid transparent',
        transition: 'background-color 180ms ease, border-color 180ms ease',
      }}
    >
      {/* Compact fixed top bar */}
      <div
        style={{
          height: 50,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '0 16px',
          gap: 10,
        }}
      >
        <div style={{ display: 'flex', alignItems: 'center', gap: 8, minWidth: 72 }}>
          {leftAction ?? (
            <span
              style={{
                display: 'inline-flex',
                alignItems: 'center',
                gap: 6,
                opacity: showCompactTitle ? 0 : 1,
                transition: 'opacity 160ms ease',
                fontSize: 12,
                fontWeight: 600,
                color: 'var(--accent)',
                letterSpacing: '0.02em',
              }}
            >
              <span
                style={{
                  width: 8,
                  height: 8,
                  borderRadius: 999,
                  background: 'linear-gradient(135deg, #527CE6, #88C0D0)',
                  boxShadow: '0 0 8px var(--accent-glow)',
                }}
              />
              日新
            </span>
          )}
        </div>

        {/* Center compact title fading in on scroll */}
        <div
          style={{
            position: 'absolute',
            left: '50%',
            transform: `translateX(-50%) translateY(${showCompactTitle ? 0 : 6}px)`,
            opacity: showCompactTitle ? 1 : 0,
            pointerEvents: 'none',
            fontSize: 16,
            fontWeight: 650,
            letterSpacing: '-0.01em',
            color: 'var(--text-primary)',
            transition: 'opacity 180ms ease, transform 200ms cubic-bezier(0.2, 0.9, 0.3, 1)',
            whiteSpace: 'nowrap',
          }}
        >
          {title}
        </div>

        {/* Right glass action buttons */}
        <div style={{ display: 'flex', alignItems: 'center', gap: 7, flexShrink: 0 }}>
          <button
            className="icon-circle-btn"
            aria-label="全局搜索"
            onClick={onSearch}
            title="搜索"
          >
            <Search size={16} strokeWidth={2} />
          </button>
          {hasCloudSync && (
            <button
              className="icon-circle-btn"
              aria-label="手动同步"
              onClick={onSync}
              title="立即同步"
              style={{ color: syncing ? 'var(--accent)' : 'var(--text-primary)' }}
            >
              <RefreshCw size={15} strokeWidth={2} className={syncing ? 'spin' : undefined} />
            </button>
          )}
          <button
            className="icon-circle-btn"
            aria-label={isDark ? '切换浅色模式' : '切换深色模式'}
            onClick={onToggleTheme}
            title="切换外观"
          >
            {isDark ? <Sun size={16} strokeWidth={2} /> : <Moon size={16} strokeWidth={2} />}
          </button>
          <button
            className="icon-circle-btn"
            aria-label="设置"
            onClick={onSettings}
            title="设置"
          >
            <Settings size={16} strokeWidth={2} />
          </button>
        </div>
      </div>

      {/* Expandable Large Title row */}
      <div
        style={{
          overflow: 'hidden',
          maxHeight: Math.round(58 * (1 - progress)),
          opacity: Math.max(0, 1 - progress * 1.45),
          transform: `translateY(${Math.round(-progress * 10)}px)`,
          padding: progress < 0.98 ? '2px 20px 10px' : '0 20px',
          pointerEvents: progress > 0.7 ? 'none' : 'auto',
          display: 'flex',
          alignItems: 'baseline',
          justifyContent: 'space-between',
          gap: 12,
        }}
      >
        <h1
          style={{
            margin: 0,
            fontSize: 31,
            fontWeight: 720,
            letterSpacing: '-0.03em',
            lineHeight: 1.12,
            color: 'var(--text-primary)',
          }}
        >
          {title}
        </h1>
        {subtitle && (
          <span
            className="tnum"
            style={{
              fontSize: 13,
              fontWeight: 540,
              color: 'var(--text-tertiary)',
              whiteSpace: 'nowrap',
            }}
          >
            {subtitle}
          </span>
        )}
      </div>
    </header>
  );
}
