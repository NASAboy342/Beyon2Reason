import { UNIT_WORDS, type Units } from './snapshot'

/** A unit that moved less than this between two snapshots (world units) is standing still: its heading is kept, it does not "walk". */
export const MOVING_DISTANCE = 0.35
/** More than this in one snapshot is a teleport (a respawn, a reused slot), not walking. */
const TELEPORT_DISTANCE = 300
const TURN_RADIANS_PER_SECOND = 7

/** Two numbers for every unit: the direction it walks in and how far it moved in the last tick. The renderer rotates and animates from them. */
export interface UnitMotion {
  /** (heading, distance) pairs; heading in radians, 0 = toward +x, world y grows downwards so positive turns clockwise on screen. */
  data: Float32Array
  /** The heading the sprite is drawn with: it turns toward `data` at a limited rate, so a unit swings around instead of snapping. */
  shown: Float32Array
}

export function createUnitMotion(capacity: number): UnitMotion {
  return { data: new Float32Array(Math.max(1, capacity) * 2), shown: new Float32Array(Math.max(1, capacity) * 2) }
}

export function ensureMotionCapacity(motion: UnitMotion, units: number): UnitMotion {
  if (motion.data.length >= units * 2) return motion
  const bigger = createUnitMotion(Math.max(units, Math.ceil((motion.data.length / 2) * 1.5)))
  bigger.data.set(motion.data)
  bigger.shown.set(motion.shown)
  return bigger
}

/** Called once for every new snapshot: heading and speed of every unit from where it was in the snapshot before. */
export function updateUnitMotion(previous: Units | null, current: Units, motion: UnitMotion): void {
  const count = current.count
  const blendable = previous !== null && previous.count === current.count
  for (let index = 0; index < count; index++) {
    const word = index * UNIT_WORDS
    let moved = 0
    if (blendable) {
      const deltaX = current.f32[word]! - previous.f32[word]!
      const deltaY = current.f32[word + 1]! - previous.f32[word + 1]!
      moved = Math.hypot(deltaX, deltaY)
      if (moved >= MOVING_DISTANCE && moved <= TELEPORT_DISTANCE) motion.data[index * 2] = Math.atan2(deltaY, deltaX)
      else if (moved > TELEPORT_DISTANCE) moved = 0
    }
    motion.data[index * 2 + 1] = moved >= MOVING_DISTANCE ? moved : 0
  }
}

const wrapAngle = (angle: number): number => {
  let wrapped = angle % (Math.PI * 2)
  if (wrapped > Math.PI) wrapped -= Math.PI * 2
  else if (wrapped < -Math.PI) wrapped += Math.PI * 2
  return wrapped
}

/** Every frame: the shown heading turns toward the wanted one by at most `seconds` × the turn rate; the distance is copied. */
export function turnShownHeadings(motion: UnitMotion, count: number, seconds: number): void {
  const mostToTurn = TURN_RADIANS_PER_SECOND * seconds
  for (let index = 0; index < count; index++) {
    const wanted = motion.data[index * 2]!
    const difference = wrapAngle(wanted - motion.shown[index * 2]!)
    motion.shown[index * 2] = Math.abs(difference) <= mostToTurn ? wanted : motion.shown[index * 2]! + Math.sign(difference) * mostToTurn
    motion.shown[index * 2 + 1] = motion.data[index * 2 + 1]!
  }
}
