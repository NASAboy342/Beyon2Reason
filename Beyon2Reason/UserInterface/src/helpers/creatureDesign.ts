/**
 * Pure logic of the creature designer: where dots sit, which places are free, adding / removing / mirroring dots, keeping the brain valid,
 * the numbers and warnings of the summary. No Vue, no fetch: every rule here mirrors a rule of the backend validator
 * (Services/EvolutionGenomeValidator.cs), and every number comes from the catalog the backend sends.
 */
import type { BodyGene, ConnectionGene, DesignCatalog, DesignDotType, Genome } from '@/services/creatureApi'

export const SLOT_COUNT = 6
export const SLOT_STEP = Math.PI / 3
/** Two dots of one parent closer than this (radians) are "the same place". The backend refuses anything under 0.01. */
export const SAME_PLACE = 0.02
/** An angle within this of a slot counts as sitting in that slot. */
const SLOT_TOLERANCE = SLOT_STEP / 2

export const cloneGenome = (genome: Genome): Genome => JSON.parse(JSON.stringify(genome)) as Genome

export const dotTypeById = (catalog: DesignCatalog, id: number): DesignDotType =>
  catalog.dotTypes.find((type) => type.id === id) ?? catalog.dotTypes[0]!

export const dotTypeByName = (catalog: DesignCatalog, name: string): DesignDotType | undefined => catalog.dotTypes.find((type) => type.name === name)

const idOf = (catalog: DesignCatalog, name: string): number => dotTypeByName(catalog, name)?.id ?? -1

/** A bare core with middle-of-the-road life settings: a valid creature to start from. */
export function newGenome(catalog: DesignCatalog): Genome {
  const middle = (range: { minimum: number; maximum: number }, wanted: number) => Math.min(range.maximum, Math.max(range.minimum, wanted))
  const limits = catalog.lifeLimits
  return {
    body: [{ dotType: idOf(catalog, 'core'), parentIndex: -1, angle: 0 }],
    hiddenNeuronCount: 0,
    connections: [],
    reproductionFraction: middle(limits.reproductionFraction, 0.8),
    reproductionCooldownSeconds: middle(limits.reproductionCooldownSeconds, 30),
    offspringEnergy: middle(limits.offspringEnergy, 2),
    dispersalDistance: middle(limits.dispersalDistance, 8),
    mutationChance: middle(limits.mutationChance, 0.5),
  }
}

// ------------------------------------------------------------------------------------------------ angles

export function normalizeAngle(angle: number): number {
  if (angle > -Math.PI && angle <= Math.PI) return angle // already in range: keep it exactly as given
  const turned = ((angle % (2 * Math.PI)) + 2 * Math.PI) % (2 * Math.PI)
  return turned > Math.PI ? turned - 2 * Math.PI : turned
}

/** The smaller turn between two angles, 0 to π. */
export const angleDifference = (first: number, second: number): number => Math.abs(normalizeAngle(first - second))

export const degreesToRadians = (degrees: number): number => (degrees * Math.PI) / 180
export const radiansToDegrees = (radians: number): number => (radians * 180) / Math.PI

// ------------------------------------------------------------------------------------------------ layout

export interface PlacedDot {
  /** Position in design units (one unit = one dot radius), the core at 0,0 facing +x. y grows downward like the screen. */
  x: number
  y: number
  /** Where the dot faces: its parent's facing plus its own angle (the core faces 0). */
  worldAngle: number
  radius: number
}

/** Where the world puts every dot of a fully grown body (same formula as EvolutionWorld.PlaceOnBond). */
export function layoutBody(body: BodyGene[], catalog: DesignCatalog): PlacedDot[] {
  const placed: PlacedDot[] = []
  body.forEach((gene, index) => {
    const radius = dotTypeById(catalog, gene.dotType).radius
    if (index === 0 || gene.parentIndex < 0 || gene.parentIndex >= index) {
      placed.push({ x: 0, y: 0, worldAngle: 0, radius })
      return
    }
    const parent = placed[gene.parentIndex]!
    const direction = parent.worldAngle + gene.angle
    const distance = (parent.radius + radius) * catalog.bondDistanceFactor
    placed.push({ x: parent.x + Math.cos(direction) * distance, y: parent.y + Math.sin(direction) * distance, worldAngle: direction, radius })
  })
  return placed
}

