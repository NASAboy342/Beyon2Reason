import type { SimCommand } from '@/services/simSocket'

/** The JSON commands of the game (see Api/SimulationEndpoints.cs). Pure, so the exact wire shape is tested. */
export const moveCommand = (unitIndices: number[], destinationX: number, destinationY: number): SimCommand => ({
  type: 'move',
  unitIndices,
  destinationX,
  destinationY,
})

export const buildCommand = (unitIndices: number[], unitTypeIdentifier: string, destinationX: number, destinationY: number): SimCommand => ({
  type: 'build',
  unitIndices,
  unitTypeIdentifier,
  destinationX,
  destinationY,
})

export const assistCommand = (unitIndices: number[], targetUnitIndex: number): SimCommand => ({ type: 'assist', unitIndices, targetUnitIndex })

export const produceCommand = (factoryIndex: number, unitTypeIdentifier: string, count: number): SimCommand => ({
  type: 'produce',
  factoryIndex,
  unitTypeIdentifier,
  count,
})

/** The stress test: `unitsPerTeam` units for every team, marching at each other. */
export const spawnArmiesCommand = (unitsPerTeam: number): SimCommand => ({ type: 'spawnArmies', count: unitsPerTeam })
