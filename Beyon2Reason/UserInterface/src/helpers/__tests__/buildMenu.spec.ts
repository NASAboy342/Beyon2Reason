import { describe, expect, it } from 'vitest'
import { firstFactoryIndex, isBuilder, productionOptionsOf, structuresBuildableBy, summarizeSelection } from '../buildMenu'
import { DEFINITIONS, TYPE, makeBuffer, meta } from './gameTestData'

describe('who builds', () => {
  it('commanders and constructors do; factories, buildings and fighters do not', () => {
    expect(DEFINITIONS.filter(isBuilder).map((definition) => definition.identifier)).toEqual(['commander', 'constructionVehicle'])
  })
})

describe('the build panel', () => {
  it('lists what the selected builders can build together, in definition order, without duplicates', () => {
    const names = structuresBuildableBy([TYPE.commander!, TYPE.constructionVehicle!, TYPE.commander!], DEFINITIONS).map((definition) => definition.identifier)
    expect(names).toEqual(['metalExtractor', 'solarCollector', 'windTurbine', 'vehiclePlant'])
  })

  it('a single constructor offers only its own list', () => {
    expect(structuresBuildableBy([TYPE.constructionVehicle!], DEFINITIONS).map((definition) => definition.identifier)).toEqual(['solarCollector', 'windTurbine'])
  })

  it('is empty when nobody in the selection builds', () => {
    expect(structuresBuildableBy([TYPE.raider!, TYPE.vehiclePlant!], DEFINITIONS)).toEqual([])
    expect(structuresBuildableBy([], DEFINITIONS)).toEqual([])
    expect(structuresBuildableBy([99], DEFINITIONS)).toEqual([])
  })
})

describe('the production panel', () => {
  it('finds the first factory of the selection', () => {
    expect(firstFactoryIndex([4, 9, 12], [TYPE.raider!, TYPE.vehiclePlant!, TYPE.vehiclePlant!], DEFINITIONS)).toBe(9)
    expect(firstFactoryIndex([4], [TYPE.raider!], DEFINITIONS)).toBe(-1)
  })

  it('lists what a factory produces', () => {
    expect(productionOptionsOf(TYPE.vehiclePlant!, DEFINITIONS).map((definition) => definition.identifier)).toEqual(['constructionVehicle', 'raider'])
    expect(productionOptionsOf(99, DEFINITIONS)).toEqual([])
  })
})

describe('selection summary', () => {
  it('counts per type with the average health', () => {
    const buffer = makeBuffer([
      { x: 0, y: 0, meta: meta(0, TYPE.raider!, 63) },
      { x: 0, y: 0, meta: meta(0, TYPE.raider!, 0) },
      { x: 0, y: 0, meta: meta(0, TYPE.commander!, 63) },
    ])
    const lines = summarizeSelection([0, 1, 2], buffer, DEFINITIONS)
    expect(lines.map((line) => [line.name, line.count])).toEqual([['Commander', 1], ['Raider', 2]])
    expect(lines[1]!.health).toBeCloseTo(0.5, 6)
    expect(lines[0]!.health).toBe(1)
  })

  it('an empty selection has no lines', () => {
    expect(summarizeSelection([], makeBuffer([]), DEFINITIONS)).toEqual([])
  })
})