export const childrenOf = (body: BodyGene[], index: number): number[] =>
  body.flatMap((gene, childIndex) => (childIndex > 0 && gene.parentIndex === index ? [childIndex] : []))

/** The dot and everything that hangs on it, in body order. */
export function subtreeOf(body: BodyGene[], index: number): number[] {
  const inside = new Set<number>([index])
  body.forEach((gene, childIndex) => {
    if (childIndex > index && inside.has(gene.parentIndex)) inside.add(childIndex)
  })
  return [...inside].sort((first, second) => first - second)
}

// ------------------------------------------------------------------------------------------------ slots

export interface Slot {
  /** 0..5, a multiple of 60° from the parent's facing. */
  slot: number
  angle: number
  x: number
  y: number
  /** free: a dot may go here · taken: a child already sits here · blocked: another dot is in the way. */
  state: 'free' | 'taken' | 'blocked'
}

/** The six places around a dot. `newRadius` is the radius of the dot that would go there (blocked = it would overlap another dot). */
export function slotsAround(body: BodyGene[], layout: PlacedDot[], parentIndex: number, catalog: DesignCatalog, newRadius = 1): Slot[] {
  const parent = layout[parentIndex]
  if (!parent) return []
  const children = childrenOf(body, parentIndex)
  const slots: Slot[] = []
  for (let slot = 0; slot < SLOT_COUNT; slot++) {
    const angle = normalizeAngle(slot * SLOT_STEP)
    const direction = parent.worldAngle + angle
    const distance = (parent.radius + newRadius) * catalog.bondDistanceFactor
    const x = parent.x + Math.cos(direction) * distance
    const y = parent.y + Math.sin(direction) * distance
    let state: Slot['state'] = 'free'
    if (children.some((child) => angleDifference(body[child]!.angle, angle) < SLOT_TOLERANCE)) state = 'taken'
    else if (layout.some((other, otherIndex) => otherIndex !== parentIndex && Math.hypot(other.x - x, other.y - y) < (other.radius + newRadius) * 0.9)) state = 'blocked'
    slots.push({ slot, angle, x, y, state })
  }
  return slots
}

/** The free slot of a dot nearest to a point (design units), or null when there is none. */
export function nearestFreeSlot(slots: Slot[], x: number, y: number): Slot | null {
  const free = slots.filter((slot) => slot.state === 'free')
  if (free.length === 0) return null
  return free.reduce((best, slot) => (Math.hypot(slot.x - x, slot.y - y) < Math.hypot(best.x - x, best.y - y) ? slot : best))
}

// ------------------------------------------------------------------------------------------------ neuron ids and the brain's ports

export const neuronId = (catalog: DesignCatalog, nodeIndex: number, channel: number): number => nodeIndex * catalog.channelsPerNode + channel
export const nodeOfNeuron = (catalog: DesignCatalog, id: number): number => Math.floor(id / catalog.channelsPerNode)
export const channelOfNeuron = (catalog: DesignCatalog, id: number): number => id % catalog.channelsPerNode

export interface PortChannel {
  id: number
  channel: number
  label: string
}

export interface PortGroup {
  nodeIndex: number
  typeName: string
  channels: PortChannel[]
}

function channelLabels(typeName: string, count: number, catalog: DesignCatalog, input: boolean): string[] {
  if (typeName === 'core') return ['bias (always 1)', 'energy level']
  if (typeName === 'radar') {
    const labels: string[] = []
    for (let sector = 0; sector < catalog.radarSectorCount; sector++)
      for (const className of catalog.classNames) labels.push(`sector ${sector + 1} · ${className}`)
    return labels
  }
  if (typeName === 'touchSensor') return catalog.classNames.map((className) => `touch · ${className}`)
  if (typeName === 'motion') return ['thrust x', 'thrust y']
  if (typeName === 'motor') return ['twist']
  return Array.from({ length: count }, (_, channel) => `${input ? 'input' : 'output'} ${channel + 1}`)
}

