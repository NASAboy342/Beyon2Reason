/**
 * The binary frame of the evolution world (see Helper/EvolutionSnapshotLayout.cs; little-endian, version 1): a 48-byte header, then the
 * dots (20 bytes each), the bonds (two u32 dot indices), the photons and the entropy sources (two f32 each).
 * Parsing is zero-copy: the typed arrays are views on the received buffer. Everything here is pure, so it is unit-tested.
 */
export const EVOLUTION_MAGIC = 0x4c4f5645 // "EVOL" as little-endian bytes
export const EVOLUTION_VERSION = 1
export const HEADER_BYTES = 48
export const DOT_BYTES = 20
export const NO_ORGANISM = 0xffffffff

export class EvolutionFrameError extends Error {}

export interface EvolutionFrameHeader {
  tick: number
  dotCount: number
  bondCount: number
  photonCount: number
  sourceCount: number
  lastTickMicros: number
  worldWidth: number
  worldHeight: number
  tickRateHz: number
  paused: boolean
  speed: number
}

export interface EvolutionFrame {
  header: EvolutionFrameHeader
  /** Per dot: x, y, angle (floats) and meta, organismId (u32), five 4-byte words. */
  dotWords: Float32Array
  dotMeta: Uint32Array
  /** Per bond: child dot index, parent dot index. */
  bonds: Uint32Array
  /** Per photon: x, y. */
  photons: Float32Array
  /** Per entropy source: x, y. */
  sources: Float32Array
}

export const dotX = (frame: EvolutionFrame, dotIndex: number): number => frame.dotWords[dotIndex * 5]!
export const dotY = (frame: EvolutionFrame, dotIndex: number): number => frame.dotWords[dotIndex * 5 + 1]!
export const dotAngle = (frame: EvolutionFrame, dotIndex: number): number => frame.dotWords[dotIndex * 5 + 2]!
export const dotMeta = (frame: EvolutionFrame, dotIndex: number): number => frame.dotMeta[dotIndex * 5 + 3]!
export const dotOrganism = (frame: EvolutionFrame, dotIndex: number): number => frame.dotMeta[dotIndex * 5 + 4]!

/** Dot meta: bits 0-4 dot type, 5-7 health in 7 steps, bit 8 loose food, bits 16-31 kind (species id, low 16 bits). */
export const metaDotType = (meta: number): number => meta & 31
export const metaHealthSteps = (meta: number): number => (meta >>> 5) & 7
export const metaIsLoose = (meta: number): boolean => (meta & (1 << 8)) !== 0
export const metaSpecies = (meta: number): number => meta >>> 16

export function parseEvolutionFrame(buffer: ArrayBuffer): EvolutionFrame {
  if (buffer.byteLength < HEADER_BYTES) throw new EvolutionFrameError(`Frame too short (${buffer.byteLength} bytes).`)
  const view = new DataView(buffer)
  if (view.getUint32(0, true) !== EVOLUTION_MAGIC) throw new EvolutionFrameError('Not an evolution frame (bad magic).')
  const dotCount = view.getUint32(8, true)
  const bondCount = view.getUint32(12, true)
  const photonCount = view.getUint32(16, true)
  const sourceCount = view.getUint32(20, true)
  const expected = HEADER_BYTES + dotCount * DOT_BYTES + bondCount * 8 + (photonCount + sourceCount) * 8
  if (buffer.byteLength !== expected) throw new EvolutionFrameError(`Frame is ${buffer.byteLength} bytes, the header promises ${expected}.`)

  const dotsStart = HEADER_BYTES
  const bondsStart = dotsStart + dotCount * DOT_BYTES
  const photonsStart = bondsStart + bondCount * 8
  const sourcesStart = photonsStart + photonCount * 8
  return {
    header: {
      tick: view.getUint32(4, true),
      dotCount,
      bondCount,
      photonCount,
      sourceCount,
      lastTickMicros: view.getUint32(24, true),
      worldWidth: view.getFloat32(28, true),
      worldHeight: view.getFloat32(32, true),
      tickRateHz: view.getUint32(36, true),
      paused: (view.getUint32(40, true) & 1) !== 0,
      speed: view.getUint32(44, true),
    },
    dotWords: new Float32Array(buffer, dotsStart, dotCount * 5),
    dotMeta: new Uint32Array(buffer, dotsStart, dotCount * 5),
    bonds: new Uint32Array(buffer, bondsStart, bondCount * 2),
    photons: new Float32Array(buffer, photonsStart, photonCount * 2),
    sources: new Float32Array(buffer, sourcesStart, sourceCount * 2),
  }
}

