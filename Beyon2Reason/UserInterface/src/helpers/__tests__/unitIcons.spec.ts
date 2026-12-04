import { describe, expect, it } from 'vitest'
import { ICONS } from '@/components/icons/icons'
import { unitIcon } from '../unitIcons'
import { DEFINITIONS } from './gameTestData'

describe('unit icons', () => {
  it('every unit type gets an icon that exists in the icon set', () => {
    for (const definition of DEFINITIONS) expect(ICONS[unitIcon(definition)]).toBeDefined()
  })

  it('an unknown unit falls back to the icon of its kind', () => {
    expect(unitIcon({ identifier: 'brandNew', kind: 'factory' })).toBe('factory')
    expect(unitIcon({ identifier: 'brandNew', kind: 'combatUnit' })).toBe('crosshair')
  })
})
