import type { FocusSession } from './focusRules';
import { generateId } from './hlc';
import type { CloudSyncBackupDto, CompletionEntry, PortablePreferencesDto, StoreDto, ThemeMode } from './types';

const DB_NAME = 'daynew_ios_db';
const DB_VERSION = 1;
const STORE_KV = 'kv';
const STORE_BACKUPS = 'backups';

export const THEME_STORAGE_KEY = 'daynew_theme_mode';
export const DEVICE_ID_STORAGE_KEY = 'daynew_device_id';

export interface LocalBackupSnapshot {
  id: string;
  createdAt: string;
  reason: string;
  store: StoreDto;
  completions: CompletionEntry[];
}

function openDb(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open(DB_NAME, DB_VERSION);
    req.onupgradeneeded = () => {
      const db = req.result;
      if (!db.objectStoreNames.contains(STORE_KV)) {
        db.createObjectStore(STORE_KV);
      }
      if (!db.objectStoreNames.contains(STORE_BACKUPS)) {
        db.createObjectStore(STORE_BACKUPS, { keyPath: 'id' });
      }
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error);
  });
}

async function kvGet<T>(key: string): Promise<T | null> {
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_KV, 'readonly');
    const req = tx.objectStore(STORE_KV).get(key);
    req.onsuccess = () => resolve((req.result as T) ?? null);
    req.onerror = () => reject(req.error);
  });
}

async function kvSet<T>(key: string, value: T): Promise<void> {
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_KV, 'readwrite');
    tx.objectStore(STORE_KV).put(value, key);
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error);
  });
}

export function getOrCreateDeviceId(): string {
  try {
    const existing = localStorage.getItem(DEVICE_ID_STORAGE_KEY);
    if (existing && existing.trim()) return existing;
    const created = `ios-${Math.random().toString(36).slice(2, 8)}`;
    localStorage.setItem(DEVICE_ID_STORAGE_KEY, created);
    return created;
  } catch {
    return 'ios-local';
  }
}

export function syncThemePreferenceToDom(mode: ThemeMode): void {
  try {
    localStorage.setItem(THEME_STORAGE_KEY, mode);
    const isDark =
      mode === 'dark' ||
      (mode === 'system' &&
        typeof window !== 'undefined' &&
        window.matchMedia?.('(prefers-color-scheme: dark)').matches);
    const theme = isDark ? 'dark' : 'light';
    document.documentElement.setAttribute('data-theme', theme);
    const meta = document.getElementById('meta-theme-color');
    const bg = isDark ? '#12151C' : '#ECEFF4';
    if (meta) meta.setAttribute('content', bg);
    document.documentElement.style.backgroundColor = bg;
  } catch {
    // ignore storage failures
  }
}

export interface PersistedWorkspace {
  store: StoreDto | null;
  completions: CompletionEntry[];
  preferences: PortablePreferencesDto | null;
  cloudSync: CloudSyncBackupDto | null;
  lastSyncedRemoteHlc: string | null;
  lastSyncedAt: string | null;
  focusSession: FocusSession | null;
}

export async function loadWorkspace(): Promise<PersistedWorkspace> {
  const [store, completions, preferences, cloudSync, lastSyncedRemoteHlc, lastSyncedAt, focusSession] =
    await Promise.all([
      kvGet<StoreDto>('store'),
      kvGet<CompletionEntry[]>('completions'),
      kvGet<PortablePreferencesDto>('preferences'),
      kvGet<CloudSyncBackupDto>('cloudSync'),
      kvGet<string>('lastSyncedRemoteHlc'),
      kvGet<string>('lastSyncedAt'),
      kvGet<FocusSession>('focusSession'),
    ]);

  return {
    store,
    completions: completions ?? [],
    preferences,
    cloudSync,
    lastSyncedRemoteHlc,
    lastSyncedAt,
    focusSession,
  };
}

export async function saveStoreAndCompletions(store: StoreDto, completions: CompletionEntry[]): Promise<void> {
  await Promise.all([kvSet('store', store), kvSet('completions', completions)]);
}

export async function savePreferences(prefs: PortablePreferencesDto): Promise<void> {
  syncThemePreferenceToDom(prefs.themeMode);
  await kvSet('preferences', prefs);
}

export async function saveCloudSync(cloud: CloudSyncBackupDto): Promise<void> {
  await kvSet('cloudSync', cloud);
}

export async function saveSyncMeta(lastSyncedRemoteHlc: string | null, lastSyncedAt: string | null): Promise<void> {
  await Promise.all([kvSet('lastSyncedRemoteHlc', lastSyncedRemoteHlc), kvSet('lastSyncedAt', lastSyncedAt)]);
}

export async function saveFocusSession(session: FocusSession | null): Promise<void> {
  await kvSet('focusSession', session);
}

export async function createLocalBackupSnapshot(
  store: StoreDto,
  completions: CompletionEntry[],
  reason: string,
): Promise<void> {
  const db = await openDb();
  const snap: LocalBackupSnapshot = {
    id: generateId('bak'),
    createdAt: new Date().toISOString(),
    reason,
    store,
    completions,
  };
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_BACKUPS, 'readwrite');
    tx.objectStore(STORE_BACKUPS).put(snap);
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error);
  });
}
