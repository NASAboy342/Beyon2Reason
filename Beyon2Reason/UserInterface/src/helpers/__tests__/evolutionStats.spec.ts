import { describe, expect, it } from 'vitest'
import { DOT_TYPES } from '../evolutionKinds'
import { defaultSaveName, formatBytes, formatDuration, formatSavedAt, parseEvolutionStats, parseOrganismDetail, StatsHistory, type EvolutionStats } from '../evolutionStats'

const frame = {
  type: 'evolution', tick: 900, seconds: 30, organisms: 120, species: 4, dots: 1000, photons: 2500, entropySources: 5,
  births: 50, mutatedBirths: 20, deathsByEating: 3, deathsByStarvation: 4, deathsByAge: 1, maximumGeneration: 6, averageEnergyFraction: 0.5,
  organismsWith: { core: 120, leaf: 100, mouth: 9, brain: 8 },
  dotsByType: { core: 120, leaf: 600 },
  topSpecies: [{ speciesId: 2, population: 80, dotsPerOrganism: 6, maximumGeneration: 5, body: { core: 1, leaf: 5 } }],
}

describe('parseEvolutionStats', () => {
  it('reads a statistics frame and fills every dot type', () => {
    const stats = parseEvolutionStats(frame)!
    expect(stats.organisms).toBe(120)
    expect(stats.organismsWith.leaf).toBe(100)
    expect(stats.organismsWith.armor).toBe(0)
    expect(Object.keys(stats.dotsByType)).toEqual([...DOT_TYPES])
    expect(stats.topSpecies[0]).toMatchObject({ speciesId: 2, population: 80, body: { core: 1, leaf: 5 } })
  })

  it('ignores other frames and bad numbers', () => {
    expect(parseEvolutionStats({ type: 'error' })).toBeNull()
    expect(parseEvolutionStats(null)).toBeNull()
    expect(parseEvolutionStats('text')).toBeNull()
    expect(parseEvolutionStats({ type: 'evolution', organisms: 'many', topSpecies: 5 })!.organisms).toBe(0)
  })
})

const statsAt = (seconds: number, organisms = 10): EvolutionStats => parseEvolutionStats({ ...frame, seconds, organisms })!

describe('StatsHistory', () => {
  it('adds a point per moment of simulated time, not per report', () => {
    const history = new StatsHistory(10)
    expect(history.push(statsAt(1))).toBe(true)
    expect(history.push(statsAt(1))).toBe(false)
    expect(history.push(statsAt(2, 15))).toBe(true)
    expect(history.points.map((p) => p.organisms)).toEqual([10, 15])
    expect(history.points[1]).toMatchObject({ leaves: 100, mouths: 9, brains: 8 })
  })

  it('keeps only the newest points', () => {
    const history = new StatsHistory(3)
    for (let second = 1; second <= 6; second++) history.push(statsAt(second))
    expect(history.points.map((p) => p.seconds)).toEqual([4, 5, 6])
  })

  it('starts again when the world did (time goes back)', () => {
    const history = new StatsHistory(10)
    history.push(statsAt(50))
    history.push(statsAt(51))
    history.push(statsAt(2))
    expect(history.points.map((p) => p.seconds)).toEqual([2])
  })
})

describe('parseOrganismDetail', () => {
  it('reads the inspector frame', () => {
    const detail = parseOrganismDetail({ type: 'organism', found: true, id: 4, speciesId: 2, generation: 3, energy: 1.5, energyCapacity: 5, hasWorkingBrain: true, body: { core: 1, mouth: 2 } })!
    expect(detail).toMatchObject({ found: true, id: 4, speciesId: 2, generation: 3, energy: 1.5, energyCapacity: 5, hasWorkingBrain: true, body: { core: 1, mouth: 2 } })
  })

  it('knows an organism that is gone and refuses other frames', () => {
    expect(parseOrganismDetail({ type: 'organism', found: false, id: 9 })).toMatchObject({ found: false, id: 9 })
    expect(parseOrganismDetail({ type: 'evolution' })).toBeNull()
  })
})

describe('formatDuration', () => {
  it('reads as seconds or minutes and seconds', () => {
    expect(formatDuration(0)).toBe('0s')
    expect(formatDuration(59.9)).toBe('59s')
    expect(formatDuration(125)).toBe('2m 05s')
    expect(formatDuration(-3)).toBe('0s')
  })
})

describe('saves helpers', () => {
  it('formatBytes reads KB and MB', () => {
    expect(formatBytes(10)).toBe('1 KB')
    expect(formatBytes(2048)).toBe('2 KB')
    expect(formatBytes(3.5 * 1024 * 1024)).toBe('3.5 MB')
  })

  it('formatSavedAt says how long ago, treating a time without zone as UTC', () => {
    const now = Date.parse('2026-12-12T12:00:00Z')
    expect(formatSavedAt('2026-12-12T11:59:40Z', now)).toBe('just now')
    expect(formatSavedAt('2026-12-12T11:55:00', now)).toBe('5 min ago')
    expect(formatSavedAt('2026-12-12T09:00:00Z', now)).toBe('3 h ago')
    expect(formatSavedAt('2026-12-01T09:00:00Z', now)).toMatch(/Dec/)
    expect(formatSavedAt('garbage', now)).toBe('')
  })

  it('defaultSaveName is the time of day', () => {
    expect(defaultSaveName(new Date(2026, 11, 12, 9, 5))).toBe('World 09:05')
  })
})
