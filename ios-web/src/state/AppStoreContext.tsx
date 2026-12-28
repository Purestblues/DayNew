import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import {
  encodeBackupZipBytes,
  inspectBackupZipBytes,
  type BackupInspectResult,
} from '../core/backupCodec';
import { runCloudSync, testCloudConnection } from '../core/cloudSync';
import { mergeCompletionEntries } from '../core/completionLog';
import { todayLocalDateStr } from '../core/dateUtils';
import { formatDue, parseDue } from '../core/deadlineRules';
import { seedDemoStore } from '../core/demoSeeder';
import {
  computeElapsedMs,
  findActiveTimedSchedule,
  type FocusIntervalSummary,
  type FocusMode,
  type FocusSession,
} from '../core/focusRules';
import { generateId, HlcClock, stampFields } from '../core/hlc';
import { hasRepeat, nextRepeatOccurrence } from '../core/repeatRules';
import {
  createLocalBackupSnapshot,
  getOrCreateDeviceId,
  loadWorkspace,
  saveCloudSync,
  saveFocusSession,
  savePreferences,
  saveStoreAndCompletions,
  saveSyncMeta,
  syncThemePreferenceToDom,
} from '../core/storage';
import {
  GOAL_FIELDS,
  LOCATION_FIELDS,
  mergeStore,
  PERSON_FIELDS,
  PRESET_FIELDS,
  SCHEDULE_FIELDS,
  TAG_FIELDS,
} from '../core/syncMergeEngine';
import {
  defaultCloudSyncConfig,
  defaultPreferences,
  emptyStore,
  type CloudSyncBackupDto,
  type CompletionEntry,
  type GoalDto,
  type GoalEdgeDto,
  type GoalNodeDto,
  type LocationDto,
  type PersonDto,
  type PortablePreferencesDto,
  type PresetDto,
  type ScheduleDto,
  type StoreDto,
  type TagDto,
  type ThemeMode,
} from '../core/types';
import { hapticFocusChime, setFeedbackSoundEnabled } from '../utils/haptics';

interface HistorySnapshot {
  store: StoreDto;
  completions: CompletionEntry[];
}

export interface EditorSeedDraft {
  id?: string;
  mode: 'schedule' | 'future' | 'deadline' | 'edit';
  title?: string;
  note?: string;
  due?: string | null;
  start?: string | null;
  end?: string | null;
  done?: boolean;
  goalId?: string | null;
  goalRefs?: Array<{ goalId: string; nodeId: string | null }>;
  tagIds?: string[];
  personIds?: string[];
  locationIds?: string[];
  presetDuration?: number;
}

export type InAppIslandMode = 'focus-only' | 'always' | 'off';

export interface ToastState {
  message: string;
  canUndo: boolean;
}

interface AppStoreContextValue {
  ready: boolean;
  deviceId: string;
  store: StoreDto;
  completions: CompletionEntry[];
  preferences: PortablePreferencesDto;
  inAppIslandMode: InAppIslandMode;
  setInAppIslandMode: (mode: InAppIslandMode) => void;
  nativeLiveActivityEnabled: boolean;
  setNativeLiveActivityEnabled: (enabled: boolean) => void;
  cloudSync: CloudSyncBackupDto;
  isDark: boolean;
  todayStr: string;
  syncing: boolean;
  lastSyncedAt: string | null;
  hasCloudConfig: boolean;
  toast: ToastState | null;
  dismissToast: () => void;
  showToast: (message: string, canUndo?: boolean) => void;
  undo: () => void;

  // Derived active lists (filtering tombstones)
  activeSchedules: ScheduleDto[];
  activeGoals: GoalDto[];
  activeTags: TagDto[];
  activePersons: PersonDto[];
  activeLocations: LocationDto[];
  activePresets: PresetDto[];

  // Preferences & Theme
  updatePreferences: (patch: Partial<PortablePreferencesDto>) => void;
  cycleThemeQuick: () => void;
  updateCloudSync: (patch: Partial<CloudSyncBackupDto>) => void;
  testCloud: (cfg?: CloudSyncBackupDto) => Promise<{ ok: boolean; message: string }>;
  triggerSyncNow: () => Promise<void>;

  // Schedules CRUD
  upsertSchedule: (draft: Partial<ScheduleDto> & { title: string }, existingId?: string) => ScheduleDto;
  deleteSchedule: (id: string) => void;
  toggleScheduleDone: (id: string) => void;
  toggleScheduleFailed: (id: string) => void;
  moveScheduleDue: (id: string, nextDate: string | null, keepTime?: boolean) => void;
  moveScheduleTime: (id: string, dateStr: string, start: string, end: string) => void;
  updateScheduleQuadrant: (id: string, urgent: boolean, important: boolean) => void;
  reorderSchedules: (orderedIds: string[]) => void;
  postponeAllOverdueToToday: (overdueIds: string[]) => void;

  // Goals CRUD
  upsertGoal: (goal: Partial<GoalDto> & { title: string; color?: string }, existingId?: string) => GoalDto;
  deleteGoal: (id: string) => void;
  toggleGoalCompleted: (id: string) => void;
  toggleGoalNodeCompleted: (goalId: string, nodeId: string) => void;
  updateGoalTree: (goalId: string, nodes: GoalNodeDto[], edges: GoalEdgeDto[], rootX?: number | null, rootY?: number | null) => void;

  // Categories CRUD
  upsertTag: (name: string, color: string, existingId?: string) => TagDto;
  deleteTag: (id: string) => void;
  upsertPerson: (name: string, existingId?: string) => PersonDto;
  deletePerson: (id: string) => void;
  upsertLocation: (name: string, existingId?: string) => LocationDto;
  deleteLocation: (id: string) => void;

  // Presets CRUD
  upsertPreset: (preset: Partial<PresetDto> & { title: string; durationMinutes: number }, existingId?: string) => PresetDto;
  deletePreset: (id: string) => void;

  // Focus Engine
  focusSession: FocusSession | null;
  focusNowMs: number;
  activeFollowCandidate: ScheduleDto | null;
  pendingIntervalSummary: FocusIntervalSummary | null;
  clearIntervalSummary: () => void;
  startTaskFocus: (task: ScheduleDto, countdownMinutes?: number | null, autoFollow?: boolean) => void;
  startFreeFocus: () => void;
  startIntervalFocus: (workMin: number, breakMin: number) => void;
  toggleFocusPause: () => void;
  addFocusMinutes: (minutes: number) => void;
  stopFocusSession: (opts?: { completeTask?: boolean; onFreeEnded?: (startedAt: Date, endedAt: Date) => void }) => void;

