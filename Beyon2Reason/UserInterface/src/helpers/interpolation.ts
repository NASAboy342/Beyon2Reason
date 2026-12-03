import type { SnapshotHeader, Units } from './snapshot'
import { UNIT_WORDS } from './snapshot'

/**
 * Client-side smoothing: the server sends ~30 snapshots/s, the screen draws 60+. While the newest snapshot is on screen
 * we blend from the previous one to it over one server interval (so what you see is one interval behind, but never jumps).
 * Nothing here allocates per frame: the result is written into a preallocated buffer.
 */
export interface InterpBuffer {
  f32: Float32Array
  u32: Uint32Array
  /** Units it can hold. */
  capacity: number
}

export function createInterpBuffer(capacity: number): InterpBuffer {
  const data = new ArrayBuffer(Math.max(1, capacity) * UNIT_WORDS * 4)
  return { f32: new Float32Array(data), u32: new Uint32Array(data), capacity: Math.max(1, capacity) }
}

/** Returns `buffer` itself when it is big enough, else a bigger one (the only allocation: when the unit count grows). */
export function ensureInterpCapacity(buffer: InterpBuffer, units: number): InterpBuffer {
  if (buffer.capacity >= units) return buffer
  return createInterpBuffer(Math.max(units, Math.ceil(buffer.capacity * 1.5)))
}

/** Blending is only meaningful between two consecutive states of the same world: same count, ticks moving forward, no long gap. */
export function canBlend(prev: SnapshotHeader | null, cur: SnapshotHeader): boolean {
  if (!prev) return false
  if (prev.count !== cur.count) return false
  const gap = cur.tick - prev.tick
  return gap > 0 && gap <= 3 // a reset sends the tick back to ~0; a long stall means the old state is stale
}

/** 0 right when the snapshot arrived, 1 one server interval later (clamped, so a paused simulation simply holds still). */
export function blendAlpha(nowMs: number, arrivalMs: number, tickRateHz: number): number {
  const interval = 1000 / Math.max(1, tickRateHz)
  const a = (nowMs - arrivalMs) / interval
  return a <= 0 ? 0 : a >= 1 ? 1 : a
}

/**
 * Fills `out` with the units to draw and returns how many. `prev` null (or not blendable) draws `cur` as it is.
 * Meta words are copied as integers (never through a float), so team ids survive exactly.
 */
export function interpolateUnits(prev: Units | null, cur: Units, alpha: number, out: InterpBuffer): number {
  const n = cur.count
  if (n === 0) return 0
  if (!prev || prev.count !== n || alpha >= 1) {
    out.u32.set(cur.u32.subarray(0, n * UNIT_WORDS))
    return n
  }
  const pf = prev.f32
  const cf = cur.f32
  const of = out.f32
  const cu = cur.u32
  const ou = out.u32
  for (let j = 0, end = n * UNIT_WORDS; j < end; j += UNIT_WORDS) {
    of[j] = pf[j]! + (cf[j]! - pf[j]!) * alpha
    of[j + 1] = pf[j + 1]! + (cf[j + 1]! - pf[j + 1]!) * alpha
    ou[j + 2] = cu[j + 2]!
  }
  return n
}
