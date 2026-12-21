import { describe, expect, it } from 'vitest'
import { burst, playEvents, playToolEffect, ring, speciesColor, wake } from '../effects'
import { ParticlePool, PARTICLE_FLOATS, PARTICLE_KIND } from '../particles'

/** A repeatable "random": 0.1, 0.2 ... 0.9, 0.1 ... */
const sequence = () => {
  let index = 0
  return () => ((index++ % 9) + 1) / 10
}

describe('ParticlePool', () => {
  it('moves particles, slows them down and removes them when their life is over', () => {
    const pool = new ParticlePool(10)
    pool.emit({ x: 0, y: 0, vx: 10, vy: 0, life: 1, size0: 2, size1: 0, color: [1, 1, 1], drag: 0 })
    pool.step(0.5)
    const out = new Float32Array(PARTICLE_FLOATS * 10)
    expect(pool.write(out)).toBe(1)
    expect(out[0]).toBeCloseTo(5)
    expect(out[3]).toBeCloseTo(0.5)
    pool.step(0.6)
    expect(pool.count).toBe(0)
  })

  it('applies drag', () => {
    const pool = new ParticlePool(2)
    pool.emit({ x: 0, y: 0, vx: 100, life: 10, size0: 1, size1: 1, color: [1, 1, 1], drag: 2 })
    for (let step = 0; step < 10; step++) pool.step(0.1)
    const out = new Float32Array(PARTICLE_FLOATS)
    pool.write(out)
    expect(out[0]).toBeLessThan(50)
    expect(out[0]).toBeGreaterThan(30)
  })

  it('refuses new particles past its limit and keeps the others', () => {
    const pool = new ParticlePool(5)
    pool.setLimit(2)
    expect(pool.emit({ x: 1, y: 0, life: 1, size0: 1, size1: 1, color: [1, 1, 1] })).toBe(true)
    expect(pool.emit({ x: 2, y: 0, life: 1, size0: 1, size1: 1, color: [1, 1, 1] })).toBe(true)
    expect(pool.emit({ x: 3, y: 0, life: 1, size0: 1, size1: 1, color: [1, 1, 1] })).toBe(false)
    expect(pool.count).toBe(2)
    pool.setLimit(0)
    expect(pool.count).toBe(0)
    expect(pool.emit({ x: 3, y: 0, life: 1, size0: 1, size1: 1, color: [1, 1, 1] })).toBe(false)
  })

  it('keeps every survivor when some die (swap-remove does not skip one)', () => {
    const pool = new ParticlePool(10)
    for (let index = 0; index < 6; index++) pool.emit({ x: index, y: 0, life: index % 2 === 0 ? 0.1 : 5, size0: 1, size1: 1, color: [1, 1, 1], drag: 0 })
    pool.step(0.2)
    expect(pool.count).toBe(3)
    const out = new Float32Array(PARTICLE_FLOATS * 10)
    pool.write(out)
    expect([out[0], out[PARTICLE_FLOATS], out[2 * PARTICLE_FLOATS]].sort()).toEqual([1, 3, 5])
  })

  it('fades out and eases the size', () => {
    const pool = new ParticlePool(2)
    pool.emit({ x: 0, y: 0, life: 1, size0: 1, size1: 9, color: [1, 0, 0], alpha: 0.8, kind: PARTICLE_KIND.ring, drag: 0 })
    const out = new Float32Array(PARTICLE_FLOATS)
    pool.write(out)
    expect([out[2], out[7], out[8]]).toEqual([1, Math.fround(0.8), PARTICLE_KIND.ring])
    pool.step(0.9)
    pool.write(out)
    expect(out[2]).toBeGreaterThan(8)
    expect(out[7]).toBeLessThan(0.2)
  })

  it('writes no more than the buffer holds', () => {
    const pool = new ParticlePool(10)
    for (let index = 0; index < 10; index++) pool.emit({ x: 0, y: 0, life: 1, size0: 1, size1: 1, color: [1, 1, 1] })
    expect(pool.write(new Float32Array(PARTICLE_FLOATS * 3))).toBe(3)
  })
})

describe('effects', () => {
  it('colours a kind like the ring of its dots: distinct kinds differ, the same kind agrees', () => {
    expect(speciesColor(3)).toEqual(speciesColor(3))
    expect(speciesColor(3)).not.toEqual(speciesColor(4))
    for (const channel of speciesColor(7)) {
      expect(channel).toBeGreaterThanOrEqual(0)
      expect(channel).toBeLessThanOrEqual(1)
    }
  })

  it('bursts and rings emit what they say', () => {
    const pool = new ParticlePool(100, sequence())
    burst(pool, 10, 10, { count: 12, speed: 20, life: 1, size: 2, color: [1, 1, 1] })
    expect(pool.count).toBe(12)
    ring(pool, 10, 10, { radius: 8, life: 1, color: [1, 1, 1] })
    expect(pool.count).toBe(13)
  })

  it('a death is a ring, shards and lingering motes in the kind colour; a die-off asks for a shake', () => {
    const pool = new ParticlePool(500, sequence())
    expect(playEvents(pool, [{ kind: 'death', x: 5, y: 5, species: 2, dots: 4 }])).toBe(0)
    expect(pool.count).toBeGreaterThan(10)
    expect(playEvents(new ParticlePool(500, sequence()), [{ kind: 'dieOff', count: 12, x: 0, y: 0 }])).toBeGreaterThan(0)
  })

  it('keeps to the budget per kind so a storm of events cannot flood the pool', () => {
    const pool = new ParticlePool(5000, sequence())
    const hits = Array.from({ length: 500 }, () => ({ kind: 'hit' as const, x: 1, y: 1, species: 1 }))
    playEvents(pool, hits, { hit: 10, lost: 0, grown: 0, birth: 0, death: 0 })
    expect(pool.count).toBeLessThanOrEqual(10 * 6)
  })

  it('every tool has an effect, and only the big ones shake', () => {
    const shakes: Record<string, number> = {}
    for (const tool of ['select', 'addSource', 'removeSource', 'plant', 'grazer', 'hunter', 'creature', 'food', 'smite'] as const) {
      const pool = new ParticlePool(500, sequence())
      shakes[tool] = playToolEffect(pool, tool, 100, 100, 40)
      expect(pool.count, tool).toBeGreaterThan(0)
    }
    expect(shakes.smite).toBeGreaterThan(shakes.plant!)
    expect(shakes.plant).toBe(0)
  })

  it('a wake spark trails behind the way the dot faces', () => {
    const pool = new ParticlePool(5, sequence())
    wake(pool, 10, 10, 0, [1, 1, 1])
    pool.step(0.1)
    const out = new Float32Array(PARTICLE_FLOATS)
    pool.write(out)
    expect(out[0]).toBeLessThan(10 - 1)
  })
})