/** Every input (sensing dots) or output (moving dots) of a body, grouped by dot. */
export function portGroups(genome: Genome, catalog: DesignCatalog, input: boolean): PortGroup[] {
  const groups: PortGroup[] = []
  genome.body.forEach((gene, nodeIndex) => {
    const type = dotTypeById(catalog, gene.dotType)
    const count = input ? type.inputChannels : type.outputChannels
    if (count === 0) return
    const labels = channelLabels(type.name, count, catalog, input)
    groups.push({
      nodeIndex,
      typeName: type.name,
      channels: Array.from({ length: count }, (_, channel) => ({ id: neuronId(catalog, nodeIndex, channel), channel, label: labels[channel] ?? `${channel}` })),
    })
  })
  return groups
}

// ------------------------------------------------------------------------------------------------ brain size and validity

export const countOfType = (genome: Genome, catalog: DesignCatalog, name: string): number =>
  genome.body.filter((gene) => dotTypeById(catalog, gene.dotType).name === name).length

export const maximumHiddenNeurons = (genome: Genome, catalog: DesignCatalog): number =>
  Math.min(catalog.limits.maximumHiddenNeurons, countOfType(genome, catalog, 'brain') * catalog.hiddenNeuronsPerBrainDot)

/** Why a connection would be refused by the backend, or null when it is fine. */
export function connectionProblem(genome: Genome, catalog: DesignCatalog, connection: ConnectionGene): string | null {
  if (!Number.isFinite(connection.weight) || Math.abs(connection.weight) > catalog.limits.maximumConnectionWeight) return 'weight out of range'
  if (connection.sourceIsHidden) {
    if (connection.sourceId < 0 || connection.sourceId >= genome.hiddenNeuronCount) return 'starts at a hidden neuron that does not exist'
  } else if (!channelExists(genome, catalog, connection.sourceId, true)) return 'starts at an input the body does not have'
  if (connection.targetIsOutput) {
    if (!channelExists(genome, catalog, connection.targetId, false)) return 'ends at an output the body does not have'
  } else {
    if (connection.targetId < 0 || connection.targetId >= genome.hiddenNeuronCount) return 'ends at a hidden neuron that does not exist'
    if (connection.sourceIsHidden && connection.sourceId >= connection.targetId) return 'a hidden neuron may only listen to a lower-numbered one'
  }
  return null
}

function channelExists(genome: Genome, catalog: DesignCatalog, id: number, input: boolean): boolean {
  if (id < 0) return false
  const gene = genome.body[nodeOfNeuron(catalog, id)]
  if (!gene) return false
  const type = dotTypeById(catalog, gene.dotType)
  return channelOfNeuron(catalog, id) < (input ? type.inputChannels : type.outputChannels)
}

export interface Cleanup {
  genome: Genome
  /** Connections that were dropped because the body no longer has what they touched. */
  removedConnections: number
  removedHiddenNeurons: number
}

/** Drops every connection the body can no longer carry and trims the hidden neurons to what the brain dots allow. Never leaves anything the backend would refuse. */
export function cleanGenome(genome: Genome, catalog: DesignCatalog): Cleanup {
  const result = cloneGenome(genome)
  const hiddenLimit = maximumHiddenNeurons(result, catalog)
  const removedHiddenNeurons = Math.max(0, result.hiddenNeuronCount - hiddenLimit)
  result.hiddenNeuronCount = Math.min(result.hiddenNeuronCount, hiddenLimit)
  const kept = result.connections.filter((connection) => connectionProblem(result, catalog, connection) === null)
  const removedConnections = result.connections.length - kept.length
  result.connections = kept
  return { genome: result, removedConnections, removedHiddenNeurons }
}

