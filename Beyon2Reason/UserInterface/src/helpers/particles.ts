/**
 * A pool of short-lived glow sprites (rings, sparks, shards, motes) simulated on the CPU and drawn by one instanced call.
 * Struct-of-arrays in typed arrays, swap-remove on death: no allocation while it runs. `random` is injectable so tests are exact.
 */
export const PARTICLE_KIND = { glow: 0, ring: 1, shard: 2, plus: 3 } as const

export interface ParticleSpec {
  x: number
  y: number
  vx?: number
  vy?: number
  /** Seconds it lives. */
  life: number
  /** Size (world units) at birth and at death. */
  size0: number
  size1: number
  color: readonly [number, number, number]
  /** Opacity at birth (it fades to 0 over the life). */
  alpha?: number
  kind?: number
  /** Share of the speed lost per second. */
  drag?: number
}

const FIELDS = 14
const X = 0
const Y = 1
const VX = 2
const VY = 3
const AGE = 4
const LIFE = 5
const SIZE0 = 6
const SIZE1 = 7
const RED = 8
const GREEN = 9
const BLUE = 10
const ALPHA = 11
const KIND = 12
const DRAG = 13

/** Floats written per particle by `write`: x, y, size, progress (0..1), r, g, b, alpha, kind. */
export const PARTICLE_FLOATS = 9

export class ParticlePool {
  private readonly data: Float32Array
  private alive = 0
  private limit: number

  constructor(readonly capacity: number, private readonly random: () => number = Math.random) {
    this.data = new Float32Array(capacity * FIELDS)
    this.limit = capacity
  }

  get count(): number {
    return this.alive
  }

  /** How many may be alive at once (at most the capacity). Lowering it kills the oldest-added ones at once. */
  setLimit(limit: number): void {
    this.limit = Math.max(0, Math.min(this.capacity, limit))
    if (this.alive > this.limit) this.alive = this.limit
  }

  get maximum(): number {
    return this.limit
  }

  clear(): void {
    this.alive = 0
  }

  /** A random number in 0..1 from the pool's source (the emitters use it so a seeded pool is repeatable). */
  rand(): number {
    return this.random()
  }

  emit(spec: ParticleSpec): boolean {
    if (this.alive >= this.limit) return false
    const base = this.alive * FIELDS
    const d = this.data
    d[base + X] = spec.x
    d[base + Y] = spec.y
    d[base + VX] = spec.vx ?? 0
    d[base + VY] = spec.vy ?? 0
    d[base + AGE] = 0
    d[base + LIFE] = Math.max(0.01, spec.life)
    d[base + SIZE0] = spec.size0
    d[base + SIZE1] = spec.size1
    d[base + RED] = spec.color[0]
    d[base + GREEN] = spec.color[1]
    d[base + BLUE] = spec.color[2]
    d[base + ALPHA] = spec.alpha ?? 1
    d[base + KIND] = spec.kind ?? PARTICLE_KIND.glow
    d[base + DRAG] = spec.drag ?? 2
    this.alive++
    return true
  }

  step(seconds: number): void {
    const d = this.data
    let index = 0
    while (index < this.alive) {
      const base = index * FIELDS
      d[base + AGE] = d[base + AGE]! + seconds
      if (d[base + AGE]! >= d[base + LIFE]!) {
        // swap-remove: the last particle takes this place (and is stepped on the next turn of the loop)
        this.alive--
        if (index < this.alive) d.copyWithin(base, this.alive * FIELDS, this.alive * FIELDS + FIELDS)
        continue
      }
      const keep = Math.exp(-d[base + DRAG]! * seconds)
      d[base + VX] = d[base + VX]! * keep
      d[base + VY] = d[base + VY]! * keep
      d[base + X] = d[base + X]! + d[base + VX]! * seconds
      d[base + Y] = d[base + Y]! + d[base + VY]! * seconds
      index++
    }
  }

  /** Writes the render records (see PARTICLE_FLOATS) and returns how many. Size eases from size0 to size1; opacity fades out with the square of the life used. */
  write(out: Float32Array): number {
    const d = this.data
    const count = Math.min(this.alive, Math.floor(out.length / PARTICLE_FLOATS))
    for (let index = 0; index < count; index++) {
      const base = index * FIELDS
      const progress = d[base + AGE]! / d[base + LIFE]!
      const eased = 1 - (1 - progress) * (1 - progress)
      const target = index * PARTICLE_FLOATS
      out[target] = d[base + X]!
      out[target + 1] = d[base + Y]!
      out[target + 2] = d[base + SIZE0]! + (d[base + SIZE1]! - d[base + SIZE0]!) * eased
      out[target + 3] = progress
      out[target + 4] = d[base + RED]!
      out[target + 5] = d[base + GREEN]!
      out[target + 6] = d[base + BLUE]!
      out[target + 7] = d[base + ALPHA]! * (1 - progress * progress)
      out[target + 8] = d[base + KIND]!
    }
    return count
  }
}
