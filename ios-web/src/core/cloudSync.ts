import { Capacitor } from '@capacitor/core';
import { gunzipSync, gzipSync, strFromU8, strToU8 } from 'fflate';
import { mergeCompletionEntries } from './completionLog';
import { mergeStore } from './syncMergeEngine';
import type { CloudSyncBackupDto, CompletionEntry, DeviceSnapshotDto, StoreDto } from './types';

const PROXY_ENDPOINT = '/api/cloud-proxy';

async function proxiedFetch(
  targetUrl: string,
  method: string,
  headers: Record<string, string>,
  body?: Uint8Array | string,
): Promise<Response> {
  const payload = typeof body === 'string' ? strToU8(body) : body;
  const reqBody = payload ? new Uint8Array(payload) : undefined;
  const upperMethod = method.toUpperCase();

  // In native Capacitor iOS/Android apps, CapacitorHttp handles requests natively via URLSession without CORS proxy.
  if (Capacitor.isNativePlatform()) {
    return fetch(targetUrl, {
      method: upperMethod,
      headers,
      body: upperMethod === 'GET' || upperMethod === 'HEAD' ? undefined : reqBody,
    });
  }

  return fetch(PROXY_ENDPOINT, {
    method: 'POST',
    headers: {
      ...headers,
      'x-target-url': targetUrl,
      'x-target-method': method,
    },
    body: reqBody,
  });
}

function normalizeBaseUrl(url: string): string {
  return url.trim().replace(/\/+$/, '');
}

function encodeBasicAuth(user: string, pass: string): string {
  const raw = `${user}:${pass}`;
  const bytes = strToU8(raw);
  let bin = '';
  for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
  return `Basic ${btoa(bin)}`;
}

async function webDavEnsureDir(baseUrl: string, auth: string): Promise<void> {
  const dirUrl = `${normalizeBaseUrl(baseUrl)}/DayNew/`;
  const res = await proxiedFetch(dirUrl, 'MKCOL', { Authorization: auth });
  // 201 Created, 405 Method Not Allowed (already exists), 301/302 OK
  if (![200, 201, 204, 301, 302, 405, 409].includes(res.status)) {
    throw new Error(`创建 WebDAV 目录失败（HTTP ${res.status}）`);
  }
}

export async function testCloudConnection(config: CloudSyncBackupDto): Promise<{ ok: boolean; message: string }> {
  if (config.syncProvider === 'webdav') {
    if (!config.webDavUrl.trim()) return { ok: false, message: '请填写 WebDAV 服务地址' };
    const auth = encodeBasicAuth(config.webDavUser, config.webDavPassword);
    try {
      const res = await proxiedFetch(normalizeBaseUrl(config.webDavUrl) + '/', 'PROPFIND', {
        Authorization: auth,
        Depth: '0',
      });
      if (res.status === 401 || res.status === 403) {
        return { ok: false, message: '认证失败，请检查账号或应用专属密码' };
      }
      if (res.status >= 200 && res.status < 300) {
        return { ok: true, message: 'WebDAV 连接成功' };
      }
      return { ok: false, message: `连接返回状态 HTTP ${res.status}` };
    } catch (err) {
      return { ok: false, message: `连接失败：${err instanceof Error ? err.message : '网络异常'}` };
    }
  }

  // S3 basic connectivity check via SigV4 ListObjectsV2
  if (!config.s3Endpoint.trim() || !config.s3Bucket.trim() || !config.s3AccessKeyId.trim() || !config.s3AccessKeySecret.trim()) {
    return { ok: false, message: '请完整填写 S3 Endpoint、Bucket 与密钥' };
  }
  try {
    const res = await s3SignedRequest(config, 'GET', '', { 'list-type': '2', 'max-keys': '1', prefix: config.s3Prefix || 'DayNew/' });
    if (res.status === 403 || res.status === 401) {
      return { ok: false, message: 'S3 鉴权失败，请检查 AccessKey / Region / Bucket' };
    }
    if (res.status >= 200 && res.status < 300) {
      return { ok: true, message: 'S3 存储连接成功' };
    }
    return { ok: false, message: `S3 返回状态 HTTP ${res.status}` };
  } catch (err) {
    return { ok: false, message: `S3 连接失败：${err instanceof Error ? err.message : '网络异常'}` };
  }
}

