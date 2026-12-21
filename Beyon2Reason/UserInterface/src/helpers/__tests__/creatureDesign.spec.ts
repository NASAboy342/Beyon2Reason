import { describe, expect, it } from 'vitest'
import {
  addDot, addHiddenNeuron, changeDotType, cleanGenome, connectPorts, designStats, designWarnings, duplicateBranch, layoutBody, mirrorBranch,
  mirrorIndexOf, neuronId, newGenome, nearestFreeSlot, portGroups, removeConnection, removeLastHiddenNeuron, removeSubtree, setDotAngle, setWeight,
  slotsAround, subtreeOf, angleDifference, normalizeAngle, connectionProblem,
} from '../creatureDesign'
import { baseGenome, catalog, grazerBody, ids } from './testCatalog'

const sixth = Math.PI / 3

describe('layout', () => {
  it('puts the core at the origin and a child one bond length away along parent facing + angle', () => {
    const genome = baseGenome()
    genome.body.push({ dotType: ids.mouth!, parentIndex: 0, angle: sixth })
    const [core, mouth] = layoutBody(genome.body, catalog)
    expect(core).toMatchObject({ x: 0, y: 0, worldAngle: 0 })
    expect(Math.hypot(mouth!.x, mouth!.y)).toBeCloseTo(2.1)
    expect(mouth!.worldAngle).toBeCloseTo(sixth)
    expect(Math.atan2(mouth!.y, mouth!.x)).toBeCloseTo(sixth)
  })

  it('adds the radii: a leaf (1.4) next to a core (1) sits (1 + 1.4) × 1.05 away, and angles accumulate down a chain', () => {
    const genome = baseGenome()
    genome.body.push({ dotType: ids.leaf!, parentIndex: 0, angle: 0 }, { dotType: ids.wood!, parentIndex: 1, angle: sixth })
    const layout = layoutBody(genome.body, catalog)
    expect(layout[1]!.x).toBeCloseTo(2.4 * 1.05)
    expect(layout[2]!.worldAngle).toBeCloseTo(sixth) // 0 + π/3
  })

  it('a newborn core on its own is just the origin', () => {
    expect(layoutBody(newGenome(catalog).body, catalog)).toHaveLength(1)
  })
})

describe('slots', () => {
  it('has six free places around a bare core', () => {
    const genome = baseGenome()
    const slots = slotsAround(genome.body, layoutBody(genome.body, catalog), 0, catalog)
    expect(slots).toHaveLength(6)
    expect(slots.every((slot) => slot.state === 'free')).toBe(true)
  })

  it('marks a place taken when a child sits there and blocked when a neighbour is in the way', () => {
    const genome = baseGenome()
    genome.body.push({ dotType: ids.mouth!, parentIndex: 0, angle: 0 }, { dotType: ids.mouth!, parentIndex: 0, angle: sixth })
    const layout = layoutBody(genome.body, catalog)
    expect(slotsAround(genome.body, layout, 0, catalog).map((slot) => slot.state)).toEqual(['taken', 'taken', 'free', 'free', 'free', 'free'])
    // the first mouth's own slot at +120° (relative to its facing 0) lands on the second mouth's place
    const around = slotsAround(genome.body, layout, 1, catalog)
    expect(around.find((slot) => slot.slot === 2)!.state).toBe('blocked')
  })

  it('picks the free slot nearest to a point', () => {
    const genome = baseGenome()
    const slots = slotsAround(genome.body, layoutBody(genome.body, catalog), 0, catalog)
    expect(nearestFreeSlot(slots, 10, 0)!.slot).toBe(0)
    expect(nearestFreeSlot(slots, -10, 0.1)!.slot).toBe(3)
    expect(nearestFreeSlot(slots.map((slot) => ({ ...slot, state: 'taken' as const })), 0, 0)).toBeNull()
  })
})