  // Backup & Demo Data
  exportBackupZip: (includeCloudSync: boolean, password?: string) => Promise<{ bytes: Uint8Array; fileName: string }>;
  inspectBackupFile: (file: File, password?: string) => Promise<BackupInspectResult>;
  applyBackupImport: (
    inspected: Extract<BackupInspectResult, { kind: 'ready' }>,
    mode: 'merge' | 'overwrite',
  ) => Promise<void>;
  reseedDemoData: () => Promise<void>;
  clearAllData: () => Promise<void>;
}

const AppStoreContext = createContext<AppStoreContextValue | null>(null);

function resolveIsDark(mode: ThemeMode): boolean {
  if (mode === 'dark') return true;
  if (mode === 'light') return false;
  if (typeof window !== 'undefined' && window.matchMedia) {
    return window.matchMedia('(prefers-color-scheme: dark)').matches;
  }
  return false;
}

export function AppStoreProvider({ children }: { children: ReactNode }) {
  const deviceId = useMemo(() => getOrCreateDeviceId(), []);
  const clockRef = useRef<HlcClock>(new HlcClock(deviceId));

  const [ready, setReady] = useState(false);
  const [store, setStore] = useState<StoreDto>(emptyStore);
  const [completions, setCompletions] = useState<CompletionEntry[]>([]);
  const [preferences, setPreferences] = useState<PortablePreferencesDto>(defaultPreferences);
  const [cloudSync, setCloudSync] = useState<CloudSyncBackupDto>(defaultCloudSyncConfig);
  const [lastSyncedRemoteHlc, setLastSyncedRemoteHlc] = useState<string | null>(null);
  const [lastSyncedAt, setLastSyncedAt] = useState<string | null>(null);
  const [syncing, setSyncing] = useState(false);
  const [isDark, setIsDark] = useState<boolean>(() => {
    try {
      const m = (localStorage.getItem('daynew_theme_mode') as ThemeMode) || 'system';
      return resolveIsDark(m);
    } catch {
      return false;
    }
  });
  const [inAppIslandMode, setInAppIslandModeState] = useState<InAppIslandMode>(() => {
    try {
      const raw = localStorage.getItem('daynew_inapp_island_mode');
      if (raw === 'always' || raw === 'off' || raw === 'focus-only') return raw;
      return 'focus-only';
    } catch {
      return 'focus-only';
    }
  });
  const setInAppIslandMode = useCallback((mode: InAppIslandMode) => {
    setInAppIslandModeState(mode);
    try {
      localStorage.setItem('daynew_inapp_island_mode', mode);
    } catch {
      // ignore storage quota / privacy mode errors
    }
  }, []);
  const [nativeLiveActivityEnabled, setNativeLiveActivityEnabledState] = useState<boolean>(() => {
    try {
      const raw = localStorage.getItem('daynew_native_live_activity');
      return raw === null ? true : raw === '1';
    } catch {
      return true;
    }
  });
  const setNativeLiveActivityEnabled = useCallback((enabled: boolean) => {
    setNativeLiveActivityEnabledState(enabled);
    try {
      localStorage.setItem('daynew_native_live_activity', enabled ? '1' : '0');
    } catch {
      // ignore storage quota / privacy mode errors
    }
  }, []);
  const [todayStr, setTodayStr] = useState(() => todayLocalDateStr());
  const [toast, setToast] = useState<ToastState | null>(null);
  const toastTimerRef = useRef<number | null>(null);
  const historyRef = useRef<HistorySnapshot[]>([]);

  // Focus runtime state
  const [focusSession, setFocusSession] = useState<FocusSession | null>(null);
  const [focusNowMs, setFocusNowMs] = useState(() => Date.now());
  const [pendingIntervalSummary, setPendingIntervalSummary] = useState<FocusIntervalSummary | null>(null);
  const intervalNotifiedRef = useRef<string | null>(null);

  const showToast = useCallback((message: string, canUndo = false) => {
    if (toastTimerRef.current) window.clearTimeout(toastTimerRef.current);
    setToast({ message, canUndo });
    toastTimerRef.current = window.setTimeout(() => {
      setToast(null);
    }, canUndo ? 4500 : 2800);
  }, []);

  const dismissToast = useCallback(() => {
    if (toastTimerRef.current) window.clearTimeout(toastTimerRef.current);
    setToast(null);
  }, []);

  // Load workspace from IndexedDB on boot
  useEffect(() => {
    let alive = true;
    loadWorkspace()
      .then(async (ws) => {
        if (!alive) return;
        const clock = clockRef.current;
        if (ws.store) {
          // Observe all existing HLCs so clock stays strictly monotonic
          const all = [
            ...ws.store.goals,
            ...ws.store.tags,
            ...ws.store.persons,
            ...ws.store.locations,
            ...ws.store.schedules,
            ...(ws.store.presets ?? []),
          ];
          for (const e of all) {
            clock.observe(e.hlc);
            if (e.fieldHlcs) {
              for (const v of Object.values(e.fieldHlcs)) clock.observe(v);
            }
          }
          setStore(ws.store);
          setCompletions(ws.completions);
        } else {
          const seeded = seedDemoStore(clock, todayLocalDateStr());
          setStore(seeded);
          setCompletions([]);
          await saveStoreAndCompletions(seeded, []);
        }

        const prefs = ws.preferences ?? defaultPreferences();
        setPreferences(prefs);
        setIsDark(resolveIsDark(prefs.themeMode));
        syncThemePreferenceToDom(prefs.themeMode);
        setFeedbackSoundEnabled(prefs.focusSoundEnabled);

        if (ws.cloudSync) setCloudSync(ws.cloudSync);
        setLastSyncedRemoteHlc(ws.lastSyncedRemoteHlc);
        setLastSyncedAt(ws.lastSyncedAt);
        if (ws.focusSession) setFocusSession(ws.focusSession);
        setReady(true);
      })
      .catch(() => {
        if (!alive) return;
        const seeded = seedDemoStore(clockRef.current, todayLocalDateStr());
        setStore(seeded);
        setReady(true);
      });
    return () => {
      alive = false;
    };
  }, []);

  // Follow system theme changes when themeMode === 'system'
  useEffect(() => {
    const mq = window.matchMedia?.('(prefers-color-scheme: dark)');
    if (!mq) return;
    const listener = () => {
      if (preferences.themeMode === 'system') {
        setIsDark(mq.matches);
        syncThemePreferenceToDom('system');
      }
    };
    mq.addEventListener?.('change', listener);
    return () => mq.removeEventListener?.('change', listener);
  }, [preferences.themeMode]);

  // Refresh todayStr every minute (handles staying open across midnight)
  useEffect(() => {
    const id = window.setInterval(() => {
      const next = todayLocalDateStr();
      setTodayStr((prev) => (prev === next ? prev : next));
    }, 30_000);
    return () => window.clearInterval(id);
  }, []);

  // Debounced IndexedDB persistence
  const persistTimerRef = useRef<number | null>(null);
  useEffect(() => {
    if (!ready) return;
    if (persistTimerRef.current) window.clearTimeout(persistTimerRef.current);
    persistTimerRef.current = window.setTimeout(() => {
      void saveStoreAndCompletions(store, completions);
    }, 260);
    return () => {
      if (persistTimerRef.current) window.clearTimeout(persistTimerRef.current);
    };
  }, [ready, store, completions]);

  // Persist focus session changes immediately
  useEffect(() => {
    if (!ready) return;
    void saveFocusSession(focusSession);
  }, [ready, focusSession]);

  // Focus ticker (absolute timestamp diff -> zero drift after iOS screen lock)
  useEffect(() => {
    if (!focusSession?.running) return;
    setFocusNowMs(Date.now());
    const id = window.setInterval(() => {
      setFocusNowMs(Date.now());
    }, 250);
    return () => window.clearInterval(id);
  }, [focusSession?.running, focusSession?.id]);

  // Handle auto-interval phase transitions
  useEffect(() => {
    if (!focusSession || !focusSession.running || focusSession.mode !== 'interval' || !focusSession.durationMs) {
      return;
    }
    const elapsed = computeElapsedMs(focusSession, focusNowMs);
    if (elapsed < focusSession.durationMs) return;

    const token = `${focusSession.id}:${focusSession.intervalRound}:${focusSession.intervalPhase}`;
    if (intervalNotifiedRef.current === token) return;
    intervalNotifiedRef.current = token;

    hapticFocusChime('end');
    const now = Date.now();
    const segDur = Math.max(1000, focusSession.durationMs);
    const finishedSeg = {
      phase: focusSession.intervalPhase,
      round: focusSession.intervalRound,
      startedEpochMs: now - segDur,
      endedEpochMs: now,
      durationMs: segDur,
    };

    const nextIsBreak = focusSession.intervalPhase === 'focus';
    const nextRound = nextIsBreak ? focusSession.intervalRound : focusSession.intervalRound + 1;
    const nextDurationMs =
      (nextIsBreak ? focusSession.intervalBreakMinutes : focusSession.intervalWorkMinutes) * 60_000;

    setFocusSession({
      ...focusSession,
      intervalPhase: nextIsBreak ? 'break' : 'focus',
      intervalRound: nextRound,
      durationMs: nextDurationMs,
      accumulatedMs: 0,
      anchorEpochMs: now,
      intervalSegments: [...focusSession.intervalSegments, finishedSeg],
    });
    showToast(nextIsBreak ? `第 ${focusSession.intervalRound} 轮专注完成，进入休息` : `休息结束，开始第 ${nextRound} 轮专注`);
  }, [focusSession, focusNowMs, showToast]);

  const pushHistory = useCallback(() => {
    historyRef.current = [...historyRef.current.slice(-29), { store, completions }];
  }, [store, completions]);

  const undo = useCallback(() => {
    const stack = historyRef.current;
    if (stack.length === 0) return;
    const prev = stack[stack.length - 1];
    historyRef.current = stack.slice(0, -1);
    setStore(prev.store);
    setCompletions(prev.completions);
    showToast('已撤销上一步操作');
  }, [showToast]);

  const updatePreferences = useCallback((patch: Partial<PortablePreferencesDto>) => {
    setPreferences((prev) => {
      const next = { ...prev, ...patch };
      setIsDark(resolveIsDark(next.themeMode));
      setFeedbackSoundEnabled(next.focusSoundEnabled);
      void savePreferences(next);
      return next;
    });
  }, []);

  const cycleThemeQuick = useCallback(() => {
    const nextMode: ThemeMode = isDark ? 'light' : 'dark';
    updatePreferences({ themeMode: nextMode });
  }, [isDark, updatePreferences]);

  const updateCloudSync = useCallback((patch: Partial<CloudSyncBackupDto>) => {
    setCloudSync((prev) => {
      const next = { ...prev, ...patch };
      void saveCloudSync(next);
      return next;
    });
  }, []);

  const hasCloudConfig = useMemo(() => {
    if (cloudSync.syncProvider === 'webdav') {
      return Boolean(cloudSync.webDavUrl.trim() && cloudSync.webDavUser.trim());
    }
    return Boolean(cloudSync.s3Endpoint.trim() && cloudSync.s3Bucket.trim() && cloudSync.s3AccessKeyId.trim());
  }, [cloudSync]);

  const testCloud = useCallback(
    async (cfg?: CloudSyncBackupDto) => testCloudConnection(cfg ?? cloudSync),
    [cloudSync],
  );

  const triggerSyncNow = useCallback(async () => {
    if (syncing || !hasCloudConfig) return;
    setSyncing(true);
    try {
      const snapHlc = clockRef.current.tick();
      const res = await runCloudSync({
        config: cloudSync,
        deviceId,
        snapshotHlc: snapHlc,
        localStore: store,
        localCompletions: completions,
        lastSyncedRemoteHlc,
        hlcTick: () => clockRef.current.tick(),
      });
      setStore(res.mergedDto);
      setCompletions(res.mergedCompletions);
      const nowIso = new Date().toISOString();
      setLastSyncedRemoteHlc(res.maxRemoteHlc || lastSyncedRemoteHlc);
      setLastSyncedAt(nowIso);
      await saveSyncMeta(res.maxRemoteHlc || lastSyncedRemoteHlc, nowIso);
      const detail =
        res.conflictCopiesCount > 0
          ? `同步完成，保留 ${res.conflictCopiesCount} 条 [冲突] 副本`
          : res.updatedCount > 0
            ? `同步完成，已合并 ${res.updatedCount} 处更新`
            : '已是最新状态';
      showToast(detail);
    } catch (err) {
      showToast(err instanceof Error ? err.message : '同步失败');
    } finally {
      setSyncing(false);
    }
  }, [syncing, hasCloudConfig, cloudSync, deviceId, store, completions, lastSyncedRemoteHlc, showToast]);

  // Derived active lists
  const activeSchedules = useMemo(() => store.schedules.filter((s) => !s.del), [store.schedules]);
  const activeGoals = useMemo(() => store.goals.filter((g) => !g.del), [store.goals]);
  const activeTags = useMemo(() => store.tags.filter((t) => !t.del), [store.tags]);
  const activePersons = useMemo(() => store.persons.filter((p) => !p.del), [store.persons]);
  const activeLocations = useMemo(() => store.locations.filter((l) => !l.del), [store.locations]);
  const activePresets = useMemo(() => (store.presets ?? []).filter((p) => !p.del), [store.presets]);

  // ==================== Schedules CRUD ====================

  const upsertSchedule = useCallback(
    (draft: Partial<ScheduleDto> & { title: string }, existingId?: string): ScheduleDto => {
      pushHistory();
      const hlc = clockRef.current.tick();
      let result!: ScheduleDto;

      setStore((prev) => {
        const idx = existingId ? prev.schedules.findIndex((s) => s.id === existingId) : -1;
        if (idx >= 0) {
          const old = prev.schedules[idx];
          const fMap: Record<string, string> = { ...(old.fieldHlcs ?? {}) };
          const updated: ScheduleDto = {
            ...old,
            ...draft,
            id: old.id,
            del: false,
            hlc,
            fieldHlcs: fMap,
          };
          if (draft.title !== undefined && draft.title !== old.title) fMap.title = hlc;
          if (draft.note !== undefined && draft.note !== old.note) fMap.note = hlc;
          if (draft.due !== undefined && draft.due !== old.due) fMap.due = hlc;
          if (draft.start !== undefined || draft.end !== undefined) fMap.time = hlc;
          if (draft.repeat !== undefined && draft.repeat !== old.repeat) fMap.repeat = hlc;
          if (draft.remind !== undefined && draft.remind !== old.remind) fMap.remind = hlc;
          if (draft.done !== undefined && draft.done !== old.done) fMap.done = hlc;
          if (draft.failed !== undefined && draft.failed !== old.failed) fMap.failed = hlc;
          if (draft.urgent !== undefined || draft.important !== undefined) fMap.flags = hlc;
          if (draft.goalId !== undefined || draft.goalRefs !== undefined) fMap.goals = hlc;
          if (draft.tagIds !== undefined) fMap.tags = hlc;
          if (draft.personIds !== undefined) fMap.persons = hlc;
          if (draft.locationIds !== undefined) fMap.locations = hlc;
          if (draft.order !== undefined && draft.order !== old.order) fMap.order = hlc;
          updated.fieldHlcs = fMap;
          result = updated;
          const next = [...prev.schedules];
          next[idx] = updated;
          return { ...prev, schedules: next };
        }

        const maxOrder = prev.schedules.reduce((m, s) => (!s.del && s.order > m ? s.order : m), 0);
        const created: ScheduleDto = {
          id: existingId || generateId('sch'),
          title: draft.title.trim() || '未命名日程',
          note: draft.note ?? '',
          due: draft.due ?? null,
          start: draft.start ?? null,
          end: draft.end ?? null,
          repeat: draft.repeat ?? '',
          remind: draft.remind ?? '',
          done: Boolean(draft.done),
          failed: Boolean(draft.failed),
          urgent: Boolean(draft.urgent),
          important: Boolean(draft.important),
          goalId: draft.goalId ?? draft.goalRefs?.[0]?.goalId ?? null,
          goalRefs: draft.goalRefs ?? (draft.goalId ? [{ goalId: draft.goalId, nodeId: null }] : []),
          tagIds: draft.tagIds ?? [],
          personIds: draft.personIds ?? [],
          locationIds: draft.locationIds ?? [],
          order: draft.order ?? maxOrder + 1024,
          hlc,
          del: false,
          fieldHlcs: stampFields(hlc, SCHEDULE_FIELDS),
        };
        result = created;
        return { ...prev, schedules: [created, ...prev.schedules] };
      });
      return result;
    },
    [pushHistory],
  );

  const deleteSchedule = useCallback(
    (id: string) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        schedules: prev.schedules.map((s) => (s.id === id ? { ...s, del: true, hlc } : s)),
      }));
      showToast('已删除日程', true);
    },
    [pushHistory, showToast],
  );

  const toggleScheduleDone = useCallback(
    (id: string) => {
      const target = store.schedules.find((s) => s.id === id && !s.del);
      if (!target) return;
      pushHistory();
      const hlc = clockRef.current.tick();
      const nowIso = new Date().toISOString();
      const parsedDue = parseDue(target.due);

      // Repeating task advances to next occurrence while appending completion log
      if (!target.done && hasRepeat(target.repeat)) {
        const nextDate = nextRepeatOccurrence(parsedDue.date, target.repeat, todayStr);
        const nextDue = nextDate ? formatDue(nextDate, parsedDue.dueTimeText) : target.due;
        setStore((prev) => ({
          ...prev,
          schedules: prev.schedules.map((s) =>
            s.id === id
              ? {
                  ...s,
                  due: nextDue,
                  done: false,
                  failed: false,
                  hlc,
                  fieldHlcs: { ...(s.fieldHlcs ?? {}), due: hlc, done: hlc, failed: hlc },
                }
              : s,
          ),
        }));
        setCompletions((prev) => [
          ...prev,
          { id: target.id, for: parsedDue.date ?? todayStr, at: nowIso, done: true },
        ]);
        showToast(`已完成，已推进至 ${nextDate}`, true);
        return;
      }

      const nextDone = !target.done;
      setStore((prev) => ({
        ...prev,
        schedules: prev.schedules.map((s) =>
          s.id === id
            ? {
                ...s,
                done: nextDone,
                failed: nextDone ? false : s.failed,
                hlc,
                fieldHlcs: { ...(s.fieldHlcs ?? {}), done: hlc, failed: hlc },
              }
            : s,
        ),
      }));
      setCompletions((prev) => [
        ...prev,
        { id: target.id, for: parsedDue.date, at: nowIso, done: nextDone },
      ]);
      showToast(nextDone ? '已完成 1 项日程' : '已恢复为待办', true);
    },
    [store.schedules, pushHistory, todayStr, showToast],
  );

  const toggleScheduleFailed = useCallback(
    (id: string) => {
      const target = store.schedules.find((s) => s.id === id && !s.del);
      if (!target) return;
      pushHistory();
      const hlc = clockRef.current.tick();
      const nextFailed = !target.failed;
      setStore((prev) => ({
        ...prev,
        schedules: prev.schedules.map((s) =>
          s.id === id
            ? {
                ...s,
                failed: nextFailed,
                done: nextFailed ? false : s.done,
                hlc,
                fieldHlcs: { ...(s.fieldHlcs ?? {}), failed: hlc, done: hlc },
              }
            : s,
        ),
      }));
      showToast(nextFailed ? '已标为失败（不会推进重复周期）' : '已取消失败标记', true);
    },
    [store.schedules, pushHistory, showToast],
  );

  const moveScheduleDue = useCallback(
    (id: string, nextDate: string | null, keepTime = true) => {
      const target = store.schedules.find((s) => s.id === id && !s.del);
      if (!target) return;
      pushHistory();
      const hlc = clockRef.current.tick();
      const parsed = parseDue(target.due);
      const nextDue = nextDate ? formatDue(nextDate, keepTime ? parsed.dueTimeText : null) : null;
      const clearTimeRange = nextDate === null;
      setStore((prev) => ({
        ...prev,
        schedules: prev.schedules.map((s) =>
          s.id === id
            ? {
                ...s,
                due: nextDue,
                start: clearTimeRange ? null : s.start,
                end: clearTimeRange ? null : s.end,
                hlc,
                fieldHlcs: {
                  ...(s.fieldHlcs ?? {}),
                  due: hlc,
                  ...(clearTimeRange ? { time: hlc } : {}),
                },
              }
            : s,
        ),
      }));
      showToast(nextDate ? `已改期至 ${nextDate === todayStr ? '今天' : nextDate}` : '已移入未来事项', true);
    },
    [store.schedules, pushHistory, todayStr, showToast],
  );

  const moveScheduleTime = useCallback(
    (id: string, dateStr: string, start: string, end: string) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        schedules: prev.schedules.map((s) =>
          s.id === id
            ? {
                ...s,
                due: dateStr,
                start,
                end,
                hlc,
                fieldHlcs: { ...(s.fieldHlcs ?? {}), due: hlc, time: hlc },
              }
            : s,
        ),
      }));
    },
    [pushHistory],
  );

  const updateScheduleQuadrant = useCallback(
    (id: string, urgent: boolean, important: boolean) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        schedules: prev.schedules.map((s) =>
          s.id === id
            ? {
                ...s,
                urgent,
                important,
                hlc,
                fieldHlcs: { ...(s.fieldHlcs ?? {}), flags: hlc },
              }
            : s,
        ),
      }));
      showToast('已更新象限优先级', true);
    },
    [pushHistory, showToast],
  );

  const reorderSchedules = useCallback(
    (orderedIds: string[]) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      const orderMap = new Map<string, number>();
      orderedIds.forEach((id, idx) => orderMap.set(id, (idx + 1) * 1024));
      setStore((prev) => ({
        ...prev,
        schedules: prev.schedules.map((s) => {
          const nextOrder = orderMap.get(s.id);
          if (nextOrder === undefined || nextOrder === s.order) return s;
          return {
            ...s,
            order: nextOrder,
            hlc,
            fieldHlcs: { ...(s.fieldHlcs ?? {}), order: hlc },
          };
        }),
      }));
    },
    [pushHistory],
  );

  const postponeAllOverdueToToday = useCallback(
    (overdueIds: string[]) => {
      if (overdueIds.length === 0) return;
      pushHistory();
      const hlc = clockRef.current.tick();
      const setIds = new Set(overdueIds);
      setStore((prev) => ({
        ...prev,
        schedules: prev.schedules.map((s) =>
          setIds.has(s.id)
            ? {
                ...s,
                due: todayStr,
                hlc,
                fieldHlcs: { ...(s.fieldHlcs ?? {}), due: hlc },
              }
            : s,
        ),
      }));
      showToast(`已将 ${overdueIds.length} 项逾期顺延至今天`, true);
    },
    [pushHistory, todayStr, showToast],
  );

  // ==================== Goals CRUD ====================

  const upsertGoal = useCallback(
    (draft: Partial<GoalDto> & { title: string; color?: string }, existingId?: string): GoalDto => {
      pushHistory();
      const hlc = clockRef.current.tick();
      let result!: GoalDto;
      setStore((prev) => {
        const idx = existingId ? prev.goals.findIndex((g) => g.id === existingId) : -1;
        if (idx >= 0) {
          const old = prev.goals[idx];
          const updated: GoalDto = {
            ...old,
            ...draft,
            id: old.id,
            del: false,
            hlc,
            fieldHlcs: {
              ...(old.fieldHlcs ?? {}),
              ...(draft.title !== undefined ? { title: hlc } : {}),
              ...(draft.color !== undefined ? { color: hlc } : {}),
              ...(draft.due !== undefined ? { due: hlc } : {}),
              ...(draft.isCompleted !== undefined ? { isCompleted: hlc } : {}),
              ...(draft.nodes !== undefined || draft.edges !== undefined ? { tree: hlc } : {}),
            },
          };
          result = updated;
          const next = [...prev.goals];
          next[idx] = updated;
          return { ...prev, goals: next };
        }
        const created: GoalDto = {
          id: existingId || generateId('goal'),
          title: draft.title.trim() || '新目标',
          color: draft.color || '#527CE6',
          isCompleted: Boolean(draft.isCompleted),
          due: draft.due ?? null,
          rootX: draft.rootX ?? 40,
          rootY: draft.rootY ?? 140,
          nodes: draft.nodes ?? [],
          edges: draft.edges ?? [],
          hlc,
          del: false,
          fieldHlcs: stampFields(hlc, GOAL_FIELDS),
        };
        result = created;
        return { ...prev, goals: [...prev.goals, created] };
      });
      return result;
    },
    [pushHistory],
  );

  const deleteGoal = useCallback(
    (id: string) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      // Deleting a goal does NOT delete tasks — it clears their goal reference
      setStore((prev) => ({
        ...prev,
        goals: prev.goals.map((g) => (g.id === id ? { ...g, del: true, hlc } : g)),
        schedules: prev.schedules.map((s) => {
          const hadRef = s.goalId === id || s.goalRefs.some((r) => r.goalId === id);
          if (!hadRef) return s;
          const nextRefs = s.goalRefs.filter((r) => r.goalId !== id);
          return {
            ...s,
            goalId: nextRefs[0]?.goalId ?? null,
            goalRefs: nextRefs,
            hlc,
            fieldHlcs: { ...(s.fieldHlcs ?? {}), goals: hlc },
          };
        }),
      }));
      showToast('已删除目标（关联任务已保留）', true);
    },
    [pushHistory, showToast],
  );

  const toggleGoalCompleted = useCallback(
    (id: string) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        goals: prev.goals.map((g) =>
          g.id === id
            ? {
                ...g,
                isCompleted: !g.isCompleted,
                hlc,
                fieldHlcs: { ...(g.fieldHlcs ?? {}), isCompleted: hlc },
              }
            : g,
        ),
      }));
    },
    [pushHistory],
  );

  const toggleGoalNodeCompleted = useCallback(
    (goalId: string, nodeId: string) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        goals: prev.goals.map((g) =>
          g.id === goalId
            ? {
                ...g,
                nodes: g.nodes.map((n) => (n.id === nodeId ? { ...n, isCompleted: !n.isCompleted } : n)),
                hlc,
                fieldHlcs: { ...(g.fieldHlcs ?? {}), tree: hlc },
              }
            : g,
        ),
      }));
    },
    [pushHistory],
  );

  const updateGoalTree = useCallback(
    (goalId: string, nodes: GoalNodeDto[], edges: GoalEdgeDto[], rootX?: number | null, rootY?: number | null) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        goals: prev.goals.map((g) =>
          g.id === goalId
            ? {
                ...g,
                nodes,
                edges,
                rootX: rootX !== undefined ? rootX : g.rootX,
                rootY: rootY !== undefined ? rootY : g.rootY,
                hlc,
                fieldHlcs: { ...(g.fieldHlcs ?? {}), tree: hlc },
              }
            : g,
        ),
      }));
    },
    [pushHistory],
  );

  // ==================== Categories CRUD ====================

  const upsertTag = useCallback((name: string, color: string, existingId?: string): TagDto => {
    const hlc = clockRef.current.tick();
    const clean = name.trim();
    let result!: TagDto;
    setStore((prev) => {
      const idx = existingId ? prev.tags.findIndex((t) => t.id === existingId) : -1;
      if (idx >= 0) {
        const old = prev.tags[idx];
        const updated: TagDto = {
          ...old,
          name: clean,
          color,
          del: false,
          hlc,
          fieldHlcs: { ...(old.fieldHlcs ?? {}), name: hlc, color: hlc },
        };
        result = updated;
        const next = [...prev.tags];
        next[idx] = updated;
        return { ...prev, tags: next };
      }
      const created: TagDto = {
        id: existingId || generateId('tag'),
        name: clean,
        color: color || '#527CE6',
        hlc,
        del: false,
        fieldHlcs: stampFields(hlc, TAG_FIELDS),
      };
      result = created;
      return { ...prev, tags: [...prev.tags, created] };
    });
    return result;
  }, []);

  const deleteTag = useCallback(
    (id: string) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        tags: prev.tags.map((t) => (t.id === id ? { ...t, del: true, hlc } : t)),
      }));
      showToast('已删除标签', true);
    },
    [pushHistory, showToast],
  );

  const upsertPerson = useCallback((name: string, existingId?: string): PersonDto => {
    const hlc = clockRef.current.tick();
    const clean = name.trim();
    let result!: PersonDto;
    setStore((prev) => {
      const idx = existingId ? prev.persons.findIndex((p) => p.id === existingId) : -1;
      if (idx >= 0) {
        const old = prev.persons[idx];
        const updated: PersonDto = { ...old, name: clean, del: false, hlc, fieldHlcs: { name: hlc } };
        result = updated;
        const next = [...prev.persons];
        next[idx] = updated;
        return { ...prev, persons: next };
      }
      const created: PersonDto = {
        id: existingId || generateId('per'),
        name: clean,
        hlc,
        del: false,
        fieldHlcs: stampFields(hlc, PERSON_FIELDS),
      };
      result = created;
      return { ...prev, persons: [...prev.persons, created] };
    });
    return result;
  }, []);

  const deletePerson = useCallback(
    (id: string) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        persons: prev.persons.map((p) => (p.id === id ? { ...p, del: true, hlc } : p)),
      }));
      showToast('已删除人物', true);
    },
    [pushHistory, showToast],
  );

  const upsertLocation = useCallback((name: string, existingId?: string): LocationDto => {
    const hlc = clockRef.current.tick();
    const clean = name.trim();
    let result!: LocationDto;
    setStore((prev) => {
      const idx = existingId ? prev.locations.findIndex((l) => l.id === existingId) : -1;
      if (idx >= 0) {
        const old = prev.locations[idx];
        const updated: LocationDto = { ...old, name: clean, del: false, hlc, fieldHlcs: { name: hlc } };
        result = updated;
        const next = [...prev.locations];
        next[idx] = updated;
        return { ...prev, locations: next };
      }
      const created: LocationDto = {
        id: existingId || generateId('loc'),
        name: clean,
        hlc,
        del: false,
        fieldHlcs: stampFields(hlc, LOCATION_FIELDS),
      };
      result = created;
      return { ...prev, locations: [...prev.locations, created] };
    });
    return result;
  }, []);

  const deleteLocation = useCallback(
    (id: string) => {
      pushHistory();
      const hlc = clockRef.current.tick();
      setStore((prev) => ({
        ...prev,
        locations: prev.locations.map((l) => (l.id === id ? { ...l, del: true, hlc } : l)),
      }));
      showToast('已删除地点', true);
    },
    [pushHistory, showToast],
  );

  // ==================== Presets CRUD ====================

  const upsertPreset = useCallback(
    (draft: Partial<PresetDto> & { title: string; durationMinutes: number }, existingId?: string): PresetDto => {
      const hlc = clockRef.current.tick();
      let result!: PresetDto;
      setStore((prev) => {
        const curList = prev.presets ?? [];
        const idx = existingId ? curList.findIndex((p) => p.id === existingId) : -1;
        if (idx >= 0) {
          const old = curList[idx];
          const updated: PresetDto = {
            ...old,
            ...draft,
            id: old.id,
            del: false,
            hlc,
            fieldHlcs: stampFields(hlc, PRESET_FIELDS),
          };
          result = updated;
          const next = [...curList];
          next[idx] = updated;
          return { ...prev, presets: next };
        }
        const created: PresetDto = {
          id: existingId || generateId('pre'),
          title: draft.title.trim() || '快捷日程',
          durationMinutes: Math.max(5, draft.durationMinutes),
          remind: draft.remind ?? '',
          note: draft.note ?? '',
          urgent: Boolean(draft.urgent),
          important: Boolean(draft.important),
          goalId: draft.goalId ?? null,
          goalRefs: draft.goalRefs ?? (draft.goalId ? [{ goalId: draft.goalId, nodeId: null }] : []),
          tagIds: draft.tagIds ?? [],
          personIds: draft.personIds ?? [],
          locationIds: draft.locationIds ?? [],
          hlc,
          del: false,
          fieldHlcs: stampFields(hlc, PRESET_FIELDS),
        };
        result = created;
        return { ...prev, presets: [...curList, created] };
      });
      return result;
    },
    [],
  );

  const deletePreset = useCallback((id: string) => {
    const hlc = clockRef.current.tick();
    setStore((prev) => ({
      ...prev,
      presets: (prev.presets ?? []).map((p) => (p.id === id ? { ...p, del: true, hlc } : p)),
    }));
  }, []);

  // ==================== Focus Engine ====================

  const activeFollowCandidate = useMemo(() => findActiveTimedSchedule(activeSchedules), [activeSchedules, focusNowMs]);

  const startSessionHelper = useCallback((mode: FocusMode, opts: {
    taskId: string | null;
    taskTitle: string;
    scheduleTimeRange: string | null;
    autoFollow: boolean;
    durationMs: number | null;
    workMin?: number;
    breakMin?: number;
  }) => {
    const now = Date.now();
    hapticFocusChime('start');
    intervalNotifiedRef.current = null;
    setFocusNowMs(now);
    setFocusSession({
      id: generateId('foc'),
      mode,
      taskId: opts.taskId,
      taskTitle: opts.taskTitle,
      scheduleTimeRange: opts.scheduleTimeRange,
      autoFollow: opts.autoFollow,
      durationMs: opts.durationMs,
      running: true,
      startedEpochMs: now,
      accumulatedMs: 0,
      anchorEpochMs: now,
      intervalWorkMinutes: opts.workMin ?? preferences.focusIntervalWorkMinutes,
      intervalBreakMinutes: opts.breakMin ?? preferences.focusIntervalBreakMinutes,
      intervalRound: 1,
      intervalPhase: 'focus',
      intervalSegments: [],
    });
  }, [preferences.focusIntervalBreakMinutes, preferences.focusIntervalWorkMinutes]);

  const startTaskFocus = useCallback((task: ScheduleDto, countdownMinutes?: number | null, autoFollow = false) => {
    let durationMs: number | null = null;
    if (countdownMinutes !== undefined) {
      durationMs = countdownMinutes !== null ? countdownMinutes * 60_000 : null;
    } else if (task.start && task.end) {
      const [sh, sm] = task.start.split(':').map(Number);
      const [eh, em] = task.end.split(':').map(Number);
      const diff = (eh * 60 + em) - (sh * 60 + sm);
      if (diff > 0) durationMs = diff * 60_000;
    } else {
      durationMs = 25 * 60_000;
    }
    startSessionHelper('task', {
      taskId: task.id,
      taskTitle: task.title,
      scheduleTimeRange: task.start && task.end ? `${task.start}–${task.end}` : null,
      autoFollow,
      durationMs,
    });
  }, [startSessionHelper]);

  const startFreeFocus = useCallback(() => {
    startSessionHelper('free', {
      taskId: null,
      taskTitle: '自由专注',
      scheduleTimeRange: null,
      autoFollow: false,
      durationMs: null,
    });
  }, [startSessionHelper]);

  const startIntervalFocus = useCallback((workMin: number, breakMin: number) => {
    updatePreferences({
      focusIntervalWorkMinutes: workMin,
      focusIntervalBreakMinutes: breakMin,
    });
    startSessionHelper('interval', {
      taskId: null,
      taskTitle: `自动间歇 (${workMin}/${breakMin})`,
      scheduleTimeRange: null,
      autoFollow: false,
      durationMs: workMin * 60_000,
      workMin,
      breakMin,
    });
  }, [startSessionHelper, updatePreferences]);

  const toggleFocusPause = useCallback(() => {
    setFocusSession((prev) => {
      if (!prev) return null;
      const now = Date.now();
      setFocusNowMs(now);
      if (prev.running) {
        return {
          ...prev,
          running: false,
          accumulatedMs: computeElapsedMs(prev, now),
        };
      }
      return {
        ...prev,
        running: true,
        anchorEpochMs: now,
      };
    });
  }, []);

  const addFocusMinutes = useCallback((minutes: number) => {
    setFocusSession((prev) => {
      if (!prev) return null;
      const base = prev.durationMs ?? computeElapsedMs(prev, Date.now());
      return {
        ...prev,
        durationMs: Math.max(60_000, base + minutes * 60_000),
      };
    });
  }, []);

  const stopFocusSession = useCallback(
    (opts?: { completeTask?: boolean; onFreeEnded?: (startedAt: Date, endedAt: Date) => void }) => {
      if (!focusSession) return;
      const now = Date.now();
      const elapsed = computeElapsedMs(focusSession, now);

      if (focusSession.mode === 'interval') {
        const curSeg = elapsed >= 5_000
          ? [{
              phase: focusSession.intervalPhase,
              round: focusSession.intervalRound,
              startedEpochMs: now - elapsed,
              endedEpochMs: now,
              durationMs: elapsed,
            }]
          : [];
        const allSegs = [...focusSession.intervalSegments, ...curSeg];
        const totalFocusMs = allSegs.filter((s) => s.phase === 'focus').reduce((a, b) => a + b.durationMs, 0);
        const totalBreakMs = allSegs.filter((s) => s.phase === 'break').reduce((a, b) => a + b.durationMs, 0);
        const focusRoundsCompleted = allSegs.filter((s) => s.phase === 'focus').length;
        if (allSegs.length > 0) {
          setPendingIntervalSummary({
            workMinutes: focusSession.intervalWorkMinutes,
            breakMinutes: focusSession.intervalBreakMinutes,
            totalFocusMs,
            totalBreakMs,
            focusRoundsCompleted,
            startedEpochMs: focusSession.startedEpochMs,
            endedEpochMs: now,
            segments: allSegs,
          });
        }
      } else if (focusSession.mode === 'free' && opts?.onFreeEnded) {
        opts.onFreeEnded(new Date(focusSession.startedEpochMs), new Date(now));
      } else if (opts?.completeTask && focusSession.taskId) {
        toggleScheduleDone(focusSession.taskId);
      }

      hapticFocusChime('end');
      setFocusSession(null);
    },
    [focusSession, toggleScheduleDone],
  );

  // ==================== Backup & Demo ====================

  const exportBackupZip = useCallback(
    async (includeCloudSync: boolean, password?: string) => {
      const bytes = await encodeBackupZipBytes(
        {
          dto: store,
          completions,
          preferences,
          cloudSync: includeCloudSync ? cloudSync : null,
        },
        {
          includeCloudSync,
          password,
          appVersion: '1.0.0-ios',
          platform: 'ios-web',
        },
      );
      const stamp = new Date().toISOString().slice(0, 10);
      const fileName = includeCloudSync
        ? `DayNew-encrypted-${stamp}.daynew.zip`
        : `DayNew-backup-${stamp}.daynew.zip`;
      return { bytes, fileName };
    },
    [store, completions, preferences, cloudSync],
  );

  const inspectBackupFile = useCallback(async (file: File, password?: string) => {
    const raw = new Uint8Array(await file.arrayBuffer());
    return inspectBackupZipBytes(file.name, raw, password);
  }, []);

  const applyBackupImport = useCallback(
    async (inspected: Extract<BackupInspectResult, { kind: 'ready' }>, mode: 'merge' | 'overwrite') => {
      await createLocalBackupSnapshot(store, completions, `before-import-${mode}`);
      pushHistory();
      if (mode === 'overwrite') {
        setStore(inspected.dto);
        setCompletions(inspected.hasCompletionsEntry ? inspected.completions : []);
      } else {
        const rep = mergeStore(store, inspected.dto, {
          conflictHlcGenerator: () => clockRef.current.tick(),
        });
        setStore(rep.mergedDto);
        if (inspected.hasCompletionsEntry) {
          setCompletions(mergeCompletionEntries(completions, inspected.completions).entries);
        }
      }
      if (inspected.preferences) {
        updatePreferences(inspected.preferences);
      }
      if (inspected.cloudSync) {
        updateCloudSync(inspected.cloudSync);
      }
      showToast(mode === 'overwrite' ? '已覆盖导入备份（原数据已本地快照）' : '已按 ID 合并导入备份');
    },
    [store, completions, pushHistory, updatePreferences, updateCloudSync, showToast],
  );

  const reseedDemoData = useCallback(async () => {
    await createLocalBackupSnapshot(store, completions, 'before-reseed');
    const seeded = seedDemoStore(clockRef.current, todayLocalDateStr());
    setStore(seeded);
    setCompletions([]);
    await saveStoreAndCompletions(seeded, []);
    showToast('已重载精选演示数据');
  }, [store, completions, showToast]);

  const clearAllData = useCallback(async () => {
    await createLocalBackupSnapshot(store, completions, 'before-clear');
    const empty = emptyStore();
    setStore(empty);
    setCompletions([]);
    await saveStoreAndCompletions(empty, []);
    showToast('已清空全部数据（本地快照已留存）');
  }, [store, completions, showToast]);

  const value: AppStoreContextValue = {
    ready,
    deviceId,
    store,
    completions,
    preferences,
    inAppIslandMode,
    setInAppIslandMode,
    nativeLiveActivityEnabled,
    setNativeLiveActivityEnabled,
    cloudSync,
    isDark,
    todayStr,
    syncing,
    lastSyncedAt,
    hasCloudConfig,
    toast,
    dismissToast,
    showToast,
    undo,
    activeSchedules,
    activeGoals,
    activeTags,
    activePersons,
    activeLocations,
    activePresets,
    updatePreferences,
    cycleThemeQuick,
    updateCloudSync,
    testCloud,
    triggerSyncNow,
    upsertSchedule,
    deleteSchedule,
    toggleScheduleDone,
    toggleScheduleFailed,
    moveScheduleDue,
    moveScheduleTime,
    updateScheduleQuadrant,
    reorderSchedules,
    postponeAllOverdueToToday,
    upsertGoal,
    deleteGoal,
    toggleGoalCompleted,
    toggleGoalNodeCompleted,
    updateGoalTree,
    upsertTag,
    deleteTag,
    upsertPerson,
    deletePerson,
    upsertLocation,
    deleteLocation,
    upsertPreset,
    deletePreset,
    focusSession,
    focusNowMs,
    activeFollowCandidate,
    pendingIntervalSummary,
    clearIntervalSummary: () => setPendingIntervalSummary(null),
    startTaskFocus,
    startFreeFocus,
    startIntervalFocus,
    toggleFocusPause,
    addFocusMinutes,
    stopFocusSession,
    exportBackupZip,
    inspectBackupFile,
    applyBackupImport,
    reseedDemoData,
    clearAllData,
  };

  return <AppStoreContext.Provider value={value}>{children}</AppStoreContext.Provider>;
}

export function useAppStore(): AppStoreContextValue {
  const ctx = useContext(AppStoreContext);
  if (!ctx) throw new Error('useAppStore must be used inside AppStoreProvider');
  return ctx;
}
