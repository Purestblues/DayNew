/**
 * Hybrid Logical Clock (HLC):
 * Format: "{12-hex-lowercase-ms}-{4-hex-lowercase-counter}-{deviceId}"
 * Strictly aligned with Windows HlcClock.cs and Android HlcClock.kt.
 */
export interface ParsedHlc {
  phys: number;
  counter: number;
}

export const DEFAULT_DEVICE_ID = 'ios-local';
export const MAX_COUNTER = 0xffff;

export class HlcClock {
  private lastPhys = 0;
  private counter = 0;
  private readonly defaultDeviceId: string;
  private readonly nowMs: () => number;

  constructor(defaultDeviceId: string = DEFAULT_DEVICE_ID, nowMs: () => number = () => Date.now()) {
    this.defaultDeviceId = normalizeDeviceId(defaultDeviceId);
    this.nowMs = nowMs;
  }

  tick(deviceId?: string | null): string {
    const dev = normalizeDeviceId(deviceId ?? this.defaultDeviceId);
    const now = this.nowMs();
    if (now > this.lastPhys) {
      this.lastPhys = now;
      this.counter = 0;
    } else {
      this.counter++;
      if (this.counter > MAX_COUNTER) {
        this.lastPhys++;
        this.counter = 0;
      }
    }
    return HlcClock.format(this.lastPhys, this.counter, dev);
  }

  receive(remoteHlc: string | null | undefined, deviceId?: string | null): string {
    const dev = normalizeDeviceId(deviceId ?? this.defaultDeviceId);
    const now = this.nowMs();
    const parsed = HlcClock.tryParse(remoteHlc);

    if (!parsed) {
      if (now > this.lastPhys) {
        this.lastPhys = now;
        this.counter = 0;
      } else {
        this.counter++;
        if (this.counter > MAX_COUNTER) {
          this.lastPhys++;
          this.counter = 0;
        }
      }
      return HlcClock.format(this.lastPhys, this.counter, dev);
    }

    const { phys: rPhys, counter: rCnt } = parsed;
    const maxPhys = Math.max(now, this.lastPhys, rPhys);
    if (maxPhys === this.lastPhys && maxPhys === rPhys) {
      this.counter = Math.max(this.counter, rCnt) + 1;
    } else if (maxPhys === this.lastPhys) {
      this.counter++;
    } else if (maxPhys === rPhys) {
      this.lastPhys = maxPhys;
      this.counter = rCnt + 1;
    } else {
      this.lastPhys = now;
      this.counter = 0;
    }

    if (this.counter > MAX_COUNTER) {
      this.lastPhys++;
      this.counter = 0;
    }

    return HlcClock.format(this.lastPhys, this.counter, dev);
  }

  observe(hlc: string | null | undefined): void {
    const parsed = HlcClock.tryParse(hlc);
    if (!parsed) return;
    if (parsed.phys > this.lastPhys) {
      this.lastPhys = parsed.phys;
      this.counter = parsed.counter;
    } else if (parsed.phys === this.lastPhys && parsed.counter > this.counter) {
      this.counter = parsed.counter;
    }
  }

  static compare(a: string | null | undefined, b: string | null | undefined): number {
    const ae = !a;
    const be = !b;
    if (ae && be) return 0;
    if (ae) return -1;
    if (be) return 1;
    if (a === b) return 0;
    return a! < b! ? -1 : 1;
  }

  static max(a: string | null | undefined, b: string | null | undefined): string {
    return HlcClock.compare(a, b) >= 0 ? (a ?? '') : (b ?? '');
  }

  static format(phys: number, counter: number, deviceId: string): string {
    const pHex = Math.max(0, Math.floor(phys)).toString(16).padStart(12, '0');
    const cHex = Math.max(0, Math.floor(counter)).toString(16).padStart(4, '0');
    return `${pHex}-${cHex}-${deviceId}`;
  }

  static tryParse(hlc: string | null | undefined): ParsedHlc | null {
    if (!hlc || !hlc.trim()) return null;
    const firstDash = hlc.indexOf('-');
    if (firstDash <= 0) return null;
    const secondDash = hlc.indexOf('-', firstDash + 1);
    if (secondDash <= firstDash + 1) return null;

    const physPart = hlc.slice(0, firstDash);
    const cntPart = hlc.slice(firstDash + 1, secondDash);
    if (!/^[0-9a-fA-F]+$/.test(physPart) || !/^[0-9a-fA-F]+$/.test(cntPart)) return null;
    const phys = parseInt(physPart, 16);
    const cnt = parseInt(cntPart, 16);
    if (!Number.isFinite(phys) || !Number.isFinite(cnt)) return null;
    return { phys, counter: Math.max(0, cnt) };
  }
}

function normalizeDeviceId(deviceId: string | null | undefined): string {
  const raw = (deviceId ?? '').trim();
  return raw.length === 0 ? DEFAULT_DEVICE_ID : raw;
}

export function stampFields(hlc: string, fields: readonly string[]): Record<string, string> {
  const map: Record<string, string> = {};
  for (const f of fields) map[f] = hlc;
  return map;
}

export function generateId(prefix: string): string {
  const rand =
    typeof globalThis.crypto !== 'undefined' && typeof globalThis.crypto.randomUUID === 'function'
      ? globalThis.crypto.randomUUID().replace(/-/g, '').slice(0, 10)
      : Math.random().toString(36).slice(2, 12);
  return `${prefix}_${rand}`;
}
