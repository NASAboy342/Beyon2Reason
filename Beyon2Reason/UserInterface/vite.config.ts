import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath, URL } from 'node:url'

import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'

// The dev backend may fall back to a random free port: it writes the port to this file.
const apiPortFile = path.join(os.tmpdir(), 'beyon2reason-api-port')
function apiTarget() {
  try {
    const p = Number(fs.readFileSync(apiPortFile, 'utf8').trim())
    if (Number.isInteger(p) && p >= 1024 && p <= 65535) return `http://localhost:${p}`
  } catch {
    /* backend not running */
  }
  return 'http://localhost:8000'
}


// Resolve the proxy target per request, so restarting the backend on another port needs no Vite restart.
// Call the original WITHOUT the callback argument when there is none: http-proxy reads arguments by position.
// web(req, res, opts, cb?)  ·  ws(req, socket, head, opts?, cb?) is called by Vite as ws(req, socket, head).
function resolveTargetPerRequest(proxy: { web: unknown; ws: unknown }) {
  const web = (proxy.web as (...a: unknown[]) => void).bind(proxy)
  const ws = (proxy.ws as (...a: unknown[]) => void).bind(proxy)
  Object.assign(proxy, {
    web: (req: unknown, res: unknown, o: object, cb?: unknown) => {
      const t = { ...o, target: apiTarget() }
      return cb ? web(req, res, t, cb) : web(req, res, t)
    },
    ws: (req: unknown, socket: unknown, head: unknown, cb?: unknown) => {
      const t = { target: apiTarget() }
      return cb ? ws(req, socket, head, t, cb) : ws(req, socket, head, t)
    },
  })
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [vue(), tailwindcss()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: 'http://localhost:8000', configure: resolveTargetPerRequest },
      // The simulation WebSocket: same dynamic target, resolved for every upgrade.
      '/sim': { target: 'http://localhost:8000', ws: true, configure: resolveTargetPerRequest },
      // The evolution world's WebSocket.
      '/evo': { target: 'http://localhost:8000', ws: true, configure: resolveTargetPerRequest },
    },
  },
  build: {
    // Release: the built UI is embedded in the .NET project (Resources/wwwroot) and copied to wwwroot.
    outDir: 'dist',
  },
})
