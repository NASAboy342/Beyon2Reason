import { metaIsDead, metaIsSite, metaTeam, metaUnitType, UNIT_WORDS } from './snapshot'

/** The units of one frame: x, y and meta per unit (the interpolation buffer and a parsed snapshot both look like this). */
export interface UnitBuffer {
  f32: Float32Array
  u32: Uint32Array
}

/** Indices into the unit list plus the unit type each one had when it was selected (to notice a slot that was reused). */
export interface Selection {
  indices: number[]
  types: number[]
}

export const EMPTY_SELECTION: Selection = { indices: [], types: [] }

const metaOf = (buffer: UnitBuffer, index: number): number => buffer.u32[index * UNIT_WORDS + 2]!

/** Alive, finished, and ours: only these can be selected and ordered. */
export function isOwnLivingUnit(buffer: UnitBuffer, index: number, team: number): boolean {
  const meta = metaOf(buffer, index)
  return !metaIsDead(meta) && !metaIsSite(meta) && metaTeam(meta) === team
}

export function makeSelection(indices: number[], buffer: UnitBuffer): Selection {
  const sorted = [...new Set(indices)].sort((first, second) => first - second)
  return { indices: sorted, types: sorted.map((index) => metaUnitType(metaOf(buffer, index))) }
}

/**
 * The nearest own living unit under a world point: within the unit's own radius, but at least `minimumRadius` (so a unit that is
 * 1 pixel wide on screen can still be clicked). -1 when there is none.
 */
export function pickUnitAt(
  buffer: UnitBuffer,
  count: number,
  worldX: number,
  worldY: number,
  team: number,
  radiusOfType: ArrayLike<number>,
  minimumRadius: number,
): number {
  return pickNearest(buffer, count, worldX, worldY, radiusOfType, minimumRadius, (index) => isOwnLivingUnit(buffer, index, team))
}

/** The nearest own building site (a structure under construction) under a world point, for "assist". */
export function pickOwnSiteAt(
  buffer: UnitBuffer,
  count: number,
  worldX: number,
  worldY: number,
  team: number,
  radiusOfType: ArrayLike<number>,
  minimumRadius: number,
): number {
  return pickNearest(buffer, count, worldX, worldY, radiusOfType, minimumRadius, (index) => {
    const meta = metaOf(buffer, index)
    return !metaIsDead(meta) && metaIsSite(meta) && metaTeam(meta) === team
  })
}

function pickNearest(
  buffer: UnitBuffer,
  count: number,
  worldX: number,
  worldY: number,
  radiusOfType: ArrayLike<number>,
  minimumRadius: number,
  isCandidate: (index: number) => boolean,
): number {
  let best = -1
  let bestSquaredDistance = Infinity
  for (let index = 0; index < count; index++) {
    if (!isCandidate(index)) continue
    const radius = Math.max(radiusOfType[metaUnitType(metaOf(buffer, index))] ?? 0, minimumRadius)
    const offsetX = buffer.f32[index * UNIT_WORDS]! - worldX
    const offsetY = buffer.f32[index * UNIT_WORDS + 1]! - worldY
    const squaredDistance = offsetX * offsetX + offsetY * offsetY
    if (squaredDistance <= radius * radius && squaredDistance < bestSquaredDistance) {
      best = index
      bestSquaredDistance = squaredDistance
    }
  }
  return best
}

/** All own living units whose centre is inside the rectangle (any two opposite corners). */
export function unitsInBox(buffer: UnitBuffer, count: number, firstX: number, firstY: number, secondX: number, secondY: number, team: number): number[] {
  const left = Math.min(firstX, secondX)
  const right = Math.max(firstX, secondX)
  const top = Math.min(firstY, secondY)
  const bottom = Math.max(firstY, secondY)
  const inside: number[] = []
  for (let index = 0; index < count; index++) {
    if (!isOwnLivingUnit(buffer, index, team)) continue
    const x = buffer.f32[index * UNIT_WORDS]!
    const y = buffer.f32[index * UNIT_WORDS + 1]!
    if (x >= left && x <= right && y >= top && y <= bottom) inside.push(index)
  }
  return inside
}

/** Shift adds to the selection (clicking an already selected unit with Shift removes it); without Shift the picked units replace it. */
export function combineSelection(current: number[], picked: number[], additive: boolean): number[] {
  if (!additive) return picked
  const result = new Set(current)
  const isSingleClick = picked.length === 1
  for (const index of picked) {
    if (isSingleClick && result.has(index)) result.delete(index)
    else result.add(index)
  }
  return [...result]
}

/** Drops every entry that is gone, dead, not ours, not finished, or whose slot now holds a unit of another type. */
export function pruneSelection(selection: Selection, buffer: UnitBuffer, count: number, team: number): Selection {
  const indices: number[] = []
  const types: number[] = []
  selection.indices.forEach((index, position) => {
    if (index >= count || !isOwnLivingUnit(buffer, index, team)) return
    if (metaUnitType(metaOf(buffer, index)) !== selection.types[position]) return
    indices.push(index)
    types.push(selection.types[position]!)
  })
  return indices.length === selection.indices.length ? selection : { indices, types }
}
