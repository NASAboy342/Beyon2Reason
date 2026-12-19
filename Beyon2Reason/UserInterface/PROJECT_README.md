# Beyon2Reason — frontend

Vue 3 (`<script setup lang="ts">`), TypeScript, Vite, Pinia, vue-router (hash history), Tailwind CSS v4, Vitest, Playwright.
UI template: `minimal-ui-components.html` (tokens in `src/assets/main.css`, light + dark via `data-theme`).

## Structure
```
src/main.ts          bootstrap; installs Enter activation + context-menu policy (desktop standards)
src/App.vue          shell: collapsible sidebar (components/layout), theme toggle
src/views/           EvolutionView (the app's only screen, route `/`; every other path redirects to it)
src/components/      charts/ (LineChart), evolution/ (EvolutionCanvas, EvolutionStatsPanel, OrganismInspector, EvolutionSavesPanel), icons/ (AppIcon + icon set), context-menu/ (ContextMenu, useContextMenu, policies), layout/ (AppSidebar, useSidebarCollapse)
src/stores/          Pinia setup stores (theme, evolution = connection + frames + tools + saves)
src/services/        httpClient.ts (the only fetch) + evoApi.ts mirroring Api/*Endpoints.cs; evoSocket.ts (the only WebSocket, auto-reconnect)
src/helpers/         pure logic with tests: evolutionFrame (binary parser), evolutionStats, evolutionKinds, evolutionTools, dotGrid, camera, color, chart, simUrl (socket url + backoff), sidebarCollapse, webgl
e2e/                 Playwright: evolution view, icon audit, collapsible sidebar (chromium), native-fidelity smoke (webkit)
```

## Rules in force
- Every clickable has an `AppIcon`; icon-only tools carry `title` + `aria-label`. Audit: `e2e/icons.spec.ts`.
- Desktop: every quick action also in a right-click menu (`ContextMenu` + `useContextMenu`); every clickable is focusable and Enter activates it.
- No `fetch` outside `services/httpClient.ts`. Every interactive element has a `data-testid`.

## Feature log
| Date | Feature | Notes |
|---|---|---|
| 2026-12-12 | Collapsible sidebar (factory standard) | `components/layout/AppSidebar.vue` + `useSidebarCollapse.ts` + `helpers/sidebarCollapse.ts` (from `UI templates/components/collapsible-sidebar/`); App.vue builds its nav from a list. Toggle button, Ctrl/⌘+B, and the sidebar's right-click menu; collapsed = icon rail with `title`/`aria-label`; remembered in `localStorage` (`beyon2reason-sidebar-collapsed`). Test: `e2e/sidebar.spec.ts`. |
| 2026-12-11 | Evolution view (`/#/`, was `/#/evolution`) | Fully wired to the real backend (`GET /api/evo/info`, WebSocket `/evo`, `services/evoSocket.ts`, `stores/evolution.ts`). `EvolutionCanvas` (WebGL2): the frame's dot buffer is uploaded as is and drawn in one instanced call (type colour, species ring, facing notch, health shading, selection ring), bonds one LINES draw, photons POINTS, entropy sources a glow. Pan drag, zoom wheel; tools (Inspect, Entropy source, Remove source, Plant, Grazer, Hunter, Food, Disaster) apply on click; keys V E X P G H F D pick a tool, Space pause, Enter = tool at view centre, R new world, 0 fit, arrows/+/− move. Right-click menu with the same actions (keyboard: menu key). Side panel: population curves (`LineChart` copied from UI templates, with `!` fixes for `noUncheckedIndexedAccess`), ability bars, biggest kinds, organism inspector, dot legend. Speeds 1×–8×. **Saved worlds** panel (`EvolutionSavesPanel`, `evoApi.saves/save/load/remove`, store `saveWorld/loadSave/deleteSave`): name + Save, Continue, Delete (asks with a second press), a right-click menu on each row and *Save world* in the canvas menu; loading clears the curves and the inspector. **Not done:** frame interpolation (30 Hz frames drawn as they come), following a selected organism, genome/brain graph view. |
| 2026-12-19 | Renderer survives a lost graphics context | A long-running native window lost its WebGL context and stayed blank ("The graphics context was lost. Waiting for it to come back…") while the server was fine. `EvolutionCanvas` now waits 1.5 s for `webglcontextrestored`, then replaces the canvas element (`:key="canvasKey"`) to get a brand-new context (up to 5 tries, then a message to reload), and emits `recovered` so the view drops the banner. The per-frame GPU upload reuses buffer storage (`bufferSubData`, grow ×1.5) instead of `bufferData` 30×/s. The root cause of the loss itself is not proven. e2e forces a permanent loss and checks the rebuild. |
| 2026-12-18 | Dot grid toggle | Button "Dot grid" (`data-testid=grid-toggle`, `aria-pressed`), key **B** on the canvas, and a right-click menu item; remembered in `localStorage` (`beyon2reason-show-dot-grid`, `stores/evolution.ts` `showDotGrid`). `EvolutionCanvas` draws a decorative 2D layer (`dotgrid-overlay`, never takes the pointer) over the WebGL canvas: cell lines, a tint by occupancy and the dot count per cell once a cell is ≥ 30 px. Cell side from `info.gridCellSize`; counting in `helpers/dotGrid.ts` (same clamp as the backend), recomputed once per new frame. No dashboard in this app, so nothing to add there. |
| 2026-12-18 | Evolution only | Home, Simulation and Game views, their stores, services, helpers, components and tests were removed. Routes: `/` is the Evolution view, anything else redirects to it; the sidebar has the single item Evolution (still collapsible). The Vite proxy no longer forwards `/sim`. |
