/**
 * The effects frame of the server (Beyon2Reason/Helper/EffectsLayout.cs), a binary message that comes right before the snapshot of its tick:
 *   header, 20 bytes: u32 magic "EFFX" · u32 tick · u32 projectileCount · u32 eventCount · u32 beamCount
 *   then (projectileCount + eventCount + beamCount) × 20 bytes, five words each:
 *     projectile: f32 x · f32 y · f32 velocityX · f32 velocityY · meta
 *     event:      f32 x · f32 y · f32 a · f32 b · meta        (muzzle flash: a, b = direction · impact: a = splash radius, b = damage · death: a = radius, b = 1 for a structure)
 *     beam:       f32 fromX · f32 fromY · f32 toX · f32 toY · meta   (a builder working on a site)
 *   meta: bits 0-7 team · bits 8-11 event kind · bit 12 splash · bits 16-23 unit type index (shooter / victim / builder)
 */
export const EFFECTS_MAGIC = 0x58465845
export const EFFECTS_HEADER_BYTES = 20
export const EFFECT_WORDS = 5
export const EVENT_MUZZLE_FLASH = 1
export const EVENT_IMPACT = 2
export const EVENT_DEATH = 3
const SNAPSHOT_MAGIC = 0x50414e53

export interface EffectsFrame {
  tick: number
  projectileCount: number
  eventCount: number
  beamCount: number
  /** Records as floats / as u32 words: projectiles first, then events, then beams. */
  f32: Float32Array
  u32: Uint32Array
}

/** The first four bytes tell snapshot and effects frame apart (both are binary). */
export function binaryFrameKind(buffer: ArrayBuffer): 'snapshot' | 'effects' | 'unknown' {
  if (buffer.byteLength < 4) return 'unknown'
  const magic = new DataView(buffer).getUint32(0, true)
  return magic === SNAPSHOT_MAGIC ? 'snapshot' : magic === EFFECTS_MAGIC ? 'effects' : 'unknown'
}

/** Null when the bytes are not a whole effects frame (it is only decoration: a bad one is dropped, not reported). */
export function parseEffectsFrame(buffer: ArrayBuffer): EffectsFrame | null {
  if (buffer.byteLength < EFFECTS_HEADER_BYTES) return null
  const view = new DataView(buffer)
  if (view.getUint32(0, true) !== EFFECTS_MAGIC) return null
  const projectileCount = view.getUint32(8, true)
  const eventCount = view.getUint32(12, true)
  const beamCount = view.getUint32(16, true)
  const words = (projectileCount + eventCount + beamCount) * EFFECT_WORDS
  if (buffer.byteLength < EFFECTS_HEADER_BYTES + words * 4) return null
  return {
    tick: view.getUint32(4, true),
    projectileCount,
    eventCount,
    beamCount,
    f32: new Float32Array(buffer, EFFECTS_HEADER_BYTES, words),
    u32: new Uint32Array(buffer, EFFECTS_HEADER_BYTES, words),
  }
}

export const effectTeam = (meta: number): number => meta & 0xff
export const effectKind = (meta: number): number => (meta >>> 8) & 0xf
export const effectIsSplash = (meta: number): boolean => (meta & 0x1000) !== 0
export const effectUnitType = (meta: number): number => (meta >>> 16) & 0xff
