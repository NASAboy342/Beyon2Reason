import { requestJson } from './httpClient'

/** One synapse of a genome (Models/EvolutionConnectionGene). A neuron id is node index × channelsPerNode + channel. */
export interface ConnectionGene {
  sourceIsHidden: boolean
  sourceId: number
  targetIsOutput: boolean
  targetId: number
  weight: number
}

/** One dot of the body plan (Models/EvolutionBodyGene): `dotType` is the dot type's id, `angle` is in radians relative to the parent's facing. */
export interface BodyGene {
  dotType: number
  parentIndex: number
  angle: number
}

/** Models/EvolutionGenome. */
export interface Genome {
  body: BodyGene[]
  hiddenNeuronCount: number
  connections: ConnectionGene[]
  reproductionFraction: number
  reproductionCooldownSeconds: number
  offspringEnergy: number
  dispersalDistance: number
  mutationChance: number
}

export interface DesignDotType {
  name: string
  id: number
  placeable: boolean
  buildCost: number
  upkeepPerSecond: number
  health: number
  weight: number
  radius: number
  nutrition: number
  isRigid: boolean
  inputChannels: number
  outputChannels: number
  description: string
}

export interface Range {
  minimum: number
  maximum: number
}

/** Models/EvolutionDesignCatalog: everything the designer needs to know about the rules (never copied into the UI). */
export interface DesignCatalog {
  dotTypes: DesignDotType[]
  bondDistanceFactor: number
  bondLength: number
  radarSectorCount: number
  classNames: string[]
  hiddenNeuronsPerBrainDot: number
  channelsPerNode: number
  coreEnergyCapacity: number
  energyStorageCapacity: number
  limits: {
    maximumBodyDots: number
    maximumHiddenNeurons: number
    maximumConnections: number
    maximumConnectionWeight: number
    maximumNameLength: number
    maximumDescriptionLength: number
  }
  lifeLimits: {
    reproductionFraction: Range
    reproductionCooldownSeconds: Range
    offspringEnergy: Range
    dispersalDistance: Range
    mutationChance: Range
  }
}

export interface CreatureTemplate {
  name: string
  genome: Genome
}

export interface CreatureInfo {
  id: string
  name: string
  description: string
  dotCount: number
  hiddenNeuronCount: number
  connectionCount: number
  updatedAtUtc: string
}

export interface CreatureDesign {
  id: string
  name: string
  description: string
  createdAtUtc: string
  updatedAtUtc: string
  genome: Genome
}

/** Mirrors Api/EvolutionCreatureEndpoints.cs. */
export const creatureApi = {
  catalog: () => requestJson<DesignCatalog>('/api/evo/design/catalog'),
  templates: () => requestJson<CreatureTemplate[]>('/api/evo/design/templates'),
  list: () => requestJson<CreatureInfo[]>('/api/evo/creatures'),
  get: (id: string) => requestJson<CreatureDesign>(`/api/evo/creatures/${encodeURIComponent(id)}`),
  save: (name: string, description: string, genome: Genome) =>
    requestJson<CreatureDesign>('/api/evo/creatures', { method: 'PUT', body: JSON.stringify({ name, description, genome }) }),
  remove: (id: string) => requestJson<{ deleted: string }>(`/api/evo/creatures/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  spawn: (id: string, positionX: number, positionY: number) =>
    requestJson<{ spawned: string }>(`/api/evo/creatures/${encodeURIComponent(id)}/spawn`, { method: 'POST', body: JSON.stringify({ positionX, positionY }) }),
}
