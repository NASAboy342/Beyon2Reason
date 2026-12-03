import { describe, expect, it } from 'vitest'
import { isPaused, parseSnapshot, SnapshotError } from '../snapshot'
import { makeSnapshot } from './testSnapshot'

describe('parseSnapshot', () => {
  it('reads the header and the units', () => {
    const buf = makeSnapshot({ tick: 42, lastTickMicros: 777, world: 1024, tickRateHz: 60, flags: 1, units: [{ x: 1.5, y: 2.5, team: 3 }, { x: 10, y: 20, team: 1 }] })
    const s = parseSnapshot(buf)
    expect(s.header).toEqual({ tick: 42, count: 2, lastTickMicros: 777, worldWidth: 1024, worldHeight: 1024, tickRateHz: 60, flags: 1 })
    expect(Array.from(s.units.f32.subarray(0, 2))).toEqual([1.5, 2.5])
    expect(s.units.u32[2]! & 0xff).toBe(3)
    expect(s.units.f32[3]).toBe(10)
    expect(s.units.u32[5]).toBe(1)
    expect(isPaused(s.header)).toBe(true)
  })

  it('exposes views over the same memory (no copy)', () => {
    const buf = makeSnapshot({ units: [{ x: 5, y: 6 }] })
    const s = parseSnapshot(buf)
    expect(s.units.f32.buffer).toBe(buf)
    expect(s.units.f32.byteOffset).toBe(32)
    expect(s.units.f32.length).toBe(3)
  })

  it('accepts an empty world', () => {
    const s = parseSnapshot(makeSnapshot({ units: [] }))
    expect(s.header.count).toBe(0)
    expect(s.units.f32.length).toBe(0)
  })

  it('rejects a buffer shorter than the header', () => {
    expect(() => parseSnapshot(new ArrayBuffer(10))).toThrow(SnapshotError)
  })

  it('rejects a wrong magic', () => {
    const buf = makeSnapshot({ units: [] })
    new DataView(buf).setUint32(0, 0xdeadbeef, true)
    expect(() => parseSnapshot(buf)).toThrow(/magic/)
  })

  it('rejects a truncated unit block', () => {
    const buf = makeSnapshot({ units: [{ x: 1, y: 1 }, { x: 2, y: 2 }] })
    expect(() => parseSnapshot(buf.slice(0, buf.byteLength - 1))).toThrow(/truncated/)
  })

  it('a count that would overflow the buffer is rejected, not read out of bounds', () => {
    const buf = makeSnapshot({ units: [{ x: 1, y: 1 }] })
    new DataView(buf).setUint32(8, 1_000_000, true)
    expect(() => parseSnapshot(buf)).toThrow(SnapshotError)
  })

  it('the paused flag is bit 0 only', () => {
    expect(isPaused(parseSnapshot(makeSnapshot({ units: [], flags: 0 })).header)).toBe(false)
    expect(isPaused(parseSnapshot(makeSnapshot({ units: [], flags: 2 })).header)).toBe(false)
  })
})
