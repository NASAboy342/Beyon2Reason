import { describe, expect, it } from 'vitest'
import { cellIndexOf, countDotsPerCell, dotGridLayout, occupancyAlpha } from '../dotGrid'

describe('dotGridLayout', () => {
  it('covers the world with whole cells', () => {
    expect(dotGridLayout(900, 900, 100)).toEqual({ cellSize: 100, columns: 9, rows: 9 })
    expect(dotGridLayout(950, 400, 100)).toEqual({ cellSize: 100, columns: 10, rows: 4 })
  })
  it('is null while the cell side is unknown', () => {
    expect(dotGridLayout(900, 900, 0)).toBeNull()
    expect(dotGridLayout(900, 900, Number.NaN)).toBeNull()
    expect(dotGridLayout(0, 900, 100)).toBeNull()
  })
})

describe('cellIndexOf', () => {
  const layout = dotGridLayout(300, 200, 100)!
  it('is row-major from the top-left', () => {
    expect(cellIndexOf(layout, 10, 10)).toBe(0)
    expect(cellIndexOf(layout, 150, 10)).toBe(1)
    expect(cellIndexOf(layout, 10, 150)).toBe(3)
    expect(cellIndexOf(layout, 299, 199)).toBe(5)
  })
  it('puts a dot on a border in the next cell, and one outside the world in the nearest edge cell', () => {
    expect(cellIndexOf(layout, 100, 0)).toBe(1)
    expect(cellIndexOf(layout, -5, -5)).toBe(0)
    expect(cellIndexOf(layout, 999, 999)).toBe(5)
  })
})

describe('countDotsPerCell', () => {
  const layout = dotGridLayout(200, 200, 100)!
  // x, y, angle, meta, organism per dot
  const words = new Float32Array([10, 10, 0, 0, 0, 20, 30, 0, 0, 0, 150, 10, 0, 0, 0, 150, 150, 0, 0, 0, 999, 999, 0, 0, 0])
  it('counts every dot once, so the cells add up to the dot count', () => {
    const counts = countDotsPerCell(words, 5, layout)
    expect(Array.from(counts)).toEqual([2, 1, 0, 2])
    expect(counts.reduce((sum, count) => sum + count, 0)).toBe(5)
  })
  it('only reads dotCount dots and reuses the buffer it is given', () => {
    const first = countDotsPerCell(words, 5, layout)
    const second = countDotsPerCell(words, 2, layout, first)
    expect(second).toBe(first)
    expect(Array.from(second)).toEqual([2, 0, 0, 0])
  })
})

describe('occupancyAlpha', () => {
  it('leaves empty cells clear and grows with the count', () => {
    expect(occupancyAlpha(0, 10)).toBe(0)
    expect(occupancyAlpha(1, 10)).toBeLessThan(occupancyAlpha(10, 10))
    expect(occupancyAlpha(50, 10)).toBe(occupancyAlpha(10, 10))
  })
})
