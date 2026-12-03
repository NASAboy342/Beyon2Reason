import { requestJson } from './httpClient'

export interface SimInfo {
  worldWidth: number
  worldHeight: number
  tickRateHz: number
  maxUnits: number
  snapshotVersion: number
  headerBytes: number
  unitBytes: number
}

/** Mirrors Api/SimEndpoints.cs (the /sim WebSocket itself is in simSocket.ts). */
export const simApi = {
  info: () => requestJson<SimInfo>('/api/sim/info'),
}