/** The organism whose dot is nearest to a world point, within `maxDistance`; null when there is none (loose food does not count). */
export function findOrganismAt(frame: EvolutionFrame, worldX: number, worldY: number, maxDistance: number): number | null {
  let bestDistance = maxDistance * maxDistance
  let found: number | null = null
  for (let dotIndex = 0; dotIndex < frame.header.dotCount; dotIndex++) {
    const organismId = dotOrganism(frame, dotIndex)
    if (organismId === NO_ORGANISM) continue
    const dx = dotX(frame, dotIndex) - worldX
    const dy = dotY(frame, dotIndex) - worldY
    const distance = dx * dx + dy * dy
    if (distance < bestDistance) {
      bestDistance = distance
      found = organismId
    }
  }
  return found
}

/** The nearest entropy source to a point within `maxDistance`, as its index; null when none. */
export function findSourceAt(frame: EvolutionFrame, worldX: number, worldY: number, maxDistance: number): number | null {
  let bestDistance = maxDistance * maxDistance
  let found: number | null = null
  for (let sourceIndex = 0; sourceIndex < frame.header.sourceCount; sourceIndex++) {
    const dx = frame.sources[sourceIndex * 2]! - worldX
    const dy = frame.sources[sourceIndex * 2 + 1]! - worldY
    const distance = dx * dx + dy * dy
    if (distance < bestDistance) {
      bestDistance = distance
      found = sourceIndex
    }
  }
  return found
}

/** The position of an organism's core... or any of its dots: the mean of the dots that carry the id (for "follow" and the selection ring). */
export function organismCenter(frame: EvolutionFrame, organismId: number): { x: number; y: number; dots: number } | null {
  let sumX = 0
  let sumY = 0
  let dots = 0
  for (let dotIndex = 0; dotIndex < frame.header.dotCount; dotIndex++) {
    if (dotOrganism(frame, dotIndex) !== organismId) continue
    sumX += dotX(frame, dotIndex)
    sumY += dotY(frame, dotIndex)
    dots++
  }
  return dots === 0 ? null : { x: sumX / dots, y: sumY / dots, dots }
}

export interface OrganismSummary {
  dots: number
  species: number
  x: number
  y: number
  /** How many dots of each type (index = dot type number). */
  byType: number[]
}

/** What an organism is made of, for the hover card: its dots counted by type, its kind and where it is. Null when it is not in the frame. */
export function describeOrganism(frame: EvolutionFrame, organismId: number): OrganismSummary | null {
  const byType = new Array<number>(12).fill(0)
  let dots = 0
  let sumX = 0
  let sumY = 0
  let species = 0
  for (let dotIndex = 0; dotIndex < frame.header.dotCount; dotIndex++) {
    if (dotOrganism(frame, dotIndex) !== organismId) continue
    const meta = dotMeta(frame, dotIndex)
    byType[metaDotType(meta)] = (byType[metaDotType(meta)] ?? 0) + 1
    species = metaSpecies(meta)
    sumX += dotX(frame, dotIndex)
    sumY += dotY(frame, dotIndex)
    dots++
  }
  return dots === 0 ? null : { dots, species, x: sumX / dots, y: sumY / dots, byType }
}