describe('adding dots', () => {
  it('appends a dot on its parent', () => {
    const result = addDot(baseGenome(), catalog, 0, sixth, ids.mouth!, false)
    expect(result.error).toBeUndefined()
    expect(result.genome.body).toHaveLength(2)
    expect(result.genome.body[1]).toEqual({ dotType: ids.mouth, parentIndex: 0, angle: sixth })
    expect(result.added).toEqual([1])
  })

  it('refuses the core, fat, a taken place, a missing parent and a full body', () => {
    const base = baseGenome()
    expect(addDot(base, catalog, 0, 0, ids.core!, false).error).toBeTruthy()
    expect(addDot(base, catalog, 0, 0, ids.fat!, false).error).toBeTruthy()
    expect(addDot(base, catalog, 5, 0, ids.mouth!, false).error).toBeTruthy()
    const once = addDot(base, catalog, 0, 0, ids.mouth!, false).genome
    expect(addDot(once, catalog, 0, 0.001, ids.mouth!, false).error).toContain('already')
    const full = baseGenome()
    for (let count = 1; count < 40; count++) full.body.push({ dotType: ids.wood!, parentIndex: count - 1, angle: 0 })
    expect(addDot(full, catalog, 0, sixth, ids.mouth!, false).error).toContain('at most 40')
  })

  it('does not change the genome it was given', () => {
    const base = baseGenome()
    addDot(base, catalog, 0, 0, ids.mouth!, true)
    expect(base.body).toHaveLength(1)
  })

  it('mirror placement adds the twin at the negated angle', () => {
    const result = addDot(baseGenome(), catalog, 0, sixth, ids.mouth!, true)
    expect(result.genome.body.map((gene) => gene.angle)).toEqual([0, sixth, -sixth])
    expect(result.added).toEqual([1, 2])
  })

  it('mirror placement on the axis adds no twin (it would be the same place)', () => {
    expect(addDot(baseGenome(), catalog, 0, 0, ids.motion!, true).genome.body).toHaveLength(2)
    expect(addDot(baseGenome(), catalog, 0, Math.PI, ids.motion!, true).genome.body).toHaveLength(2)
  })

  it('mirror placement follows the twin of the parent', () => {
    let genome = addDot(baseGenome(), catalog, 0, sixth, ids.wood!, true).genome // wood at +60° and −60°
    genome = addDot(genome, catalog, 1, 0, ids.mouth!, true).genome // a mouth on the +60° wood: its twin goes on the −60° wood
    expect(genome.body).toHaveLength(5)
    expect(genome.body[4]).toMatchObject({ dotType: ids.mouth, parentIndex: 2 })
    expect(genome.body[4]!.angle).toBeCloseTo(0)
  })

  it('mirror placement skips a twin that has no room left', () => {
    const genome = baseGenome()
    genome.body.push({ dotType: ids.wood!, parentIndex: 0, angle: -sixth })
    const result = addDot(genome, catalog, 0, sixth, ids.mouth!, true)
    expect(result.genome.body).toHaveLength(3) // the −60° place is taken: only the mouth is added
  })
})

describe('mirror lookups', () => {
  it('finds the twin of a dot, itself when it is on the axis, and -1 without one', () => {
    const genome = addDot(addDot(baseGenome(), catalog, 0, 0, ids.motion!, false).genome, catalog, 0, sixth, ids.mouth!, true).genome
    expect(mirrorIndexOf(genome.body, 0)).toBe(0)
    expect(mirrorIndexOf(genome.body, 1)).toBe(1) // motion on the axis
    expect(mirrorIndexOf(genome.body, 2)).toBe(3)
    expect(mirrorIndexOf(genome.body, 3)).toBe(2)
    const lonely = addDot(baseGenome(), catalog, 0, sixth, ids.mouth!, false).genome
    expect(mirrorIndexOf(lonely.body, 1)).toBe(-1)
  })

  it('mirrorBranch copies a whole branch to the other side', () => {
    let genome = addDot(baseGenome(), catalog, 0, sixth, ids.wood!, false).genome
    genome = addDot(genome, catalog, 1, sixth, ids.mouth!, false).genome
    const result = mirrorBranch(genome, catalog, 1)
    expect(result.error).toBeUndefined()
    expect(result.genome.body.slice(3)).toEqual([
      { dotType: ids.wood, parentIndex: 0, angle: -sixth },
      { dotType: ids.mouth, parentIndex: 3, angle: -sixth },
    ])
    expect(mirrorBranch(result.genome, catalog, 1).error).toBeTruthy() // the twin exists now
  })

  it('mirrorBranch refuses a dot on the axis, the core and a branch whose parent has no twin', () => {
    const onAxis = addDot(baseGenome(), catalog, 0, 0, ids.motion!, false).genome
    expect(mirrorBranch(onAxis, catalog, 1).error).toContain('own mirror')
    expect(mirrorBranch(onAxis, catalog, 0).error).toBeTruthy()
    let genome = addDot(baseGenome(), catalog, 0, sixth, ids.wood!, false).genome
    genome = addDot(genome, catalog, 1, 0, ids.mouth!, false).genome
    expect(mirrorBranch(genome, catalog, 2).error).toContain('parent')
  })
})