export interface SyncRunResult {
  mergedDto: StoreDto;
  mergedCompletions: CompletionEntry[];
  updatedCount: number;
  conflictCopiesCount: number;
  maxRemoteHlc: string;
  pulledDevices: number;
}

export async function runCloudSync(params: {
  config: CloudSyncBackupDto;
  deviceId: string;
  snapshotHlc: string;
  localStore: StoreDto;
  localCompletions: CompletionEntry[];
  lastSyncedRemoteHlc: string | null;
  hlcTick: () => string;
}): Promise<SyncRunResult> {
  const { config, deviceId, snapshotHlc, localStore, localCompletions, lastSyncedRemoteHlc, hlcTick } = params;

  if (config.syncProvider === 'webdav') {
    const auth = encodeBasicAuth(config.webDavUser, config.webDavPassword);
    const syncDirUrl = `${normalizeBaseUrl(config.webDavUrl)}/DayNew/sync/`;
    await webDavEnsureDir(config.webDavUrl, auth);
    await proxiedFetch(syncDirUrl, 'MKCOL', { Authorization: auth });

    const propRes = await proxiedFetch(syncDirUrl, 'PROPFIND', {
      Authorization: auth,
      Depth: '1',
      Accept: 'application/xml, text/xml',
    });

    if (propRes.status === 401 || propRes.status === 403) {
      throw new Error('WebDAV 认证失败，请检查账号和应用密码');
    }

    const xmlText = await propRes.text();
    const remoteFiles = extractDeviceSnapshotFilenames(xmlText, deviceId);

    let mergedDto = localStore;
    let mergedCompletions = localCompletions;
    let updatedCount = 0;
    let conflictCopiesCount = 0;
    let maxRemoteHlc = lastSyncedRemoteHlc ?? '';
    let pulledDevices = 0;

    for (const fileName of remoteFiles) {
      const getRes = await proxiedFetch(`${syncDirUrl}${fileName}`, 'GET', { Authorization: auth });
      if (!getRes.ok) continue;
      const buf = new Uint8Array(await getRes.arrayBuffer());
      const snapshot = decodeSnapshotPayload(buf);
      if (!snapshot) continue;
      pulledDevices++;
      const rep = mergeStore(mergedDto, snapshot.store, {
        lastSyncedRemoteHlc,
        conflictHlcGenerator: hlcTick,
      });
      mergedDto = rep.mergedDto;
      updatedCount += rep.updatedCount;
      conflictCopiesCount += rep.conflictCopiesCount;
      if (rep.maxRemoteHlc && rep.maxRemoteHlc > maxRemoteHlc) maxRemoteHlc = rep.maxRemoteHlc;
      if (snapshot.completions?.length) {
        const cm = mergeCompletionEntries(mergedCompletions, snapshot.completions);
        mergedCompletions = cm.entries;
        updatedCount += cm.addedCount;
      }
    }

    // Upload this device's snapshot atomically (gzipped JSON)
    const ownSnapshot: DeviceSnapshotDto = {
      version: 1,
      deviceId,
      snapshotHlc,
      store: mergedDto,
      completions: mergedCompletions,
    };
    const gz = gzipSync(strToU8(JSON.stringify(ownSnapshot)));
    const ownUrl = `${syncDirUrl}device-${deviceId}.json.gz`;
    const putRes = await proxiedFetch(
      ownUrl,
      'PUT',
      {
        Authorization: auth,
        'Content-Type': 'application/gzip',
      },
      gz,
    );
    if (putRes.status < 200 || putRes.status >= 300) {
      throw new Error(`上传本机快照失败（HTTP ${putRes.status}）`);
    }

    return { mergedDto, mergedCompletions, updatedCount, conflictCopiesCount, maxRemoteHlc, pulledDevices };
  }

  // S3 provider sync
  const prefix = (config.s3Prefix || 'DayNew/').replace(/^\/+/, '').replace(/\/?$/, '/') + 'sync/';
  const listRes = await s3SignedRequest(config, 'GET', '', { 'list-type': '2', prefix });
  if (!listRes.ok) throw new Error(`拉取 S3 目录失败（HTTP ${listRes.status}）`);
  const listXml = await listRes.text();
  const keys = extractS3DeviceKeys(listXml, deviceId);

  let mergedDto = localStore;
  let mergedCompletions = localCompletions;
  let updatedCount = 0;
  let conflictCopiesCount = 0;
  let maxRemoteHlc = lastSyncedRemoteHlc ?? '';
  let pulledDevices = 0;

  for (const key of keys) {
    const getRes = await s3SignedRequest(config, 'GET', key);
    if (!getRes.ok) continue;
    const buf = new Uint8Array(await getRes.arrayBuffer());
    const snapshot = decodeSnapshotPayload(buf);
    if (!snapshot) continue;
    pulledDevices++;
    const rep = mergeStore(mergedDto, snapshot.store, {
      lastSyncedRemoteHlc,
      conflictHlcGenerator: hlcTick,
    });
    mergedDto = rep.mergedDto;
    updatedCount += rep.updatedCount;
    conflictCopiesCount += rep.conflictCopiesCount;
    if (rep.maxRemoteHlc && rep.maxRemoteHlc > maxRemoteHlc) maxRemoteHlc = rep.maxRemoteHlc;
    if (snapshot.completions?.length) {
      const cm = mergeCompletionEntries(mergedCompletions, snapshot.completions);
      mergedCompletions = cm.entries;
      updatedCount += cm.addedCount;
    }
  }

  const ownSnapshot: DeviceSnapshotDto = {
    version: 1,
    deviceId,
    snapshotHlc,
    store: mergedDto,
    completions: mergedCompletions,
  };
  const gz = gzipSync(strToU8(JSON.stringify(ownSnapshot)));
  const ownKey = `${prefix}device-${deviceId}.json.gz`;
  const putRes = await s3SignedRequest(config, 'PUT', ownKey, {}, gz, 'application/gzip');
  if (!putRes.ok) throw new Error(`上传 S3 快照失败（HTTP ${putRes.status}）`);

  return { mergedDto, mergedCompletions, updatedCount, conflictCopiesCount, maxRemoteHlc, pulledDevices };
}

