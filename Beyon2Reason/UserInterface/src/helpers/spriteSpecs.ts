import type { UnitDefinitionDto } from './gameTypes'

/**
 * How a unit type looks and moves on screen. The look is painted at start-up (see spriteAtlas.ts) from the painter named here, so there is
 * no image file to ship; the movement is done by the shader from these numbers:
 *  - `walk`: the sprite cycles through its frames while the unit moves (treads, legs) and rests on frame 0 when it stands,
 *  - `cycle`: it cycles all the time (lights, a pump, a shimmering panel),
 *  - `spin`: the whole sprite turns around its centre (the blades of a wind turbine, a radar dish),
 *  - `none`.
 * A unit type the table does not know (a new row in unitDefinitions.json) gets a painter by its kind, so it is never invisible.
 */
export type PainterName =
  | 'commander' | 'constructor' | 'advancedConstructor' | 'raider' | 'assaultTank' | 'artilleryTank' | 'heavyTank'
  | 'solarCollector' | 'windTurbine' | 'metalExtractor' | 'advancedMetalExtractor' | 'energyConverter' | 'vehiclePlant'
  | 'advancedVehiclePlant' | 'nanoTurret' | 'radarTower' | 'fusionReactor' | 'genericBuilding' | 'genericVehicle'

export type AnimationMode = 'none' | 'walk' | 'cycle' | 'spin'

export interface SpriteSpec {
  painter: PainterName
  /** How many frames the sprite sheet has for this type (1, 2 or 4). */
  frames: 1 | 2 | 4
  animation: AnimationMode
  framesPerSecond: number
  /** Radians per second of the whole sprite (only for `spin`). */
  spinRadiansPerSecond: number
  /** The sprite turns to face the direction the unit walks in. */
  facesHeading: boolean
}

export const FRAMES_PER_TYPE = 4
export const MAXIMUM_SPRITE_TYPES = 32

const still = (painter: PainterName): SpriteSpec => ({ painter, frames: 1, animation: 'none', framesPerSecond: 0, spinRadiansPerSecond: 0, facesHeading: false })
const walker = (painter: PainterName, framesPerSecond = 8): SpriteSpec => ({ painter, frames: 2, animation: 'walk', framesPerSecond, spinRadiansPerSecond: 0, facesHeading: true })
const cycler = (painter: PainterName, framesPerSecond: number): SpriteSpec => ({ painter, frames: 4, animation: 'cycle', framesPerSecond, spinRadiansPerSecond: 0, facesHeading: false })
const spinner = (painter: PainterName, spinRadiansPerSecond: number): SpriteSpec => ({ painter, frames: 1, animation: 'spin', framesPerSecond: 0, spinRadiansPerSecond, facesHeading: false })

const BY_IDENTIFIER: Record<string, SpriteSpec> = {
  commander: walker('commander', 6),
  constructionVehicle: walker('constructor'),
  advancedConstructionVehicle: walker('advancedConstructor'),
  raider: walker('raider', 10),
  assaultTank: walker('assaultTank'),
  artilleryTank: walker('artilleryTank', 6),
  heavyTank: walker('heavyTank', 5),
  solarCollector: cycler('solarCollector', 2),
  windTurbine: spinner('windTurbine', 2.4),
  metalExtractor: cycler('metalExtractor', 3),
  advancedMetalExtractor: cycler('advancedMetalExtractor', 4),
  energyConverter: cycler('energyConverter', 4),
  vehiclePlant: cycler('vehiclePlant', 3),
  advancedVehiclePlant: cycler('advancedVehiclePlant', 4),
  nanoTurret: cycler('nanoTurret', 5),
  radarTower: spinner('radarTower', 1.6),
  fusionReactor: cycler('fusionReactor', 5),
}

/** The sprite spec of a unit type: by identifier when known, else by kind (a structure stands still, a mobile unit walks). */
export function spriteSpecFor(definition: Pick<UnitDefinitionDto, 'identifier' | 'kind' | 'speed'>): SpriteSpec {
  const known = BY_IDENTIFIER[definition.identifier]
  if (known) return known
  return definition.speed > 0 ? walker('genericVehicle') : still('genericBuilding')
}

/** The layer of the sprite sheet for a unit type and frame. */
export const spriteLayer = (typeIndex: number, frame: number): number => typeIndex * FRAMES_PER_TYPE + frame

/**
 * Per unit type, four numbers for the vertex shader: frames, frames per second, spin rate, flags (1 = faces its heading, 2 = animates only
 * while moving, 4 = spins).
 */
export function shaderSpecFor(spec: SpriteSpec): [number, number, number, number] {
  const flags = (spec.facesHeading ? 1 : 0) + (spec.animation === 'walk' ? 2 : 0) + (spec.animation === 'spin' ? 4 : 0)
  return [spec.frames, spec.framesPerSecond, spec.spinRadiansPerSecond, flags]
}