describe('duplicate, angle and type', () => {
  it('duplicates a branch into the next free place of its parent', () => {
    let genome = addDot(baseGenome(), catalog, 0, 0, ids.wood!, false).genome
    genome = addDot(genome, catalog, 1, sixth, ids.mouth!, false).genome
    const result = duplicateBranch(genome, catalog, 1)
    expect(result.error).toBeUndefined()
    expect(result.genome.body).toHaveLength(5)
    expect(result.genome.body[3]).toMatchObject({ dotType: ids.wood, parentIndex: 0 })
    expect(result.genome.body[4]).toMatchObject({ dotType: ids.mouth, parentIndex: 3 })
    expect(result.genome.body[4]!.angle).toBeCloseTo(sixth)
    expect(subtreeOf(result.genome.body, 3)).toEqual([3, 4])
  })

  it('refuses to duplicate when nothing is free or the core is chosen', () => {
    const genome = baseGenome()
    for (let slot = 0; slot < 6; slot++) genome.body.push({ dotType: ids.mouth!, parentIndex: 0, angle: normalizeAngle(slot * sixth) })
    expect(duplicateBranch(genome, catalog, 1).error).toContain('free place')
    expect(duplicateBranch(genome, catalog, 0).error).toBeTruthy()
  })

  it('turns a dot to a free angle and refuses a taken one', () => {
    const genome = addDot(addDot(baseGenome(), catalog, 0, 0, ids.mouth!, false).genome, catalog, 0, sixth, ids.mouth!, false).genome
    expect(setDotAngle(genome, 1, 2 * sixth).genome.body[1]!.angle).toBeCloseTo(2 * sixth)
    expect(setDotAngle(genome, 1, sixth).error).toContain('already')
    expect(setDotAngle(genome, 0, 1).error).toBeTruthy()
    expect(setDotAngle(genome, 1, Number.NaN).error).toBeTruthy()
  })

  it('changes a dot type and drops the wires the new type cannot carry', () => {
    const genome = grazerBody()
    genome.hiddenNeuronCount = 1
    genome.connections.push({ sourceIsHidden: false, sourceId: neuronId(catalog, 4, 3), targetIsOutput: true, targetId: neuronId(catalog, 1, 0), weight: 1 })
    const result = changeDotType(genome, catalog, 4, ids.mouth!) // the radar becomes a mouth
    expect(result.genome.connections).toHaveLength(0)
    expect(result.removedConnections).toBe(1)
    expect(changeDotType(genome, catalog, 0, ids.mouth!).error).toBeTruthy()
    expect(changeDotType(genome, catalog, 1, ids.fat!).error).toBeTruthy()
  })
})

