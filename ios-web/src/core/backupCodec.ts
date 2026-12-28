import { strFromU8, strToU8, unzipSync, zipSync } from 'fflate';
import { formatCompletionLines, parseCompletionLines } from './completionLog';
import type {
  BackupCountsDto,
  BackupEncryptionDto,
  BackupManifestDto,
  CloudSyncBackupDto,
  CompletionEntry,
  PortablePreferencesDto,
  StoreDto,
} from './types';

export const CURRENT_SCHEMA_VERSION = 2;
export const FORMAT_ID = 'daynew-backup';

export const MANIFEST_ENTRY_NAME = 'manifest.json';
export const DATA_ENTRY_NAME = 'data.json';
export const COMPLETIONS_ENTRY_NAME = 'completions.ndjson';
export const PREFERENCES_ENTRY_NAME = 'preferences.json';
export const CLOUD_SYNC_ENTRY_NAME = 'cloud-sync.json';
export const ENCRYPTED_PAYLOAD_ENTRY_NAME = 'payload.enc';

export const KDF_ALGORITHM = 'PBKDF2-HMAC-SHA256';
export const CIPHER_ALGORITHM = 'AES-256-GCM';
export const DEFAULT_ITERATIONS = 200_000;
export const SALT_BYTES = 16;
export const NONCE_BYTES = 12;
export const TAG_BYTES = 16;
export const KEY_BYTES = 32;
export const MIN_PASSWORD_LENGTH = 8;

const ASSOCIATED_DATA = new TextEncoder().encode('daynew-backup-v2');

function getSubtle(): SubtleCrypto {
  const s = globalThis.crypto?.subtle;
  if (!s) throw new Error('当前浏览器环境不支持 Web Crypto 安全加密 API（请使用 HTTPS 或 localhost 访问）');
  return s;
}

function toArrayBufferView(bytes: Uint8Array): Uint8Array<ArrayBuffer> {
  const copy = new Uint8Array(bytes.byteLength);
  copy.set(bytes);
  return copy;
}

function bytesToBase64(bytes: Uint8Array): string {
  if (typeof Buffer !== 'undefined') {
    return Buffer.from(bytes).toString('base64');
  }
  let bin = '';
  const chunk = 0x8000;
  for (let i = 0; i < bytes.length; i += chunk) {
    bin += String.fromCharCode(...bytes.subarray(i, i + chunk));
  }
  return btoa(bin);
}

function base64ToBytes(b64: string): Uint8Array<ArrayBuffer> {
  if (typeof Buffer !== 'undefined') {
    const buf = Buffer.from(b64, 'base64');
    return toArrayBufferView(new Uint8Array(buf.buffer, buf.byteOffset, buf.byteLength));
  }
  const bin = atob(b64);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}

export function validatePasswordForExport(password: string | null | undefined): void {
  if (!password || password.length < MIN_PASSWORD_LENGTH) {
    throw new Error(`导出包含云备份数据时必须设置至少 ${MIN_PASSWORD_LENGTH} 位密码`);
  }
}

export async function sha256Hex(bytes: Uint8Array): Promise<string> {
  const digest = await getSubtle().digest('SHA-256', toArrayBufferView(bytes));
  const arr = new Uint8Array(digest);
  let hex = '';
  for (let i = 0; i < arr.length; i++) {
    hex += arr[i].toString(16).padStart(2, '0');
  }
  return hex;
}

async function deriveAesKey(password: string, salt: Uint8Array, iterations: number): Promise<CryptoKey> {
  const subtle = getSubtle();
  const pwBytes = new TextEncoder().encode(password);
  const baseKey = await subtle.importKey('raw', toArrayBufferView(pwBytes), 'PBKDF2', false, ['deriveKey']);
  return subtle.deriveKey(
    {
      name: 'PBKDF2',
      salt: toArrayBufferView(salt),
      iterations,
      hash: 'SHA-256',
    },
    baseKey,
    {
      name: 'AES-GCM',
      length: KEY_BYTES * 8,
    },
    false,
    ['encrypt', 'decrypt'],
  );
}

