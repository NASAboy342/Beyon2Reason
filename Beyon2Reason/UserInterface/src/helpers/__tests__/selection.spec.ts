import { describe, expect, it } from 'vitest'
import { combineSelection, isOwnLivingUnit, makeSelection, pickOwnSiteAt, pickUnitAt, pruneSelection, unitsInBox } from '../selection'
import { DEFINITIONS, TYPE, makeBuffer, meta } from './gameTestData'

const radii = DEFINITIONS.map((definition) => definition.radius)

const scene = () =>
  makeBuffer([
    { x: 100, y: 100, meta: meta(0, TYPE.commander!) }, // 0 own
    { x: 110, y: 100, meta: meta(0, TYPE.raider!) }, // 1 own, next to it
    { x: 300, y: 300, meta: meta(1, TYPE.raider!) }, // 2 enemy
    { x: 105, y: 105, meta: meta(0, TYPE.raider!, 0, { dead: true }) }, // 3 dead
    { x: 400, y: 400, meta: meta(0, TYPE.solarCollector!, 20, { site: true }) }, // 4 own site
    { x: 500, y: 500, meta: meta(0, TYPE.raider!) }, // 5 own
  ])

describe('who can be selected', () => {
  it('only own, living, finished units', () => {
    const buffer = scene()
    expect(isOwnLivingUnit(buffer, 0, 0)).toBe(true)
    expect(isOwnLivingUnit(buffer, 2, 0)).toBe(false) // enemy
    expect(isOwnLivingUnit(buffer, 3, 0)).toBe(false) // dead
    expect(isOwnLivingUnit(buffer, 4, 0)).toBe(false) // site
  })
})

describe('picking by click', () => {
  it('takes the nearest own unit under the point', () => {
    const buffer = scene()
    expect(pickUnitAt(buffer, buffer.count, 101, 100, 0, radii, 3)).toBe(0)
    expect(pickUnitAt(buffer, buffer.count, 111, 100, 0, radii, 3)).toBe(1)
  })

  it('ignores enemies, dead slots and empty ground', () => {
    const buffer = scene()
    expect(pickUnitAt(buffer, buffer.count, 300, 300, 0, radii, 3)).toBe(-1)
    expect(pickUnitAt(buffer, buffer.count, 105, 105, 0, radii, 0)).toBe(0) // the dead slot at 105,105 is skipped, the commander (radius 12) is under it
    expect(pickUnitAt(buffer, buffer.count, 900, 900, 0, radii, 3)).toBe(-1)
  })

  it('a unit smaller than the minimum radius can still be clicked', () => {
    const buffer = makeBuffer([{ x: 50, y: 50, meta: meta(0, TYPE.raider!) }]) // radius 10
    expect(pickUnitAt(buffer, buffer.count, 58, 50, 0, radii, 3)).toBe(0)
    expect(pickUnitAt(buffer, buffer.count, 70, 50, 0, radii, 20)).toBe(0) // zoomed far out: the minimum radius is 20 world units
    expect(pickUnitAt(buffer, buffer.count, 70, 50, 0, radii, 3)).toBe(-1)
  })

  it('finds an own site for assist, and nothing else', () => {
    const buffer = scene()
    expect(pickOwnSiteAt(buffer, buffer.count, 405, 400, 0, radii, 3)).toBe(4)
    expect(pickOwnSiteAt(buffer, buffer.count, 100, 100, 0, radii, 3)).toBe(-1)
  })
})

describe('box selection', () => {
  it('takes own living finished units whose centre is inside, whichever corner comes first', () => {
    const buffer = scene()
    expect(unitsInBox(buffer, buffer.count, 90, 90, 120, 120, 0)).toEqual([0, 1])
    expect(unitsInBox(buffer, buffer.count, 120, 120, 90, 90, 0)).toEqual([0, 1])
  })

  it('leaves out the enemy, the dead and the sites', () => {
    const buffer = scene()
    expect(unitsInBox(buffer, buffer.count, 0, 0, 1000, 1000, 0)).toEqual([0, 1, 5])
  })

  it('an empty rectangle selects nothing', () => {
    const buffer = scene()
    expect(unitsInBox(buffer, buffer.count, 700, 700, 800, 800, 0)).toEqual([])
  })
})

describe('combining with the current selection', () => {
  it('without Shift the new units replace the old ones', () => {
    expect(combineSelection([1, 2], [5], false)).toEqual([5])
  })

  it('Shift adds a box', () => {
    expect(combineSelection([1, 2], [2, 5, 6], true).sort()).toEqual([1, 2, 5, 6])
  })

  it('Shift on one unit that is already selected removes it', () => {
    expect(combineSelection([1, 2], [2], true)).toEqual([1])
    expect(combineSelection([1], [2], true).sort()).toEqual([1, 2])
  })
})

describe('forgetting stale selections', () => {
  it('records the type of every selected unit, sorted and without duplicates', () => {
    const buffer = scene()
    const selection = makeSelection([5, 0, 5, 1], buffer)
    expect(selection.indices).toEqual([0, 1, 5])
    expect(selection.types).toEqual([TYPE.commander, TYPE.raider, TYPE.raider])
  })

  it('keeps a selection that is still valid (and returns the same object)', () => {
    const buffer = scene()
    const selection = makeSelection([0, 1], buffer)
    expect(pruneSelection(selection, buffer, buffer.count, 0)).toBe(selection)
  })

  it('drops units that died, changed team or changed type, and indices beyond the list', () => {
    const before = scene()
    const selection = makeSelection([0, 1, 5], before)
    const after = makeBuffer([
      { x: 100, y: 100, meta: meta(0, TYPE.commander!, 0, { dead: true }) }, // 0 died
      { x: 110, y: 100, meta: meta(0, TYPE.windTurbine!) }, // 1 the slot was reused by another type
      { x: 300, y: 300, meta: meta(1, TYPE.raider!) },
    ])
    const pruned = pruneSelection(selection, after, after.count, 0)
    expect(pruned.indices).toEqual([])
    expect(pruned.types).toEqual([])
  })

  it('keeps the valid ones next to the stale ones', () => {
    const before = scene()
    const selection = makeSelection([0, 5], before)
    const after = scene()
    after.u32[2] = meta(0, TYPE.commander!, 0, { dead: true })
    const pruned = pruneSelection(selection, after, after.count, 0)
    expect(pruned.indices).toEqual([5])
  })
})
