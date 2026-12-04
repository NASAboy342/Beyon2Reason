import { describe, expect, it } from 'vitest'
import {
  blockAround, circleStroke, fillOutline, formationFromStroke, FORMATION_SPACING, isClosedStroke, lineStroke, pointsAlongPath, simplifyStroke,
  spreadAlongStroke, strokeLength, type Point,
} from '../formation'

const bounds = { width: 4096, height: 4096 }
const from = { x: 0, y: 500 }
const nearestNeighbourDistance = (places: Point[]) =>
  Math.min(...places.map((place, index) => Math.min(...places.filter((_, other) => other !== index).map((other) => Math.hypot(place.x - other.x, place.y - other.y)))))

describe('formation', () => {
  it('measures a stroke', () => {
    expect(strokeLength([{ x: 0, y: 0 }, { x: 3, y: 4 }, { x: 3, y: 10 }])).toBe(11)
    expect(strokeLength([])).toBe(0)
  })

  it('tells a loop from a line', () => {
    const line = [{ x: 0, y: 0 }, { x: 100, y: 0 }, { x: 200, y: 0 }, { x: 300, y: 0 }]
    expect(isClosedStroke(line)).toBe(false)
    expect(isClosedStroke(circleStroke({ x: 500, y: 500 }, 20))).toBe(true)
    expect(isClosedStroke([{ x: 0, y: 0 }, { x: 5, y: 0 }])).toBe(false) // too short to enclose anything
  })

  it('puts points evenly along a path, both ends included', () => {
    const points = pointsAlongPath([{ x: 0, y: 0 }, { x: 100, y: 0 }], 5).map((entry) => entry.point.x)
    expect(points).toEqual([0, 25, 50, 75, 100])
    expect(pointsAlongPath([{ x: 0, y: 0 }, { x: 100, y: 0 }], 1)[0]!.point.x).toBe(50)
  })

  it('follows the corners of a path', () => {
    const corner = pointsAlongPath([{ x: 0, y: 0 }, { x: 100, y: 0 }, { x: 100, y: 100 }], 3)
    expect(corner[1]!.point).toEqual({ x: 100, y: 0 })
    expect(corner[2]!.point).toEqual({ x: 100, y: 100 })
  })

  it('makes a compact block that is centred and has room for every unit', () => {
    const block = blockAround({ x: 1000, y: 1000 }, 10)
    expect(block).toHaveLength(10)
    expect(nearestNeighbourDistance(block)).toBeGreaterThanOrEqual(FORMATION_SPACING - 0.001)
    const meanX = block.reduce((sum, place) => sum + place.x, 0) / block.length
    expect(Math.abs(meanX - 1000)).toBeLessThan(FORMATION_SPACING)
  })

  it('spreads the units over the whole drawn line when they fit in one row', () => {
    const places = spreadAlongStroke([{ x: 1000, y: 1000 }, { x: 1400, y: 1000 }], 5, from)
    expect(places.map((place) => place.x)).toEqual([1000, 1100, 1200, 1300, 1400])
    expect(places.every((place) => place.y === 1000)).toBe(true)
  })

  it('adds rows on the side the units come from when the line is too short for them', () => {
    // 100 units long = 4 per row at 26 spacing; 10 units need 3 rows
    const places = spreadAlongStroke([{ x: 1000, y: 1000 }, { x: 1100, y: 1000 }], 10, { x: 1050, y: 700 })
    expect(places).toHaveLength(10)
    const rowsY = [...new Set(places.map((place) => Math.round(place.y)))].sort((first, second) => first - second)
    expect(rowsY.length).toBeGreaterThanOrEqual(3)
    expect(Math.min(...rowsY)).toBeLessThan(1000) // the extra rows are on the side of the units (above: y 700)
    expect(Math.max(...rowsY)).toBe(1000)
    expect(nearestNeighbourDistance(places)).toBeGreaterThanOrEqual(FORMATION_SPACING - 1)
  })

  it('fills a closed outline evenly, inside it, with exactly the number of units', () => {
    const outline = circleStroke({ x: 2000, y: 2000 }, 40)
    const places = fillOutline(outline, 40)
    expect(places).toHaveLength(40)
    const radius = Math.hypot(outline[0]!.x - 2000, outline[0]!.y - 2000)
    expect(places.every((place) => Math.hypot(place.x - 2000, place.y - 2000) <= radius + 1)).toBe(true)
    expect(nearestNeighbourDistance(places)).toBeGreaterThanOrEqual(FORMATION_SPACING * 0.9)
  })

  it('falls back to a block when the outline is too small for the units', () => {
    const tiny = [{ x: 0, y: 0 }, { x: 30, y: 0 }, { x: 30, y: 30 }, { x: 0, y: 30 }, { x: 0, y: 0 }]
    expect(fillOutline(tiny, 30)).toHaveLength(30)
  })

  it('gives a click a block around it', () => {
    const places = formationFromStroke([{ x: 700, y: 800 }], 6, from, bounds)
    expect(places).toHaveLength(6)
    expect(Math.abs(places.reduce((sum, place) => sum + place.x, 0) / 6 - 700)).toBeLessThan(FORMATION_SPACING)
  })

  it('always returns exactly one place per unit, whatever was drawn', () => {
    const strokes: Point[][] = [
      [{ x: 100, y: 100 }],
      [{ x: 100, y: 100 }, { x: 600, y: 140 }],
      [{ x: 100, y: 100 }, { x: 400, y: 100 }, { x: 400, y: 400 }, { x: 100, y: 400 }, { x: 105, y: 110 }],
      circleStroke({ x: 800, y: 800 }, 50),
    ]
    for (const stroke of strokes) {
      for (const count of [1, 2, 7, 33, 120]) expect(formationFromStroke(stroke, count, from, bounds)).toHaveLength(count)
    }
    expect(formationFromStroke([], 5, from, bounds)).toEqual([])
    expect(formationFromStroke([{ x: 1, y: 1 }], 0, from, bounds)).toEqual([])
  })

  it('keeps the places inside the map', () => {
    const places = formationFromStroke([{ x: -300, y: 4400 }, { x: 5000, y: 4400 }], 12, from, bounds)
    for (const place of places) {
      expect(place.x).toBeGreaterThanOrEqual(0)
      expect(place.x).toBeLessThanOrEqual(bounds.width - 1)
      expect(place.y).toBeLessThanOrEqual(bounds.height - 1)
    }
  })

  it('draws the menu line across the way the units come from', () => {
    const [first, second] = lineStroke({ x: 1000, y: 1000 }, { x: 0, y: 1000 }, 10)
    expect(first!.x).toBeCloseTo(1000)
    expect(second!.x).toBeCloseTo(1000)
    expect(Math.abs(first!.y - second!.y)).toBeCloseTo(10 * FORMATION_SPACING)
  })

  it('thins a stroke but keeps its end', () => {
    const dense = Array.from({ length: 101 }, (_, index) => ({ x: index, y: 0 }))
    const thin = simplifyStroke(dense, 10)
    expect(thin.length).toBeLessThan(15)
    expect(thin[thin.length - 1]).toEqual({ x: 100, y: 0 })
  })
})
