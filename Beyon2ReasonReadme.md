# Beyon2Reason

Desktop prototype (Photino + Vue) for pushing C# to simulate and stream thousands of units in real time.

## Prerequisites
- .NET 8 SDK
- Node.js 22+ (the Vue scaffold requires `^22.18 || >=24.12`)
- macOS or Windows

## Run locally
<!-- run-test reads this section. One block per process; `ready` is the URL to poll. -->

| Process | Directory | Command | Port | Ready check |
|---|---|---|---|---|
| frontend | `Beyon2Reason/UserInterface` | `npm run dev` | 5173 | `http://localhost:5173` |
| backend  | `Beyon2Reason` | `dotnet run` | 8000 (or a random free port, see below) | `http://localhost:<port>/api/health` |

First time: `npm install` in `Beyon2Reason/UserInterface` (a `.npmrc` there sets `legacy-peer-deps=true`, see Notes).
Logs: `$TMPDIR/beyon2reason-frontend.log`, `$TMPDIR/beyon2reason-backend.log`
`dotnet run` (Debug) opens the native window pointed at the Vite dev server.

The Debug backend binds 8000 (or `BEYON2REASON_PORT`) if free, else up to 5 random free ports, else exits with a message.
The chosen port is written to `<temp>/beyon2reason-api-port`; the Vite proxy reads it per request.