/** Renumbers the neuron ids of dots after some dots were removed (`indexMap[old]` = new index, or -1 when the dot is gone); dropped ones are counted. */
function remapConnections(connections: ConnectionGene[], indexMap: number[], catalog: DesignCatalog): ConnectionGene[] {
  const result: ConnectionGene[] = []
  const remap = (id: number): number => {
    const node = indexMap[nodeOfNeuron(catalog, id)]
    return node === undefined || node < 0 ? -1 : neuronId(catalog, node, channelOfNeuron(catalog, id))
  }
  for (const connection of connections) {
    const next = { ...connection }
    if (!connection.sourceIsHidden) {
      next.sourceId = remap(connection.sourceId)
      if (next.sourceId < 0) continue
    }
    if (connection.targetIsOutput) {
      next.targetId = remap(connection.targetId)
      if (next.targetId < 0) continue
    }
    result.push(next)
  }
  return result
}

// ------------------------------------------------------------------------------------------------ editing the body

export interface EditResult {
  genome: Genome
  /** What went wrong (the genome is then unchanged), in a sentence the user can read. */
  error?: string
  /** Indexes of the dots that were added. */
  added?: number[]
  removedDots?: number
  removedConnections?: number
}

const refuse = (genome: Genome, error: string): EditResult => ({ genome, error })

function slotIsTaken(body: BodyGene[], parentIndex: number, angle: number, except = -1): boolean {
  return childrenOf(body, parentIndex).some((child) => child !== except && angleDifference(body[child]!.angle, angle) < SAME_PLACE)
}

/** Adds a dot of a type on a parent at an angle. With `mirror` its twin across the body's axis is added too when that place exists and is free. */
export function addDot(genome: Genome, catalog: DesignCatalog, parentIndex: number, angle: number, typeId: number, mirror: boolean): EditResult {
  const type = catalog.dotTypes.find((candidate) => candidate.id === typeId)
  if (!type || !type.placeable) return refuse(genome, 'That dot type cannot be placed.')
  if (parentIndex < 0 || parentIndex >= genome.body.length) return refuse(genome, 'Pick a dot to attach it to first.')
  if (genome.body.length >= catalog.limits.maximumBodyDots) return refuse(genome, `A body has at most ${catalog.limits.maximumBodyDots} dots.`)
  if (slotIsTaken(genome.body, parentIndex, angle)) return refuse(genome, 'Another dot already sits in that place.')

  const result = cloneGenome(genome)
  result.body.push({ dotType: typeId, parentIndex, angle: normalizeAngle(angle) })
  const added = [result.body.length - 1]

  if (mirror) {
    const twinParent = mirrorIndexOf(genome.body, parentIndex)
    const twinAngle = normalizeAngle(-angle)
    const roomForTwin = result.body.length < catalog.limits.maximumBodyDots
    const sameSpot = twinParent === parentIndex && angleDifference(twinAngle, angle) < SAME_PLACE
    if (twinParent >= 0 && roomForTwin && !sameSpot && !slotIsTaken(result.body, twinParent, twinAngle)) {
      result.body.push({ dotType: typeId, parentIndex: twinParent, angle: twinAngle })
      added.push(result.body.length - 1)
    }
  }
  return { genome: result, added }
}

/** The index of the dot that mirrors this one across the body's axis (the dot itself when it sits on the axis), or -1 when there is none. */
export function mirrorIndexOf(body: BodyGene[], index: number): number {
  if (index === 0) return 0
  const gene = body[index]
  if (!gene) return -1
  const parentMirror = mirrorIndexOf(body, gene.parentIndex)
  if (parentMirror < 0) return -1
  const wanted = normalizeAngle(-gene.angle)
  if (parentMirror === gene.parentIndex && angleDifference(wanted, gene.angle) < SAME_PLACE) return index
  return childrenOf(body, parentMirror).find((child) => body[child]!.dotType === gene.dotType && angleDifference(body[child]!.angle, wanted) < SAME_PLACE) ?? -1
}

/** Removes a dot and everything on it; the brain loses what referenced them. The core cannot be removed. */
export function removeSubtree(genome: Genome, catalog: DesignCatalog, index: number): EditResult {
  if (index <= 0 || index >= genome.body.length) return refuse(genome, 'The core cannot be removed.')
  const gone = new Set(subtreeOf(genome.body, index))
  const indexMap: number[] = []
  const body: BodyGene[] = []
  genome.body.forEach((gene, oldIndex) => {
    if (gone.has(oldIndex)) {
      indexMap.push(-1)
      return
    }
    indexMap.push(body.length)
    body.push({ ...gene, parentIndex: gene.parentIndex < 0 ? -1 : indexMap[gene.parentIndex]! })
  })
  const remapped: Genome = { ...cloneGenome(genome), body, connections: remapConnections(genome.connections, indexMap, catalog) }
  const cleaned = cleanGenome(remapped, catalog)
  return { genome: cleaned.genome, removedDots: gone.size, removedConnections: genome.connections.length - cleaned.genome.connections.length }
}

