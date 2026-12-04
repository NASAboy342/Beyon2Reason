import { describe, expect, it } from 'vitest'
import { formatAmount, formatRate, netEnergyPerSecond, parseEconomyFrame, resourceState, teamEconomy } from '../economy'

const team = (over: Record<string, number> = {}) => ({
  team: 0, metal: 1000, energy: 800, metalStorage: 1000, energyStorage: 1000, metalIncomePerSecond: 2, energyIncomePerSecond: 25, energyUpkeepPerSecond: 3, kills: 0, ...over,
})

describe('parseEconomyFrame', () => {
  it('reads a frame as the server sends it', () => {
    const frame = parseEconomyFrame({ type: 'economy', tick: 80, teams: [team(), team({ team: 1 })] })
    expect(frame?.tick).toBe(80)
    expect(frame?.teams).toHaveLength(2)
    expect(teamEconomy(frame, 1)?.team).toBe(1)
  })

  it('ignores anything that is not an economy report', () => {
    expect(parseEconomyFrame(null)).toBeNull()
    expect(parseEconomyFrame('text')).toBeNull()
    expect(parseEconomyFrame({ type: 'error', message: 'x' })).toBeNull()
    expect(parseEconomyFrame({ type: 'economy', tick: 'soon', teams: [] })).toBeNull()
    expect(parseEconomyFrame({ type: 'economy', tick: 1, teams: [{ team: 0 }] })).toBeNull()
    expect(parseEconomyFrame({ type: 'economy', tick: 1, teams: 'many' })).toBeNull()
  })

  it('teamEconomy is null for an unknown team or no frame', () => {
    expect(teamEconomy(null, 0)).toBeNull()
    expect(teamEconomy({ tick: 1, teams: [team()] }, 5)).toBeNull()
  })
})

describe('numbers for the resource bar', () => {
  it('net energy is income minus upkeep', () => {
    expect(netEnergyPerSecond(team())).toBe(22)
    expect(netEnergyPerSecond(team({ energyUpkeepPerSecond: 30 }))).toBe(-5)
  })

  it('formats amounts compactly', () => {
    expect(formatAmount(0)).toBe('0')
    expect(formatAmount(949.6)).toBe('950')
    expect(formatAmount(9999)).toBe('9999')
    expect(formatAmount(12400)).toBe('12.4k')
    expect(formatAmount(20000)).toBe('20k')
  })

  it('formats rates with an explicit sign', () => {
    expect(formatRate(2)).toBe('+2.0/s')
    expect(formatRate(-3.25)).toBe('-3.3/s')
    expect(formatRate(0)).toBe('+0.0/s')
  })

  it('says when a resource is empty or overflowing', () => {
    expect(resourceState(0, 1000, 0)).toBe('empty')
    expect(resourceState(0.4, 1000, -2)).toBe('empty')
    expect(resourceState(0, 1000, 2)).toBe('ok') // empty but filling
    expect(resourceState(1000, 1000, 5)).toBe('full')
    expect(resourceState(1000, 1000, 0)).toBe('ok')
    expect(resourceState(500, 1000, 5)).toBe('ok')
  })
})
