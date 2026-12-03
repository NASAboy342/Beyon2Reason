import { describe, expect, it } from 'vitest'
import { createInterpBuffer } from '../interpolation'
import { SimFeed } from '../simFeed'
import { SnapshotError } from '../snapshot'
import { makeSnapshot } from './testSnapshot'

describe('SimFeed', () => {
  it('draws the first snapshot as it is', () => {
    const feed = new SimFeed()
    const out = createInterpBuffer(2)
    feed.push(makeSnapshot({ tick: 1, units: [{ x: 10, y: 10 }, { x: 20, y: 20 }] }), 1000)
    expect(feed.count).toBe(2)
    expect(feed.frame(1005, out)).toBe(2)
    expect(out.f32[0]).toBe(10)
  })

  it('then blends from the previous to the newest over one server interval', () => {
    const feed = new SimFeed()
    const out = createInterpBuffer(1)
    feed.push(makeSnapshot({ tick: 1, units: [{ x: 0, y: 0 }] }), 1000)
    feed.push(makeSnapshot({ tick: 2, units: [{ x: 30, y: 60 }] }), 1100)
    feed.frame(1100, out)
    expect(out.f32[0]).toBe(0) // just arrived: still showing the previous state
    feed.frame(1100 + 1000 / 60, out)
    expect(out.f32[0]).toBeCloseTo(15, 4)
    feed.frame(1100 + 100, out)
    expect(out.f32[0]).toBe(30)
  })

  it('a reset (tick goes back) is not blended', () => {
    const feed = new SimFeed()
    const out = createInterpBuffer(1)
    feed.push(makeSnapshot({ tick: 200, units: [{ x: 0, y: 0 }] }), 1000)
    feed.push(makeSnapshot({ tick: 1, units: [{ x: 500, y: 500 }] }), 1100)
    feed.frame(1100, out)
    expect(out.f32[0]).toBe(500)
  })

  it('keeps the previous state when a bad buffer arrives', () => {
    const feed = new SimFeed()
    feed.push(makeSnapshot({ tick: 1, units: [{ x: 1, y: 1 }] }), 1000)
    expect(() => feed.push(new ArrayBuffer(5), 1100)).toThrow(SnapshotError)
    expect(feed.count).toBe(1)
    expect(feed.header?.tick).toBe(1)
  })

  it('counts snapshots and bytes in the stats', () => {
    const feed = new SimFeed()
    feed.stats.recordFrame(0)
    for (let i = 0; i < 10; i++) feed.push(makeSnapshot({ tick: i + 1, units: [{ x: 0, y: 0 }], lastTickMicros: 3000 }), i * 100)
    feed.stats.recordFrame(1000)
    expect(feed.stats.snapshotsPerSec).toBeCloseTo(10, 0)
    expect(feed.stats.serverTickMs).toBeCloseTo(3, 5)
  })

  it('has nothing to draw before the first snapshot, and after clear()', () => {
    const feed = new SimFeed()
    const out = createInterpBuffer(1)
    expect(feed.frame(0, out)).toBe(0)
    feed.push(makeSnapshot({ units: [{ x: 1, y: 1 }] }), 0)
    feed.clear()
    expect(feed.count).toBe(0)
    expect(feed.header).toBeNull()
  })
})
