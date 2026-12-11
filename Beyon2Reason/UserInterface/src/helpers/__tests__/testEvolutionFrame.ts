/** Builds an evolution frame exactly as the backend does (Helper/EvolutionSnapshotLayout.cs). Test helper only. */
export interface TestDot {
  x: number
  y: number
  angle?: number
  type?: number
  healthSteps?: number
  loose?: boolean
  species?: number
  organism?: number
}

export function makeEvolutionFrame(opts: {
  tick?: number
  dots?: TestDot[]
  bonds?: [number, number][]
  photons?: [number, number][]
  sources?: [number, number][]
  world?: number
  paused?: boolean
  speed?: number
  lastTickMicros?: number
}): ArrayBuffer {
  const dots = opts.dots ?? []
  const bonds = opts.bonds ?? []
  const photons = opts.photons ?? []
  const sources = opts.sources ?? []
  const buffer = new ArrayBuffer(48 + dots.length * 20 + bonds.length * 8 + (photons.length + sources.length) * 8)
  const view = new DataView(buffer)
  view.setUint32(0, 0x4c4f5645, true)
  view.setUint32(4, opts.tick ?? 1, true)
  view.setUint32(8, dots.length, true)
  view.setUint32(12, bonds.length, true)
  view.setUint32(16, photons.length, true)
  view.setUint32(20, sources.length, true)
  view.setUint32(24, opts.lastTickMicros ?? 1500, true)
  view.setFloat32(28, opts.world ?? 900, true)
  view.setFloat32(32, opts.world ?? 900, true)
  view.setUint32(36, 30, true)
  view.setUint32(40, opts.paused ? 1 : 0, true)
  view.setUint32(44, opts.speed ?? 1, true)
  let offset = 48
  for (const dot of dots) {
    view.setFloat32(offset, dot.x, true)
    view.setFloat32(offset + 4, dot.y, true)
    view.setFloat32(offset + 8, dot.angle ?? 0, true)
    const meta = ((dot.type ?? 0) & 31) | (((dot.healthSteps ?? 7) & 7) << 5) | (dot.loose ? 1 << 8 : 0) | (((dot.species ?? 1) & 0xffff) << 16)
    view.setUint32(offset + 12, meta >>> 0, true)
    view.setUint32(offset + 16, dot.loose ? 0xffffffff : (dot.organism ?? 1), true)
    offset += 20
  }
  for (const [child, parent] of bonds) {
    view.setUint32(offset, child, true)
    view.setUint32(offset + 4, parent, true)
    offset += 8
  }
  for (const [x, y] of [...photons, ...sources]) {
    view.setFloat32(offset, x, true)
    view.setFloat32(offset + 4, y, true)
    offset += 8
  }
  return buffer
}
