/**
 * What changed between two frames, found without any help from the backend (a frame carries no dot ids).
 * Dots of one organism are matched by type and place (they keep their order in the frame, new ones are appended, destroyed ones are removed),
 * loose food by the nearest free piece close enough to be the same one. From that: which dots to blend between, and the events the
 * effects play (a birth, a death, a dot that lost health, a dot that was lost or grew, a new kind, a kind that died out, a die-off).
 * Pure: no DOM, no WebGL, unit-tested with synthetic frames.
 */
import { dotOrganism, dotX, dotY, metaDotType, metaHealthSteps, metaIsLoose, metaSpecies, NO_ORGANISM, type EvolutionFrame } from '@/helpers/evolutionFrame'

/** A dot can move at most this far between two frames at the top speed and still be the same dot (world units). */
export const MAXIMUM_MATCH_DISTANCE = 25
/** Loose food drifts slowly: a piece this near its old place is the same piece. */
export const FOOD_MATCH_DISTANCE = 3
/** Deaths in one frame that count as a die-off. */
export const DIE_OFF_DEATHS = 6
/** More than this share of the organisms being new or gone at once means the world was reset or loaded: no effects storm. */
export const RELOAD_SHARE = 0.6

export type FrameEvent =
  | { kind: 'birth'; x: number; y: number; species: number }
  | { kind: 'death'; x: number; y: number; species: number; dots: number }
  | { kind: 'hit'; x: number; y: number; species: number }
  | { kind: 'lost'; x: number; y: number; species: number }
  | { kind: 'grown'; x: number; y: number; species: number }
  | { kind: 'newKind'; species: number }
  | { kind: 'extinctKind'; species: number }
  | { kind: 'dieOff'; count: number; x: number; y: number }

export interface FrameDiff {
  /** For every dot of the new frame: the index of the same dot in the previous frame, or -1. */
  matches: Int32Array
  /** Indexes (new frame) of dots that lost health. */
  hitDots: number[]
  /** Indexes (new frame) of dots that did not exist before (a grown dot, a newborn's dots, a new piece of food). */
  newDots: number[]
  events: FrameEvent[]
  /** True when the whole world changed at once (reset, load): nothing is matched and no events are made. */
  reloaded: boolean
}

interface OrganismGroup {
  indices: number[]
  species: number
  x: number
  y: number
}

interface FrameIndex {
  organisms: Map<number, OrganismGroup>
  loose: number[]
  species: Set<number>
}

function indexFrame(frame: EvolutionFrame): FrameIndex {
  const organisms = new Map<number, OrganismGroup>()
  const loose: number[] = []
  const species = new Set<number>()
  for (let dotIndex = 0; dotIndex < frame.header.dotCount; dotIndex++) {
    const organismId = dotOrganism(frame, dotIndex)
    const meta = frame.dotMeta[dotIndex * 5 + 3]!
    if (organismId === NO_ORGANISM || metaIsLoose(meta)) {
      loose.push(dotIndex)
      continue
    }
    let group = organisms.get(organismId)
    if (!group) {
      group = { indices: [], species: metaSpecies(meta), x: 0, y: 0 }
      organisms.set(organismId, group)
      species.add(group.species)
    }
    group.indices.push(dotIndex)
    group.x += dotX(frame, dotIndex)
    group.y += dotY(frame, dotIndex)
  }
  for (const group of organisms.values()) {
    group.x /= group.indices.length
    group.y /= group.indices.length
  }
  return { organisms, loose, species }
}

const typeAt = (frame: EvolutionFrame, dotIndex: number): number => metaDotType(frame.dotMeta[dotIndex * 5 + 3]!)
const healthAt = (frame: EvolutionFrame, dotIndex: number): number => metaHealthSteps(frame.dotMeta[dotIndex * 5 + 3]!)

export class FrameTracker {
  private previous: EvolutionFrame | null = null
  private previousIndex: FrameIndex | null = null
  private readonly seenKinds = new Set<number>()

  /** The frame the next `update` is compared with. */
  get previousFrame(): EvolutionFrame | null {
    return this.previous
  }

  reset(): void {
    this.previous = null
    this.previousIndex = null
    this.seenKinds.clear()
  }

