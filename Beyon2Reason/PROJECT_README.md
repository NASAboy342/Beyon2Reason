# Beyon2Reason — backend (Photino host + minimal API)

.NET 8, Photino.NET (window) + Photino.NET.Server (static file server + Kestrel), Newtonsoft.Json, Microsoft DI.

## Structure
```
Program.cs        composition root: static server, DI container (separate from the sealed host), window
Api/              one static class per feature: Map<Feature>Endpoints(this WebApplication webApplication, I<Feature>Service service)
Models/           DTOs / records
Services/         I<Feature>Service + implementation
Repositories/     persistence only (none yet; ask JSON file vs SQLite when first needed)
Enum/             enums (namespace Beyon2Reason.Enums): SimulationFlags, UnitKind, IdleBehavior, OrderKind
GameData/         game data files (JSON, copied next to the program): unitDefinitions.json, gameRules.json
Helper/           JsonHelper (Newtonsoft), EndpointHelpers.Try, PortFinder, SnapshotLayout (wire format constants), SimulationRandom (stateless hash random numbers), GameDataPaths, UnitDefinitionValidator, GameRulesValidator
Resources/wwwroot embedded built UI (release)
UserInterface/    Vue app, see its PROJECT_README.md
```

## Simulation (Services/Simulation*.cs, Api/SimulationEndpoints.cs)
- `SimulationWorld` — the simulation, no threads and no ASP.NET types, so it is benchmarked and tested alone. Struct-of-arrays (`float[]` position, velocity and separation velocity for X and Y, `byte[]` team), `SpatialGrid` (16-unit cells, counting sort rebuilt each tick), separation + wander workload, `Parallel.For` over 1024-unit chunks, deterministic (`StateHash()` equal for the same seed whatever the parallelism).
- **Orders and unit types (M1, `SimulationWorld.Orders.cs`)**: every unit has a unit type index (from `IUnitDefinitionCatalog`, speed per type), an order (only `Move` for now) and a settled flag. `IssueMoveOrder` builds one `FlowField` per destination cell (Dijkstra over the 32-unit `NavigationGrid`, 8 directions, no corner cutting, max 64 fields, the least recently used is dropped when full) that the whole group shares; each tick a walking unit reads one byte and walks that way at its type's speed. A unit settles when within 6 units of its destination, or when it touches a settled unit of its own group inside the settle zone (a disc around the destination sized from the group: about 220 square units per unit), so a group fills in from the inside out and does not pile up. `AddObstacle` blocks navigation cells (units slide along them, fields are rebuilt). `IdleBehavior.Wander` (default, UI demo and benchmark) keeps the old random walk for units without an order, `Stand` is the game mode. Orders change the world only between ticks; during a tick every unit writes only its own entries (still deterministic at any thread count).
- `SimulationService` (`ISimulationService`) — owns the tick thread: fixed 30 Hz, drift-free deadlines (start + k·period), sleeps when no client is subscribed, never tries to catch up after an overrun. Client commands are queued and applied at the start of a tick (the world is only touched by the tick thread). After each tick the world is encoded into a ring of 4 `SnapshotSlot` buffers; a sender borrows the newest with a `SnapshotLease`, the writer only reuses a slot that is not latest and has no leases (if none is free the snapshot is skipped, a slow client never slows the sim and never sees a torn buffer).
- `/sim` (WebSocket, binary out / JSON text in) and `GET /api/sim/info` — see the contract below.

### Wire contract (snapshot version 1, little-endian)
Header 32 bytes: `u32 magic 0x50414E53 ("SNAP")`, `u32 tick`, `u32 count`, `u32 lastTickMicros` (duration of the previous tick: step + encode), `f32 worldW`, `f32 worldH`, `u32 tickRateHz`, `u32 flags` (bit 0 = paused). Then `count × 12` bytes: `f32 x`, `f32 y`, `u32 meta` (team in bits 0..7, unit type index = position in `unitDefinitions.json` in bits 8..23; the UI only reads the team). The unit block starts at offset 32, so a browser can view it as `Float32Array`/`Uint32Array` without copying.
Client → server, JSON text: `{"type":"setCount","count":N}` (0..MaxUnits, otherwise an error frame), `{"type":"pause"}`, `{"type":"resume"}`, `{"type":"reset"}`, `{"type":"move","unitIndices":[0,1,2],"destinationX":x,"destinationY":y}` (`unitIndices` left out = every unit; destination must be inside the world, indices non-negative, otherwise an error frame; indices that no longer exist are skipped). Errors come back as `{"type":"error","message":"…"}` text frames and the socket stays open. A plain HTTP request to `/sim` is a 400.

