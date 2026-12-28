import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';

const outDir = path.resolve(import.meta.dirname, '..', 'public', 'icons');
fs.mkdirSync(outDir, { recursive: true });

// Pure JS CRC32 + PNG writer (zero external native dependencies)
const crcTable = new Uint32Array(256);
for (let n = 0; n < 256; n++) {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  crcTable[n] = c >>> 0;
}
function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i++) c = crcTable[(c ^ buf[i]) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}
function chunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length, 0);
  const t = Buffer.from(type, 'ascii');
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(Buffer.concat([t, data])), 0);
  return Buffer.concat([len, t, data, crc]);
}
function encodePng(width, height, rgba) {
  const stride = width * 4;
  const raw = Buffer.alloc((stride + 1) * height);
  for (let y = 0; y < height; y++) {
    raw[y * (stride + 1)] = 0;
    rgba.copy(raw, y * (stride + 1) + 1, y * stride, (y + 1) * stride);
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8; // bit depth
  ihdr[9] = 6; // RGBA
  const sig = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);
  const idat = zlib.deflateSync(raw, { level: 9 });
  return Buffer.concat([sig, chunk('IHDR', ihdr), chunk('IDAT', idat), chunk('IEND', Buffer.alloc(0))]);
}

function clamp(v, lo = 0, hi = 1) {
  return Math.max(lo, Math.min(hi, v));
}
function mix(a, b, t) {
  return a + (b - a) * t;
}
function smoothstep(edge0, edge1, x) {
  const t = clamp((x - edge0) / (edge1 - edge0));
  return t * t * (3 - 2 * t);
}
function sdRoundedBox(px, py, cx, cy, hw, hh, r) {
  const dx = Math.abs(px - cx) - hw + r;
  const dy = Math.abs(py - cy) - hh + r;
  return Math.min(Math.max(dx, dy), 0) + Math.hypot(Math.max(dx, 0), Math.max(dy, 0)) - r;
}

function renderIcon(size, roundedMask = false) {
  const rgba = Buffer.alloc(size * size * 4);
  const aa = 1.5 / size;

  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const u = (x + 0.5) / size;
      const v = (y + 0.5) / size;

      // Diagonal Nord Frost Aurora gradient (#345FE0 -> #527CE6 -> #7CA9F8)
      const g = clamp(u * 0.58 + v * 0.52);
      let r = mix(52, 124, g);
      let gr = mix(95, 169, g);
      let b = mix(224, 248, g);

      // Soft top-left specular glow
      const gd = Math.hypot(u - 0.28, v - 0.20) / 0.72;
      const glow = Math.pow(clamp(1 - gd), 2.1) * 0.34;
      r = mix(r, 255, glow);
      gr = mix(gr, 255, glow);
      b = mix(b, 255, glow);

      // Soft bottom-right aurora teal tint
      const td = Math.hypot(u - 0.85, v - 0.88) / 0.65;
      const teal = Math.pow(clamp(1 - td), 2.0) * 0.22;
      r = mix(r, 136, teal);
      gr = mix(gr, 192, teal);
      b = mix(b, 208, teal);

      // Subtle inner glass frame line
      const frameSd = Math.abs(sdRoundedBox(u, v, 0.5, 0.5, 0.455, 0.455, 0.18));
      const frameAlpha = (1 - smoothstep(0.0, 0.008, frameSd)) * 0.22;
      r = mix(r, 255, frameAlpha);
      gr = mix(gr, 255, frameAlpha);
      b = mix(b, 255, frameAlpha);

      // Rising sun disk (Nord "DayNew" mark)
      const sunSd = Math.hypot(u - 0.5, v - 0.46) - 0.172;
      if (v <= 0.595) {
        const sunA = 1 - smoothstep(-aa, aa, sunSd);
        const sunGrad = clamp((v - 0.28) / 0.31);
        const sr = mix(255, 224, sunGrad);
        const sg = mix(255, 236, sunGrad);
        const sb = 255;
        r = mix(r, sr, sunA * 0.98);
        gr = mix(gr, sg, sunA * 0.98);
        b = mix(b, sb, sunA * 0.98);
      }

      // Soft halo around sun
      const halo = Math.exp(-Math.max(0, sunSd) * 14) * 0.18;
      if (v <= 0.62) {
        r = mix(r, 255, halo);
        gr = mix(gr, 255, halo);
        b = mix(b, 255, halo);
      }

      // Three crisp horizon / timeline bars
      const bars = [
        { cy: 0.595, hw: 0.295, hh: 0.022, a: 0.97 },
        { cy: 0.682, hw: 0.215, hh: 0.018, a: 0.72 },
        { cy: 0.762, hw: 0.125, hh: 0.015, a: 0.46 },
      ];
      for (const bar of bars) {
        const bsd = sdRoundedBox(u, v, 0.5, bar.cy, bar.hw, bar.hh, bar.hh);
        const ba = (1 - smoothstep(-aa, aa, bsd)) * bar.a;
        r = mix(r, 255, ba);
        gr = mix(gr, 255, ba);
        b = mix(b, 255, ba);
      }

      // Crisp morning sparkles
      const sp1 = Math.hypot(u - 0.685, v - 0.285) - 0.026;
      const sp1A = (1 - smoothstep(-aa, aa, sp1)) * 0.92;
      r = mix(r, 255, sp1A);
      gr = mix(gr, 255, sp1A);
      b = mix(b, 255, sp1A);

      const sp2 = Math.hypot(u - 0.752, v - 0.352) - 0.014;
      const sp2A = (1 - smoothstep(-aa, aa, sp2)) * 0.62;
      r = mix(r, 255, sp2A);
      gr = mix(gr, 255, sp2A);
      b = mix(b, 255, sp2A);

      let alpha = 255;
      if (roundedMask) {
        const maskSd = sdRoundedBox(u, v, 0.5, 0.5, 0.5, 0.5, 0.22);
        alpha = Math.round((1 - smoothstep(-aa, aa, maskSd)) * 255);
      }

      const idx = (y * size + x) * 4;
      rgba[idx] = Math.round(clamp(r, 0, 255));
      rgba[idx + 1] = Math.round(clamp(gr, 0, 255));
      rgba[idx + 2] = Math.round(clamp(b, 0, 255));
      rgba[idx + 3] = alpha;
    }
  }
  return encodePng(size, size, rgba);
}

// iOS apple-touch-icon & App Store / Xcode icon MUST be opaque (no transparency; iOS applies its own squircle mask)
fs.writeFileSync(path.join(outDir, 'apple-touch-icon.png'), renderIcon(180, false));
fs.writeFileSync(path.join(outDir, 'icon-192.png'), renderIcon(192, false));
fs.writeFileSync(path.join(outDir, 'icon-512.png'), renderIcon(512, false));
fs.writeFileSync(path.join(outDir, 'icon-1024.png'), renderIcon(1024, false));
console.log('Generated Nord Frost icons (incl. 1024x1024) in', outDir);
