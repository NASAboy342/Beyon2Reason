import { describe, expect, it } from 'vitest'
import { budgetPercent, megabytesPerSec, StatsTracker } from '../simStats'

describe('StatsTracker', () => {
  it('turns one second of counters into rates', () => {
    const s = new StatsTracker()
    s.recordFrame(0) // starts the window
    for (let i = 0; i < 30; i++) s.recordSnapshot(i * 33, 120_032, 2000)
    for (let i = 1; i <= 60; i++) s.recordFrame(i * (1000 / 60)) // the frame at 1000 ms closes the window
    expect(s.fps).toBeGreaterThan(55)
    expect(s.fps).toBeLessThan(65)
    expect(s.snapshotsPerSec).toBeCloseTo(30, 0)
    expect(megabytesPerSec(s.bytesPerSec)).toBeCloseTo((30 * 120_032) / 1024 / 1024, 1)
    expect(s.serverTickMs).toBeCloseTo(2, 5)
  })

  it('keeps the last value until a window completes', () => {
    const s = new StatsTracker()
    s.recordFrame(0)
    s.recordSnapshot(100, 1000, 5000)
    expect(s.snapshotsPerSec).toBe(0)
    expect(s.serverTickMs).toBe(0)
  })

  it('rates fall to zero when nothing arrives (refresh from a timer)', () => {
    const s = new StatsTracker()
    s.recordFrame(0)
    for (let i = 0; i < 30; i++) s.recordSnapshot(i * 30, 1000, 1000)
    s.recordFrame(1000)
    expect(s.snapshotsPerSec).toBeGreaterThan(0)
    s.refresh(2100)
    expect(s.snapshotsPerSec).toBe(0)
    expect(s.bytesPerSec).toBe(0)
    expect(s.serverTickMs).toBe(1) // the mean is kept: no new samples to replace it
  })
})

describe('budgetPercent', () => {
  it('100 % means the tick took as long as the time between ticks', () => {
    expect(budgetPercent(1000 / 30, 30)).toBeCloseTo(100, 5)
    expect(budgetPercent(16.67, 30)).toBeCloseTo(50, 0)
    expect(budgetPercent(110, 30)).toBeGreaterThan(300)
    expect(budgetPercent(5, 0)).toBe(0)
  })
})