export async function encryptAes256Gcm(
  plaintext: Uint8Array,
  password: string,
  opts?: { salt?: Uint8Array; nonce?: Uint8Array; iterations?: number },
): Promise<{ cipherWithTag: Uint8Array; meta: BackupEncryptionDto }> {
  validatePasswordForExport(password);
  const salt = opts?.salt ? toArrayBufferView(opts.salt) : globalThis.crypto.getRandomValues(new Uint8Array(SALT_BYTES));
  const nonce = opts?.nonce
    ? toArrayBufferView(opts.nonce)
    : globalThis.crypto.getRandomValues(new Uint8Array(NONCE_BYTES));
  const iterations = opts?.iterations ?? DEFAULT_ITERATIONS;

  const key = await deriveAesKey(password, salt, iterations);
  const encrypted = await getSubtle().encrypt(
    {
      name: 'AES-GCM',
      iv: nonce,
      additionalData: ASSOCIATED_DATA,
      tagLength: TAG_BYTES * 8,
    },
    key,
    toArrayBufferView(plaintext),
  );

  return {
    cipherWithTag: new Uint8Array(encrypted),
    meta: {
      kdf: KDF_ALGORITHM,
      iterations,
      saltBase64: bytesToBase64(salt),
      cipher: CIPHER_ALGORITHM,
      nonceBase64: bytesToBase64(nonce),
      tagBytes: TAG_BYTES,
    },
  };
}

export async function decryptAes256Gcm(
  cipherWithTag: Uint8Array,
  password: string,
  meta: BackupEncryptionDto,
): Promise<Uint8Array> {
  if (!password) throw new Error('请输入备份包密码');
  if (meta.kdf.toUpperCase() !== KDF_ALGORITHM) {
    throw new Error(`不支持的密钥派生算法：${meta.kdf}`);
  }
  if (meta.cipher.toUpperCase() !== CIPHER_ALGORITHM) {
    throw new Error(`不支持的加密算法：${meta.cipher}`);
  }
  if (meta.iterations < 1 || meta.iterations > 5_000_000) {
    throw new Error('加密迭代参数异常');
  }
  if (meta.tagBytes !== TAG_BYTES) {
    throw new Error(`不支持的认证标签长度：${meta.tagBytes}`);
  }

  let salt: Uint8Array<ArrayBuffer>;
  let nonce: Uint8Array<ArrayBuffer>;
  try {
    salt = base64ToBytes(meta.saltBase64);
    nonce = base64ToBytes(meta.nonceBase64);
  } catch {
    throw new Error('加密参数格式损坏');
  }
  if (salt.length < 8 || nonce.length !== NONCE_BYTES || cipherWithTag.length < TAG_BYTES) {
    throw new Error('加密载荷长度异常或已损坏');
  }

  const key = await deriveAesKey(password, salt, meta.iterations);
  try {
    const plain = await getSubtle().decrypt(
      {
        name: 'AES-GCM',
        iv: nonce,
        additionalData: ASSOCIATED_DATA,
        tagLength: TAG_BYTES * 8,
      },
      key,
      toArrayBufferView(cipherWithTag),
    );
    return new Uint8Array(plain);
  } catch {
    throw new Error('密码错误或备份包已损坏');
  }
}

export interface BackupPackageContent {
  dto: StoreDto;
  completions: CompletionEntry[];
  preferences?: PortablePreferencesDto | null;
  cloudSync?: CloudSyncBackupDto | null;
}

export type BackupInspectResult =
  | {
      kind: 'needs-password';
      fileName: string;
      manifest: BackupManifestDto;
    }
  | {
      kind: 'ready';
      fileName: string;
      manifest: BackupManifestDto | null;
      dto: StoreDto;
      completions: CompletionEntry[];
      hasCompletionsEntry: boolean;
      preferences: PortablePreferencesDto | null;
      cloudSync: CloudSyncBackupDto | null;
    };

function findEntry(entries: Record<string, Uint8Array>, target: string): Uint8Array | undefined {
  const lowerTarget = target.toLowerCase();
  for (const [k, v] of Object.entries(entries)) {
    const kl = k.toLowerCase();
    const base = kl.includes('/') ? kl.slice(kl.lastIndexOf('/') + 1) : kl;
    if (kl === lowerTarget || base === lowerTarget) return v;
  }
  return undefined;
}

async function verifyChecksum(manifest: BackupManifestDto, entryName: string, bytes: Uint8Array): Promise<void> {
  const checksums = manifest.checksums ?? {};
  const lower = entryName.toLowerCase();
  let expected: string | undefined;
  for (const [k, v] of Object.entries(checksums)) {
    if (k.toLowerCase() === lower) {
      expected = v?.trim();
      break;
    }
  }
  if (!expected) return;
  const actual = await sha256Hex(bytes);
  if (actual.toLowerCase() !== expected.toLowerCase()) {
    throw new Error(`备份包校验失败（${entryName}），文件可能已损坏或被篡改`);
  }
}

function stripBom(text: string): string {
  return text.startsWith('\uFEFF') ? text.slice(1) : text;
}

