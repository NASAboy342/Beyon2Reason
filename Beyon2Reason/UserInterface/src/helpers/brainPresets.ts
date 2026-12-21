/**
 * One-click brain wiring: the maths the hand-written seeds use (EvolutionSeedGenomes.WireSteering / WireSearching).
 * A preset needs a brain dot (without one the brain does nothing), a motion dot to steer, and for the chasing ones a radar.
 * It uses the first radar and steers every motion dot; wires it creates replace the weight of a wire that already joins the same two ports.
 */
import type { ConnectionGene, DesignCatalog, Genome } from '@/services/creatureApi'
import { cloneGenome, countOfType, layoutBody, neuronId, sameEnds } from '@/helpers/creatureDesign'

export type PresetId = 'chaseFood' | 'chaseOther' | 'fleeOther' | 'wander'

export interface PresetInfo {
  id: PresetId
  label: string
  hint: string
}

export const PRESETS: PresetInfo[] = [
  { id: 'chaseFood', label: 'Chase food', hint: 'The radar pushes the motion dots toward loose food' },
  { id: 'chaseOther', label: 'Chase other kinds', hint: 'The radar pushes the motion dots toward other kinds (prey)' },
  { id: 'fleeOther', label: 'Flee other kinds', hint: 'The radar pushes the motion dots away from other kinds (danger)' },
  { id: 'wander', label: 'Wander forward', hint: 'The bias input pushes the motion dots gently forward' },
]

const CHASE_GAIN = 6
const WANDER_GAIN = 0.8

const indexesOf = (genome: Genome, catalog: DesignCatalog, name: string): number[] =>
  genome.body.flatMap((gene, index) => (catalog.dotTypes.find((type) => type.id === gene.dotType)?.name === name ? [index] : []))

/** Why a preset cannot be used on this body (null = it can). */
export function presetProblem(id: PresetId, genome: Genome, catalog: DesignCatalog): string | null {
  if (countOfType(genome, catalog, 'brain') === 0) return 'Add a brain dot first: without one the brain does nothing.'
  if (countOfType(genome, catalog, 'motion') === 0) return 'Add a motion dot first: there is nothing to steer.'
  if (id !== 'wander' && countOfType(genome, catalog, 'radar') === 0) return 'Add a radar dot first: there is nothing to see with.'
  return null
}

/** The wires of a preset (empty when the preset does not apply). */
export function presetConnections(id: PresetId, genome: Genome, catalog: DesignCatalog): ConnectionGene[] {
  if (presetProblem(id, genome, catalog)) return []
  const layout = layoutBody(genome.body, catalog)
  const motionDots = indexesOf(genome, catalog, 'motion')
  const connections: ConnectionGene[] = []

  if (id === 'wander') {
    const biasInput = neuronId(catalog, 0, 0)
    for (const motion of motionDots) {
      const forwardInMotionFrame = 0 - layout[motion]!.worldAngle // the core faces 0
      connections.push(wire(biasInput, neuronId(catalog, motion, 0), WANDER_GAIN * Math.cos(forwardInMotionFrame)))
      connections.push(wire(biasInput, neuronId(catalog, motion, 1), WANDER_GAIN * Math.sin(forwardInMotionFrame)))
    }
    return connections
  }

  const className = id === 'chaseFood' ? 'food' : 'otherKind'
  const classIndex = catalog.classNames.indexOf(className)
  const gain = id === 'fleeOther' ? -CHASE_GAIN : CHASE_GAIN
  const radar = indexesOf(genome, catalog, 'radar')[0]!
  const radarFacing = layout[radar]!.worldAngle
  for (const motion of motionDots) {
    for (let sector = 0; sector < catalog.radarSectorCount; sector++) {
      const sectorCenter = ((sector + 0.5) * 2 * Math.PI) / catalog.radarSectorCount
      const localDirection = radarFacing + sectorCenter - layout[motion]!.worldAngle
      const input = neuronId(catalog, radar, sector * catalog.classNames.length + classIndex)
      connections.push(wire(input, neuronId(catalog, motion, 0), gain * Math.cos(localDirection)))
      connections.push(wire(input, neuronId(catalog, motion, 1), gain * Math.sin(localDirection)))
    }
  }
  return connections
}

const wire = (sourceId: number, targetId: number, weight: number): ConnectionGene => ({
  sourceIsHidden: false,
  sourceId,
  targetIsOutput: true,
  targetId,
  weight: Math.round(weight * 100) / 100,
})

export interface PresetResult {
  genome: Genome
  added: number
  error?: string
}

export function applyPreset(id: PresetId, genome: Genome, catalog: DesignCatalog): PresetResult {
  const problem = presetProblem(id, genome, catalog)
  if (problem) return { genome, added: 0, error: problem }
  const result = cloneGenome(genome)
  let added = 0
  for (const connection of presetConnections(id, genome, catalog)) {
    const existing = result.connections.find((other) => sameEnds(other, connection))
    if (existing) existing.weight = connection.weight
    else if (result.connections.length < catalog.limits.maximumConnections) {
      result.connections.push(connection)
      added++
    }
  }
  return { genome: result, added }
}
