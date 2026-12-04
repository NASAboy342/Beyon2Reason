import { describe, expect, it } from 'vitest'
import { ARMY_PRESETS, formatCount } from '../presets'

describe('army presets', () => {
  it('grow, and stay far below what the server accepts (1 000 000 units in all)', () => {
    expect([...ARMY_PRESETS].sort((first, second) => first - second)).toEqual([...ARMY_PRESETS])
    expect(Math.max(...ARMY_PRESETS) * 2).toBeLessThan(1_000_000)
  })

  it('shows them compactly', () => {
    expect(ARMY_PRESETS.map(formatCount)).toEqual(['1k', '5k', '20k', '50k'])
  })
})
