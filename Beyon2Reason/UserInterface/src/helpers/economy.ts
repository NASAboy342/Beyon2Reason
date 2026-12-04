/** The "economy" text frame of the server (see Services/SimulationService.cs). */
export interface TeamEconomy {
  team: number
  metal: number
  energy: number
  metalStorage: number
  energyStorage: number
  metalIncomePerSecond: number
  energyIncomePerSecond: number
  energyUpkeepPerSecond: number
  kills: number
  /** The only score of the game: it rises with held metal spots and kills, and decays. */
  dominance: number
  /** Seconds until this team's Commander is back; 0 when it is alive. */
  respawnSecondsLeft: number
  metalSpotsHeld: number
}

export interface EconomyFrame {
  tick: number
  teams: TeamEconomy[]
}

const FIELDS: (keyof TeamEconomy)[] = [
  'team', 'metal', 'energy', 'metalStorage', 'energyStorage', 'metalIncomePerSecond', 'energyIncomePerSecond', 'energyUpkeepPerSecond', 'kills',
  'dominance', 'respawnSecondsLeft', 'metalSpotsHeld',
]

/** A frame that is not shaped like an economy report is ignored (null) instead of breaking the readout. */
export function parseEconomyFrame(value: unknown): EconomyFrame | null {
  if (typeof value !== 'object' || value === null) return null
  const frame = value as { type?: unknown; tick?: unknown; teams?: unknown }
  if (frame.type !== 'economy' || typeof frame.tick !== 'number' || !Array.isArray(frame.teams)) return null
  const teams: TeamEconomy[] = []
  for (const entry of frame.teams as Record<string, unknown>[]) {
    if (typeof entry !== 'object' || entry === null) return null
    if (FIELDS.some((field) => typeof entry[field] !== 'number')) return null
    teams.push(entry as unknown as TeamEconomy)
  }
  return { tick: frame.tick, teams }
}

export const teamEconomy = (frame: EconomyFrame | null, team: number): TeamEconomy | null => frame?.teams.find((entry) => entry.team === team) ?? null

/** Energy per second after the upkeep of the extractors. */
export const netEnergyPerSecond = (team: TeamEconomy): number => team.energyIncomePerSecond - team.energyUpkeepPerSecond

/** 950 → "950", 12 400 → "12.4k". */
export function formatAmount(amount: number): string {
  const rounded = Math.round(amount)
  if (Math.abs(rounded) < 10_000) return String(rounded)
  return `${(rounded / 1000).toFixed(1).replace(/\.0$/, '')}k`
}

/** 2 → "+2.0/s", -3 → "-3.0/s". */
export const formatRate = (perSecond: number): string => `${perSecond < 0 ? '-' : '+'}${Math.abs(perSecond).toFixed(1)}/s`

export type ResourceState = 'ok' | 'full' | 'empty'

/** "full": income is being thrown away. "empty": nothing in stock and nothing coming in (everything that costs it stalls). */
export function resourceState(stock: number, storage: number, netPerSecond: number): ResourceState {
  if (stock < 1 && netPerSecond <= 0) return 'empty'
  if (storage > 0 && stock >= storage - 0.5 && netPerSecond > 0) return 'full'
  return 'ok'
}

/** 1234.6 → "1,235". Dominance is a feeling, not a bank balance: whole numbers only. */
export const formatDominance = (dominance: number): string => Math.round(dominance).toLocaleString('en-US')

export type Leader = 'you' | 'rival' | 'even'

export interface Standing {
  /** Your part of the two Dominance values together, 0 to 1 (0.5 when both are 0). */
  yourShare: number
  /** Who is the top dog. A lead of less than 5 % of the total counts as even. */
  leader: Leader
}

export function dominanceStanding(yours: number, rivals: number): Standing {
  const total = yours + rivals
  const yourShare = total > 0 ? yours / total : 0.5
  const isEven = Math.abs(yours - rivals) < Math.max(1, total * 0.05)
  return { yourShare, leader: isEven ? 'even' : yours > rivals ? 'you' : 'rival' }
}

/** 12.4 → "13 s" (rounded up: it says 1 s until it is really back). */
export const formatSeconds = (seconds: number): string => `${Math.ceil(seconds)} s`
