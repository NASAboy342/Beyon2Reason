import { describe, expect, it } from 'vitest'
import { FRAMES_PER_TYPE, MAXIMUM_SPRITE_TYPES, shaderSpecFor, spriteLayer, spriteSpecFor } from '../spriteSpecs'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

// the real data file of the game: a new unit type must always get a sprite
const GAME_UNITS = JSON.parse(
  readFileSync(resolve(process.cwd(), '..', 'GameData', 'unitDefinitions.json'), 'utf8'),
) as { identifier: string; kind: 'commander' | 'constructor' | 'factory' | 'building' | 'combatUnit'; speed: number }[]

describe('sprite specs', () => {
  it('gives every shipped unit type a look, an animation that suits it and a valid frame count', () => {
    for (const definition of GAME_UNITS) {
      const spec = spriteSpecFor(definition)
      expect([1, 2, 4]).toContain(spec.frames)
      expect(spec.frames).toBeLessThanOrEqual(FRAMES_PER_TYPE)
      expect(spec.facesHeading).toBe(definition.speed > 0) // mobile units face the way they walk, structures never turn
    }
  })

  it('walks the vehicles, spins the blades and the dish, and cycles the lights of the plants', () => {
    expect(spriteSpecFor({ identifier: 'raider', kind: 'combatUnit', speed: 60 }).animation).toBe('walk')
    expect(spriteSpecFor({ identifier: 'windTurbine', kind: 'building', speed: 0 }).animation).toBe('spin')
    expect(spriteSpecFor({ identifier: 'radarTower', kind: 'building', speed: 0 }).animation).toBe('spin')
    expect(spriteSpecFor({ identifier: 'vehiclePlant', kind: 'factory', speed: 0 }).animation).toBe('cycle')
  })

  it('still gives a type it has never heard of a painter, by what it is', () => {
    expect(spriteSpecFor({ identifier: 'newThing', kind: 'building', speed: 0 }).painter).toBe('genericBuilding')
    expect(spriteSpecFor({ identifier: 'newWalker', kind: 'combatUnit', speed: 40 }).painter).toBe('genericVehicle')
  })

  it('packs the spec for the shader: frames, rate, spin and flags', () => {
    const walker = shaderSpecFor(spriteSpecFor({ identifier: 'raider', kind: 'combatUnit', speed: 60 }))
    expect(walker[0]).toBe(2)
    expect(walker[3]).toBe(1 + 2) // faces its heading, animates only while moving
    const turbine = shaderSpecFor(spriteSpecFor({ identifier: 'windTurbine', kind: 'building', speed: 0 }))
    expect(turbine[2]).toBeGreaterThan(0)
    expect(turbine[3]).toBe(4)
  })

  it('numbers the layers by type and frame', () => {
    expect(spriteLayer(0, 0)).toBe(0)
    expect(spriteLayer(3, 2)).toBe(14)
    expect(spriteLayer(MAXIMUM_SPRITE_TYPES - 1, FRAMES_PER_TYPE - 1)).toBe(MAXIMUM_SPRITE_TYPES * FRAMES_PER_TYPE - 1)
  })
})