## Game data (M0 of GamePlan.md)
- `GameData/unitDefinitions.json` (array of `UnitDefinition`, 11 starter types) and `GameData/gameRules.json` (`GameRules`: map, team starts, metal spots, respawn, Dominance, fallback kit; no win/lose rule). Kinds are written as camelCase text (`combatUnit`). Numbers are balance placeholders inspired by Beyond All Reason, to be tuned by playing.
- `UnitDefinitionCatalog` (`IUnitDefinitionCatalog`) loads and validates once; every type has a stable numeric index (file order) for struct-of-arrays use. `GameRulesService` (`IGameRulesService`) does the same for the rules. Both throw `InvalidOperationException` with every problem listed; `Program.cs` loads them at start and exits with that message if a file is broken. Lookups of unknown ids or indexes throw `ArgumentException`.
- `GET /api/game/definitions` returns `{ unitDefinitions, gameRules }` (camelCase).

## Conventions
- **Names are written in full words, never abbreviated** (methods, variables, parameters, fields, classes, tests, loop counters): `unitIndex`, not `i`; `positionX`, not `x`; `exception`, not `ex`; `SimulationWorld`, not `SimWorld`. Readability and simplicity come first. Exceptions: names the language or framework gives us (`args` in top-level statements, `Math.Max`), and the URL routes and JSON field names the UI relies on (`/sim`, `/api/sim/info`, `tickRateHz`, `maxUnits`): the C# side keeps full words (`TicksPerSecond`, `MaximumUnitCount`) and maps to those JSON names with `[JsonProperty]`.
- DI always; endpoints never name a concrete type. JSON only through `Helper/JsonHelper`.
- Throw `ArgumentException` (→ 400) / `InvalidOperationException` (→ 409) for expected failures.
- Debug: API on port 8000 or a free fallback, written to `<temp>/beyon2reason-api-port`; UI at the Vite dev server (5173). Release: UI and API both served by `PhotinoServer` at its own base URL.

## Feature log
| Date | Feature | Notes |
|---|---|---|
| 2026-12-01 | Skeleton | `GET /api/health`, `GET /api/app/version` |
| 2026-12-01 | Simulation core + `/sim` stream | `SimulationWorld`, `SpatialGrid`, `SimulationService`, `SimulationEndpoints`. Defaults: 10 000 units, 4096×4096 world, 30 Hz, cap 1 000 000. **Stubs / later experiments:** quantized or delta snapshots, viewport culling, parallel grid build (serial counting sort today), reordering units by cell for cache locality. Benchmark: `dotnet test -c Release --filter "Category=Benchmark" --logger "console;verbosity=detailed"` |
| 2026-12-03 | M0 game data and rules | `Models/UnitDefinition.cs`, `Models/GameRules.cs`, `Services/UnitDefinitionCatalog.cs`, `Services/GameRulesService.cs`, validators in `Helper/`, `GameData/*.json`, `GET /api/game/definitions`. **Stubs / not modelled yet:** Commander D-Gun, wind that varies (fixed average 12), geothermal, T2 types, anti-air and nano-turret assist rules (the nano turret has build power and range only), leader-aggression and catch-up rules, balance numbers are placeholders. The simulation does not use these definitions yet (M1). |
| 2026-12-04 | M1 orders, unit types, flow-field movement | `Services/SimulationWorld.Orders.cs`, `Services/FlowField.cs`, `Services/NavigationGrid.cs`, `Enum/OrderKind.cs`, `Enum/IdleBehavior.cs`, `move` command on `/sim`, `ISimulationService.MoveUnits`. **Measured (Release, 11-core M3 Pro):** 10k units to one point: 0.9 ms/tick on 1 thread, 0.3 ms on all cores; 100k: 14 / 3.0 ms; 250k: 64 / 9.8 ms (the flow field itself costs 1-10 ms once per order); the old wander benchmark is unchanged. **Stubs / not yet:** per-unit order queue (shift-queue), orders other than move, per-type collision radius (separation radius is still one constant), turn rate and acceleration (units change heading instantly), settled units still run the neighbour search (could be skipped), `Reset` respawns every unit as a wanderer, obstacles can only be added from code (no map data yet), the UI has no way to give orders yet. |
