# Beyon2Reason — game plan (2D, inspired by Beyond All Reason)

Status: M0 to M7 done. What is left is the "not built" lists of each milestone (reclaim, attack orders, AI levels, leader-aggression and catch-up help, upgrading extractors in place, air and naval layers, per-client fog). Written 2026-12-03. After M7: a look-and-feel pass (factory status, painted textures for everything, animation, visible shots and explosions, drawn formations) is done; see the two PROJECT_README feature logs.

## 0. Design pillar: war without reason

The name is the rule: **Beyon2Reason**. Nobody fights to win. Armies fight because fighting is the point, and each side wants to *feel* dominant, not to erase the other. Consequences for the design:

- **No game over, no win screen, no elimination.** A faction cannot be wiped out: if everything is lost, a Commander drops in again at a fallback start with a small kit.
- **Commander death is a humiliation, not an ending.** The Commander respawns after a delay. The killer gets a bounty (the Commander wreck's metal, about 1250 in BAR, plus Dominance score). The victim loses part of their stock and some of their standing.
- **Dominance is the only score.** It rises with territory held (metal spots), Commanders killed and enemy structures destroyed, and decays slowly so nobody can rest. It is a feeling on screen (a bar, a rank, a name for the current top dog), never a finish line.
- **The world keeps war alive.** The leader draws attention (more enemy aggression toward whoever dominates), and weak sides get small catch-up help, so the fight never settles into peace.
- **Short loops inside an endless game**: a base taken, a Commander killed, a tier reached, every few minutes.
- **Hard unit cap per player** (or old units fading) so an endless game never outgrows the machine. Raising that cap is the performance experiment.

## 1. What Beyond All Reason is (what we copy, what we drop)

Sources: beyondallreason.info (economy guides, unit pages, gameplay page), the Recoil engine docs and wiki mirror. The engine docs site was unreachable (404) during research, so engine facts marked *(known, unverified here)* come from general knowledge of the Spring/Recoil engine.

| Pillar | How BAR does it | Our 2D version |
|---|---|---|
| Economy | 3 resources: **Metal**, **Energy**, **Build power**. Income is continuous (per second), not harvested by workers. Metal extractors sit on fixed metal spots; energy from solar/wind/geothermal/fusion; energy converters make metal. Storage caps; overflow is lost or shared. | Same. Spending is continuous while building (rate = build power / build time). |
| Construction | Every builder/factory has *build power*. Items have metal cost, energy cost, build time. Many builders can **assist** one build. Nano turrets are static builders. | Same formula: progress per second = build power / build time; resources drain proportionally; stalls when income is short. |
| Commander | One per player, builds, fights, has a D-Gun, dies → game ends (or continues, rule is a setting). | Commander unit, builds basics, one weapon. Death means respawn + bounty, never game over (see section 0). |
| Tech tiers | T1 factories → T1 units; T1 constructors → T2 factories; T2 → T3 (gantry). | T1 and T2 first, T3 later. |
| Reclaim | Wrecks give 1/3–2/3 of metal cost; living units/buildings can be reclaimed slowly. | Wrecks as map objects, reclaimable with build power. |
| Combat | Projectiles with real travel, ballistic arcs, area damage, range, reload, terrain/line of sight, radar vs vision, jammers. | Projectiles with travel time and splash. Radar/fog of war in a later phase. |
| Scale | Thousands of units, lockstep deterministic simulation at 30 sim frames/s, only orders cross the network *(known, unverified here)*. | Same tick (30 Hz) and determinism we already have. Our twist: server-authoritative C# sim streaming snapshots to the browser. |

Real numbers collected from the BAR site (use as balance reference, scaled as needed):

| Item | Metal | Energy | Build time | Notes |
|---|---|---|---|---|
| Metal extractor T1 | 50 | 500 | 1800 | 1–3 metal/s depending on spot, upkeep 3 energy/s |
| Metal extractor T2 | 620 | 7700 | 14900 | 4× the T1 metal, upkeep 20 energy/s |
| Solar T1 | 155 | 0 | 2600 | +20 energy/s |
| Wind T1 | 40 | 175 | 1600 | depends on map wind |
| Geothermal | 560 | 13000 | 13100 | +300 energy/s, only on vents |
| Energy converter T1 | | | | 70 energy → 1 metal/s |
| Construction vehicle T1 | 135 | 1950 | 4050 | 1380 HP, speed 54, sight 330, build power 90 |
| Nano turret | | | | ~200 build power, large assist radius |
| Storage | | | | commander and constructors add storage; storage buildings +3000 metal / +6000 energy |

Rules of thumb from the guides: start with 2 extractors; about 2 constructors or 1 nano turret per 100 energy/s and 5 metal/s; save 1000–2000 metal before going T2.

Dropped for now: water/air/hover layers, terrain deformation, ballistic arcs (start with straight and simple arcs later), multiplayer, factions beyond one.

## 2. The central design decision: who owns the truth

We already have: C# deterministic sim → binary snapshots → WebGL view. For a game this stays true, with two additions:

1. **Orders go up** (client → server, JSON or small binary): select is client-only; the server only receives commands (`move`, `attack`, `build`, `assist`, `reclaim`, `patrol`, `setRallyPoint`, `queueUnit`).
2. **Snapshots get richer**: units (position, heading, team, type, health bucket, build progress), buildings, projectiles, wrecks, per-player resources. Delta/visible-only snapshots become necessary (already on the list of experiments).

Single player vs AI first, so the server being authoritative costs nothing and keeps the C# performance experiment as the point of the project. Lockstep multiplayer stays possible later because the sim is deterministic and driven only by an order queue.

## 3. Game machine architecture (backend, `Services/Game/`)

All in `SimulationWorld`'s style: struct-of-arrays, no allocation per tick, `Parallel.For` over chunks, deterministic. Full-word names throughout.

| Module | Responsibility |
|---|---|
| `UnitDefinition` (data table) | Per unit type: health, speed, turn rate, radius, costs, build time, build power, weapons, sight, tech level, build list. Loaded from a JSON file so balance changes need no code. |
| `UnitStore` | The existing store, extended: type id, owner, health, heading, order queue head, build progress, state flags. Dead slots are recycled (free list) with a generation counter so stale references are detected. |
| `OrderSystem` | Per-unit queue of orders (move, attack, build, assist, reclaim, patrol, guard). Commands from players are validated and turned into orders at the tick start. |
| `Pathfinding` | **Flow fields per destination** shared by a whole group (cheap for thousands), on a coarse grid (e.g. 32 units/cell) with a cost layer for buildings and terrain. Local steering + the spatial grid we already have for separation. Fields cached and reused while the destination is the same. |
| `EconomySystem` | Per player: metal/energy stock, income, storage, usage. One pass per tick: sum income, then distribute spending to active builders proportionally (stall factor when short). |
| `ConstructionSystem` | Builders and factories advance build progress, assist, reclaim, repair. Factories spawn finished units at the exit and send them to the rally point. |
| `CombatSystem` | Target acquisition using the spatial grid (nearest enemy in range, throttled: each unit scans every N ticks, staggered by unit index); weapon reload, projectiles with travel time, splash damage, death → wreck. |
| `ProjectileStore` | Struct-of-arrays, separate from units; collision against the grid. |
| `VisibilitySystem` (later) | Fog of war and radar as a coarse grid per team. |
| `GameRules` | Commander respawn (delay, penalty, bounty), Dominance score and decay, fallback start so nobody is eliminated, start positions, starting resources, metal spot list, map definition. No win/lose. |
| `AiPlayer` (later) | Simple scripted opponent that emits the same commands a human would. |

Tick order (all deterministic): apply commands → orders → economy → construction → pathing/steering → movement → combat/projectiles → deaths/spawns → snapshot.

Determinism: keep float math but fixed tick and fixed iteration order; add the "same state hash at 1 and 8 threads" test per system. Revisit fixed-point only if cross-machine lockstep becomes a goal.

## 4. Frontend (`UserInterface/`), after the backend milestones

- Real RTS view: selection box, control groups, right-click orders, build menu (icons per rule 7), minimap, resource bar (metal/energy with income and stall), unit info panel, order queue shortcuts, context menu (rule 8), Enter activation (rule 9).
- Rendering: instanced sprites per unit type (texture atlas), team colour tint, health bars for selected/damaged only, projectile and building layers, still one draw call per layer.
- Keep zero per-frame allocation and the client interpolation we have.

## 5. Milestones (each ends with passing tests, a commit, and a playable check)

| # | Milestone | Done when |
|---|---|---|
| M0 | **Data and rules**: `UnitDefinition` JSON, unit types for ~8 starter units (commander, T1 constructor, extractor, solar, wind, converter, bot lab, 3 combat units), map definition with metal spots. | Loads, validated by tests. |
| M1 | **Orders + movement** (DONE 2026-12-04): unit types (speed per type), move orders, shared flow fields, group move that fills in around the destination, obstacles. Per-unit order queue and turning are stubs. | 10k units reach one point with nobody closer than 4 units; 1 vs 8 thread hash equal; benchmark: 10k = 0.3 ms, 100k = 3.0 ms per tick on 11 cores. |
| M2 | **Economy + construction** (DONE 2026-12-04): per-team metal/energy with storage, extractors on metal spots, solar/wind, converter, commander and constructors build (builders walk to the site, assist), nano turret assists, factories produce queued units, stall behaviour, `StartGame`. Readout for the UI, rejection feedback and buildings as obstacles are stubs. | Scripted tests give exact stocks after N ticks; metal and energy stalls verified; 211 tests pass. |
| M3 | **Combat** (DONE 2026-12-04): target acquisition, weapons, homing projectiles, splash, death with economy cleanup, slot reuse with generations, wrecks. Reclaim, attack orders and the Commander rules are stubs. | Two 5k armies fight; kill counts and state identical on 1 and 8 threads and on every run; a fight tick is 0.7 ms at 10k and 3.0 ms at 100k units. |
| M4 | **Playable UI** (DONE 2026-12-04): Game view with box select, move/build/assist/produce, build panel, context menu, resource bar, minimap, order-rejection toasts. The Dominance bar belongs to M5. | You can start, build an economy, make an army and fight an idle Commander; 48 browser tests, 115 unit tests, 266 backend tests pass. |
| M5 | **Opponent AI** and the endless loop (DONE 2026-12-04): Dominance from held spots and kills with decay, Commander respawn with bounty and penalty, fallback start with a kit, a scripted AI through the public world API, Dominance card, respawn banners and an AI switch in the UI. Leader-draws-aggression and catch-up help are stubs. | Twenty simulated minutes against an idle human run without a rejected order, nobody is ever eliminated, results are identical on 1 and 8 threads; 292 backend, 119 unit and 53 browser tests pass. |
| M6 | **Scale pass** (DONE 2026-12-04): measured first (tick phase timings, game-scale benchmark). Built what the numbers asked for: cell-order separation pass, sorted copies in the target grid, projectile budget, a `spawnArmies` stress command with UI buttons and a stats overlay. Not built because the numbers say it is not needed: parallel grid build (0.7 ms of 5 ms at 200k), delta/quantized/visible-only snapshots (69 MB/s at 200k, fine), cache-friendly *unit ordering* (unit indices are ids; the cell-order iteration gives the benefit without renumbering). | 200 000 units fighting cost 5.2 ms per tick on 11 cores (20 000: 0.6 ms); a raw client gets 30 snapshots per second with 40 000 units; numbers in the readme; 311 backend, 122 unit and 57 browser tests pass. |
| M7 | **Second tier, nano turrets, fog of war and radar** (DONE 2026-12-04): 6 new unit types (radar tower, fusion reactor, advanced extractor / plant / constructor, heavy tank), nano turrets that help by themselves, fog of war per team with radar dots (hidden on the server, 2-bit fog frame, veil in the UI), an AI that respects the fog and builds the second tier, a fog switch in the UI. | 359 backend, 133 unit and 63 browser tests pass; the visibility update costs 0.2 ms per tick at 10k units and 1.4 ms at 100k. |

## 6. Decisions that are yours (my recommendation first)

1. **Commander death rule**: DECIDED, there is no ending. Death = respawn, bounty and a Dominance swing (section 0).
2. **Opponent**: AI first, multiplayer later.
3. **Faction**: one faction for now with T1 + T2; BAR's two (Armada/Cortex) are mostly mirrored.
4. **Map**: one hand-made symmetric map (4096×4096, 8–12 metal spots per side), generated from a seed later.
5. **Art**: simple team-coloured shapes first, sprites later.

## 7. Risks

- Flow-field pathing with thousands of units is the biggest unknown; mitigated by benchmarking in M1 before anything depends on it.
- Combat target scanning is the next cost after separation; mitigated by staggered scans and the spatial grid.
- Snapshot size grows with unit data; mitigated in M6 (delta + visible-only).
- Engine facts about Recoil could not be verified from its docs site this session; they only guide design, nothing depends on them.
