import { requestJson } from './httpClient'

export interface EvolutionInfo {
  snapshotVersion: number
  worldWidth: number
  worldHeight: number
  ticksPerSecond: number
  headerBytes: number
  dotBytes: number
  maximumEntropySources: number
  maximumPhotons: number
  seedNames: string[]
  dotTypes: string[]
  dotRadii: Record<string, number>
  allowedSpeeds: number[]
}

/** Mirrors Api/EvolutionEndpoints.cs (the /evo WebSocket itself is in evoSocket.ts). */
export const evoApi = {
  info: () => requestJson<EvolutionInfo>('/api/evo/info'),
}
