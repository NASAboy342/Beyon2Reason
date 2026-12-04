import { describe, expect, it } from 'vitest'
import { assistCommand, buildCommand, moveCommand, produceCommand, spawnArmiesCommand } from '../orders'

describe('order commands (the exact JSON the backend expects)', () => {
  it('move', () => {
    expect(JSON.parse(JSON.stringify(moveCommand([1, 2], 10.5, 20)))).toEqual({ type: 'move', unitIndices: [1, 2], destinationX: 10.5, destinationY: 20 })
  })

  it('build', () => {
    expect(JSON.parse(JSON.stringify(buildCommand([0], 'solarCollector', 540, 2048)))).toEqual({
      type: 'build', unitIndices: [0], unitTypeIdentifier: 'solarCollector', destinationX: 540, destinationY: 2048,
    })
  })

  it('assist', () => {
    expect(JSON.parse(JSON.stringify(assistCommand([0, 3], 7)))).toEqual({ type: 'assist', unitIndices: [0, 3], targetUnitIndex: 7 })
  })

  it('produce', () => {
    expect(JSON.parse(JSON.stringify(produceCommand(5, 'raider', 5)))).toEqual({ type: 'produce', factoryIndex: 5, unitTypeIdentifier: 'raider', count: 5 })
  })

  it('spawnArmies', () => {
    expect(JSON.parse(JSON.stringify(spawnArmiesCommand(20000)))).toEqual({ type: 'spawnArmies', count: 20000 })
  })
})
