<div align="center">
  <img src=".github/assets/icon.png" alt="Beyon2Reason icon" width="96" />

  <h1>Beyon2Reason</h1>

  <p><b>An evolution simulation where nobody is told what to become.</b></p>
  <p>A living world of soft-bonded dots that eat, sense, think and copy themselves with mutation — and you can design your own creature and drop it in.</p>

  <p>
    <a href="https://github.com/NASAboy342/Beyon2Reason/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/NASAboy342/Beyon2Reason"></a>
    <img alt="Platforms" src="https://img.shields.io/badge/platform-macOS%20%7C%20Windows-blue">
    <a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-green"></a>
  </p>
</div>

<img src=".github/assets/screenshot-world.png" alt="Beyon2Reason: the living world" width="100%" />

## What is Beyon2Reason?

Beyon2Reason is a desktop toy-universe. Organisms are small trees of dots — a core that holds the genome, mouths, energy stores, brains, radar, touch sensors, motion dots, armor, leaves and wood — joined by soft bonds. They eat what they touch, steer by what their radar sees, grow back what they lose, and make mutated copies of themselves. Some changes are big enough to count as a new *kind*, and the population drifts, competes and surprises you. The name is the rule: nothing is scripted beyond the first three seeds (plant, grazer, hunter).

Everything runs on your own computer: the world is simulated by a .NET backend and drawn in real time in the window. No account, no cloud, no network needed (the app only contacts GitHub if you press *Check for updates* in its About window).

## Features

- **A living world** — light from entropy sources is the only energy: plants catch it with leaves, animals eat plants or each other. Light even pushes plants away from a source, and a fading dot gives off a few photons.
- **Design your own creature** — drag dot types onto a body, wire its brain (what it senses → what it does, with presets such as *Chase food* or *Flee*), tune how it breeds, save it, then drop it into the world with the **Creature** tool.
- **Gods' tools** — inspect an organism, place or remove light sources, drop plants, grazers, hunters, your own creatures or food, or cause a disaster. Hold **Shift** and drag to paint food or destruction.
- **Alive to look at** — smooth motion, animated dots (radar sweeps, chomping mouths, beating cores), glowing bonds, particles for births, deaths and hits, toasts for new and extinct kinds, a hover card, a minimap and a camera that can follow an organism. Turn the effects down if your graphics are slow.
- **Tune the world, keep what evolves** — change the world's rules live (sliders and presets), watch an organism's brain light up, save an evolved creature as your own design, and turn on optional synthesized sound.
- **Statistics** — population curves, which abilities exist, the biggest kinds, and a detailed look at the organism you inspect.
- **Saved worlds** — keep the whole world (every organism, genome and photon) and continue it later.
- **Made to be used from the keyboard** — every action also has a shortcut and a right-click menu; light and dark themes.

<img src=".github/assets/screenshot-design.png" alt="Beyon2Reason: the creature designer" width="100%" />

## Download

Grab the latest build for your OS from the [**Releases**](https://github.com/NASAboy342/Beyon2Reason/releases/latest) page:

| OS | File |
|---|---|
| macOS (Apple Silicon) | `Beyon2Reason-X.Y.Z-osx-arm64.dmg` |
| Windows (64-bit) | `Beyon2Reason-X.Y.Z-win-x64-setup.exe` |

> **Note:** builds aren't code-signed yet (no Apple Developer Program / Windows code-signing certificate). macOS will show an "unidentified developer" warning on first launch — right-click the app and choose **Open** to bypass it. Windows will show a SmartScreen warning — click **More info → Run anyway**.

**Updates:** the version is shown at the bottom of the sidebar; *About → Check for updates* asks GitHub for the latest release and opens the download in your browser (there is no automatic update, and nothing is checked until you press the button).

Your saved worlds and designed creatures are plain JSON files in `~/Library/Application Support/Beyon2Reason` (Windows: `%APPDATA%\Beyon2Reason`).

<img src=".github/assets/screenshot-brain.png" alt="Beyon2Reason: wiring a creature's brain" width="100%" />

## Tech stack

Beyon2Reason is a [Photino.NET](https://www.tryphotino.io/) desktop app: a lightweight native window around a web UI, backed by a real ASP.NET Core minimal API — no Electron, no bundled Chromium. The simulation is deterministic per seed and uses every CPU core for its physics.

- **Backend:** .NET 8, ASP.NET Core Minimal APIs, Photino.NET / Photino.NET.Server, Newtonsoft.Json
- **Frontend:** Vue 3 (Composition API) + TypeScript, Vite, Pinia, Tailwind CSS v4, WebGL2 for the world
- **Tests:** NUnit + NSubstitute (backend), Vitest + Playwright (frontend)
- **CI/CD:** GitHub Actions builds and publishes both platforms automatically from a pushed version tag

## Development

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22+

### Running locally

```bash
# Frontend (terminal 1)
cd Beyon2Reason/UserInterface
npm install
npm run dev

# Backend + native window (terminal 2)
cd Beyon2Reason
dotnet run
```

In debug builds the app's native window loads the Vite dev server directly, so frontend changes hot-reload while you work.

### Testing

```bash
# Backend unit tests
dotnet test

# Frontend unit tests
cd Beyon2Reason/UserInterface && npm run test:unit

# UI tests (Playwright): start the app first (see above); give the backend a throwaway data folder
# with BEYON2REASON_DATA_DIR so the tests never touch your real saves
cd Beyon2Reason/UserInterface && npx playwright install chromium webkit && npx playwright test
```

### Project structure

```
Beyon2Reason/
├── Api/              # Minimal API endpoint groups (info, saves, creatures, the /evo WebSocket)
├── Services/         # The evolution world and its rules, saves, creature designer
├── Models/           # DTOs and persisted records
├── Repositories/     # JSON file persistence (saved worlds, designed creatures)
├── Enum/, Helper/    # Enums, shared helpers
├── GameData/         # evolutionRules.json: every number of the simulation
├── AppIcon/          # app.ico (Windows) and app.icns (macOS) + the source SVG
└── UserInterface/    # Vue 3 frontend (src/views, components, stores, services, helpers)
Beyon2Reason.Test/    # Backend tests
scripts/              # Packaging scripts (macOS .dmg, Windows installer)
.github/workflows/    # CI release pipeline
```

For detailed architecture notes and conventions, see `Beyon2Reason/PROJECT_README.md` (backend) and `Beyon2Reason/UserInterface/PROJECT_README.md` (frontend); the run, test and deploy steps are in `Beyon2ReasonReadme.md`.

## Releasing

Releases are fully automated: bump `<Version>` in `Beyon2Reason.csproj`, commit, tag `vX.Y.Z`, and push the tag — GitHub Actions builds the macOS `.dmg` and the Windows installer in parallel and publishes the GitHub Release with generated notes. To test the build without releasing, run the **Release** workflow manually (*Actions → Release → Run workflow*): it builds both platforms but publishes nothing.

Build locally: `scripts/package-macos.sh osx-arm64` (macOS; output in `Deployed/MacOs/`) or `pwsh scripts/package-windows.ps1` (Windows with Inno Setup; output in `Deployed/Windows/`).

## License

[MIT](LICENSE) — free to use, modify, and redistribute, including commercially.
