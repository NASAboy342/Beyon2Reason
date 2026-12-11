import { describe, expect, it } from 'vitest'
import { backoffMs, buildEvolutionUrl, buildSimUrl } from '../simUrl'
import { COUNT_PRESETS, formatCount } from '../presets'

describe('buildSimUrl', () => {
  it('follows the page origin', () => {
    expect(buildSimUrl({ protocol: 'http:', host: 'localhost:5173' })).toBe('ws://localhost:5173/sim')
    expect(buildSimUrl({ protocol: 'https:', host: 'example.test' })).toBe('wss://example.test/sim')
  })
})

describe('buildEvolutionUrl', () => {
  it('follows the page origin, on the /evo path', () => {
    expect(buildEvolutionUrl({ protocol: 'http:', host: 'localhost:5173' })).toBe('ws://localhost:5173/evo')
    expect(buildEvolutionUrl({ protocol: 'https:', host: 'example.test' })).toBe('wss://example.test/evo')
  })
})

describe('backoffMs', () => {
  it('doubles from 250 ms and stops at 5 s', () => {
    expect([0, 1, 2, 3, 4, 5, 6, 20].map(backoffMs)).toEqual([250, 500, 1000, 2000, 4000, 5000, 5000, 5000])
    expect(backoffMs(-3)).toBe(250)
  })
})

describe('presets', () => {
  it('format as 1k … 1M and never exceed the backend cap', () => {
    expect(COUNT_PRESETS.map(formatCount)).toEqual(['1k', '10k', '50k', '100k', '250k', '500k', '1M'])
    expect(Math.max(...COUNT_PRESETS)).toBeLessThanOrEqual(1_000_000)
    expect(formatCount(1234)).toBe('1234')
  })
})