/** Changes the type of a dot. Connections the new type cannot carry are dropped. */
export function changeDotType(genome: Genome, catalog: DesignCatalog, index: number, typeId: number): EditResult {
  const type = catalog.dotTypes.find((candidate) => candidate.id === typeId)
  if (index <= 0 || !type || !type.placeable) return refuse(genome, 'That dot cannot change into this type.')
  const changed = cloneGenome(genome)
  changed.body[index]!.dotType = typeId
  const cleaned = cleanGenome(changed, catalog)
  return { genome: cleaned.genome, removedConnections: genome.connections.length - cleaned.genome.connections.length }
}

/** Turns a dot to another angle around its parent (radians). */
export function setDotAngle(genome: Genome, index: number, angle: number): EditResult {
  if (index <= 0 || index >= genome.body.length) return refuse(genome, 'The core has no angle.')
  if (!Number.isFinite(angle)) return refuse(genome, 'The angle must be a number.')
  const gene = genome.body[index]!
  if (slotIsTaken(genome.body, gene.parentIndex, angle, index)) return refuse(genome, 'Another dot already sits in that place.')
  const changed = cloneGenome(genome)
  changed.body[index]!.angle = normalizeAngle(angle)
  return { genome: changed }
}

/** Copies a dot's branch to the next free place of the same parent. */
export function duplicateBranch(genome: Genome, catalog: DesignCatalog, index: number): EditResult {
  if (index <= 0 || index >= genome.body.length) return refuse(genome, 'The core cannot be duplicated.')
  const branch = subtreeOf(genome.body, index)
  if (genome.body.length + branch.length > catalog.limits.maximumBodyDots) return refuse(genome, `That would be more than ${catalog.limits.maximumBodyDots} dots.`)
  const parentIndex = genome.body[index]!.parentIndex
  const rootType = dotTypeById(catalog, genome.body[index]!.dotType)
  const slot = slotsAround(genome.body, layoutBody(genome.body, catalog), parentIndex, catalog, rootType.radius).find((candidate) => candidate.state === 'free')
  if (!slot) return refuse(genome, 'There is no free place left around its parent.')
  return copyBranch(genome, branch, parentIndex, slot.angle, false)
}

/** Copies a dot's branch to the mirrored place across the body's axis. */
export function mirrorBranch(genome: Genome, catalog: DesignCatalog, index: number): EditResult {
  if (index <= 0 || index >= genome.body.length) return refuse(genome, 'The core is its own mirror.')
  if (mirrorIndexOf(genome.body, index) === index) return refuse(genome, 'This dot is already on the axis: it is its own mirror.')
  const gene = genome.body[index]!
  const parentMirror = mirrorIndexOf(genome.body, gene.parentIndex)
  if (parentMirror < 0) return refuse(genome, 'Its parent has no mirror twin yet: mirror the parent first.')
  const mirroredAngle = normalizeAngle(-gene.angle)
  if (slotIsTaken(genome.body, parentMirror, mirroredAngle)) return refuse(genome, 'The mirrored place is already taken.')
  const branch = subtreeOf(genome.body, index)
  if (genome.body.length + branch.length > catalog.limits.maximumBodyDots) return refuse(genome, `That would be more than ${catalog.limits.maximumBodyDots} dots.`)
  return copyBranch(genome, branch, parentMirror, mirroredAngle, true)
}

