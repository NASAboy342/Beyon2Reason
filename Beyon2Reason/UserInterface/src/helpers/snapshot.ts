/**
 * Binary snapshot sent by the backend over /sim (version 1, little-endian). Mirrors Beyon2Reason/Helper/SnapshotLayout.cs.
 *
 *   header, 32 bytes:  u32 magic "SNAP" · u32 tick · u32 count · u32 lastTickMicros · f32 worldW · f32 worldH · u32 tickRateHz · u32 flags
 *   then count × 12 bytes: f32 x · f32 y · u32 meta
 *   meta: bits 0-7 team · bits 8-15 unit type index · bit 16 radar dot (an enemy only radar detects) · bit 17 hidden (an enemy in the fog: do not draw) ·
 *         bits 24-29 health fraction (a site: build progress) in 63 steps · bit 30 building site · bit 31 dead slot
 *
 * The unit block starts at offset 32 (4-byte aligned), so it is exposed as typed-array VIEWS over the received buffer: nothing is copied.
 */
export const SNAPSHOT_MAGIC = 0x50414e53
export const SNAPSHOT_VERSION = 1
export const HEADER_BYTES = 32
export const UNIT_BYTES = 12
/** Floats (or u32 words) per unit in the views: x, y, meta. */
export const UNIT_WORDS = 3
export const FLAG_PAUSED = 1

export interface SnapshotHeader {
  tick: number
  count: number
  /** How long the server's previous tick took (simulation step + encoding), in microseconds. */
  lastTickMicros: number
  worldWidth: number
  worldHeight: number
  tickRateHz: number
  flags: number
}

/** The same memory seen as floats (x, y) and as u32 words (meta). Length is count × UNIT_WORDS. */
export interface Units {
  count: number
  f32: Float32Array
  u32: Uint32Array
}

export interface ParsedSnapshot {
  header: SnapshotHeader
  units: Units
}

export class SnapshotError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'SnapshotError'
  }
}

export function parseSnapshot(buffer: ArrayBuffer): ParsedSnapshot {
  if (buffer.byteLength < HEADER_BYTES) throw new SnapshotError(`Snapshot too short: ${buffer.byteLength} bytes.`)
  const view = new DataView(buffer)
  if (view.getUint32(0, true) !== SNAPSHOT_MAGIC) throw new SnapshotError('Not a snapshot (bad magic).')

  const count = view.getUint32(8, true)
  const needed = HEADER_BYTES + count * UNIT_BYTES
  if (buffer.byteLength < needed) throw new SnapshotError(`Snapshot truncated: ${count} units need ${needed} bytes, got ${buffer.byteLength}.`)

  const header: SnapshotHeader = {
    tick: view.getUint32(4, true),
    count,
    lastTickMicros: view.getUint32(12, true),
    worldWidth: view.getFloat32(16, true),
    worldHeight: view.getFloat32(20, true),
    tickRateHz: view.getUint32(24, true),
    flags: view.getUint32(28, true),
  }
  const words = count * UNIT_WORDS
  return { header, units: { count, f32: new Float32Array(buffer, HEADER_BYTES, words), u32: new Uint32Array(buffer, HEADER_BYTES, words) } }
}

export const isPaused = (header: SnapshotHeader): boolean => (header.flags & FLAG_PAUSED) !== 0

// --- the meta word of a unit ---
export const META_FRACTION_STEPS = 63
const SITE_BIT = 0x40000000
const DEAD_BIT = 0x80000000
const RADAR_DOT_BIT = 0x10000
const HIDDEN_BIT = 0x20000

export const metaTeam = (meta: number): number => meta & 0xff
export const metaUnitType = (meta: number): number => (meta >>> 8) & 0xff
/** Health of a finished unit, build progress of a site: 0 to 1. */
export const metaFraction = (meta: number): number => ((meta >>> 24) & 0x3f) / META_FRACTION_STEPS
export const metaIsSite = (meta: number): boolean => (meta & SITE_BIT) !== 0
/** A dead slot: it stays in the list until a later unit reuses it. Never draw it. */
export const metaIsDead = (meta: number): boolean => (meta & DEAD_BIT) !== 0

/** An enemy that only radar detects: draw a small anonymous dot of its team (its type and health are not sent). */
export const metaIsRadarDot = (meta: number): boolean => (meta & RADAR_DOT_BIT) !== 0
/** An enemy the viewer cannot see: its position is not even sent. Never draw it. */
export const metaIsHidden = (meta: number): boolean => (meta & HIDDEN_BIT) !== 0
