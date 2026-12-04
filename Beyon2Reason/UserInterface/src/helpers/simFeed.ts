import { blendAlpha, canBlend, interpolateUnits, type InterpBuffer } from './interpolation'
import { parseSnapshot, type ParsedSnapshot, type SnapshotHeader } from './snapshot'
import { StatsTracker } from './simStats'
import { createUnitMotion, ensureMotionCapacity, turnShownHeadings, updateUnitMotion, type UnitMotion } from './animation'

/**
 * Where snapshots land and where the renderer takes its frames from. Plain class on purpose (not reactive): it is touched
 * every frame. Keeps the last two snapshots (zero-copy views over their buffers) and blends between them.
 */
export class SimFeed {
  readonly stats = new StatsTracker()
  prev: ParsedSnapshot | null = null
  cur: ParsedSnapshot | null = null
  /** performance.now() when `cur` arrived. */
  curArrival = 0
  /** Heading and speed of every unit, for the sprites (updated with every snapshot). */
  motion: UnitMotion = createUnitMotion(256)

  get header(): SnapshotHeader | null {
    return this.cur?.header ?? null
  }

  /** Units in the newest snapshot (what the next frame will draw). */
  get count(): number {
    return this.cur?.units.count ?? 0
  }

  /** @throws SnapshotError when the bytes are not a valid snapshot (the previous state is kept). */
  push(buffer: ArrayBuffer, nowMs: number): void {
    const next = parseSnapshot(buffer)
    this.prev = canBlend(this.cur?.header ?? null, next.header) ? this.cur : null
    this.cur = next
    this.curArrival = nowMs
    this.motion = ensureMotionCapacity(this.motion, next.units.count)
    updateUnitMotion(this.prev?.units ?? null, next.units, this.motion)
    this.stats.recordSnapshot(nowMs, buffer.byteLength, next.header.lastTickMicros)
  }

  /** Writes this frame's positions into `out` (which must hold `count` units) and returns how many to draw. */
  frame(nowMs: number, out: InterpBuffer): number {
    const cur = this.cur
    if (!cur) return 0
    const alpha = this.prev ? blendAlpha(nowMs, this.curArrival, cur.header.tickRateHz) : 1
    return interpolateUnits(this.prev?.units ?? null, cur.units, alpha, out)
  }

  /** Every frame: the headings the sprites show turn toward the real ones. */
  turnHeadings(seconds: number): void {
    turnShownHeadings(this.motion, this.count, seconds)
  }

  clear(): void {
    this.prev = null
    this.cur = null
    this.motion = createUnitMotion(256)
  }
}
