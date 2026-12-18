import { describe, expect, it } from 'vitest'
import { backoffMs, buildEvolutionUrl } from '../simUrl'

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
