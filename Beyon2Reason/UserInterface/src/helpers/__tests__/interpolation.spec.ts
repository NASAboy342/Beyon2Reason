import { describe, expect, it } from 'vitest'
import { blendAlpha, canBlend, createInterpBuffer, ensureInterpCapacity, interpolateUnits } from '../interpolation'
import { parseSnapshot, type SnapshotHeader } from '../snapshot'
import { makeSnapshot } from './testSnapshot'

const snap = (units: { x: number; y: number; team?: number }[], tick = 1) => parseSnapshot(makeSnapshot({ units, tick }))
const header = (tick: number, count: number): SnapshotHeader => ({ tick, count, lastTickMicros: 0, worldWidth: 1, worldHeight: 1, tickRateHz: 30, flags: 0 })

describe('blendAlpha', () => {
  it('goes 0 → 1 over one server interval and clamps', () => {
    expect(blendAlpha(1000, 1000, 30)).toBe(0)
    expect(blendAlpha(1000 + 1000 / 60, 1000, 30)).toBeCloseTo(0.5, 5)
    expect(blendAlpha(1000 + 1000 / 30 + 0.001, 1000, 30)).toBe(1)
    expect(blendAlpha(5000, 1000, 30)).toBe(1) // paused: the last snapshot just holds
    expect(blendAlpha(900, 1000, 30)).toBe(0) // clock skew
  })
})

describe('canBlend', () => {
  it('needs a previous snapshot of the same size, moving forward a little', () => {
    expect(canBlend(null, header(5, 10))).toBe(false)
    expect(canBlend(header(4, 10), header(5, 10))).toBe(true)
    expect(canBlend(header(4, 10), header(6, 10))).toBe(true) // one snapshot was skipped
    expect(canBlend(header(4, 10), header(5, 11))).toBe(false) // count changed
    expect(canBlend(header(40, 10), header(2, 10))).toBe(false) // reset: the tick went back
    expect(canBlend(header(5, 10), header(5, 10))).toBe(false) // same tick
    expect(canBlend(header(4, 10), header(60, 10))).toBe(false) // long gap
  })
})

describe('interpolateUnits', () => {
  const prev = snap([{ x: 0, y: 0, team: 1 }, { x: 100, y: 200, team: 2 }])
  const cur = snap([{ x: 10, y: 20, team: 1 }, { x: 200, y: 100, team: 3 }])

  it('blends positions linearly', () => {
    const out = createInterpBuffer(2)
    expect(interpolateUnits(prev.units, cur.units, 0.5, out)).toBe(2)
    expect(Array.from(out.f32.subarray(0, 2))).toEqual([5, 10])
    expect(Array.from(out.f32.subarray(3, 5))).toEqual([150, 150])
  })

  it('alpha 0 is the previous state, alpha 1 the current one', () => {
    const out = createInterpBuffer(2)
    interpolateUnits(prev.units, cur.units, 0, out)
    expect(Array.from(out.f32.subarray(0, 2))).toEqual([0, 0])
    interpolateUnits(prev.units, cur.units, 1, out)
    expect(Array.from(out.f32.subarray(0, 2))).toEqual([10, 20])
  })

  it('takes the team from the current snapshot, bit for bit', () => {
    const out = createInterpBuffer(2)
    interpolateUnits(prev.units, cur.units, 0.3, out)
    expect(out.u32[2]).toBe(1)
    expect(out.u32[5]).toBe(3)
  })

  it('draws the current snapshot as it is without a previous one', () => {
    const out = createInterpBuffer(2)
    interpolateUnits(null, cur.units, 0.2, out)
    expect(Array.from(out.f32.subarray(0, 2))).toEqual([10, 20])
    expect(out.u32[5]).toBe(3)
  })

  it('falls back to the current snapshot when the count changed', () => {
    const out = createInterpBuffer(3)
    const bigger = snap([{ x: 1, y: 1 }, { x: 2, y: 2 }, { x: 3, y: 3 }])
    expect(interpolateUnits(prev.units, bigger.units, 0.5, out)).toBe(3)
    expect(Array.from(out.f32.subarray(0, 2))).toEqual([1, 1])
  })

  it('returns 0 for an empty world', () => {
    expect(interpolateUnits(null, snap([]).units, 0.5, createInterpBuffer(1))).toBe(0)
  })

  it('does not allocate: the output buffer is reused', () => {
    const out = createInterpBuffer(2)
    const before = out.f32.buffer
    interpolateUnits(prev.units, cur.units, 0.5, out)
    expect(out.f32.buffer).toBe(before)
  })
})

describe('ensureInterpCapacity', () => {
  it('keeps the buffer when it is big enough and grows otherwise', () => {
    const b = createInterpBuffer(100)
    expect(ensureInterpCapacity(b, 100)).toBe(b)
    const bigger = ensureInterpCapacity(b, 1000)
    expect(bigger).not.toBe(b)
    expect(bigger.capacity).toBeGreaterThanOrEqual(1000)
  })
})
