import type { UnitDefinitionDto } from '../gameTypes'
import type { UnitBuffer } from '../selection'
import { UNIT_WORDS } from '../snapshot'

/** A small set of unit definitions shaped like the shipped unitDefinitions.json (test helper only). */
export const DEFINITIONS: UnitDefinitionDto[] = [
  def('commander', 'Commander', 'commander', 12, 300, ['solarCollector', 'metalExtractor', 'vehiclePlant']),
  def('constructionVehicle', 'Construction Vehicle', 'constructor', 14, 90, ['solarCollector', 'windTurbine']),
  def('metalExtractor', 'Metal Extractor', 'building', 16, 0, [], 50, 500),
  def('solarCollector', 'Solar Collector', 'building', 24, 0, [], 155, 0),
  def('windTurbine', 'Wind Turbine', 'building', 14, 0, [], 40, 175),
  def('vehiclePlant', 'Vehicle Plant', 'factory', 40, 100, ['constructionVehicle', 'raider']),
  def('raider', 'Raider', 'combatUnit', 10, 0, [], 70, 900),
]

function def(
  identifier: string,
  name: string,
  kind: UnitDefinitionDto['kind'],
  radius: number,
  buildPower: number,
  buildList: string[],
  metalCost = 100,
  energyCost = 0,
): UnitDefinitionDto {
  return {
    identifier, name, kind, radius, buildPower, buildList, metalCost, energyCost,
    techLevel: 1, radarRange: 0, health: 300, speed: kind === 'building' || kind === 'factory' ? 0 : 50, buildTime: 1000, buildRange: 100, sightRange: 300, weapons: [],
  }
}

export const TYPE = Object.fromEntries(DEFINITIONS.map((definition, index) => [definition.identifier, index])) as Record<string, number>

/** meta word: team, type, fraction (0..63), flags. */
export function meta(team: number, type: number, fraction = 63, flags: { site?: boolean; dead?: boolean; radar?: boolean; hidden?: boolean } = {}): number {
  return (team | (type << 8) | (flags.radar ? 0x10000 : 0) | (flags.hidden ? 0x20000 : 0) | (fraction << 24) | (flags.site ? 0x40000000 : 0) | (flags.dead ? 0x80000000 : 0)) >>> 0
}

export interface TestUnit {
  x: number
  y: number
  meta: number
}

export function makeBuffer(units: TestUnit[]): UnitBuffer & { count: number } {
  const data = new ArrayBuffer(units.length * UNIT_WORDS * 4)
  const f32 = new Float32Array(data)
  const u32 = new Uint32Array(data)
  units.forEach((unit, index) => {
    f32[index * UNIT_WORDS] = unit.x
    f32[index * UNIT_WORDS + 1] = unit.y
    u32[index * UNIT_WORDS + 2] = unit.meta
  })
  return { f32, u32, count: units.length }
}
