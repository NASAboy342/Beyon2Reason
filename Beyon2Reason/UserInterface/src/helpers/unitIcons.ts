import type { IconName } from '@/components/icons/icons'
import type { UnitDefinitionDto } from './gameTypes'

const BY_IDENTIFIER: Record<string, IconName> = {
  commander: 'star',
  constructionVehicle: 'hammer',
  metalExtractor: 'box',
  solarCollector: 'sun',
  windTurbine: 'refresh',
  energyConverter: 'swap',
  vehiclePlant: 'factory',
  nanoTurret: 'zap',
  raider: 'crosshair',
  assaultTank: 'flame',
  artilleryTank: 'target',
  radarTower: 'globe',
  fusionReactor: 'cpu',
  advancedMetalExtractor: 'coins',
  heavyTank: 'triangle',
}

const BY_KIND: Record<UnitDefinitionDto['kind'], IconName> = {
  commander: 'star',
  constructor: 'hammer',
  factory: 'factory',
  building: 'box',
  combatUnit: 'crosshair',
}

/** The icon of a unit type in the panels: by identifier when known, else by kind. */
export const unitIcon = (definition: Pick<UnitDefinitionDto, 'identifier' | 'kind'>): IconName =>
  BY_IDENTIFIER[definition.identifier] ?? BY_KIND[definition.kind]