function normalizeStoreDto(raw: Partial<StoreDto>): StoreDto {
  return {
    version: typeof raw.version === 'number' ? raw.version : 1,
    goals: Array.isArray(raw.goals) ? raw.goals : [],
    tags: Array.isArray(raw.tags) ? raw.tags : [],
    persons: Array.isArray(raw.persons) ? raw.persons : [],
    locations: Array.isArray(raw.locations) ? raw.locations : [],
    schedules: Array.isArray(raw.schedules) ? raw.schedules : [],
    // Preserve exact null vs [] semantics!
    presets: raw.presets === undefined || raw.presets === null ? null : Array.isArray(raw.presets) ? raw.presets : null,
  };
}

function parseStoreDto(json: string): StoreDto {
  try {
    return normalizeStoreDto(JSON.parse(stripBom(json)) as Partial<StoreDto>);
  } catch {
    throw new Error('data.json 不是有效的 JSON 格式');
  }
}

function parseManifest(json: string): BackupManifestDto {
  try {
    return JSON.parse(stripBom(json)) as BackupManifestDto;
  } catch {
    throw new Error('manifest.json 不是有效的 JSON 格式');
  }
}

export async function encodeBackupZipBytes(
  content: BackupPackageContent,
  opts: {
    includeCloudSync: boolean;
    password?: string | null;
    appVersion?: string;
    platform?: string;
    exportedAt?: string;
    fixedSalt?: Uint8Array;
    fixedNonce?: Uint8Array;
    fixedIterations?: number;
  },
): Promise<Uint8Array> {
  if (opts.includeCloudSync) {
    validatePasswordForExport(opts.password);
  }

  const dataBytes = strToU8(JSON.stringify(content.dto, null, 2));
  const completionsBytes = strToU8(formatCompletionLines(content.completions));
  const prefsBytes = content.preferences ? strToU8(JSON.stringify(content.preferences, null, 2)) : null;
  const cloudBytes =
    opts.includeCloudSync && content.cloudSync ? strToU8(JSON.stringify(content.cloudSync, null, 2)) : null;

  const counts: BackupCountsDto = {
    schedules: content.dto.schedules.filter((x) => !x.del).length,
    goals: content.dto.goals.filter((x) => !x.del).length,
    tags: content.dto.tags.filter((x) => !x.del).length,
    persons: content.dto.persons.filter((x) => !x.del).length,
    locations: content.dto.locations.filter((x) => !x.del).length,
    presets: content.dto.presets ? content.dto.presets.filter((x) => !x.del).length : 0,
    completions: content.completions.length,
  };

  const appVersion = opts.appVersion ?? '1.0.0-ios';
  const platform = opts.platform ?? 'ios-web';
  const exportedAt = opts.exportedAt ?? new Date().toISOString();

  if (opts.includeCloudSync) {
    const innerFiles: Record<string, Uint8Array> = {
      [DATA_ENTRY_NAME]: dataBytes,
      [COMPLETIONS_ENTRY_NAME]: completionsBytes,
    };
    if (prefsBytes) innerFiles[PREFERENCES_ENTRY_NAME] = prefsBytes;
    if (cloudBytes) innerFiles[CLOUD_SYNC_ENTRY_NAME] = cloudBytes;

    const innerZip = zipSync(innerFiles, { level: 6 });
    const { cipherWithTag, meta } = await encryptAes256Gcm(innerZip, opts.password!, {
      salt: opts.fixedSalt,
      nonce: opts.fixedNonce,
      iterations: opts.fixedIterations,
    });

    const manifest: BackupManifestDto = {
      schemaVersion: CURRENT_SCHEMA_VERSION,
      format: FORMAT_ID,
      appVersion,
      platform,
      exportedAt,
      encrypted: true,
      includeCloudSync: true,
      encryption: meta,
      counts: null,
      checksums: {
        [ENCRYPTED_PAYLOAD_ENTRY_NAME]: await sha256Hex(cipherWithTag),
      },
    };

    return zipSync(
      {
        [MANIFEST_ENTRY_NAME]: strToU8(JSON.stringify(manifest, null, 2)),
        [ENCRYPTED_PAYLOAD_ENTRY_NAME]: cipherWithTag,
      },
      { level: 6 },
    );
  }

  const checksums: Record<string, string> = {
    [DATA_ENTRY_NAME]: await sha256Hex(dataBytes),
    [COMPLETIONS_ENTRY_NAME]: await sha256Hex(completionsBytes),
  };
  if (prefsBytes) {
    checksums[PREFERENCES_ENTRY_NAME] = await sha256Hex(prefsBytes);
  }

  const manifest: BackupManifestDto = {
    schemaVersion: CURRENT_SCHEMA_VERSION,
    format: FORMAT_ID,
    appVersion,
    platform,
    exportedAt,
    encrypted: false,
    includeCloudSync: false,
    encryption: null,
    counts,
    checksums,
  };

  const files: Record<string, Uint8Array> = {
    [MANIFEST_ENTRY_NAME]: strToU8(JSON.stringify(manifest, null, 2)),
    [DATA_ENTRY_NAME]: dataBytes,
    [COMPLETIONS_ENTRY_NAME]: completionsBytes,
  };
  if (prefsBytes) files[PREFERENCES_ENTRY_NAME] = prefsBytes;

  return zipSync(files, { level: 6 });
}

