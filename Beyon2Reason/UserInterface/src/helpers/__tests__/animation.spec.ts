import { describe, expect, it } from 'vitest'
import { createUnitMotion, ensureMotionCapacity, MOVING_DISTANCE, turnShownHeadings, updateUnitMotion } from '../animation'
import type { Units } from '../snapshot'

function unitsAt(positions: [number, number][]): Units {
  const buffer = new ArrayBuffer(positions.length * 12)
  const f32 = new Float32Array(buffer)
  positions.forEach(([x, y], index) => {
    f32[index * 3] = x
    f32[index * 3 + 1] = y
  })
  return { count: positions.length, f32, u32: new Uint32Array(buffer) }
}

describe('unit motion', () => {
  it('faces the way a unit moved and reports how far', () => {
    const motion = createUnitMotion(4)
    updateUnitMotion(unitsAt([[0, 0], [0, 0]]), unitsAt([[1, 0], [0, 2]]), motion)
    expect(motion.data[0]).toBeCloseTo(0)
    expect(motion.data[1]).toBeCloseTo(1)
    expect(motion.data[2]).toBeCloseTo(Math.PI / 2) // world y grows downwards: +y is clockwise on screen
    expect(motion.data[3]).toBeCloseTo(2)
  })

  it('keeps the heading of a unit that stands still, and reports no movement', () => {
    const motion = createUnitMotion(2)
    updateUnitMotion(unitsAt([[0, 0]]), unitsAt([[0, 1]]), motion)
    const heading = motion.data[0]!
    updateUnitMotion(unitsAt([[0, 1]]), unitsAt([[0, 1 + MOVING_DISTANCE / 2]]), motion)
    expect(motion.data[0]).toBe(heading)
    expect(motion.data[1]).toBe(0)
  })

  it('does not call a teleport walking', () => {
    const motion = createUnitMotion(2)
    updateUnitMotion(unitsAt([[0, 0]]), unitsAt([[1000, 0]]), motion)
    expect(motion.data[1]).toBe(0)
    expect(motion.data[0]).toBe(0)
  })

  it('has no movement when there is no earlier snapshot or the unit count changed', () => {
    const motion = createUnitMotion(3)
    updateUnitMotion(null, unitsAt([[5, 5]]), motion)
    expect(motion.data[1]).toBe(0)
    updateUnitMotion(unitsAt([[0, 0]]), unitsAt([[3, 0], [9, 9]]), motion)
    expect(motion.data[1]).toBe(0)
  })

  it('grows and keeps what it had', () => {
    const motion = createUnitMotion(2)
    motion.data[0] = 1.5
    const bigger = ensureMotionCapacity(motion, 100)
    expect(bigger.data.length).toBeGreaterThanOrEqual(200)
    expect(bigger.data[0]).toBe(1.5)
    expect(ensureMotionCapacity(bigger, 50)).toBe(bigger)
  })

  it('swings the shown heading toward the real one at a limited rate, the short way round', () => {
    const motion = createUnitMotion(1)
    motion.shown[0] = Math.PI - 0.1
    motion.data[0] = -Math.PI + 0.1 // a short way over the +-180 degree mark
    turnShownHeadings(motion, 1, 0.01)
    expect(motion.shown[0]).toBeGreaterThan(Math.PI - 0.1) // it turned further positive, not back through zero
    motion.shown[0] = 0
    motion.data[0] = 0.5
    turnShownHeadings(motion, 1, 1)
    expect(motion.shown[0]).toBe(0.5)
  })

  it('copies the speed for the shader', () => {
    const motion = createUnitMotion(1)
    motion.data[1] = 2.5
    turnShownHeadings(motion, 1, 0.016)
    expect(motion.shown[1]).toBe(2.5)
  })
})