function copyBranch(genome: Genome, branch: number[], newParent: number, rootAngle: number, flipAngles: boolean): EditResult {
  const result = cloneGenome(genome)
  const newIndexOf = new Map<number, number>()
  const added: number[] = []
  for (const oldIndex of branch) {
    const gene = genome.body[oldIndex]!
    const isRoot = oldIndex === branch[0]
    result.body.push({
      dotType: gene.dotType,
      parentIndex: isRoot ? newParent : newIndexOf.get(gene.parentIndex)!,
      angle: isRoot ? rootAngle : flipAngles ? normalizeAngle(-gene.angle) : gene.angle,
    })
    newIndexOf.set(oldIndex, result.body.length - 1)
    added.push(result.body.length - 1)
  }
  return { genome: result, added }
}

// ------------------------------------------------------------------------------------------------ editing the brain

/** A place a wire can start or end. Inputs only start wires, outputs only end them, hidden neurons do both. */
export interface Port {
  kind: 'input' | 'hidden' | 'output'
  /** A neuron id for inputs and outputs, the neuron number for a hidden one. */
  id: number
}

export interface ConnectResult {
  genome: Genome
  /** Index of the new (or already existing) connection. */
  index?: number
  existed?: boolean
  error?: string
}

/** Joins two ports with a wire, the way the user dragged it (from → to), or says why not. */
export function connectPorts(genome: Genome, catalog: DesignCatalog, from: Port, to: Port, weight = 1): ConnectResult {
  let source = from
  let target = to
  // Dragging the "wrong" way round is fine when only one reading is possible: an output or a hidden target at the start.
  if (from.kind === 'output' && to.kind !== 'output') {
    source = to
    target = from
  } else if (from.kind === 'hidden' && to.kind === 'input') {
    source = to
    target = from
  }
  if (source.kind === 'output') return { genome, error: 'An output only receives wires.' }
  if (target.kind === 'input') return { genome, error: 'An input only sends wires: it cannot be the end of one.' }
  if (source.kind === 'hidden' && target.kind === 'hidden' && source.id >= target.id)
    return { genome, error: 'A hidden neuron may only listen to a lower-numbered hidden neuron.' }

  const connection: ConnectionGene = {
    sourceIsHidden: source.kind === 'hidden',
    sourceId: source.id,
    targetIsOutput: target.kind === 'output',
    targetId: target.id,
    weight,
  }
  const problem = connectionProblem(genome, catalog, connection)
  if (problem) return { genome, error: `That wire is not possible: ${problem}.` }
  const existing = genome.connections.findIndex((other) => sameEnds(other, connection))
  if (existing >= 0) return { genome, index: existing, existed: true }
  if (genome.connections.length >= catalog.limits.maximumConnections) return { genome, error: `A brain has at most ${catalog.limits.maximumConnections} connections.` }
  const result = cloneGenome(genome)
  result.connections.push(connection)
  return { genome: result, index: result.connections.length - 1 }
}

export const sameEnds = (first: ConnectionGene, second: ConnectionGene): boolean =>
  first.sourceIsHidden === second.sourceIsHidden && first.sourceId === second.sourceId && first.targetIsOutput === second.targetIsOutput && first.targetId === second.targetId

export function setWeight(genome: Genome, catalog: DesignCatalog, index: number, weight: number): Genome {
  const result = cloneGenome(genome)
  const limit = catalog.limits.maximumConnectionWeight
  if (result.connections[index] && Number.isFinite(weight)) result.connections[index]!.weight = Math.min(limit, Math.max(-limit, Math.round(weight * 100) / 100))
  return result
}

export function removeConnection(genome: Genome, index: number): Genome {
  const result = cloneGenome(genome)
  result.connections.splice(index, 1)
  return result
}

/** Adds one hidden neuron, if the brain dots allow it. */
export function addHiddenNeuron(genome: Genome, catalog: DesignCatalog): EditResult {
  if (genome.hiddenNeuronCount >= maximumHiddenNeurons(genome, catalog))
    return refuse(genome, countOfType(genome, catalog, 'brain') === 0 ? 'Hidden neurons need a brain dot.' : 'Every brain dot is full: add another brain dot for more hidden neurons.')
  return { genome: { ...cloneGenome(genome), hiddenNeuronCount: genome.hiddenNeuronCount + 1 } }
}

