import { describe, expect, it } from 'vitest'
import { activationLayout, activeCount, describeNode, wireSignal } from '../brainActivity'
import { neuronId } from '../creatureDesign'
import { catalog, grazerBody, ids } from './testCatalog'

/** The seed grazer's body: core 0, motion 1, mouths 2 and 3, radar 4, brain 5. */
const grazer = () => {
  const genome = grazerBody()
  genome.hiddenNeuronCount = 3
  genome.connections.push(
    { sourceIsHidden: false, sourceId: neuronId(catalog, 4, 6), targetIsOutput: true, targetId: neuronId(catalog, 1, 0), weight: 2 }, // radar sector 2 other → thrust x
    { sourceIsHidden: false, sourceId: neuronId(catalog, 0, 0), targetIsOutput: false, targetId: 1, weight: -1 }, // bias → hidden 2
    { sourceIsHidden: true, sourceId: 1, targetIsOutput: true, targetId: neuronId(catalog, 1, 1), weight: 0.5 }, // hidden 2 → thrust y
  )
  return genome
}

describe('activationLayout', () => {
  it('orders inputs by body node, then hidden, then outputs, like the backend brain', () => {
    const layout = activationLayout(grazer(), catalog)
    expect(layout.inputs).toHaveLength(2 + 24) // core bias+energy, radar 6×4
    expect(layout.hidden).toHaveLength(3)
    expect(layout.outputs).toHaveLength(2) // motion thrust x, y
    expect(layout.total).toBe(26 + 3 + 2)
    expect(layout.inputs[0]).toMatchObject({ index: 0, nodeIndex: 0, typeName: 'core', channel: 0 })
    expect(layout.inputs[2]).toMatchObject({ index: 2, nodeIndex: 4, typeName: 'radar', channel: 0 })
    expect(layout.hidden[0]!.index).toBe(26)
    expect(layout.outputs[1]).toMatchObject({ index: 26 + 3 + 1, nodeIndex: 1, typeName: 'motion', channel: 1 })
  })

  it('resolves the genome wires to activation indexes', () => {
    const layout = activationLayout(grazer(), catalog)
    expect(layout.wires).toEqual([
      { from: 2 + 6, to: 29, weight: 2 }, // radar channel 6 is input 8; thrust x is output 29
      { from: 0, to: 27, weight: -1 }, // bias → hidden 2 (index 26 + 1)
      { from: 27, to: 30, weight: 0.5 },
    ])
  })

  it('skips wires that point at something the body does not have, and caps the hidden neurons at what the brain dots allow', () => {
    const genome = grazer()
    genome.hiddenNeuronCount = 20 // one brain dot allows 8
    genome.connections.push(
      { sourceIsHidden: false, sourceId: neuronId(catalog, 2, 0), targetIsOutput: true, targetId: neuronId(catalog, 1, 0), weight: 1 }, // a mouth has no input
      { sourceIsHidden: true, sourceId: 15, targetIsOutput: true, targetId: neuronId(catalog, 1, 0), weight: 1 }, // hidden 15 does not exist
    )
    const layout = activationLayout(genome, catalog)
    expect(layout.hidden).toHaveLength(8)
    expect(layout.wires).toHaveLength(3)
  })

  it('has no outputs for a body with nothing to move, and nothing at all for a bare core', () => {
    const plant = { ...grazerBody(), body: grazerBody().body.filter((gene) => gene.dotType !== ids.motion) }
    expect(activationLayout(plant, catalog).outputs).toHaveLength(0)
    const bare = { ...grazerBody(), body: [grazerBody().body[0]!], connections: [], hiddenNeuronCount: 0 }
    expect(activationLayout(bare, catalog)).toMatchObject({ total: 2 })
  })
})

describe('activity helpers', () => {
  it('counts the neurons that are doing something', () => {
    expect(activeCount([0, 0.01, -0.02, 0.5, -0.9, 1])).toBe(3)
    expect(activeCount([])).toBe(0)
  })

  it('a wire carries its weight times what its source says', () => {
    expect(wireSignal({ from: 1, to: 2, weight: -2 }, [0, 0.5, 0])).toBe(-1)
    expect(wireSignal({ from: 9, to: 2, weight: 2 }, [0, 0.5, 0])).toBeCloseTo(0)
  })

  it('names neurons in words', () => {
    const layout = activationLayout(grazer(), catalog)
    expect(describeNode(layout.inputs[0]!, catalog)).toBe('core (dot 0) bias')
    expect(describeNode(layout.inputs[8]!, catalog)).toBe('radar (dot 4) sector 2 · otherKind')
    expect(describeNode(layout.hidden[1]!, catalog)).toBe('hidden neuron 2')
    expect(describeNode(layout.outputs[1]!, catalog)).toBe('motion (dot 1) thrust y')
  })
})