## Using the app
- **Sidebar**: the button at its bottom (or Ctrl/⌘+B, or right-click the sidebar) collapses it to an icon rail and back; the choice is remembered.
- **Game** (sidebar): a playable 2D war on a 4096×4096 map. You are the blue Commander at the left edge, the red Commander on the right is idle (an AI comes later). Gather metal (extractors on the amber diamonds) and energy (solar, wind), build a vehicle plant and an army. **Select**: drag a box (Shift adds) or click. **Orders**: with units selected press **M** and click the ground, or right-click the map and choose *Move here*. **Build**: select the Commander or a Construction Vehicle, click a structure in the panel (cost shown), click the map to place it (Esc cancels); several builders can help with *Assist construction* (right-click the building site). **Produce**: select a Vehicle Plant and queue units (×1, ×5). **View**: wheel zooms, W A S D / arrows / middle-drag pan, F fits, the minimap moves the view. The bar on top shows metal, energy (with income per second), **Dominance** (yours against the rival's; it rises with the metal spots you hold and what you destroy, and decays) and kills; when an order is refused a message says why. There is no winning and no game over: when a Commander dies it returns after 20 s (its team loses part of its stock and Dominance, the killer is paid a bounty), and a side with nothing left returns at a fallback position with a small kit. An **AI opponent** plays the right side: it builds an economy and a vehicle plant, makes an army and sends waves at your Commander. *Opponent: AI / Idle* switches it (new game); *New game* starts again. **Fog of war and radar**: you only see what your units see; the rest of the map is a dark veil (darker where you have never been) and enemies you have not spotted are not shown at all. A **radar tower** detects far beyond sight and shows enemies as small anonymous dots. *Fog: On/Off* in the header (or the right-click menu) starts a new game with or without it. **Second tier**: a Construction Vehicle can build the *Advanced Vehicle Plant*, which makes *Advanced Construction Vehicles* (advanced metal extractors give four times the metal, fusion reactors +750 energy, radar towers) and *Heavy Tanks*; a **Nano Turret** next to a building site helps build it by itself. **Stress test**: the flame buttons (1k … 50k) put that many units on each side and send them at each other; the overlay on the map shows the server tick time, the share of the 33 ms budget, snapshots per second, data rate and render fps, so you can see how far your machine gets (the server alone does 200 000 units fighting in about 5 ms per tick, see below).
- **Game controls (new):** every unit type has its own painted look and animation, shots and explosions are visible, and a selected **factory** shows what it is building (progress, time left, queue). To move a group in a **formation**, select it and **drag with the right mouse button** (or press M and drag with the left): a line or curve spreads the units along it, a closed loop fills its inside, and a plain click is still one destination. The units walk there and arrange themselves. The right-click menu also has *Line formation here* / *Circle formation here*. Escape while drawing cancels.
- **Evolution** (sidebar): a living world. Organisms are dots joined by soft bonds: a core (genome), mouths, energy stores, brains, radar, touch sensors, motors, motion dots, armor, leaves and wood. Entropy sources (the glowing amber spots) give off photons; only leaves catch them, so plants live near light. Light also pushes leaves (only leaves) away from a source, so plants cannot stay crowded on top of one. Animals chase what their radar sees (it only reaches 10 dot radii), eat what they touch, and copy themselves when full; each copy may mutate its body, its brain or its life settings, and a big enough change is a new *kind* (the coloured ring). Pick a tool in the bar (or a key) and click the world: **Inspect** (V) an organism, place (E) or remove (X) an entropy source, drop a **Plant** (P), **Grazer** (G), **Hunter** (H), **Food** (F) or cause a **Disaster** (D). Space pauses, Enter uses the tool at the centre, R starts a new world, 0 fits the view, 1×–8× changes the speed. The right panel shows the population curves, which abilities exist, the biggest kinds and the organism you inspect. **Saved worlds** (right panel): type a name and *Save* to keep the whole world (every organism, genome and photon); *Continue* brings a save back in place of the running world; the trash button asks twice. Saves are JSON files in `~/Library/Application Support/Beyon2Reason/evolution-saves` (Windows: `%APPDATA%\Beyon2Reason`), or in the folder named by `BEYON2REASON_DATA_DIR`. The rules live in `Beyon2Reason/GameData/evolutionRules.json`.
- **Simulation** (sidebar): live view of the C# simulation. Choose how many units (1k–1M), Pause/Resume, Reset, Fit view. Drag to pan, scroll to zoom. With the canvas focused: Space or Enter pause/resume, R reset, F fit. Right-click the canvas for the same actions.
- The overlay shows the server tick time and how much of the 33 ms tick budget it uses (red above 100 %), snapshots per second, data rate and render fps.
- The simulation only runs while the Simulation or Game view is open (it sleeps when nobody is watching). Opening the Game starts a new game; opening the Simulation goes back to the wandering demo.

## Benchmark (no UI)
`dotnet test -c Release --filter "Category=Benchmark" --logger "console;verbosity=detailed"` prints the tick time for 10k … 1M units, on 1 thread and on all cores. Use Release: Debug numbers are 3–4× worse. `GameScaleTickBreakdown` shows where a tick goes for two mixed armies fighting with everything on.

Measured on an 11-core Apple M3 Pro (Release, median or average tick; the budget at 30 Hz is 33.3 ms):

| Load | 1 thread | 11 cores |
|---|---|---|
| Game fight (economy, combat, endless loop), 20 000 units | 0.6 ms | 0.6 ms |
| … 50 000 units | 1.7 ms | 0.8 ms |
| … 100 000 units | 6.2 ms | 2.0 ms |
| … 200 000 units | 25.8 ms | 5.2 ms |
| Wandering stress test, 100 000 units | 11.5 ms | 2.5 ms |
| … 500 000 units | 156 ms | 24 ms |
| … 1 000 000 units | 534 ms | 73 ms |

A snapshot of 200 000 units is 2.3 MB (69 MB/s at 30 Hz); a plain WebSocket client keeps getting 30 snapshots per second with 40 000 units fighting (`StreamRateTests`). What the *browser* adds (drawing) depends on your GPU: use the overlay in the Game view. Headless Chromium in the tests draws in software and is much slower than a real window.

> Run the e2e tests with `BEYON2REASON_DATA_DIR` pointing at a temp folder (the evolution tests save and delete worlds).

## Stop locally
Use the `stop-test` skill. Ports: 5173, 8000 (or the one in `<temp>/beyon2reason-api-port`). Process match: `bin/Debug/net8.0/Beyon2Reason`.

## Tests
- Backend: `dotnet test` (NUnit + NSubstitute, project `Beyon2Reason.Test`)
- Frontend unit: `npm run test:unit` (in `Beyon2Reason/UserInterface`)
- Frontend e2e: `npx playwright test` (app must be running; `npx playwright install chromium webkit` once). They run one at a time (`workers: 1`) because they share one real simulation. Headless Chromium draws WebGL in software (SwiftShader), so the render fps it shows says nothing about a real GPU.

## Build
```
cd Beyon2Reason/UserInterface && npm run build        # dist/
```
Packaging (copy `dist/` into `Beyon2Reason/Resources/wwwroot` and `Beyon2Reason/wwwroot`, `dotnet publish -c Release`) is added by `setup-deploy`.

## Deploy
<!-- deploy reads this section. Filled in by setup-deploy. -->
TBD — run `setup-deploy`.

## Versioning
Single source of truth: `<Version>` in `Beyon2Reason/Beyon2Reason.csproj`.

## Notes
- `npm install` fails with npm 11.5 (`Cannot read properties of null (reading 'edgesOut')`) on the freshly scaffolded dependency set; `legacy-peer-deps=true` in `UserInterface/.npmrc` is the workaround.
- No app icon yet (`Beyon2Reason/AppIcon/` is empty): add `app.ico` (Windows) and `app.icns` (macOS), then set `<ApplicationIcon>` and `SetIconFile`.