/** Removes the last hidden neuron and every wire that touched it. */
export function removeLastHiddenNeuron(genome: Genome, catalog: DesignCatalog): EditResult {
  if (genome.hiddenNeuronCount === 0) return refuse(genome, 'There are no hidden neurons.')
  const result = cloneGenome(genome)
  result.hiddenNeuronCount -= 1
  const cleaned = cleanGenome(result, catalog).genome
  return { genome: cleaned, removedConnections: genome.connections.length - cleaned.connections.length }
}

// ------------------------------------------------------------------------------------------------ numbers and warnings

export interface DesignStats {
  dotCount: number
  byType: { name: string; count: number }[]
  /** Energy the core pays to grow every dot after itself. */
  buildCost: number
  energyCapacity: number
  /** Energy per second the dots cost by existing (thrust, torque and the brain's neurons come on top). */
  upkeepPerSecond: number
  hiddenNeurons: number
  connections: number
}

export function designStats(genome: Genome, catalog: DesignCatalog): DesignStats {
  const counts = new Map<string, number>()
  let buildCost = 0
  let upkeep = 0
  genome.body.forEach((gene, index) => {
    const type = dotTypeById(catalog, gene.dotType)
    counts.set(type.name, (counts.get(type.name) ?? 0) + 1)
    if (index > 0) buildCost += type.buildCost
    upkeep += type.upkeepPerSecond
  })
  return {
    dotCount: genome.body.length,
    byType: catalog.dotTypes.filter((type) => counts.has(type.name)).map((type) => ({ name: type.name, count: counts.get(type.name)! })),
    buildCost,
    energyCapacity: catalog.coreEnergyCapacity + (counts.get('energyStorage') ?? 0) * catalog.energyStorageCapacity,
    upkeepPerSecond: upkeep,
    hiddenNeurons: genome.hiddenNeuronCount,
    connections: genome.connections.length,
  }
}

export interface DesignWarning {
  id: string
  level: 'error' | 'warning' | 'info'
  text: string
}

export function designWarnings(genome: Genome, catalog: DesignCatalog): DesignWarning[] {
  const warnings: DesignWarning[] = []
  const count = (name: string) => countOfType(genome, catalog, name)
  if (genome.body.length > catalog.limits.maximumBodyDots) warnings.push({ id: 'over-limit', level: 'error', text: `More than ${catalog.limits.maximumBodyDots} dots: the backend will refuse it.` })
  if (count('mouth') === 0 && count('leaf') === 0) warnings.push({ id: 'no-food-source', level: 'warning', text: 'No mouth and no leaf: nothing here can get energy.' })
  const movers = count('motion') + count('motor')
  if (movers > 0 && count('brain') === 0) warnings.push({ id: 'brainless', level: 'warning', text: 'Motion or motor dots but no brain dot: they will act at random.' })
  if (count('energyStorage') === 0) warnings.push({ id: 'no-storage', level: 'info', text: `No energy store: the creature holds only ${catalog.coreEnergyCapacity} energy.` })

  genome.body.forEach((gene, index) => {
    const type = dotTypeById(catalog, gene.dotType)
    if (type.name === 'radar' && !genome.connections.some((connection) => !connection.sourceIsHidden && nodeOfNeuron(catalog, connection.sourceId) === index))
      warnings.push({ id: `radar-${index}`, level: 'warning', text: `Radar (dot ${index}) sees but nothing reads it: no wire starts at it.` })
    if (type.name === 'motion' && !genome.connections.some((connection) => connection.targetIsOutput && nodeOfNeuron(catalog, connection.targetId) === index))
      warnings.push({ id: `motion-${index}`, level: 'warning', text: `Motion (dot ${index}) has no wire going into it: it will not be steered.` })
  })
  return warnings
}

/** Short lines for the library and the tooltips. */
export const describeCounts = (dots: number, hidden: number, connections: number): string =>
  `${dots} dots · ${hidden} hidden · ${connections} wires`

/** Same content, regardless of key order or float noise: used to tell whether a design has unsaved changes. */
export const designFingerprint = (name: string, description: string, genome: Genome): string => JSON.stringify([name.trim(), description.trim(), genome])
