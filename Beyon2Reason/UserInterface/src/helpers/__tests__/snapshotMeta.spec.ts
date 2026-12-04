import { describe, expect, it } from 'vitest'
import { metaFraction, metaIsDead, metaIsSite, metaTeam, metaUnitType, META_FRACTION_STEPS } from '../snapshot'
import { meta } from './gameTestData'

describe('the meta word of a unit', () => {
  it('reads team, type and health without the other fields leaking in', () => {
    const word = meta(3, 17, 40)
    expect(metaTeam(word)).toBe(3)
    expect(metaUnitType(word)).toBe(17)
    expect(metaFraction(word)).toBeCloseTo(40 / META_FRACTION_STEPS, 6)
    expect(metaIsSite(word)).toBe(false)
    expect(metaIsDead(word)).toBe(false)
  })

  it('full health is exactly 1 and a dead slot is 0', () => {
    expect(metaFraction(meta(0, 0, 63))).toBe(1)
    expect(metaFraction(meta(0, 0, 0, { dead: true }))).toBe(0)
  })

  it('reads the site flag (bit 30) and the dead flag (bit 31) from an unsigned word', () => {
    expect(metaIsSite(meta(0, 3, 20, { site: true }))).toBe(true)
    expect(metaIsDead(meta(0, 3, 0, { dead: true }))).toBe(true)
    expect(metaIsDead(meta(0, 3, 20, { site: true }))).toBe(false)
  })

  it('keeps the team and type when the flags are set', () => {
    const word = meta(1, 9, 5, { site: true })
    expect(metaTeam(word)).toBe(1)
    expect(metaUnitType(word)).toBe(9)
  })
})
