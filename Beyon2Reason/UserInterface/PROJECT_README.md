# Beyon2Reason — frontend

Vue 3 (`<script setup lang="ts">`), TypeScript, Vite, Pinia, vue-router (hash history), Tailwind CSS v4, Vitest, Playwright.
UI template: `minimal-ui-components.html` (tokens in `src/assets/main.css`, light + dark via `data-theme`).

## Structure
```
src/main.ts          bootstrap; installs Enter activation + context-menu policy (desktop standards)
src/App.vue          shell: sidebar, theme toggle
src/views/           one component per route
src/components/      icons/ (AppIcon + icon set), context-menu/ (ContextMenu, useContextMenu, policies), sim/ (SimCanvas: WebGL2 renderer of the demo), game/ (GameCanvas: WebGL2 units + Canvas2D overlay, ResourceBar, CommandPanel, MiniMap)
src/stores/          Pinia setup stores (app, theme, sim = connection + snapshots + economy, game = definitions, selection, placing, orders)
src/services/        httpClient.ts (the only fetch) + <feature>Api.ts mirroring Api/*Endpoints.cs; simSocket.ts (the only WebSocket, auto-reconnect)
src/helpers/         pure logic with tests: snapshot (binary parser, zero-copy views, meta word), interpolation, simStats, simFeed, camera, color, simUrl, presets; game: selection, buildMenu, economy, rejections, orders, minimap, unitIcons, gameTypes, webgl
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
| 2026-12-04 | Game view (`/#/game`) | Fully wired to the real backend (no mock): `GET /api/game/definitions` and the `/sim` WebSocket in game mode. The first live connection sends `startGame` (the Simulation view sends `stopGame`, a no-op without a game), so each visit is a new game. `GameCanvas`: units drawn in one instanced WebGL2 call (size per unit type, dead slots hidden, sites faded), a Canvas2D layer above it (selection rings, health bars of damaged/selected units, build progress, metal spots, selection box, placing ghost, order markers). **Controls:** left-drag box select (Shift adds), click picks; the panel's *Build* buttons enter placing mode (click places, Esc cancels); M then click, or the Move button, or the menu's *Move here*, orders a move; W A S D / arrows / middle-drag / Space-drag pan, wheel zooms, F fits; right-click opens the menu (Move here, Assist construction on a site, Build X here, Produce X, Pause, Fit view, Clear selection). Panels: resource bar (stock/storage, income, net energy, kills, and the **Dominance card**: yours against the rival's, a share bar, "You lead / Rival leads / Even" and the metal spots you hold; red when empty), selection + build + production panel in its own column beside the map, minimap (click/drag moves the camera), toast with a readable sentence per rejected order. The canvas exposes `data-*` readouts for the tests (unit count, camera, selection, placing). **Endless loop (M5):** a banner says when your Commander fell and when it returns (and a smaller one for the rival's); the header's *Opponent: AI / Idle* switch starts a new game with or without the AI opponent (`?ai=off` in the URL does the same on load, which the e2e tests use to keep unit counts predictable). **Stubs:** no attack orders (units shoot what is in range), no shift-queued builds, no control groups, the selection is index-based (a reused slot of the same type and team would stay selected), the view is not refitted when the window is resized. |
