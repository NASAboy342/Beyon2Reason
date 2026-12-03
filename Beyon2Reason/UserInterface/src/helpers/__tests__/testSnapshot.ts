/** Builds a snapshot exactly as the backend does (header 32 B + 12 B per unit, little-endian). Test helper only. */
export function makeSnapshot(opts: {
  tick?: number
  units: { x: number; y: number; team?: number }[]
  lastTickMicros?: number
  world?: number
  tickRateHz?: number
  flags?: number
}): ArrayBuffer {
  const n = opts.units.length
  const buf = new ArrayBuffer(32 + 12 * n)
  const v = new DataView(buf)
  v.setUint32(0, 0x50414e53, true)
  v.setUint32(4, opts.tick ?? 1, true)
  v.setUint32(8, n, true)
  v.setUint32(12, opts.lastTickMicros ?? 1000, true)
  v.setFloat32(16, opts.world ?? 4096, true)
  v.setFloat32(20, opts.world ?? 4096, true)
  v.setUint32(24, opts.tickRateHz ?? 30, true)
  v.setUint32(28, opts.flags ?? 0, true)
  opts.units.forEach((u, i) => {
    v.setFloat32(32 + i * 12, u.x, true)
    v.setFloat32(36 + i * 12, u.y, true)
    v.setUint32(40 + i * 12, u.team ?? 0, true)
  })
  return buf
}
