import { useEffect, useMemo, useRef, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { currentMinutesOfDay } from './core/dateUtils';
import { formatClockMinutes } from './core/deadlineRules';
import { splitFocusSpan } from './core/focusRules';
import { laneFor } from './core/laneRules';
import { findFreeStart, getTimedBlocksForDate } from './core/timelineLayout';
import type { ScheduleDto } from './core/types';
import {
  buildLiveActivityPayload,
  endNativeDynamicIsland,
  isNativeIosApp,
  syncNativeDynamicIsland,
} from './native/liveActivityBridge';
import { AppStoreProvider, useAppStore, type EditorSeedDraft } from './state/AppStoreContext';
import { DynamicIsland } from './components/ui/DynamicFocusIsland';
import { FloatingTabBar, type MainTab } from './components/ui/FloatingTabBar';
import { UndoToast } from './components/ui/UndoToast';
import { OverviewScreen } from './screens/OverviewScreen';
import { TimelineScreen } from './screens/TimelineScreen';
import { FocusScreen } from './screens/FocusScreen';
import { GoalsScreen } from './screens/GoalsScreen';
import { OrganizeHubScreen, type OrganizeSubPage } from './screens/OrganizeHubScreen';
import { ScheduleEditorSheet } from './screens/ScheduleEditorSheet';
import { SpotlightSearchModal } from './screens/SpotlightSearchModal';
import { SettingsSheet } from './screens/SettingsSheet';

function DayNewShell() {
  const {
    ready,
    activeSchedules,
    activeGoals,
    activeTags,
    todayStr,
    inAppIslandMode,
    nativeLiveActivityEnabled,
    focusSession,
    focusNowMs,
    toast,
    dismissToast,
    undo,
    startTaskFocus,
    startFreeFocus,
    startIntervalFocus,
    toggleFocusPause,
    addFocusMinutes,
    stopFocusSession,
    toggleScheduleDone,
  } = useAppStore();

  const [activeTab, setActiveTab] = useState<MainTab>('overview');
  const [editorSeed, setEditorSeed] = useState<EditorSeedDraft | null>(null);
  const [searchOpen, setSearchOpen] = useState(false);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const [jumpGoalId, setJumpGoalId] = useState<string | null>(null);
  const [jumpOrganizePage, setJumpOrganizePage] = useState<OrganizeSubPage | undefined>(undefined);

  const lastLiveSigRef = useRef<string>('');
  const [liveClockTick, setLiveClockTick] = useState(0);

  // Periodically nudge hardware Dynamic Island sync so timeline block boundaries stay fresh
  useEffect(() => {
    if (!isNativeIosApp() || !nativeLiveActivityEnabled) return;
    const id = window.setInterval(() => setLiveClockTick((v) => v + 1), 30_000);
    return () => window.clearInterval(id);
  }, [nativeLiveActivityEnabled]);

  useEffect(() => {
    if (!ready || !isNativeIosApp()) return;
    if (!nativeLiveActivityEnabled) {
      if (lastLiveSigRef.current !== '__off__') {
        lastLiveSigRef.current = '__off__';
        void endNativeDynamicIsland();
      }
      return;
    }
    const payload = buildLiveActivityPayload({
      schedules: activeSchedules,
      goals: activeGoals,
      focusSession,
      now: new Date(),
      todayStr,
    });
    const sig = JSON.stringify({
      mode: payload.mode,
      title: payload.title,
      subtitle: payload.subtitle,
      accentKey: payload.accentKey,
      timerStartEpochSec: payload.timerStartEpochSec,
      timerEndEpochSec: payload.timerEndEpochSec,
      timerCountsDown: payload.timerCountsDown,
      timerRunning: payload.timerRunning,
      progressBucket: Math.round(payload.progress * 50),
      compactBadge: payload.compactBadge,
      todayDone: payload.todayDone,
      todayTotal: payload.todayTotal,
      overdueCount: payload.overdueCount,
      nextTimelineLabel: payload.nextTimelineLabel,
      topGoalTitle: payload.topGoalTitle,
      topGoalPct: payload.topGoalPct,
    });
    if (sig === lastLiveSigRef.current) return;
    lastLiveSigRef.current = sig;
    void syncNativeDynamicIsland(payload);
  }, [ready, nativeLiveActivityEnabled, activeSchedules, activeGoals, focusSession, todayStr, liveClockTick]);

  const overdueCount = useMemo(() => {
    const now = new Date();
    return activeSchedules.filter((s) => laneFor(s, now) === 'overdue').length;
  }, [activeSchedules]);

  const handleStartFocusTask = (task: ScheduleDto) => {
    startTaskFocus(task);
    setActiveTab('focus');
  };

  const handleGoToGoal = (goalId: string) => {
    setJumpGoalId(goalId);
    setActiveTab('goals');
  };

  const handleOpenPresetsManager = () => {
    setJumpOrganizePage('presets');
    setActiveTab('organize');
  };

  const handleQuickScheduleFreeSlot = () => {
    const base = Math.ceil(currentMinutesOfDay() / 15) * 15;
    const free = findFreeStart(getTimedBlocksForDate(activeSchedules, todayStr), base, 45, 15);
    setEditorSeed({
      mode: 'schedule',
      due: todayStr,
      start: formatClockMinutes(free.startMinutes),
      end: formatClockMinutes(free.endMinutes),
    });
  };

  const handleStopFocusFromIsland = () => {
    if (!focusSession) return;
    if (focusSession.mode === 'free') {
      stopFocusSession({
        onFreeEnded: (startedAt, endedAt) => {
          const segs = splitFocusSpan(startedAt, endedAt);
          const first = segs[0];
          setEditorSeed({
            mode: 'schedule',
            title: '',
            note:
              segs.length > 1
                ? `跨日自由专注，已拆分首段（共 ${segs.length} 段）：${segs.map((x) => x.rangeLabel).join(' / ')}`
                : '自由专注记录',
            due: first.date,
            start: first.startText,
            end: first.endText,
            done: true,
          });
        },
      });
    } else if (focusSession.mode === 'interval') {
      stopFocusSession();
      setActiveTab('focus');
    } else {
      stopFocusSession({ completeTask: true });
    }
  };

  if (!ready) {
    return (
      <div
        className="app-shell"
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'center',
          gap: 12,
          flexDirection: 'column',
        }}
      >
        <img
          src="/icons/apple-touch-icon.png"
          alt="日新"
          style={{
            width: 68,
            height: 68,
            borderRadius: 18,
            boxShadow: '0 16px 34px -10px rgba(82,124,230,0.45)',
          }}
        />
        <span style={{ fontSize: 13.5, fontWeight: 560, color: 'var(--text-tertiary)' }}>
          正在开启日新…
        </span>
      </div>
    );
  }

  const showInAppIsland =
    inAppIslandMode === 'always' || (inAppIslandMode === 'focus-only' && Boolean(focusSession));

  return (
    <div
      className="app-shell"
      style={showInAppIsland ? ({ '--header-sat': '0px' } as React.CSSProperties) : undefined}
    >
      {/* In-app Liquid Glass Island (defaults to focus-only to avoid clashing with iPhone's hardware Dynamic Island) */}
      {showInAppIsland && (
        <DynamicIsland
          schedules={activeSchedules}
          goals={activeGoals}
          tags={activeTags}
          todayStr={todayStr}
          focusSession={focusSession}
          focusNowMs={focusNowMs}
          onTogglePause={toggleFocusPause}
          onAddFocusMinutes={addFocusMinutes}
          onStopFocus={handleStopFocusFromIsland}
          onStartTaskFocus={handleStartFocusTask}
          onStartFreeFocus={() => {
            startFreeFocus();
            setActiveTab('focus');
          }}
          onStartIntervalFocus={(workMin, breakMin) => {
            startIntervalFocus(workMin, breakMin);
            setActiveTab('focus');
          }}
          onToggleTaskDone={toggleScheduleDone}
          onOpenTab={(tab) => setActiveTab(tab)}
          onGoToGoal={handleGoToGoal}
          onOpenOverdue={() => {
            setJumpOrganizePage('overdue');
            setActiveTab('organize');
          }}
          onQuickScheduleFreeSlot={handleQuickScheduleFreeSlot}
        />
      )}

      {/* Main Page Host */}
      <main style={{ flex: '1 1 auto', minHeight: 0, position: 'relative' }}>
        <AnimatePresence mode="wait" initial={false}>
          <motion.div
            key={activeTab}
            initial={{ opacity: 0, y: 6 }}
            animate={{ opacity: 1, y: 0 }}
            exit={{ opacity: 0, y: -4 }}
            transition={{ duration: 0.14, ease: [0.22, 1, 0.36, 1] }}
            style={{ position: 'absolute', inset: 0 }}
          >
            {activeTab === 'overview' && (
              <OverviewScreen
                onOpenSearch={() => setSearchOpen(true)}
                onOpenSettings={() => setSettingsOpen(true)}
                onOpenEditor={setEditorSeed}
                onStartFocusTask={handleStartFocusTask}
                onGoToGoal={handleGoToGoal}
                onGoToFocus={() => setActiveTab('focus')}
              />
            )}
            {activeTab === 'timeline' && (
              <TimelineScreen
                onOpenSearch={() => setSearchOpen(true)}
                onOpenSettings={() => setSettingsOpen(true)}
                onOpenEditor={setEditorSeed}
                onOpenPresetsManager={handleOpenPresetsManager}
              />
            )}
            {activeTab === 'focus' && (
              <FocusScreen
                onOpenSearch={() => setSearchOpen(true)}
                onOpenSettings={() => setSettingsOpen(true)}
                onOpenEditor={setEditorSeed}
              />
            )}
            {activeTab === 'goals' && (
              <GoalsScreen
                focusGoalId={jumpGoalId}
                onClearFocusGoal={() => setJumpGoalId(null)}
                onOpenSearch={() => setSearchOpen(true)}
                onOpenSettings={() => setSettingsOpen(true)}
                onOpenEditor={setEditorSeed}
              />
            )}
            {activeTab === 'organize' && (
              <OrganizeHubScreen
                initialSubPage={jumpOrganizePage}
                onClearSubPage={() => setJumpOrganizePage(undefined)}
                onOpenSearch={() => setSearchOpen(true)}
                onOpenSettings={() => setSettingsOpen(true)}
                onOpenEditor={setEditorSeed}
                onStartFocusTask={handleStartFocusTask}
                onGoToGoal={handleGoToGoal}
              />
            )}
          </motion.div>
        </AnimatePresence>
      </main>

      {/* Undo / Status Toast */}
      <UndoToast
        message={toast?.message ?? null}
        canUndo={Boolean(toast?.canUndo)}
        onUndo={undo}
        onDismiss={dismissToast}
      />

      {/* Liquid Glass Floating Bottom Dock + Quick Add FAB */}
      <FloatingTabBar
        activeTab={activeTab}
        overdueCount={overdueCount}
        isFocusRunning={Boolean(focusSession?.running)}
        isEditorOpen={Boolean(editorSeed)}
        onSelectTab={setActiveTab}
        onQuickAdd={() =>
          setEditorSeed({
            mode: 'schedule',
          })
        }
      />

      {/* Global Overlays */}
      <ScheduleEditorSheet seed={editorSeed} onClose={() => setEditorSeed(null)} />

      <SpotlightSearchModal
        open={searchOpen}
        onClose={() => setSearchOpen(false)}
        onOpenTask={(id) => setEditorSeed({ mode: 'edit', id })}
        onOpenGoal={handleGoToGoal}
        onOpenCategories={() => {
          setJumpOrganizePage('categories');
          setActiveTab('organize');
        }}
      />

      <SettingsSheet open={settingsOpen} onClose={() => setSettingsOpen(false)} />
    </div>
  );
}

export function App() {
  return (
    <AppStoreProvider>
      <DayNewShell />
    </AppStoreProvider>
  );
}

export default App;