  update(latest: EvolutionFrame): FrameDiff {
    const index = indexFrame(latest)
    const previous = this.previous
    const previousIndex = this.previousIndex
    this.previous = latest
    this.previousIndex = index
    const matches = new Int32Array(latest.header.dotCount).fill(-1)
    const diff: FrameDiff = { matches, hitDots: [], newDots: [], events: [], reloaded: false }

    if (!previous || !previousIndex) {
      for (const kind of index.species) this.seenKinds.add(kind)
      return diff
    }

    const goneIds = [...previousIndex.organisms.keys()].filter((id) => !index.organisms.has(id))
    const bornIds = [...index.organisms.keys()].filter((id) => !previousIndex.organisms.has(id))
    const biggest = Math.max(index.organisms.size, previousIndex.organisms.size, 1)
    const tickWentBack = latest.header.tick < previous.header.tick
    if (tickWentBack || (goneIds.length + bornIds.length) / biggest > RELOAD_SHARE) {
      diff.reloaded = true
      for (const kind of index.species) this.seenKinds.add(kind)
      return diff
    }

    // dots of organisms that live on
    for (const [organismId, group] of index.organisms) {
      const before = previousIndex.organisms.get(organismId)
      if (!before) continue
      this.matchOrganism(previous, latest, before, group, diff)
    }

    // food
    this.matchFood(previous, latest, previousIndex.loose, index.loose, diff)

    // births and deaths
    for (const id of bornIds) {
      const group = index.organisms.get(id)!
      diff.events.push({ kind: 'birth', x: group.x, y: group.y, species: group.species })
      for (const dotIndex of group.indices) diff.newDots.push(dotIndex)
    }
    for (const id of goneIds) {
      const group = previousIndex.organisms.get(id)!
      diff.events.push({ kind: 'death', x: group.x, y: group.y, species: group.species, dots: group.indices.length })
    }
    if (goneIds.length >= DIE_OFF_DEATHS) {
      const centre = goneIds.reduce((sum, id) => ({ x: sum.x + previousIndex.organisms.get(id)!.x, y: sum.y + previousIndex.organisms.get(id)!.y }), { x: 0, y: 0 })
      diff.events.push({ kind: 'dieOff', count: goneIds.length, x: centre.x / goneIds.length, y: centre.y / goneIds.length })
    }

    // kinds
    for (const kind of index.species) {
      if (!this.seenKinds.has(kind)) {
        this.seenKinds.add(kind)
        diff.events.push({ kind: 'newKind', species: kind })
      }
    }
    for (const kind of previousIndex.species) if (!index.species.has(kind)) diff.events.push({ kind: 'extinctKind', species: kind })
    return diff
  }

  private matchOrganism(previous: EvolutionFrame, latest: EvolutionFrame, before: OrganismGroup, after: OrganismGroup, diff: FrameDiff): void {
    const species = after.species
    const tookPrevious = new Set<number>()
    const sameLength = before.indices.length === after.indices.length

    if (sameLength) {
      // the usual case: same dots in the same order; check type and distance so a reordering can never blend across the body
      after.indices.forEach((dotIndex, position) => {
        const previousIndex = before.indices[position]!
        if (typeAt(latest, dotIndex) === typeAt(previous, previousIndex) && this.near(previous, latest, previousIndex, dotIndex, MAXIMUM_MATCH_DISTANCE)) {
          diff.matches[dotIndex] = previousIndex
          tookPrevious.add(previousIndex)
        }
      })
    } else {
      // dots came or went: nearest free dot of the same type
      for (const dotIndex of after.indices) {
        let best = -1
        let bestDistance = MAXIMUM_MATCH_DISTANCE * MAXIMUM_MATCH_DISTANCE
        for (const previousIndex of before.indices) {
          if (tookPrevious.has(previousIndex) || typeAt(previous, previousIndex) !== typeAt(latest, dotIndex)) continue
          const dx = dotX(previous, previousIndex) - dotX(latest, dotIndex)
          const dy = dotY(previous, previousIndex) - dotY(latest, dotIndex)
          const distance = dx * dx + dy * dy
          if (distance < bestDistance) {
            bestDistance = distance
            best = previousIndex
          }
        }
        if (best >= 0) {
          diff.matches[dotIndex] = best
          tookPrevious.add(best)
        }
      }
    }

    for (const dotIndex of after.indices) {
      const previousIndex = diff.matches[dotIndex]!
      if (previousIndex < 0) {
        diff.newDots.push(dotIndex)
        diff.events.push({ kind: 'grown', x: dotX(latest, dotIndex), y: dotY(latest, dotIndex), species })
      } else if (healthAt(latest, dotIndex) < healthAt(previous, previousIndex)) {
        diff.hitDots.push(dotIndex)
        diff.events.push({ kind: 'hit', x: dotX(latest, dotIndex), y: dotY(latest, dotIndex), species })
      }
    }
    for (const previousIndex of before.indices) {
      if (!tookPrevious.has(previousIndex)) diff.events.push({ kind: 'lost', x: dotX(previous, previousIndex), y: dotY(previous, previousIndex), species })
    }
  }

