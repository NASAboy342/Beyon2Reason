# Beyon2Reason — frontend

Vue 3 (`<script setup lang="ts">`), TypeScript, Vite, Pinia, vue-router (hash history), Tailwind CSS v4, Vitest, Playwright.
UI template: `minimal-ui-components.html` (tokens in `src/assets/main.css`, light + dark via `data-theme`).

## Structure
```
src/main.ts          bootstrap; installs Enter activation + context-menu policy (desktop standards)
src/App.vue          shell: sidebar, theme toggle
src/views/           one component per route
src/components/      icons/ (AppIcon + icon set), context-menu/ (ContextMenu, useContextMenu, policies), sim/ (SimCanvas: WebGL2 renderer)
src/stores/          Pinia setup stores (app, theme)
src/services/        httpClient.ts (the only fetch) + <feature>Api.ts mirroring Api/*Endpoints.cs; simSocket.ts (the only WebSocket, auto-reconnect)
src/helpers/         pure logic with tests: snapshot (binary parser, zero-copy views), interpolation, simStats, simFeed, camera, color, simUrl, presets
e2e/                 Playwright: icon audit (chromium), native-fidelity smoke (webkit)
```

## Rules in force
- Every clickable has an `AppIcon`; icon-only tools carry `title` + `aria-label`. Audit: `e2e/icons.spec.ts`.
- Desktop: every quick action also in a right-click menu (`ContextMenu` + `useContextMenu`); every clickable is focusable and Enter activates it.
- No `fetch` outside `services/httpClient.ts`. Every interactive element has a `data-testid`.

## Feature log
| Date | Feature | Notes |
|---|---|---|
| 2026-12-01 | Skeleton | Home view showing backend status + version from `/api/app/version` |
| 2026-12-01 | Simulation view (`/#/simulation`) | Fully wired to the real backend (no mock): `GET /api/sim/info` (refuses a snapshot version other than 1) and the binary WebSocket `/sim`. `SimCanvas` draws all units with ONE instanced WebGL2 draw call (plus one for the world floor): the last two snapshots are blended (alpha = time since arrival / server interval; a reset or a count change is drawn unblended) into a preallocated buffer, uploaded with one `bufferSubData`, no per-frame allocation. Pan = drag, zoom = wheel, team colours read from the theme tokens (light + dark). Stats overlay (units, server tick ms and % of the 33 ms budget, tick, snapshots/s, MB/s, render fps), status pill (connecting / live / paused / reconnecting / offline), count presets 1k…1M, Pause/Resume, Reset, Fit. Keys with the canvas focused: Space or Enter = pause/resume, R = reset, F = fit. Every action is also in the canvas right-click menu. Server error frames show as a dismissible banner; the socket reconnects (250 ms doubling to 5 s). Dev: Vite proxies `/sim` with `ws:true`, target resolved per upgrade from the port file. **Not done:** touch gestures; a responsive layout below ~900 px (the shell sidebar is fixed-width); WebGL context-loss recovery is wired but not exercised by a test. |
