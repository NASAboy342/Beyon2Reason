import { describe, expect, it } from 'vitest'
import { applyPreset, presetConnections, presetProblem } from '../brainPresets'
import { connectionProblem, neuronId } from '../creatureDesign'
import { baseGenome, catalog, grazerBody } from './testCatalog'

describe('brain presets', () => {
  it('say why they cannot be used', () => {
    expect(presetProblem('chaseFood', baseGenome(), catalog)).toContain('brain')
    const noMotion = grazerBody()
    noMotion.body.splice(1, 1) // the motion dot goes
    expect(presetProblem('wander', noMotion, catalog)).toContain('motion')
    const noRadar = grazerBody()
    noRadar.body = noRadar.body.filter((gene) => gene.dotType !== 5)
    expect(presetProblem('chaseFood', noRadar, catalog)).toContain('radar')
    expect(presetProblem('wander', noRadar, catalog)).toBeNull()
    expect(presetProblem('chaseFood', grazerBody(), catalog)).toBeNull()
  })

  it('chase: twelve wires (6 sectors × 2 outputs) from the food inputs of the radar, all valid', () => {
    const genome = grazerBody()
    const wires = presetConnections('chaseFood', genome, catalog)
    expect(wires).toHaveLength(12)
    const radar = 4
    expect(wires.every((wire) => !wire.sourceIsHidden && wire.targetIsOutput)).toBe(true)
    expect(new Set(wires.map((wire) => wire.sourceId))).toEqual(new Set(Array.from({ length: 6 }, (_, sector) => neuronId(catalog, radar, sector * 4 + 3))))
    for (const wire of wires) expect(connectionProblem(genome, catalog, wire)).toBeNull()
  })

  it('steers toward the sector: the motion dot faces 0 and the radar faces 120°, so the sector straight ahead of the motion dot pushes forward', () => {
    const genome = grazerBody()
    const wires = presetConnections('chaseFood', genome, catalog)
    const radarFacing = (2 * Math.PI) / 3
    const best = [...Array(6).keys()].map((sector) => {
      const direction = radarFacing + ((sector + 0.5) * 2 * Math.PI) / 6
      return { sector, forward: Math.cos(direction) }
    }).sort((first, second) => second.forward - first.forward)[0]!
    const x = wires.find((wire) => wire.sourceId === neuronId(catalog, 4, best.sector * 4 + 3) && wire.targetId === neuronId(catalog, 1, 0))!
    expect(x.weight).toBeGreaterThan(5)
  })

  it('flee is the chase with every weight turned around, and "other kinds" reads the other class', () => {
    const genome = grazerBody()
    const chase = presetConnections('chaseOther', genome, catalog)
    const flee = presetConnections('fleeOther', genome, catalog)
    expect(chase[0]!.sourceId).toBe(neuronId(catalog, 4, 2))
    flee.forEach((wire, index) => expect(wire.weight).toBeCloseTo(-chase[index]!.weight, 2))
  })

  it('wander: the bias pushes every motion dot forward in its own frame', () => {
    const genome = grazerBody()
    genome.body[1]!.angle = Math.PI / 2 // the thruster faces 90°: forward is its local −90°, i.e. thrust y negative
    const [x, y] = presetConnections('wander', genome, catalog)
    expect(x!.sourceId).toBe(neuronId(catalog, 0, 0))
    expect(x!.weight).toBeCloseTo(0, 1)
    expect(y!.weight).toBeCloseTo(-0.8, 1)
  })

  it('steers every motion dot', () => {
    const genome = grazerBody()
    genome.body.push({ dotType: 8, parentIndex: 0, angle: Math.PI })
    expect(presetConnections('chaseFood', genome, catalog)).toHaveLength(24)
  })

  it('applying twice replaces weights instead of doubling the wires', () => {
    const once = applyPreset('chaseFood', grazerBody(), catalog)
    expect(once.added).toBe(12)
    const twice = applyPreset('chaseFood', once.genome, catalog)
    expect(twice.added).toBe(0)
    expect(twice.genome.connections).toHaveLength(12)
    expect(applyPreset('chaseFood', baseGenome(), catalog).error).toBeTruthy()
  })
})
