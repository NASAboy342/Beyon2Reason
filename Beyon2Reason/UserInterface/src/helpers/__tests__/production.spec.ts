import { describe, expect, it } from 'vitest'
import { formatEta, formatProgress, parseProductionFrame, queuedUnitCount, reportOfFactory } from '../production'

const frame = {
  type: 'production',
  tick: 240,
  factories: [
    {
      unitIndex: 7,
      team: 0,
      currentUnitTypeIdentifier: 'raider',
      progress: 0.42,
      secondsLeft: 10.4,
      isWaitingForResources: false,
      queue: [{ unitTypeIdentifier: 'raider', count: 2 }, { unitTypeIdentifier: 'artilleryTank', count: 1 }],
    },
  ],
}

describe('production frame', () => {
  it('reads what the server sends', () => {
    const parsed = parseProductionFrame(frame)!
    expect(parsed.tick).toBe(240)
    expect(parsed.factories[0]!.currentUnitTypeIdentifier).toBe('raider')
    expect(queuedUnitCount(parsed.factories[0]!)).toBe(3)
    expect(reportOfFactory(parsed, 7)!.progress).toBe(0.42)
    expect(reportOfFactory(parsed, 8)).toBeNull()
    expect(reportOfFactory(null, 7)).toBeNull()
  })

  it('ignores frames of another shape', () => {
    expect(parseProductionFrame(null)).toBeNull()
    expect(parseProductionFrame({ type: 'economy' })).toBeNull()
    expect(parseProductionFrame({ type: 'production', tick: 1, factories: [{ unitIndex: 'x', progress: 0, queue: [] }] })).toBeNull()
  })

  it('keeps progress between 0 and 1 and tolerates a missing eta', () => {
    const parsed = parseProductionFrame({ ...frame, factories: [{ ...frame.factories[0], progress: 1.7, secondsLeft: null }] })!
    expect(parsed.factories[0]!.progress).toBe(1)
    expect(parsed.factories[0]!.secondsLeft).toBeNull()
  })

  it('writes the time left and the progress for people', () => {
    expect(formatEta(9.2)).toBe('10 s')
    expect(formatEta(0.1)).toBe('1 s')
    expect(formatEta(75)).toBe('1:15')
    expect(formatEta(null)).toBe('–')
    expect(formatProgress(0.996)).toBe('99 %')
    expect(formatProgress(0)).toBe('0 %')
    expect(formatProgress(1)).toBe('100 %')
  })
})
