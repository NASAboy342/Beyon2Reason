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
- **Sidebar**: three screens, **Evolution** (the simulation), **Design** (your own creatures) and **World rules**. The button at its bottom (or Ctrl/⌘+B, or right-click the sidebar) collapses it to an icon rail and back; the choice is remembered.
- **The world** (the Evolution screen): a living world. Organisms are dots joined by soft bonds: a core (genome), mouths, energy stores, brains, radar, touch sensors, motors, motion dots, armor, leaves and wood. Entropy sources (the glowing amber spots) give off photons; only leaves catch them, so plants live near light. Light also pushes leaves (only leaves) away from a source, so plants cannot stay crowded on top of one. Animals chase what their radar sees (it only reaches 10 dot radii), eat what they touch, and copy themselves when full; each copy may mutate its body, its brain or its life settings, and a big enough change is a new *kind* (the coloured ring). Pick a tool in the bar (or a key) and click the world: **Inspect** (V) an organism, place (E) or remove (X) an entropy source, drop a **Plant** (P), **Grazer** (G), **Hunter** (H), **Food** (F) or cause a **Disaster** (D). **Creature** (C): drops a creature you designed; pick it in the list that appears next to the tools. **Effects** (button, key **Q**): Off, Low or Full; the world animates and reacts: births, deaths, hits and growth burst into particles, thrusters leave wakes, toasts announce a new or extinct kind and die-offs, and the camera eases, glides and shakes. Hover an organism for a card of what it is made of; **Follow** (button or **T**) keeps the inspected organism in the middle; **Map** (button or **M**) is a minimap you can press or drag to move the view; **Shift + drag** with Food or Disaster paints along the stroke. Turn the effects down if your graphics are slow. **Dot grid** (button in the bar, key **B**, or the right-click menu; remembered): draws the cells the physics sorts dots into, tints the busy ones and prints how many dots each holds (the numbers appear once you zoom in). Space pauses, Enter uses the tool at the centre, R starts a new world, 0 fits the view, 1×–8× changes the speed. The right panel shows the population curves, which abilities exist, the biggest kinds and the organism you inspect. **Saved worlds** (button in the bar, key **W**, opens a pop-up): type a name and *Save* to keep the whole world (every organism, genome and photon); *Continue* brings a save back in place of the running world; the trash button asks twice. Saves are JSON files in `~/Library/Application Support/Beyon2Reason/evolution-saves` (Windows: `%APPDATA%\Beyon2Reason`), or in the folder named by `BEYON2REASON_DATA_DIR`. Designed creatures are in the `evolution-creatures` folder beside them. The rules live in `Beyon2Reason/GameData/evolutionRules.json`.
- **Design** (sidebar): build your own creature, save it, then drop it into the world with the **Creature** tool. Left: your saved creatures (open, duplicate, delete) and *New creature* or a copy of the plant, grazer or hunter to start from. Middle: **Body** (drag a dot-type bar onto a highlighted place, or click a bar and then a dot, or press Enter on a focused bar; *Mirror placement* adds the twin on the other side; select a dot to change its type or angle, duplicate, mirror or delete it; scroll to zoom, drag the background to pan), **Brain** (drag from a port to another to wire what it senses to what it does, click a wire to set its weight; the presets *Chase food*, *Chase other kinds*, *Flee other kinds* and *Wander forward* wire the usual behaviours; it needs a brain dot to work) and **Life** (when and how it copies itself). Right: what it costs and what looks wrong. Name it and press **Save** (Ctrl/⌘+S; the same name replaces, another name makes a new one); Undo/Redo with Ctrl/⌘+Z. Everything also has a right-click menu. Creatures are JSON files in the `evolution-creatures` folder beside the saved worlds.
- **Save an organism as a design**: inspect a living organism, press **Save as design** (or right-click it, *Save organism #N as a design*), name it, and it joins your creature library and the **Creature** tool. Open it in the designer to change it.
- **My creatures** (button in the Evolution bar, key **L**, or the canvas menu): a pop-up listing every creature you saved (designed, or kept from a living organism). **Use** picks it in the Creature tool and switches to it, so the next click drops it; the pencil opens it in the designer; the trash button asks twice. Saved creatures stay between sessions.
- **Brain activity**: the inspector shows the organism's brain live: sensor inputs, hidden neurons and outputs light up (blue positive, red negative) and the wires carrying signal glow. It keeps its last values while the world is paused.
- **World rules** (sidebar): tune 18 rules of the running world (light, life and death, hunting, movement) with sliders or numbers, or apply a preset (Lush garden, Harsh desert, Hunters' paradise, Slow-motion life). Changes apply at once and are remembered in `evolution-rule-overrides.json` in the app's data folder; the shipped `GameData/evolutionRules.json` is never written. Each rule has a reset button; **Reset all** asks twice.
- **Sound** (off by default): the **Sound** button, key **S** or the canvas menu turns on synthesized sounds (births, deaths, hits, tools). The choice is remembered.
- **Version and updates**: the running version (`v0.2.0`) is the button at the bottom of the sidebar (right-click menu: *About Beyon2Reason…*); it opens **About**: logo, version and **Check for updates**. The check asks GitHub (the repository set in the csproj as assembly metadata `GitHubRepository`) for the latest release only when you press the button; the answer is *up to date*, *update available* (with **Download**, the file for your system, and **Release notes**, both opened in your browser), *no release yet*, *GitHub unreachable* or *failed*, and it is remembered until you quit. There is no automatic update or install.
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
Packaging (copying `dist/` into `Beyon2Reason/wwwroot`, `dotnet publish`, the .app/.dmg and the Windows installer) is done by `scripts/` — see Deploy.

## Deploy
<!-- deploy reads this section. Filled in by setup-deploy. -->
Desktop app, Photino. Packaging = `scripts/package-macos.sh` (.app + .dmg, ad-hoc signed) and `scripts/package-windows.ps1` + `scripts/windows-installer.iss` (Inno Setup installer); CI = `.github/workflows/release.yml`. Output goes to `Deployed/` (git-ignored). Bundle id `net.ppiinn.beyon2reason`. The GitHub-facing README is `README.md` (images in `.github/assets/`), the licence is `LICENSE` (MIT).

1. **Preflight**: `git status` clean; `dotnet test` and `cd Beyon2Reason/UserInterface && npm run test:unit` pass; `npm run build` passes (type-check + Vite).
2. **Refresh the public face** (every release whose UI changed): re-shoot the landing page and README screenshots (see *Landing page* → re-shoot, on an empty throwaway data folder), look at every image, update the feature copy, run the landing check, commit.
3. **Version**: the single source is `<Version>` in `Beyon2Reason/Beyon2Reason.csproj` (the scripts and the app read it). Confirm the bump with the user (patch = fix, minor = feature), edit it, commit `Bump version to X.Y.Z`.
4. **Local package check (macOS, optional but recommended)**: `scripts/package-macos.sh osx-arm64`, then launch the built app on throwaway data and look at it: `BEYON2REASON_DATA_DIR=$(mktemp -d) Deployed/MacOs/Beyon2Reason.app/Contents/MacOS/Beyon2Reason`; find its port with `lsof -nP -a -p <pid> -iTCP -sTCP:LISTEN` (it serves on 8000 when free); check `/index.html`, `/api/health`, `/api/app/version` (must show the new version), save a world (`POST /api/evo/saves`), and that `Contents/MacOS` holds `AppIcon/`, `GameData/` and `wwwroot/` next to the executable. Stop it by its exact PID.
5. **Tag** (the user does this): `git tag vX.Y.Z && git push origin main vX.Y.Z`. Never tag or push on their behalf.
6. **CI**: pushing the tag runs *Release*: macOS and Windows build in parallel, then a `release` job creates the GitHub Release with generated notes and attaches `Beyon2Reason-X.Y.Z-osx-arm64.dmg` and `Beyon2Reason-X.Y.Z-win-x64-setup.exe`. Watch it with `gh run watch` (needs the user's say-so for `gh`). To test the build without releasing: *Actions → Release → Run workflow* (or `gh workflow run release.yml`); only a real tag push publishes.
7. **Verify**: the release page lists both files, the notes are sensible, the `README.md` badge shows the new version, and the Windows installer's file name has the same version.
8. **If the version in the README Download table names changed**, keep `README.md` in step (it uses `X.Y.Z` as a placeholder, so normally nothing to do).

**Known limitations**: builds are not code-signed or notarised: macOS shows "unidentified developer" (right-click → Open), Windows SmartScreen shows "More info → Run anyway". Apple Silicon only for macOS (`osx-arm64`); an Intel build needs `osx-x64` added to the workflow. The Windows installer can only be built on Windows (CI); it was not run locally.

## Landing page
`Landing/index.html` is one static file (no build step, works from `file://` and any static host) with `Landing/screenshots/` (six screens, light + dark, 1280x800) and `Landing/icon.png`. It uses the app's design tokens (light/dark follow the visitor's system or the toggle) and only claims what is built. The download buttons start on the releases page and the page's script upgrades them to the real files of the latest release (`CONFIG.repo` and the asset name patterns at the bottom of the file: `.dmg`, `-setup.exe`).
- **Preview**: `open Landing/index.html`. Verify with `node <Foundation>/.claude/skills/create-landing-page/templates/check-landing.mjs Landing/index.html <scratch folder> Beyon2Reason/UserInterface/node_modules/playwright/index.mjs`.
- **Re-shoot the screenshots** (after a noticeable UI change or a logo change; the same run refreshes the README's `.github/assets/screenshot-*.png`): start the backend on an **empty throwaway data folder** (`BEYON2REASON_DATA_DIR=$(mktemp -d) dotnet run` in `Beyon2Reason/`) and Vite, then `cd Beyon2Reason/UserInterface && LANDING=1 npx playwright test e2e/landing-screenshots.spec.ts --project=chromium`. The spec seeds invented creatures and saved worlds through the API and refuses to run on a data folder that is not empty. LOOK at every image afterwards.
- **Not published**: hosting it (for example GitHub Pages from the `Landing/` folder) is the owner's step.

## Versioning
Single source of truth: `<Version>` in `Beyon2Reason/Beyon2Reason.csproj`.

## Notes
- `npm install` fails with npm 11.5 (`Cannot read properties of null (reading 'edgesOut')`) on the freshly scaffolded dependency set; `legacy-peer-deps=true` in `UserInterface/.npmrc` is the workaround.
- **One logo everywhere**: the master is `Beyon2Reason/AppIcon/icon.svg` (a small organism in the app's own dot colours). Everything else is derived from it by `node scripts/make-icons.mjs` (run from the repo root; macOS + ImageMagick): `app.ico`, `app.icns`, `icon-512.png`, the in-app `UserInterface/public/app-icon.svg` (sidebar brand via `brand-image`, browser favicon) and `favicon.ico`, `.github/assets/icon.png`, and the landing page's `icon.svg|png` and inline logo. Never edit those by hand; after a logo change run the script and re-shoot the screenshots (they show the sidebar logo). `<ApplicationIcon>` and `SetIconFile` use it; the window icon is only set when the file exists.
