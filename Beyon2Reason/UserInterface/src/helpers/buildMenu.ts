import type { UnitDefinitionDto } from './gameTypes'
import type { UnitBuffer } from './selection'
import { metaFraction, metaUnitType, UNIT_WORDS } from './snapshot'

/** A unit that places structures: it has build power and a build list, and it is not a factory (factories produce units). */
export const isBuilder = (definition: UnitDefinitionDto): boolean => definition.buildPower > 0 && definition.kind !== 'factory' && definition.buildList.length > 0

/** Everything the selected builders can build together, in the order of the definitions (that is the order of the build panel). */
export function structuresBuildableBy(selectedTypes: number[], definitions: UnitDefinitionDto[]): UnitDefinitionDto[] {
  const buildable = new Set<string>()
  for (const typeIndex of new Set(selectedTypes)) {
    const definition = definitions[typeIndex]
    if (definition && isBuilder(definition)) definition.buildList.forEach((identifier) => buildable.add(identifier.toLowerCase()))
  }
  return definitions.filter((definition) => buildable.has(definition.identifier.toLowerCase()))
}

/** The first factory in the selection: the one the production panel talks to. -1 when the selection has none. */
export function firstFactoryIndex(selectedIndices: number[], selectedTypes: number[], definitions: UnitDefinitionDto[]): number {
  const position = selectedTypes.findIndex((typeIndex) => definitions[typeIndex]?.kind === 'factory')
  return position < 0 ? -1 : selectedIndices[position]!
}

/** What a factory type can produce, in the order of the definitions. */
export function productionOptionsOf(factoryTypeIndex: number, definitions: UnitDefinitionDto[]): UnitDefinitionDto[] {
  const factory = definitions[factoryTypeIndex]
  if (!factory) return []
  const producible = new Set(factory.buildList.map((identifier) => identifier.toLowerCase()))
  return definitions.filter((definition) => producible.has(definition.identifier.toLowerCase()))
}

export interface SelectionLine {
  typeIndex: number
  name: string
  count: number
  /** Average health, 0 to 1. */
  health: number
}

/** "3 × Raider, 1 × Commander": one line per unit type, with the average health. */
export function summarizeSelection(indices: number[], buffer: UnitBuffer, definitions: UnitDefinitionDto[]): SelectionLine[] {
  const lines = new Map<number, { count: number; healthSum: number }>()
  for (const index of indices) {
    const meta = buffer.u32[index * UNIT_WORDS + 2]!
    const line = lines.get(metaUnitType(meta)) ?? { count: 0, healthSum: 0 }
    line.count++
    line.healthSum += metaFraction(meta)
    lines.set(metaUnitType(meta), line)
  }
  return [...lines.entries()]
    .sort(([first], [second]) => first - second)
    .map(([typeIndex, line]) => ({ typeIndex, name: definitions[typeIndex]?.name ?? `Type ${typeIndex}`, count: line.count, health: line.healthSum / line.count }))
}
