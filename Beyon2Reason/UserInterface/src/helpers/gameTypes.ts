/** What GET /api/game/definitions returns (Models/UnitDefinition.cs and Models/GameRules.cs, camelCase). */
export type UnitKind = 'commander' | 'constructor' | 'factory' | 'building' | 'combatUnit'

export interface WeaponDto {
  name: string
  damage: number
  range: number
  reloadSeconds: number
  splashRadius: number
  projectileSpeed: number
}

export interface UnitDefinitionDto {
  identifier: string
  name: string
  techLevel: number
  kind: UnitKind
  health: number
  speed: number
  radius: number
  metalCost: number
  energyCost: number
  buildTime: number
  buildPower: number
  buildRange: number
  sightRange: number
  radarRange: number
  buildList: string[]
  weapons: WeaponDto[]
}

export interface MetalSpotDto {
  positionX: number
  positionY: number
  metalPerSecond: number
}

export interface TeamStartDto {
  teamIndex: number
  positionX: number
  positionY: number
}

export interface GameRulesDto {
  mapWidth: number
  mapHeight: number
  teamStarts: TeamStartDto[]
  metalSpots: MetalSpotDto[]
}

export interface GameDefinitions {
  unitDefinitions: UnitDefinitionDto[]
  gameRules: GameRulesDto
}

/** The team the person at the keyboard plays (the other one is an idle commander until the AI of milestone 5). */
export const LOCAL_TEAM = 0
