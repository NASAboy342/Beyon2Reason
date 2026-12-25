import { DOT_TYPES, type DotTypeName } from './evolutionKinds'

/** The statistics text frame {"type":"evolution", ...} (Models/EvolutionStatistics.cs). */
export interface SpeciesSummary {
  speciesId: number
  population: number
  dotsPerOrganism: number
  maximumGeneration: number
  body: Record<string, number>
}

export interface EvolutionStats {
  tick: number
  seconds: number
  organisms: number
  species: number
  dots: number
  photons: number
  entropySources: number
  births: number
  mutatedBirths: number
  deathsByEating: number
  deathsByStarvation: number
  deathsByAge: number
  maximumGeneration: number
  averageEnergyFraction: number
  organismsWith: Record<DotTypeName, number>
  dotsByType: Record<DotTypeName, number>
  topSpecies: SpeciesSummary[]
}

const number = (value: unknown): number => (typeof value === 'number' && Number.isFinite(value) ? value : 0)

function countsByType(value: unknown): Record<DotTypeName, number> {
  const source = (value ?? {}) as Record<string, unknown>
  return Object.fromEntries(DOT_TYPES.map((name) => [name, number(source[name])])) as Record<DotTypeName, number>
}

/** Returns null for anything that is not a statistics frame, so a stray message never breaks the panel. */
export function parseEvolutionStats(frame: unknown): EvolutionStats | null {
  if (typeof frame !== 'object' || frame === null) return null
  const f = frame as Record<string, unknown>
  if (f.type !== 'evolution') return null
  const species = Array.isArray(f.topSpecies) ? f.topSpecies : []
  return {
    tick: number(f.tick),
    seconds: number(f.seconds),
    organisms: number(f.organisms),
    species: number(f.species),
    dots: number(f.dots),
    photons: number(f.photons),
    entropySources: number(f.entropySources),
    births: number(f.births),
    mutatedBirths: number(f.mutatedBirths),
    deathsByEating: number(f.deathsByEating),
    deathsByStarvation: number(f.deathsByStarvation),
    deathsByAge: number(f.deathsByAge),
    maximumGeneration: number(f.maximumGeneration),
    averageEnergyFraction: number(f.averageEnergyFraction),
    organismsWith: countsByType(f.organismsWith),
    dotsByType: countsByType(f.dotsByType),
    topSpecies: species.map((entry) => {
      const s = entry as Record<string, unknown>
      return {
        speciesId: number(s.speciesId),
        population: number(s.population),
        dotsPerOrganism: number(s.dotsPerOrganism),
        maximumGeneration: number(s.maximumGeneration),
        body: Object.fromEntries(Object.entries((s.body ?? {}) as Record<string, unknown>).map(([k, v]) => [k, number(v)])),
      }
    }),
  }
}

export interface HistoryPoint {
  seconds: number
  organisms: number
  species: number
  mouths: number
  brains: number
  leaves: number
}

/** The last `capacity` points of the population curves. A point is added only when simulated time moved on; a world that started again (time went back) clears it. */
export class StatsHistory {
  points: HistoryPoint[] = []

  constructor(private readonly capacity = 300) {}

  push(stats: EvolutionStats): boolean {
    const last = this.points[this.points.length - 1]
    if (last && stats.seconds < last.seconds) this.points = []
    else if (last && stats.seconds === last.seconds) return false
    this.points.push({
      seconds: stats.seconds,
      organisms: stats.organisms,
      species: stats.species,
      mouths: stats.organismsWith.mouth,
      brains: stats.organismsWith.brain,
      leaves: stats.organismsWith.leaf,
    })
    if (this.points.length > this.capacity) this.points.splice(0, this.points.length - this.capacity)
    return true
  }

  clear(): void {
    this.points = []
  }
}

/** The inspector's frame {"type":"organism", ...} (Models/EvolutionOrganismDetail). */
export interface OrganismDetail {
  found: boolean
  id: number
  speciesId: number
  generation: number
  parentId: number
  children: number
  ageSeconds: number
  energy: number
  energyCapacity: number
  liveDots: number
  missingDots: number
  extraDots: number
  hasWorkingBrain: boolean
  inputNeurons: number
  hiddenNeurons: number
  outputNeurons: number
  connections: number
  reproductionFraction: number
  reproductionCooldownSeconds: number
  offspringEnergy: number
  dispersalDistance: number
  mutationChance: number
  coreX: number
  coreY: number
  body: Record<string, number>
  /** Every neuron's value in the brain's order: inputs (0..1), then hidden and outputs (-1..1). Empty without a brain. */
  activations: number[]
}

export function parseOrganismDetail(frame: unknown): OrganismDetail | null {
  if (typeof frame !== 'object' || frame === null) return null
  const f = frame as Record<string, unknown>
  if (f.type !== 'organism') return null
  return {
    found: f.found === true,
    id: number(f.id),
    speciesId: number(f.speciesId),
    generation: number(f.generation),
    parentId: number(f.parentId),
    children: number(f.children),
    ageSeconds: number(f.ageSeconds),
    energy: number(f.energy),
    energyCapacity: number(f.energyCapacity),
    liveDots: number(f.liveDots),
    missingDots: number(f.missingDots),
    extraDots: number(f.extraDots),
    hasWorkingBrain: f.hasWorkingBrain === true,
    inputNeurons: number(f.inputNeurons),
    hiddenNeurons: number(f.hiddenNeurons),
    outputNeurons: number(f.outputNeurons),
    connections: number(f.connections),
    reproductionFraction: number(f.reproductionFraction),
    reproductionCooldownSeconds: number(f.reproductionCooldownSeconds),
    offspringEnergy: number(f.offspringEnergy),
    dispersalDistance: number(f.dispersalDistance),
    mutationChance: number(f.mutationChance),
    coreX: number(f.coreX),
    coreY: number(f.coreY),
    body: Object.fromEntries(Object.entries((f.body ?? {}) as Record<string, unknown>).map(([k, v]) => [k, number(v)])),
    activations: Array.isArray(f.activations) ? f.activations.map((value) => number(value)) : [],
  }
}

export const formatDuration = (seconds: number): string => {
  const whole = Math.max(0, Math.floor(seconds))
  const minutes = Math.floor(whole / 60)
  return minutes > 0 ? `${minutes}m ${String(whole % 60).padStart(2, '0')}s` : `${whole}s`
}

export const formatBytes = (bytes: number): string =>
  bytes >= 1024 * 1024 ? `${(bytes / (1024 * 1024)).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`

/** "just now", "5 min ago", "3 h ago", or the date for anything older than a day. */
export function formatSavedAt(savedAtUtc: string, now: number = Date.now()): string {
  const saved = Date.parse(savedAtUtc.endsWith('Z') ? savedAtUtc : `${savedAtUtc}Z`)
  if (!Number.isFinite(saved)) return ''
  const minutes = Math.max(0, Math.floor((now - saved) / 60000))
  if (minutes < 1) return 'just now'
  if (minutes < 60) return `${minutes} min ago`
  if (minutes < 60 * 24) return `${Math.floor(minutes / 60)} h ago`
  return new Date(saved).toLocaleDateString('en-US', { month: 'short', day: 'numeric' })
}

/** A name for a save the user did not name: "World 14:32". */
export const defaultSaveName = (now: Date = new Date()): string =>
  `World ${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`
