import type { DesignCatalog, DesignDotType, Genome } from '@/services/creatureApi'

const dot = (name: string, id: number, extra: Partial<DesignDotType> = {}): DesignDotType => ({
  name, id, placeable: name !== 'core' && name !== 'fat', buildCost: 0.5, upkeepPerSecond: 0.002, health: 1, weight: 1, radius: 1, nutrition: 0.4,
  isRigid: false, inputChannels: 0, outputChannels: 0, description: name, ...extra,
})

/** The catalog the real backend sends with its default rules (numbers copied from GameData/evolutionRules.json at the time of writing). */
export const catalog: DesignCatalog = {
  dotTypes: [
    dot('core', 0, { inputChannels: 2, buildCost: 1 }),
    dot('mouth', 1, { buildCost: 0.6 }),
    dot('energyStorage', 2, { buildCost: 0.6 }),
    dot('brain', 3, { buildCost: 0.8, upkeepPerSecond: 0.01 }),
    dot('motor', 4, { outputChannels: 1 }),
    dot('radar', 5, { inputChannels: 24, upkeepPerSecond: 0.006 }),
    dot('touchSensor', 6, { inputChannels: 4 }),
    dot('armor', 7, { health: 3, weight: 1.5 }),
    dot('motion', 8, { outputChannels: 2 }),
    dot('leaf', 9, { radius: 1.4, buildCost: 0.3 }),
    dot('wood', 10, { health: 2, isRigid: true }),
    dot('fat', 11),
  ],
  bondDistanceFactor: 1.05,
  bondLength: 2.1,
  radarSectorCount: 6,
  classNames: ['ownBody', 'kin', 'otherKind', 'food'],
  hiddenNeuronsPerBrainDot: 8,
  channelsPerNode: 64,
  coreEnergyCapacity: 2,
  energyStorageCapacity: 3,
  limits: { maximumBodyDots: 40, maximumHiddenNeurons: 32, maximumConnections: 400, maximumConnectionWeight: 10, maximumNameLength: 60, maximumDescriptionLength: 300 },
  lifeLimits: {
    reproductionFraction: { minimum: 0.3, maximum: 1 },
    reproductionCooldownSeconds: { minimum: 6, maximum: 150 },
    offspringEnergy: { minimum: 0.4, maximum: 8 },
    dispersalDistance: { minimum: 3, maximum: 40 },
    mutationChance: { minimum: 0.1, maximum: 0.95 },
  },
}

export const ids = Object.fromEntries(catalog.dotTypes.map((type) => [type.name, type.id])) as Record<string, number>

export const baseGenome = (): Genome => ({
  body: [{ dotType: 0, parentIndex: -1, angle: 0 }],
  hiddenNeuronCount: 0,
  connections: [],
  reproductionFraction: 0.8,
  reproductionCooldownSeconds: 30,
  offspringEnergy: 2,
  dispersalDistance: 8,
  mutationChance: 0.5,
})

/** core, motion in front, mouths at ±60°, radar at +120°, brain at −120° (the seed grazer's body without its storage). */
export function grazerBody(): Genome {
  const genome = baseGenome()
  const sixth = Math.PI / 3
  genome.body.push(
    { dotType: ids.motion!, parentIndex: 0, angle: 0 },
    { dotType: ids.mouth!, parentIndex: 0, angle: sixth },
    { dotType: ids.mouth!, parentIndex: 0, angle: -sixth },
    { dotType: ids.radar!, parentIndex: 0, angle: 2 * sixth },
    { dotType: ids.brain!, parentIndex: 0, angle: -2 * sixth },
  )
  return genome
}
