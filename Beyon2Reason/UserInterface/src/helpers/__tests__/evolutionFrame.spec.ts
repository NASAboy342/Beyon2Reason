import { describe, expect, it } from 'vitest'
import {
  dotAngle, dotMeta, dotOrganism, dotX, dotY, EvolutionFrameError, findOrganismAt, findSourceAt, metaDotType, metaHealthSteps, metaIsLoose, metaSpecies,
  NO_ORGANISM, organismCenter, parseEvolutionFrame,
} from '../evolutionFrame'
import { makeEvolutionFrame } from './testEvolutionFrame'

describe('parseEvolutionFrame', () => {
  it('reads the header', () => {
    const frame = parseEvolutionFrame(makeEvolutionFrame({ tick: 77, world: 600, paused: true, speed: 4, lastTickMicros: 2500, dots: [{ x: 1, y: 2 }], sources: [[5, 6]], photons: [[7, 8], [9, 10]] }))
    expect(frame.header).toMatchObject({ tick: 77, dotCount: 1, bondCount: 0, photonCount: 2, sourceCount: 1, worldWidth: 600, worldHeight: 600, tickRateHz: 30, paused: true, speed: 4, lastTickMicros: 2500 })
  })

  it('reads dots, bonds, photons and sources as views on the same buffer', () => {
    const buffer = makeEvolutionFrame({
      dots: [{ x: 10, y: 20, angle: 1.5, type: 9, healthSteps: 3, species: 12, organism: 5 }, { x: 30, y: 40, loose: true, type: 11 }],
      bonds: [[1, 0]],
      photons: [[100, 200]],
      sources: [[300, 400]],
    })
    const frame = parseEvolutionFrame(buffer)
    expect([dotX(frame, 0), dotY(frame, 0), dotAngle(frame, 0)]).toEqual([10, 20, 1.5])
    const meta = dotMeta(frame, 0)
    expect([metaDotType(meta), metaHealthSteps(meta), metaIsLoose(meta), metaSpecies(meta)]).toEqual([9, 3, false, 12])
    expect(dotOrganism(frame, 0)).toBe(5)
    expect(metaIsLoose(dotMeta(frame, 1))).toBe(true)
    expect(dotOrganism(frame, 1)).toBe(NO_ORGANISM)
    expect(Array.from(frame.bonds)).toEqual([1, 0])
    expect(Array.from(frame.photons)).toEqual([100, 200])
    expect(Array.from(frame.sources)).toEqual([300, 400])
    expect(frame.dotWords.buffer).toBe(buffer) // zero-copy
  })

  it('accepts an empty world', () => {
    const frame = parseEvolutionFrame(makeEvolutionFrame({}))
    expect(frame.header.dotCount).toBe(0)
    expect(frame.dotWords.length).toBe(0)
  })

  it('refuses a frame that is not one, is too short or does not match its header', () => {
    expect(() => parseEvolutionFrame(new ArrayBuffer(10))).toThrow(EvolutionFrameError)
    const wrongMagic = makeEvolutionFrame({})
    new DataView(wrongMagic).setUint32(0, 0x50414e53, true) // a war snapshot
    expect(() => parseEvolutionFrame(wrongMagic)).toThrow(/magic/)
    const cut = makeEvolutionFrame({ dots: [{ x: 1, y: 1 }, { x: 2, y: 2 }] }).slice(0, 80)
    expect(() => parseEvolutionFrame(cut)).toThrow(/promises/)
  })
})

describe('picking', () => {
  const frame = parseEvolutionFrame(
    makeEvolutionFrame({
      dots: [{ x: 100, y: 100, organism: 7 }, { x: 110, y: 100, organism: 8 }, { x: 105, y: 101, loose: true }],
      sources: [[500, 500], [20, 20]],
    }),
  )

  it('finds the organism of the nearest dot within the distance', () => {
    expect(findOrganismAt(frame, 101, 100, 5)).toBe(7)
    expect(findOrganismAt(frame, 109, 100, 5)).toBe(8)
  })

  it('ignores loose food and far points', () => {
    expect(findOrganismAt(frame, 105, 101, 0.5)).toBeNull() // only the loose dot is that close
    expect(findOrganismAt(frame, 300, 300, 5)).toBeNull()
  })

  it('finds the nearest entropy source', () => {
    expect(findSourceAt(frame, 495, 498, 10)).toBe(0)
    expect(findSourceAt(frame, 25, 22, 10)).toBe(1)
    expect(findSourceAt(frame, 250, 250, 10)).toBeNull()
  })

  it('centres on the dots of an organism', () => {
    const two = parseEvolutionFrame(makeEvolutionFrame({ dots: [{ x: 10, y: 10, organism: 3 }, { x: 20, y: 30, organism: 3 }, { x: 99, y: 99, organism: 4 }] }))
    expect(organismCenter(two, 3)).toEqual({ x: 15, y: 20, dots: 2 })
    expect(organismCenter(two, 99)).toBeNull()
  })
})
