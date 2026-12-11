import { describe, expect, it } from 'vitest'
import { formatNumber, linearScale, nearestIndex, niceTicks } from '../chart'

describe('niceTicks', () => {
  it('uses round steps that cover the range', () => {
    const t = niceTicks(0, 10, 5)
    expect(t[0]).toBeGreaterThanOrEqual(0)
    expect(t[t.length - 1]).toBeLessThanOrEqual(10)
    expect(t).toEqual([0, 2, 4, 6, 8, 10])
  })

  it('works for small and negative ranges', () => {
    expect(niceTicks(0.35, 0.53, 5).every((v) => v >= 0.35 - 1e-9 && v <= 0.53 + 1e-9)).toBe(true)
    expect(niceTicks(-1, 1, 5)).toContain(0)
  })

  it('handles a flat range and bad input', () => {
    expect(niceTicks(3, 3, 5).length).toBeGreaterThan(1)
    expect(niceTicks(Number.NaN, 1)).toEqual([])
    expect(niceTicks(0, 0, 5).length).toBeGreaterThan(1)
  })

  it('is ascending with no float noise', () => {
    const t = niceTicks(0.1, 0.9, 5)
    expect(t).toEqual([...t].sort((a, b) => a - b))
    expect(t.every((v) => String(v).length < 8)).toBe(true)
  })
})

describe('linearScale', () => {
  it('maps the domain onto the range (also reversed, for y axes)', () => {
    const y = linearScale(0, 10, 100, 0)
    expect(y(0)).toBe(100)
    expect(y(10)).toBe(0)
    expect(y(5)).toBe(50)
  })

  it('maps a zero-width domain to the middle', () => {
    expect(linearScale(5, 5, 0, 100)(5)).toBe(50)
  })
})

describe('nearestIndex', () => {
  const xs = [1, 2, 4, 8, 16]
  it('finds the closest entry', () => {
    expect(nearestIndex(xs, 0)).toBe(0)
    expect(nearestIndex(xs, 2.9)).toBe(1)
    expect(nearestIndex(xs, 3.1)).toBe(2)
    expect(nearestIndex(xs, 100)).toBe(4)
  })
  it('handles empty and single lists', () => {
    expect(nearestIndex([], 1)).toBe(-1)
    expect(nearestIndex([7], 100)).toBe(0)
  })
})

describe('formatNumber', () => {
  it('keeps enough digits to tell neighbours apart', () => {
    expect(formatNumber(0)).toBe('0')
    expect(formatNumber(4493.2)).toBe('4,493')
    expect(formatNumber(123.456)).toBe('123.5')
    expect(formatNumber(1.2345)).toBe('1.23')
    expect(formatNumber(0.5246)).toBe('0.525')
    expect(formatNumber(0.000612)).toBe('0.00061')
    expect(formatNumber(0.0000123)).toBe('1.2e-5')
    expect(formatNumber(Number.NaN)).toBe('—')
  })
})