describe('removing dots keeps the brain valid', () => {
  it('removes a dot with everything on it and reindexes the parents', () => {
    let genome = addDot(baseGenome(), catalog, 0, 0, ids.wood!, false).genome // 1
    genome = addDot(genome, catalog, 1, 0, ids.mouth!, false).genome // 2 on 1
    genome = addDot(genome, catalog, 0, sixth, ids.leaf!, false).genome // 3
    genome = addDot(genome, catalog, 3, 0, ids.leaf!, false).genome // 4 on 3
    const result = removeSubtree(genome, catalog, 1)
    expect(result.removedDots).toBe(2)
    expect(result.genome.body).toHaveLength(3)
    expect(result.genome.body.map((gene) => gene.parentIndex)).toEqual([-1, 0, 1])
  })

  it('renumbers the neuron ids of the dots that stay and drops the wires of the dots that go', () => {
    const genome = grazerBody() // 0 core, 1 motion, 2 mouth, 3 mouth, 4 radar, 5 brain
    genome.connections.push(
      { sourceIsHidden: false, sourceId: neuronId(catalog, 4, 5), targetIsOutput: true, targetId: neuronId(catalog, 1, 1), weight: 2 },
      { sourceIsHidden: false, sourceId: neuronId(catalog, 0, 0), targetIsOutput: true, targetId: neuronId(catalog, 1, 0), weight: 1 },
    )
    const result = removeSubtree(genome, catalog, 2) // a mouth: everything after it moves down by one
    expect(result.removedConnections).toBe(0)
    expect(result.genome.connections[0]).toMatchObject({ sourceId: neuronId(catalog, 3, 5), targetId: neuronId(catalog, 1, 1) })
    const withoutRadar = removeSubtree(genome, catalog, 4)
    expect(withoutRadar.removedConnections).toBe(1)
    expect(withoutRadar.genome.connections).toHaveLength(1)
    for (const connection of withoutRadar.genome.connections) expect(connectionProblem(withoutRadar.genome, catalog, connection)).toBeNull()
  })

  it('trims the hidden neurons when the last brain dot goes', () => {
    const genome = grazerBody()
    genome.hiddenNeuronCount = 5
    genome.connections.push({ sourceIsHidden: true, sourceId: 3, targetIsOutput: true, targetId: neuronId(catalog, 1, 0), weight: 1 })
    const result = removeSubtree(genome, catalog, 5)
    expect(result.genome.hiddenNeuronCount).toBe(0)
    expect(result.genome.connections).toHaveLength(0)
  })

  it('never removes the core', () => {
    expect(removeSubtree(baseGenome(), catalog, 0).error).toBeTruthy()
  })
})

