/**
 * Where each number of an organism's `activations` belongs: the backend sends every neuron's value in the brain's own order
 * (all inputs by body node, then the hidden neurons, then all outputs by body node), and the genome says which dot and channel that is.
 * This module rebuilds that order (the same walk as Services/EvolutionBrain.cs) and resolves the genome's wires to activation indexes. Pure.
 */
import type { DesignCatalog, Genome } from '@/services/creatureApi'
import { channelOfNeuron, dotTypeById, maximumHiddenNeurons, nodeOfNeuron } from '@/helpers/creatureDesign'

export interface ActivationNode {
  /** Index into `activations`. */
  index: number
  kind: 'input' | 'hidden' | 'output'
  /** The body dot it belongs to (inputs and outputs), or -1 for a hidden neuron. */
  nodeIndex: number
  /** The dot type's name ("radar"), or "" for a hidden neuron. */
  typeName: string
  /** The channel of that dot, or the hidden neuron's number. */
  channel: number
}

export interface ActivationWire {
  from: number
  to: number
  weight: number
}

export interface ActivationLayout {
  inputs: ActivationNode[]
  hidden: ActivationNode[]
  outputs: ActivationNode[]
  wires: ActivationWire[]
  /** inputs + hidden + outputs: what `activations.length` must be. */
  total: number
}

export function activationLayout(genome: Genome, catalog: DesignCatalog): ActivationLayout {
  const inputs: ActivationNode[] = []
  genome.body.forEach((gene, nodeIndex) => {
    const type = dotTypeById(catalog, gene.dotType)
    for (let channel = 0; channel < type.inputChannels; channel++) inputs.push({ index: inputs.length, kind: 'input', nodeIndex, typeName: type.name, channel })
  })

  const hiddenCount = Math.min(genome.hiddenNeuronCount, maximumHiddenNeurons(genome, catalog))
  const hidden: ActivationNode[] = Array.from({ length: hiddenCount }, (_, number) => ({ index: inputs.length + number, kind: 'hidden', nodeIndex: -1, typeName: '', channel: number }))

  const outputs: ActivationNode[] = []
  const firstOutput = inputs.length + hiddenCount
  genome.body.forEach((gene, nodeIndex) => {
    const type = dotTypeById(catalog, gene.dotType)
    for (let channel = 0; channel < type.outputChannels; channel++) outputs.push({ index: firstOutput + outputs.length, kind: 'output', nodeIndex, typeName: type.name, channel })
  })

  const inputOf = new Map(inputs.map((node) => [`${node.nodeIndex}:${node.channel}`, node.index]))
  const outputOf = new Map(outputs.map((node) => [`${node.nodeIndex}:${node.channel}`, node.index]))
  const wires: ActivationWire[] = []
  for (const connection of genome.connections) {
    const from = connection.sourceIsHidden
      ? connection.sourceId >= 0 && connection.sourceId < hiddenCount ? inputs.length + connection.sourceId : undefined
      : inputOf.get(`${nodeOfNeuron(catalog, connection.sourceId)}:${channelOfNeuron(catalog, connection.sourceId)}`)
    const to = connection.targetIsOutput
      ? outputOf.get(`${nodeOfNeuron(catalog, connection.targetId)}:${channelOfNeuron(catalog, connection.targetId)}`)
      : connection.targetId >= 0 && connection.targetId < hiddenCount ? inputs.length + connection.targetId : undefined
    if (from !== undefined && to !== undefined) wires.push({ from, to, weight: connection.weight })
  }
  return { inputs, hidden, outputs, wires, total: inputs.length + hiddenCount + outputs.length }
}

/** Neurons with a value this far from zero count as "active". */
export const ACTIVE_THRESHOLD = 0.05

export const activeCount = (activations: readonly number[]): number => activations.filter((value) => Math.abs(value) > ACTIVE_THRESHOLD).length

/** How much signal a wire carries now: the weight times what its source says. */
export const wireSignal = (wire: ActivationWire, activations: readonly number[]): number => wire.weight * (activations[wire.from] ?? 0)

/** A short name for a neuron, for tooltips: "radar (dot 4) sector 2 · otherKind", "hidden 3", "motion (dot 1) thrust x". */
export function describeNode(node: ActivationNode, catalog: DesignCatalog): string {
  if (node.kind === 'hidden') return `hidden neuron ${node.channel + 1}`
  const classes = catalog.classNames.length
  const channelText =
    node.typeName === 'radar' ? `sector ${Math.floor(node.channel / classes) + 1} · ${catalog.classNames[node.channel % classes] ?? ''}`
    : node.typeName === 'touchSensor' ? `touch · ${catalog.classNames[node.channel] ?? ''}`
    : node.typeName === 'core' ? (node.channel === 0 ? 'bias' : 'energy')
    : node.typeName === 'motion' ? (node.channel === 0 ? 'thrust x' : 'thrust y')
    : node.typeName === 'motor' ? 'twist'
    : `channel ${node.channel}`
  return `${node.typeName} (dot ${node.nodeIndex}) ${channelText}`
}