async function parseEntriesContent(
  fileName: string,
  entries: Record<string, Uint8Array>,
  manifest: BackupManifestDto | null,
  doVerifyChecksums: boolean,
): Promise<Extract<BackupInspectResult, { kind: 'ready' }>> {
  const dataBytes = findEntry(entries, DATA_ENTRY_NAME);
  if (!dataBytes) throw new Error(`备份包内缺少 ${DATA_ENTRY_NAME}`);
  if (doVerifyChecksums && manifest) await verifyChecksum(manifest, DATA_ENTRY_NAME, dataBytes);
  const dto = parseStoreDto(strFromU8(dataBytes));

  const compBytes = findEntry(entries, COMPLETIONS_ENTRY_NAME);
  let completions: CompletionEntry[] = [];
  if (compBytes) {
    if (doVerifyChecksums && manifest) await verifyChecksum(manifest, COMPLETIONS_ENTRY_NAME, compBytes);
    completions = parseCompletionLines(strFromU8(compBytes));
  }

  const prefsBytes = findEntry(entries, PREFERENCES_ENTRY_NAME);
  let preferences: PortablePreferencesDto | null = null;
  if (prefsBytes) {
    if (doVerifyChecksums && manifest) await verifyChecksum(manifest, PREFERENCES_ENTRY_NAME, prefsBytes);
    try {
      preferences = JSON.parse(stripBom(strFromU8(prefsBytes))) as PortablePreferencesDto;
    } catch {
      preferences = null;
    }
  }

  const cloudBytes = findEntry(entries, CLOUD_SYNC_ENTRY_NAME);
  let cloudSync: CloudSyncBackupDto | null = null;
  if (cloudBytes) {
    try {
      cloudSync = JSON.parse(stripBom(strFromU8(cloudBytes))) as CloudSyncBackupDto;
    } catch {
      cloudSync = null;
    }
  }

  return {
    kind: 'ready',
    fileName,
    manifest,
    dto,
    completions,
    hasCompletionsEntry: Boolean(compBytes),
    preferences,
    cloudSync,
  };
}

export async function inspectBackupZipBytes(
  fileName: string,
  rawBytes: Uint8Array,
  password?: string | null,
): Promise<BackupInspectResult> {
  if (!rawBytes || rawBytes.length === 0) throw new Error('所选文件为空');

  if (fileName.toLowerCase().endsWith('.json')) {
    const dto = parseStoreDto(strFromU8(rawBytes));
    return {
      kind: 'ready',
      fileName,
      manifest: null,
      dto,
      completions: [],
      hasCompletionsEntry: false,
      preferences: null,
      cloudSync: null,
    };
  }

  let entries: Record<string, Uint8Array>;
  try {
    entries = unzipSync(rawBytes);
  } catch {
    throw new Error('无法解压所选文件，请确认它是有效的 .daynew.zip 备份包');
  }

  const manifestBytes = findEntry(entries, MANIFEST_ENTRY_NAME);
  const manifest = manifestBytes ? parseManifest(strFromU8(manifestBytes)) : null;

  if (manifest) {
    if (manifest.schemaVersion > CURRENT_SCHEMA_VERSION) {
      throw new Error(
        `备份包版本（v${manifest.schemaVersion}）高于当前应用支持版本（v${CURRENT_SCHEMA_VERSION}），请先升级日新后再导入`,
      );
    }
    if (manifest.encrypted) {
      const payloadBytes = findEntry(entries, ENCRYPTED_PAYLOAD_ENTRY_NAME);
      if (!payloadBytes) throw new Error(`加密备份包缺少 ${ENCRYPTED_PAYLOAD_ENTRY_NAME}`);
      await verifyChecksum(manifest, ENCRYPTED_PAYLOAD_ENTRY_NAME, payloadBytes);

      if (!password) {
        return { kind: 'needs-password', fileName, manifest };
      }

      if (!manifest.encryption) throw new Error('加密备份包缺少 encryption 参数');
      const innerZip = await decryptAes256Gcm(payloadBytes, password, manifest.encryption);
      const innerEntries = unzipSync(innerZip);
      return parseEntriesContent(fileName, innerEntries, manifest, false);
    }
  }

  return parseEntriesContent(fileName, entries, manifest, manifest !== null);
}