function extractDeviceSnapshotFilenames(xmlText: string, ownDeviceId: string): string[] {
  const matches = xmlText.match(/device-[A-Za-z0-9_-]+\.json\.gz/g) ?? [];
  const unique = Array.from(new Set(matches));
  return unique.filter((name) => name !== `device-${ownDeviceId}.json.gz`);
}

function extractS3DeviceKeys(xmlText: string, ownDeviceId: string): string[] {
  const keys: string[] = [];
  const re = /<Key>([^<]+)<\/Key>/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(xmlText)) !== null) {
    const key = m[1];
    if (key.includes('device-') && key.endsWith('.json.gz') && !key.endsWith(`device-${ownDeviceId}.json.gz`)) {
      keys.push(key);
    }
  }
  return Array.from(new Set(keys));
}

function decodeSnapshotPayload(bytes: Uint8Array): DeviceSnapshotDto | null {
  try {
    const raw = bytes.length >= 2 && bytes[0] === 0x1f && bytes[1] === 0x8b ? gunzipSync(bytes) : bytes;
    const obj = JSON.parse(strFromU8(raw)) as DeviceSnapshotDto;
    if (obj && obj.store) return obj;
    return null;
  } catch {
    return null;
  }
}

// ==================== Minimal AWS SigV4 using Web Crypto ====================

function toHex(buf: ArrayBuffer | Uint8Array): string {
  const arr = buf instanceof Uint8Array ? buf : new Uint8Array(buf);
  let out = '';
  for (let i = 0; i < arr.length; i++) out += arr[i].toString(16).padStart(2, '0');
  return out;
}

