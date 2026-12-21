/**
 * Smooth motion between 30 Hz frames: every dot that was matched with its previous self is drawn part of the way between the two.
 * Pure: writes into a caller-owned buffer so the render loop allocates nothing.
 */
import type { EvolutionFrame } from '@/helpers/evolutionFrame'
import { MAXIMUM_MATCH_DISTANCE } from '@/helpers/frameDiff'

/** How far into the step from the previous to the latest frame we are: 0 = previous, 1 = latest. Clamped. */
export function blendFactor(now: number, latestArrivedAt: number, previousArrivedAt: number): number {
  const interval = Math.min(120, Math.max(10, latestArrivedAt - previousArrivedAt))
  return Math.min(1, Math.max(0, (now - latestArrivedAt) / interval))
}

/** The shortest way round from one angle to another. */
export function lerpAngle(from: number, to: number, amount: number): number {
  let difference = (to - from) % (2 * Math.PI)
  if (difference > Math.PI) difference -= 2 * Math.PI
  else if (difference < -Math.PI) difference += 2 * Math.PI
  return from + difference * amount
}

/**
 * Fills `out` (5 words per dot, the layout of the frame) with the latest frame's dots, and moves every matched dot back toward where it was.
 * Dots without a match, or that moved implausibly far, are left where the latest frame has them.
 */
export function blendDots(out: Float32Array, latest: EvolutionFrame, previous: EvolutionFrame | null, matches: Int32Array | null, amount: number): void {
  out.set(latest.dotWords.subarray(0, latest.header.dotCount * 5))
  if (!previous || !matches || amount >= 1) return
  const limit = MAXIMUM_MATCH_DISTANCE * MAXIMUM_MATCH_DISTANCE
  for (let dotIndex = 0; dotIndex < latest.header.dotCount; dotIndex++) {
    const previousIndex = matches[dotIndex]!
    if (previousIndex < 0) continue
    const base = dotIndex * 5
    const previousBase = previousIndex * 5
    const fromX = previous.dotWords[previousBase]!
    const fromY = previous.dotWords[previousBase + 1]!
    const toX = out[base]!
    const toY = out[base + 1]!
    const dx = toX - fromX
    const dy = toY - fromY
    if (dx * dx + dy * dy > limit) continue
    out[base] = fromX + dx * amount
    out[base + 1] = fromY + dy * amount
    out[base + 2] = lerpAngle(previous.dotWords[previousBase + 2]!, out[base + 2]!, amount)
  }
}

/** Radius of each dot type, in world units, times the factor a bond rests at (the physics' `1.05`). */
export const BOND_REST_FACTOR = 1.05
/** Floats written per bond by `writeBondSegments`: ax, ay, bx, by, stretch. */
export const BOND_FLOATS = 5

/** One segment per bond between the (blended) dots; `stretch` is how far past its rest length the bond is, 0 = rested, 1 = twice as long. */
export function writeBondSegments(out: Float32Array, words: Float32Array, meta: Uint32Array, bonds: Uint32Array, bondCount: number, radii: ArrayLike<number>): void {
  for (let bondIndex = 0; bondIndex < bondCount; bondIndex++) {
    const child = bonds[bondIndex * 2]!
    const parent = bonds[bondIndex * 2 + 1]!
    const ax = words[child * 5]!
    const ay = words[child * 5 + 1]!
    const bx = words[parent * 5]!
    const by = words[parent * 5 + 1]!
    const rest = ((radii[meta[child * 5 + 3]! & 31] ?? 1) + (radii[meta[parent * 5 + 3]! & 31] ?? 1)) * BOND_REST_FACTOR
    const stretch = Math.min(2, Math.max(0, Math.hypot(bx - ax, by - ay) / rest - 1))
    const base = bondIndex * BOND_FLOATS
    out[base] = ax
    out[base + 1] = ay
    out[base + 2] = bx
    out[base + 3] = by
    out[base + 4] = stretch
  }
}
