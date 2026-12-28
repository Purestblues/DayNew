import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';
import type { IncomingMessage, ServerResponse } from 'node:http';

const PROXY_ROUTE = '/api/cloud-proxy';
const FORWARD_REQ_HEADERS = [
  'authorization',
  'content-type',
  'content-encoding',
  'depth',
  'destination',
  'if-match',
  'if-none-match',
  'overwrite',
  'x-amz-date',
  'x-amz-content-sha256',
  'x-amz-security-token',
  'accept',
];
const FORWARD_RES_HEADERS = [
  'content-type',
  'content-encoding',
  'etag',
  'last-modified',
  'dav',
  'allow',
  'x-amz-request-id',
];

function cloudProxyPlugin(): Plugin {
  const middleware = async (req: IncomingMessage, res: ServerResponse, next: () => void) => {
    if (!req.url || !req.url.startsWith(PROXY_ROUTE)) {
      next();
      return;
    }

    if (req.method === 'OPTIONS') {
      res.statusCode = 204;
      res.setHeader('Access-Control-Allow-Origin', '*');
      res.setHeader('Access-Control-Allow-Methods', 'GET,PUT,POST,DELETE,HEAD,MKCOL,MOVE,PROPFIND,OPTIONS');
      res.setHeader('Access-Control-Allow-Headers', '*');
      res.end();
      return;
    }

    const rawTarget = req.headers['x-target-url'];
    const targetUrlStr = Array.isArray(rawTarget) ? rawTarget[0] : rawTarget;
    if (!targetUrlStr) {
      res.statusCode = 400;
      res.setHeader('Content-Type', 'application/json; charset=utf-8');
      res.end(JSON.stringify({ error: 'Missing x-target-url header' }));
      return;
    }

    let parsed: URL;
    try {
      parsed = new URL(targetUrlStr);
    } catch {
      res.statusCode = 400;
      res.setHeader('Content-Type', 'application/json; charset=utf-8');
      res.end(JSON.stringify({ error: 'Invalid target URL' }));
      return;
    }

    if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
      res.statusCode = 400;
      res.setHeader('Content-Type', 'application/json; charset=utf-8');
      res.end(JSON.stringify({ error: 'Only http and https URLs are allowed' }));
      return;
    }

    const targetMethod = (Array.isArray(req.headers['x-target-method'])
      ? req.headers['x-target-method'][0]
      : req.headers['x-target-method']) || req.method || 'GET';

    const chunks: Buffer[] = [];
    for await (const chunk of req) {
      chunks.push(Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk));
    }
    const body = chunks.length > 0 ? Buffer.concat(chunks) : undefined;

    const headers: Record<string, string> = {};
    for (const h of FORWARD_REQ_HEADERS) {
      const val = req.headers[h];
      if (val !== undefined) {
        headers[h] = Array.isArray(val) ? val.join(', ') : val;
      }
    }

    try {
      const upstream = await fetch(parsed.toString(), {
        method: targetMethod.toUpperCase(),
        headers,
        body: targetMethod.toUpperCase() === 'GET' || targetMethod.toUpperCase() === 'HEAD' ? undefined : body,
        redirect: 'manual',
      });

      res.statusCode = upstream.status;
      for (const h of FORWARD_RES_HEADERS) {
        const val = upstream.headers.get(h);
        if (val) res.setHeader(h, val);
      }
      const location = upstream.headers.get('location');
      if (location) res.setHeader('x-upstream-location', location);

      const ab = await upstream.arrayBuffer();
      res.end(Buffer.from(ab));
    } catch (err) {
      res.statusCode = 502;
      res.setHeader('Content-Type', 'application/json; charset=utf-8');
      res.end(JSON.stringify({ error: err instanceof Error ? err.message : 'Upstream proxy error' }));
    }
  };

  return {
    name: 'daynew-cloud-proxy',
    configureServer(server) {
      server.middlewares.use((req, res, next) => {
        void middleware(req, res, next);
      });
    },
    configurePreviewServer(server) {
      server.middlewares.use((req, res, next) => {
        void middleware(req, res, next);
      });
    },
  };
}

export default defineConfig({
  plugins: [react(), cloudProxyPlugin()],
  server: {
    host: '0.0.0.0',
    port: 5188,
    strictPort: true,
  },
  preview: {
    host: '0.0.0.0',
    port: 5188,
    strictPort: true,
  },
  build: {
    target: 'es2022',
    sourcemap: false,
  },
});
