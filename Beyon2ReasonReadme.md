# Beyon2Reason

Desktop app (Photino + Vue) that is one thing: an **evolution simulation**. A living world of soft-bonded dots (organisms) that eat, sense, think and copy themselves with mutation, simulated in C# and streamed to the window in real time. The name is the rule: nobody is told what to become. The window opens maximised.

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
- **Sidebar**: two screens, **Evolution** (the simulation) and **Design** (your own creatures). The button at its bottom (or Ctrl/⌘+B, or right-click the sidebar) collapses it to an icon rail and back; the choice is remembered.
- **The world** (the Evolution screen): a living world. Organisms are dots joined by soft bonds: a core (genome), mouths, energy stores, brains, radar, touch sensors, motors, motion dots, armor, leaves and wood. Entropy sources (the glowing amber spots) give off photons; only leaves catch them, so plants live near light. Light also pushes leaves (only leaves) away from a source, so plants cannot stay crowded on top of one. Animals chase what their radar sees (it only reaches 10 dot radii), eat what they touch, and copy themselves when full; each copy may mutate its body, its brain or its life settings, and a big enough change is a new *kind* (the coloured ring). Pick a tool in the bar (or a key) and click the world: **Inspect** (V) an organism, place (E) or remove (X) an entropy source, drop a **Plant** (P), **Grazer** (G), **Hunter** (H), **Food** (F) or cause a **Disaster** (D). **Creature** (C): drops a creature you designed; pick it in the list that appears next to the tools. **Effects** (button, key **Q**): Off, Low or Full; the world animates and reacts: births, deaths, hits and growth burst into particles, thrusters leave wakes, toasts announce a new or extinct kind and die-offs, and the camera eases, glides and shakes. Hover an organism for a card of what it is made of; **Follow** (button or **T**) keeps the inspected organism in the middle; **Map** (button or **M**) is a minimap you can press or drag to move the view; **Shift + drag** with Food or Disaster paints along the stroke. Turn the effects down if your graphics are slow. **Dot grid** (button in the bar, key **B**, or the right-click menu; remembered): draws the cells the physics sorts dots into, tints the busy ones and prints how many dots each holds (the numbers appear once you zoom in). Space pauses, Enter uses the tool at the centre, R starts a new world, 0 fits the view, 1×–8× changes the speed. The right panel shows the population curves, which abilities exist, the biggest kinds and the organism you inspect. **Saved worlds** (button in the bar, key **W**, opens a pop-up): type a name and *Save* to keep the whole world (every organism, genome and photon); *Continue* brings a save back in place of the running world; the trash button asks twice. Saves are JSON files in `~/Library/Application Support/Beyon2Reason/evolution-saves` (Windows: `%APPDATA%\Beyon2Reason`), or in the folder named by `BEYON2REASON_DATA_DIR`. Designed creatures are in the `evolution-creatures` folder beside them. The rules live in `Beyon2Reason/GameData/evolutionRules.json`.
- **Design** (sidebar): build your own creature, save it, then drop it into the world with the **Creature** tool. Left: your saved creatures (open, duplicate, delete) and *New creature* or a copy of the plant, grazer or hunter to start from. Middle: **Body** (drag a dot-type bar onto a highlighted place, or click a bar and then a dot, or press Enter on a focused bar; *Mirror placement* adds the twin on the other side; select a dot to change its type or angle, duplicate, mirror or delete it; scroll to zoom, drag the background to pan), **Brain** (drag from a port to another to wire what it senses to what it does, click a wire to set its weight; the presets *Chase food*, *Chase other kinds*, *Flee other kinds* and *Wander forward* wire the usual behaviours; it needs a brain dot to work) and **Life** (when and how it copies itself). Right: what it costs and what looks wrong. Name it and press **Save** (Ctrl/⌘+S; the same name replaces, another name makes a new one); Undo/Redo with Ctrl/⌘+Z. Everything also has a right-click menu. Creatures are JSON files in the `evolution-creatures` folder beside the saved worlds.
- The overlay shows the server tick time, dot and photon counts and the tick number. The world only runs while the window is open and sleeps when nobody is watching.

## Benchmark (no UI)
`dotnet test -c Release --filter "Category=Benchmark" --logger "console;verbosity=detailed"` runs the explicit evolution benchmarks (`EvolutionParallelTests`, `EvolutionScenarioExplorer`). Use Release: Debug is 3–4× slower. `BEYON2REASON_THREADS` limits how many threads the tick may use (1 = none, unset = every core).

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
