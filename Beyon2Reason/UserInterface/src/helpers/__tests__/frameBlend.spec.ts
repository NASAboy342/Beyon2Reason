import { describe, expect, it } from 'vitest'
import { parseEvolutionFrame } from '../evolutionFrame'
import { blendDots, blendFactor, lerpAngle, writeBondSegments, BOND_FLOATS } from '../frameBlend'
import { makeEvolutionFrame } from './testEvolutionFrame'

const frame = (dots: { x: number; y: number; angle?: number; type?: number }[], bonds: [number, number][] = []) => parseEvolutionFrame(makeEvolutionFrame({ dots, bonds }))

describe('blendFactor', () => {
  it('runs from 0 to 1 over the time between the last two frames and stays in range', () => {
    expect(blendFactor(1000, 1000, 967)).toBe(0)
    expect(blendFactor(1016.5, 1000, 967)).toBeCloseTo(0.5, 1)
    expect(blendFactor(1100, 1000, 967)).toBe(1)
    expect(blendFactor(900, 1000, 967)).toBe(0)
  })

  it('does not trust an absurd interval (a stall, two frames in a burst)', () => {
    expect(blendFactor(1060, 1000, 0)).toBeCloseTo(0.5, 1) // capped at 120 ms
    expect(blendFactor(1005, 1000, 999)).toBeCloseTo(0.5, 1) // at least 10 ms
  })
})

describe('lerpAngle', () => {
  it('takes the short way round', () => {
    expect(lerpAngle(0.1, 6.2, 0.5)).toBeCloseTo(0.0084, 3)
    expect(lerpAngle(0, 1, 0.25)).toBeCloseTo(0.25)
  })
})

describe('blendDots', () => {
  it('puts matched dots part of the way between their two places and leaves the rest', () => {
    const previous = frame([{ x: 0, y: 0, angle: 0 }, { x: 100, y: 100 }])
    const latest = frame([{ x: 10, y: 20, angle: 1 }, { x: 5, y: 5 }])
    const out = new Float32Array(10)
    blendDots(out, latest, previous, Int32Array.from([0, -1]), 0.5)
    expect([out[0], out[1], out[2]]).toEqual([5, 10, 0.5])
    expect([out[5], out[6]]).toEqual([5, 5])
  })

  it('draws the latest frame as it is at amount 1, without a previous frame, or when a dot jumped', () => {
    const previous = frame([{ x: 0, y: 0 }, { x: 0, y: 0 }])
    const latest = frame([{ x: 10, y: 10 }, { x: 500, y: 500 }])
    const out = new Float32Array(10)
    blendDots(out, latest, previous, Int32Array.from([0, 1]), 1)
    expect(out[0]).toBe(10)
    blendDots(out, latest, null, null, 0.5)
    expect(out[0]).toBe(10)
    blendDots(out, latest, previous, Int32Array.from([0, 1]), 0.5)
    expect(out[0]).toBe(5)
    expect(out[5]).toBe(500) // 700 units away: not the same dot
  })
})

describe('writeBondSegments', () => {
  it('writes both ends and how much the bond is stretched', () => {
    const radii = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]
    const f = frame([{ x: 0, y: 0 }, { x: 2.1, y: 0 }, { x: 0, y: 4.2 }], [[1, 0], [2, 0]])
    const out = new Float32Array(2 * BOND_FLOATS)
    writeBondSegments(out, f.dotWords, f.dotMeta, f.bonds, 2, radii)
    expect([out[0], out[1], out[2], out[3]]).toEqual([2.1, 0, 0, 0].map(Math.fround))
    expect(out[4]).toBeCloseTo(0, 4)
    expect(out[BOND_FLOATS + 4]).toBeCloseTo(1, 4)
  })
})
