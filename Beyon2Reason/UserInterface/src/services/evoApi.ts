import { requestJson } from './httpClient'
import type { Genome } from './creatureApi'

export interface EvolutionInfo {
  snapshotVersion: number
  worldWidth: number
  worldHeight: number
  ticksPerSecond: number
  /** Side of one cell of the dot grid, in world units (the grid starts at 0,0). */
  gridCellSize: number
  headerBytes: number
  dotBytes: number
  maximumEntropySources: number
  maximumPhotons: number
  seedNames: string[]
  dotTypes: string[]
  dotRadii: Record<string, number>
  allowedSpeeds: number[]
}

/** One saved world (Models/EvolutionSaveInfo). */
export interface EvolutionSave {
  id: string
  name: string
  savedAtUtc: string
  seconds: number
  organisms: number
  species: number
  dots: number
  maximumGeneration: number
  sizeInBytes: number
}

/** A copy of a living organism's genome (Models/EvolutionOrganismGenome). */
export interface OrganismGenome {
  organismId: number
  speciesId: number
  genome: Genome
}

/** Mirrors Api/EvolutionEndpoints.cs (the /evo WebSocket itself is in evoSocket.ts). */
export const evoApi = {
  info: () => requestJson<EvolutionInfo>('/api/evo/info'),
  /** The genome of a living organism (400 when it is gone). */
  organismGenome: (organismId: number) => requestJson<OrganismGenome>(`/api/evo/organisms/${organismId}/genome`),
  /** Mirrors Api/EvolutionSaveEndpoints.cs. */
  saves: () => requestJson<EvolutionSave[]>('/api/evo/saves'),
  save: (name: string) => requestJson<EvolutionSave>('/api/evo/saves', { method: 'POST', body: JSON.stringify({ name }) }),
  load: (id: string) => requestJson<{ loaded: string }>(`/api/evo/saves/${encodeURIComponent(id)}/load`, { method: 'POST' }),
  remove: (id: string) => requestJson<{ deleted: string }>(`/api/evo/saves/${encodeURIComponent(id)}`, { method: 'DELETE' }),
}