async function hmacSha256(key: Uint8Array | string, data: string): Promise<Uint8Array> {
  const subtle = globalThis.crypto.subtle;
  const k = typeof key === 'string' ? strToU8(key) : key;
  const keyCopy = new Uint8Array(k.byteLength);
  keyCopy.set(k);
  const cryptoKey = await subtle.importKey('raw', keyCopy, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
  const dataBytes = strToU8(data);
  const dataCopy = new Uint8Array(dataBytes.byteLength);
  dataCopy.set(dataBytes);
  return new Uint8Array(await subtle.sign('HMAC', cryptoKey, dataCopy));
}

async function sha256HexBytes(data: Uint8Array): Promise<string> {
  const copy = new Uint8Array(data.byteLength);
  copy.set(data);
  return toHex(await globalThis.crypto.subtle.digest('SHA-256', copy));
}

function encodeRfc3986(str: string): string {
  return encodeURIComponent(str).replace(/[!'()*]/g, (c) => '%' + c.charCodeAt(0).toString(16).toUpperCase());
}

async function s3SignedRequest(
  config: CloudSyncBackupDto,
  method: string,
  objectKey: string,
  query: Record<string, string> = {},
  body?: Uint8Array,
  contentType?: string,
): Promise<Response> {
  const endpoint = new URL(normalizeBaseUrl(config.s3Endpoint));
  const usePathStyle = config.s3ForcePathStyle || endpoint.hostname.includes('localhost') || /^\d+\.\d+\.\d+\.\d+$/.test(endpoint.hostname);
  const host = usePathStyle ? endpoint.host : `${config.s3Bucket}.${endpoint.host}`;
  const cleanKey = objectKey.replace(/^\/+/, '');
  const encodedKey = cleanKey.split('/').filter(Boolean).map(encodeRfc3986).join('/');
  const canonicalUri = usePathStyle
    ? `/${encodeRfc3986(config.s3Bucket)}${encodedKey ? '/' + encodedKey : ''}`
    : `/${encodedKey}`;

  const sortedQuery = Object.keys(query)
    .sort()
    .map((k) => `${encodeRfc3986(k)}=${encodeRfc3986(query[k])}`)
    .join('&');

  const now = new Date();
  const amzDate = now.toISOString().replace(/[:-]|\.\d{3}/g, '');
  const dateStamp = amzDate.slice(0, 8);
  const region = config.s3Region?.trim() || 'auto';
  const payloadHash = await sha256HexBytes(body ?? new Uint8Array(0));

  const canonicalHeaders = `host:${host}\nx-amz-content-sha256:${payloadHash}\nx-amz-date:${amzDate}\n`;
  const signedHeaders = 'host;x-amz-content-sha256;x-amz-date';
  const canonicalRequest = [method, canonicalUri, sortedQuery, canonicalHeaders, signedHeaders, payloadHash].join('\n');

  const credentialScope = `${dateStamp}/${region}/s3/aws4_request`;
  const stringToSign = ['AWS4-HMAC-SHA256', amzDate, credentialScope, await sha256HexBytes(strToU8(canonicalRequest))].join('\n');

  const kDate = await hmacSha256(`AWS4${config.s3AccessKeySecret}`, dateStamp);
  const kRegion = await hmacSha256(kDate, region);
  const kService = await hmacSha256(kRegion, 's3');
  const kSigning = await hmacSha256(kService, 'aws4_request');
  const signature = toHex(await hmacSha256(kSigning, stringToSign));

  const auth = `AWS4-HMAC-SHA256 Credential=${config.s3AccessKeyId}/${credentialScope}, SignedHeaders=${signedHeaders}, Signature=${signature}`;
  const fullUrl = `${endpoint.protocol}//${host}${canonicalUri}${sortedQuery ? '?' + sortedQuery : ''}`;

  const headers: Record<string, string> = {
    Authorization: auth,
    'x-amz-date': amzDate,
    'x-amz-content-sha256': payloadHash,
  };
  if (contentType) headers['Content-Type'] = contentType;

  return proxiedFetch(fullUrl, method, headers, body);
}
