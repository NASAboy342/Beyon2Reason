import { requestJson } from './httpClient'
import type { GameDefinitions } from '@/helpers/gameTypes'

/** Mirrors Api/GameEndpoints.cs. */
export const gameApi = {
  definitions: () => requestJson<GameDefinitions>('/api/game/definitions'),
}