  private matchFood(previous: EvolutionFrame, latest: EvolutionFrame, before: number[], after: number[], diff: FrameDiff): void {
    const cell = FOOD_MATCH_DISTANCE
    const grid = new Map<string, number[]>()
    for (const previousIndex of before) {
      const key = `${Math.floor(dotX(previous, previousIndex) / cell)},${Math.floor(dotY(previous, previousIndex) / cell)}`
      const bucket = grid.get(key)
      if (bucket) bucket.push(previousIndex)
      else grid.set(key, [previousIndex])
    }
    const taken = new Set<number>()
    for (const dotIndex of after) {
      const x = dotX(latest, dotIndex)
      const y = dotY(latest, dotIndex)
      const column = Math.floor(x / cell)
      const row = Math.floor(y / cell)
      let best = -1
      let bestDistance = cell * cell
      for (let rowOffset = -1; rowOffset <= 1; rowOffset++) {
        for (let columnOffset = -1; columnOffset <= 1; columnOffset++) {
          for (const previousIndex of grid.get(`${column + columnOffset},${row + rowOffset}`) ?? []) {
            if (taken.has(previousIndex)) continue
            const dx = dotX(previous, previousIndex) - x
            const dy = dotY(previous, previousIndex) - y
            const distance = dx * dx + dy * dy
            if (distance < bestDistance) {
              bestDistance = distance
              best = previousIndex
            }
          }
        }
      }
      if (best >= 0) {
        diff.matches[dotIndex] = best
        taken.add(best)
      } else diff.newDots.push(dotIndex)
    }
  }

  private near(previous: EvolutionFrame, latest: EvolutionFrame, previousIndex: number, dotIndex: number, limit: number): boolean {
    const dx = dotX(previous, previousIndex) - dotX(latest, dotIndex)
    const dy = dotY(previous, previousIndex) - dotY(latest, dotIndex)
    return dx * dx + dy * dy <= limit * limit
  }
}

/** Per-dot effect times, carried from frame to frame through the matches: when the dot was last hit and when it appeared (seconds on the renderer's clock). */
export class DotEffectTimes {
  /** Far in the past: no flash, fully grown. */
  static readonly LONG_AGO = -1000
  hit = new Float32Array(0)
  born = new Float32Array(0)

  update(diff: FrameDiff, dotCount: number, previousDotCount: number, now: number): void {
    const hit = new Float32Array(dotCount).fill(DotEffectTimes.LONG_AGO)
    const born = new Float32Array(dotCount).fill(DotEffectTimes.LONG_AGO)
    for (let dotIndex = 0; dotIndex < dotCount; dotIndex++) {
      const previousIndex = diff.matches[dotIndex]!
      if (previousIndex >= 0 && previousIndex < previousDotCount) {
        hit[dotIndex] = this.hit[previousIndex] ?? DotEffectTimes.LONG_AGO
        born[dotIndex] = this.born[previousIndex] ?? DotEffectTimes.LONG_AGO
      }
    }
    for (const dotIndex of diff.newDots) born[dotIndex] = now
    for (const dotIndex of diff.hitDots) hit[dotIndex] = now
    this.hit = hit
    this.born = born
  }

  clear(dotCount: number): void {
    this.hit = new Float32Array(dotCount).fill(DotEffectTimes.LONG_AGO)
    this.born = new Float32Array(dotCount).fill(DotEffectTimes.LONG_AGO)
  }
}