describe('brain editing', () => {
  const base = () => {
    const genome = grazerBody()
    genome.hiddenNeuronCount = 3
    return genome
  }
  const radarInput = neuronId(catalog, 4, 2)
  const motionOutput = neuronId(catalog, 1, 0)

  it('lists the inputs and outputs of the body, grouped per dot', () => {
    const inputs = portGroups(base(), catalog, true)
    expect(inputs.map((group) => [group.nodeIndex, group.typeName, group.channels.length])).toEqual([[0, 'core', 2], [4, 'radar', 24]])
    expect(inputs[1]!.channels[6]!.label).toBe('sector 2 · otherKind')
    const outputs = portGroups(base(), catalog, false)
    expect(outputs.map((group) => [group.nodeIndex, group.channels.map((channel) => channel.label)])).toEqual([[1, ['thrust x', 'thrust y']]])
  })

  it('joins an input to an output, an input to a hidden neuron, a hidden neuron to an output and a lower hidden neuron to a higher one', () => {
    let genome = base()
    for (const [from, to] of [
      [{ kind: 'input', id: radarInput }, { kind: 'output', id: motionOutput }],
      [{ kind: 'input', id: radarInput }, { kind: 'hidden', id: 0 }],
      [{ kind: 'hidden', id: 0 }, { kind: 'output', id: motionOutput }],
      [{ kind: 'hidden', id: 0 }, { kind: 'hidden', id: 2 }],
    ] as const) {
      const result = connectPorts(genome, catalog, from, to)
      expect(result.error).toBeUndefined()
      genome = result.genome
    }
    expect(genome.connections).toHaveLength(4)
    for (const connection of genome.connections) expect(connectionProblem(genome, catalog, connection)).toBeNull()
  })

  it('accepts a drag that starts at the receiving end when only one reading is possible', () => {
    const result = connectPorts(base(), catalog, { kind: 'output', id: motionOutput }, { kind: 'input', id: radarInput })
    expect(result.genome.connections[0]).toMatchObject({ sourceIsHidden: false, sourceId: radarInput, targetIsOutput: true, targetId: motionOutput })
    const fromHidden = connectPorts(base(), catalog, { kind: 'hidden', id: 1 }, { kind: 'input', id: radarInput })
    expect(fromHidden.genome.connections[0]).toMatchObject({ sourceIsHidden: false, sourceId: radarInput, targetIsOutput: false, targetId: 1 })
  })

  it('refuses input→input, output→output, output as a start toward nothing, equal or backward hidden', () => {
    const genome = base()
    expect(connectPorts(genome, catalog, { kind: 'input', id: radarInput }, { kind: 'input', id: neuronId(catalog, 0, 0) }).error).toBeTruthy()
    expect(connectPorts(genome, catalog, { kind: 'output', id: motionOutput }, { kind: 'output', id: motionOutput + 1 }).error).toBeTruthy()
    expect(connectPorts(genome, catalog, { kind: 'hidden', id: 1 }, { kind: 'hidden', id: 1 }).error).toBeTruthy()
    expect(connectPorts(genome, catalog, { kind: 'hidden', id: 2 }, { kind: 'hidden', id: 0 }).error).toContain('lower-numbered')
  })

  it('refuses a hidden neuron that does not exist', () => {
    expect(connectPorts(base(), catalog, { kind: 'input', id: radarInput }, { kind: 'hidden', id: 3 }).error).toBeTruthy()
  })

  it('returns the existing wire instead of a duplicate', () => {
    const first = connectPorts(base(), catalog, { kind: 'input', id: radarInput }, { kind: 'output', id: motionOutput }, 2)
    const again = connectPorts(first.genome, catalog, { kind: 'input', id: radarInput }, { kind: 'output', id: motionOutput }, 5)
    expect(again.existed).toBe(true)
    expect(again.index).toBe(0)
    expect(again.genome.connections).toHaveLength(1)
    expect(again.genome.connections[0]!.weight).toBe(2)
  })

  it('stops at the maximum number of connections', () => {
    const genome = base()
    for (let count = 0; count < 400; count++) genome.connections.push({ sourceIsHidden: false, sourceId: radarInput, targetIsOutput: true, targetId: motionOutput, weight: count / 100 })
    expect(connectPorts(genome, catalog, { kind: 'input', id: neuronId(catalog, 0, 0) }, { kind: 'output', id: motionOutput }).error).toContain('at most 400')
  })

  it('sets a weight within the limits (rounded to hundredths) and removes a wire', () => {
    let genome = connectPorts(base(), catalog, { kind: 'input', id: radarInput }, { kind: 'output', id: motionOutput }).genome
    expect(setWeight(genome, catalog, 0, 3.14159).connections[0]!.weight).toBe(3.14)
    expect(setWeight(genome, catalog, 0, 99).connections[0]!.weight).toBe(10)
    expect(setWeight(genome, catalog, 0, -99).connections[0]!.weight).toBe(-10)
    expect(setWeight(genome, catalog, 0, Number.NaN).connections[0]!.weight).toBe(1)
    genome = removeConnection(genome, 0)
    expect(genome.connections).toHaveLength(0)
  })

  it('adds hidden neurons up to what the brain dots allow, and removes the last with its wires', () => {
    let genome = grazerBody()
    for (let count = 0; count < 8; count++) genome = addHiddenNeuron(genome, catalog).genome
    expect(genome.hiddenNeuronCount).toBe(8)
    expect(addHiddenNeuron(genome, catalog).error).toContain('full')
    expect(addHiddenNeuron(baseGenome(), catalog).error).toContain('brain dot')
    genome = connectPorts(genome, catalog, { kind: 'input', id: radarInput }, { kind: 'hidden', id: 7 }).genome
    const trimmed = removeLastHiddenNeuron(genome, catalog)
    expect(trimmed.genome.hiddenNeuronCount).toBe(7)
    expect(trimmed.genome.connections).toHaveLength(0)
    expect(trimmed.removedConnections).toBe(1)
    expect(removeLastHiddenNeuron(baseGenome(), catalog).error).toBeTruthy()
  })

  it('cleanGenome keeps what is valid and counts what it drops', () => {
    const genome = base()
    genome.connections.push(
      { sourceIsHidden: false, sourceId: radarInput, targetIsOutput: true, targetId: motionOutput, weight: 1 },
      { sourceIsHidden: false, sourceId: neuronId(catalog, 2, 0), targetIsOutput: true, targetId: motionOutput, weight: 1 }, // a mouth has no input
      { sourceIsHidden: true, sourceId: 2, targetIsOutput: false, targetId: 1, weight: 1 }, // listens to a higher neuron
    )
    const cleaned = cleanGenome(genome, catalog)
    expect(cleaned.removedConnections).toBe(2)
    expect(cleaned.genome.connections).toHaveLength(1)
  })
})

