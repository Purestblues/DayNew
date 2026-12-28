export interface WorkHourSegmentDto {
  start: string;
  end: string;
}

export interface GoalNodeDto {
  id: string;
  title: string;
  isCompleted: boolean;
  due: string | null;
  x: number;
  y: number;
}

export interface GoalEdgeDto {
  fromId: string;
  toId: string;
  kind: string; // 'belong' | 'parallel' | 'sequence' | ...
  label: string | null;
  fromSide: string | null;
  toSide: string | null;
}

export interface GoalRefDto {
  goalId: string;
  nodeId: string | null;
}

export interface GoalDto {
  id: string;
  title: string;
  color: string;
  isCompleted: boolean;
  due: string | null;
  rootX: number | null;
  rootY: number | null;
  nodes: GoalNodeDto[];
  edges: GoalEdgeDto[];
  hlc: string;
  del: boolean;
  fieldHlcs: Record<string, string> | null;
}

export interface TagDto {
  id: string;
  name: string;
  color: string;
  hlc: string;
  del: boolean;
  fieldHlcs: Record<string, string> | null;
}

export interface PersonDto {
  id: string;
  name: string;
  hlc: string;
  del: boolean;
  fieldHlcs: Record<string, string> | null;
}

export interface LocationDto {
  id: string;
  name: string;
  hlc: string;
  del: boolean;
  fieldHlcs: Record<string, string> | null;
}

/**
 * Note: NO `lane` field is ever stored on ScheduleDto.
 * Lane is always computed live from `due` and current local date/time.
 */
export interface ScheduleDto {
  id: string;
  title: string;
  note: string;
  due: string | null;
  start: string | null;
  end: string | null;
  repeat: string;
  remind: string;
  done: boolean;
  failed: boolean;
  urgent: boolean;
  important: boolean;
  goalId: string | null;
  goalRefs: GoalRefDto[];
  tagIds: string[];
  personIds: string[];
  locationIds: string[];
  order: number;
  hlc: string;
  del: boolean;
  fieldHlcs: Record<string, string> | null;
}

export interface PresetDto {
  id: string;
  title: string;
  durationMinutes: number;
  remind: string | null;
  note: string;
  urgent: boolean;
  important: boolean;
  goalId: string | null;
  goalRefs: GoalRefDto[];
  tagIds: string[];
  personIds: string[];
  locationIds: string[];
  hlc: string;
  del: boolean;
  fieldHlcs: Record<string, string> | null;
}

/**
 * StoreDto presets semantics:
 * - null = legacy file without presets configured
 * - []   = user explicitly cleared all presets
 */
export interface StoreDto {
  version: number;
  goals: GoalDto[];
  tags: TagDto[];
  persons: PersonDto[];
  locations: LocationDto[];
  schedules: ScheduleDto[];
  presets: PresetDto[] | null;
}

/**
 * Note: wire JSON key is `"for"`, matching Windows/Android CompletionLog.
 */
export interface CompletionEntry {
  id: string;
  for: string | null;
  at: string;
  done: boolean;
}

export interface DeviceSnapshotDto {
  version: number;
  deviceId: string;
  snapshotHlc: string;
  store: StoreDto;
  completions: CompletionEntry[];
}

export interface BackupEncryptionDto {
  kdf: string;
  iterations: number;
  saltBase64: string;
  cipher: string;
  nonceBase64: string;
  tagBytes: number;
}

export interface BackupCountsDto {
  schedules: number;
  goals: number;
  tags: number;
  persons: number;
  locations: number;
  presets: number;
  completions: number;
}

export interface BackupManifestDto {
  schemaVersion: number;
  format: string;
  appVersion: string;
  platform: string;
  exportedAt: string;
  encrypted: boolean;
  includeCloudSync: boolean;
  encryption: BackupEncryptionDto | null;
  counts: BackupCountsDto | null;
  checksums: Record<string, string>;
}

export type ThemeMode = 'system' | 'light' | 'dark';

export interface PortablePreferencesDto {
  themeMode: ThemeMode;
  notifyEnabled: boolean;
  dailyDigestEnabled: boolean;
  defaultRemind: string;
  focusSoundEnabled: boolean;
  autoCheckUpdateEnabled: boolean;
  updateMirrorPrefix: string;
  workHoursEnabled: boolean;
  workHoursSegments: WorkHourSegmentDto[] | null;
  focusIntervalWorkMinutes: number;
  focusIntervalBreakMinutes: number;
}

export interface CloudSyncBackupDto {
  syncProvider: 'webdav' | 's3';
  autoSyncEnabled: boolean;
  webDavUrl: string;
  webDavUser: string;
  webDavPassword: string;
  s3Endpoint: string;
  s3Bucket: string;
  s3Region: string;
  s3Prefix: string;
  s3AccessKeyId: string;
  s3AccessKeySecret: string;
  s3ForcePathStyle: boolean;
}

export function isScheduleEnded(s: Pick<ScheduleDto, 'done' | 'failed'>): boolean {
  return Boolean(s.done || s.failed);
}

export function emptyStore(): StoreDto {
  return {
    version: 1,
    goals: [],
    tags: [],
    persons: [],
    locations: [],
    schedules: [],
    presets: [],
  };
}

export function defaultPreferences(): PortablePreferencesDto {
  return {
    themeMode: 'system',
    notifyEnabled: true,
    dailyDigestEnabled: true,
    defaultRemind: 'pre5,start',
    focusSoundEnabled: true,
    autoCheckUpdateEnabled: false,
    updateMirrorPrefix: '',
    workHoursEnabled: true,
    workHoursSegments: null,
    focusIntervalWorkMinutes: 45,
    focusIntervalBreakMinutes: 15,
  };
}

export function defaultCloudSyncConfig(): CloudSyncBackupDto {
  return {
    syncProvider: 'webdav',
    autoSyncEnabled: false,
    webDavUrl: '',
    webDavUser: '',
    webDavPassword: '',
    s3Endpoint: '',
    s3Bucket: '',
    s3Region: 'auto',
    s3Prefix: 'DayNew/',
    s3AccessKeyId: '',
    s3AccessKeySecret: '',
    s3ForcePathStyle: false,
  };
}