describe('numbers and warnings', () => {
  it('adds up the build cost (not the core), the energy capacity and the upkeep', () => {
    const genome = addDot(grazerBody(), catalog, 0, Math.PI, ids.energyStorage!, false).genome
    const stats = designStats(genome, catalog)
    expect(stats.dotCount).toBe(7)
    expect(stats.energyCapacity).toBe(2 + 3)
    expect(stats.buildCost).toBeCloseTo(0.5 + 0.6 + 0.6 + 0.5 + 0.8 + 0.6)
    expect(stats.upkeepPerSecond).toBeGreaterThan(0)
    expect(stats.byType.find((entry) => entry.name === 'mouth')!.count).toBe(2)
    expect(stats.byType.map((entry) => entry.name)).toEqual(['core', 'mouth', 'energyStorage', 'brain', 'radar', 'motion'])
  })

  const idsOf = (genome: ReturnType<typeof baseGenome>) => designWarnings(genome, catalog).map((warning) => warning.id)

  it('warns about a body that can get no energy and one with no storage', () => {
    expect(idsOf(baseGenome())).toEqual(['no-food-source', 'no-storage'])
    const plant = addDot(baseGenome(), catalog, 0, 0, ids.leaf!, false).genome
    expect(idsOf(plant)).toEqual(['no-storage'])
  })

  it('warns about moving dots with no brain, a radar nothing reads and a motion dot nothing steers', () => {
    const noBrain = addDot(baseGenome(), catalog, 0, 0, ids.motion!, false).genome
    expect(idsOf(noBrain)).toContain('brainless')
    const genome = grazerBody()
    expect(idsOf(genome)).toEqual(expect.arrayContaining(['radar-4', 'motion-1']))
    genome.connections.push({ sourceIsHidden: false, sourceId: neuronId(catalog, 4, 0), targetIsOutput: true, targetId: neuronId(catalog, 1, 0), weight: 1 })
    expect(idsOf(genome)).not.toContain('radar-4')
    expect(idsOf(genome)).not.toContain('motion-1')
  })

  it('reports a body over the limit as an error', () => {
    const genome = baseGenome()
    for (let count = 1; count <= 41; count++) genome.body.push({ dotType: ids.wood!, parentIndex: count - 1, angle: 0 })
    expect(designWarnings(genome, catalog).find((warning) => warning.id === 'over-limit')!.level).toBe('error')
  })
})

describe('angles', () => {
  it('normalises into (−π, π] and measures the smaller turn', () => {
    expect(normalizeAngle(3 * Math.PI)).toBeCloseTo(Math.PI)
    expect(normalizeAngle(-3 * Math.PI)).toBeCloseTo(Math.PI)
    expect(angleDifference(0.1, 2 * Math.PI - 0.1)).toBeCloseTo(0.2)
  })
})
