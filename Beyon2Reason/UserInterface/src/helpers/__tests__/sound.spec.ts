import { describe, expect, it } from 'vitest'
import type { FrameEvent } from '../frameDiff'
import { MAXIMUM_VOICES_PER_WINDOW, panOf, pitchOfSpecies, planSounds, planToolSound, VoiceLimiter, VOICES_PER_KIND, WINDOW_MILLISECONDS } from '../sound'
import { TOOLS } from '../evolutionTools'

const context = { worldWidth: 900 }

describe('pitchOfSpecies', () => {
  it('stays on a pentatonic scale, two octaves, and a kind always sounds the same', () => {
    expect(pitchOfSpecies(0)).toBeCloseTo(261.63)
    expect(pitchOfSpecies(4)).toBeCloseTo(261.63 * Math.pow(2, 9 / 12))
    expect(pitchOfSpecies(5)).toBeCloseTo(523.25, 1) // the same note an octave up
    expect(pitchOfSpecies(10)).toBeCloseTo(261.63) // and back
    expect(pitchOfSpecies(7)).toBe(pitchOfSpecies(7))
    for (let species = 0; species < 60; species++) expect(pitchOfSpecies(species)).toBeGreaterThan(250)
  })
})

describe('panOf', () => {
  it('goes from left to right with the world x and never reaches the extremes', () => {
    expect(panOf(0, 900)).toBeCloseTo(-0.8)
    expect(panOf(450, 900)).toBeCloseTo(0)
    expect(panOf(900, 900)).toBeCloseTo(0.8)
    expect(panOf(-500, 900)).toBe(-0.8)
    expect(panOf(5000, 900)).toBe(0.8)
  })
})

describe('planSounds', () => {
  const birth = (species = 1): FrameEvent => ({ kind: 'birth', x: 450, y: 10, species })

  it('makes a soft ping for a birth, in the kind\'s pitch', () => {
    const [voice] = planSounds([birth(3)], context)
    expect(voice).toMatchObject({ kind: 'birth', wave: 'sine', frequency: pitchOfSpecies(3), pan: 0 })
    expect(voice!.gain).toBeLessThan(0.6)
  })

  it('makes a bigger body fall lower and longer when it dies', () => {
    const small = planSounds([{ kind: 'death', x: 0, y: 0, species: 1, dots: 2 }], context)[0]!
    const big = planSounds([{ kind: 'death', x: 0, y: 0, species: 1, dots: 12 }], context)[0]!
    expect(big.frequency).toBeLessThan(small.frequency)
    expect(big.duration).toBeGreaterThan(small.duration)
    expect(small.endFrequency).toBeLessThan(small.frequency)
    expect(small.wave).toBe('triangle')
  })

  it('keeps a hit very short and quiet, a die-off low and long, a new kind three rising notes, an extinct kind two falling ones', () => {
    const hit = planSounds([{ kind: 'hit', x: 0, y: 0, species: 1 }], context)[0]!
    expect(hit.duration).toBeLessThan(0.05)
    expect(hit.gain).toBeLessThan(0.2)
    const dieOff = planSounds([{ kind: 'dieOff', count: 9, x: 450, y: 0 }], context)[0]!
    expect(dieOff).toMatchObject({ wave: 'sawtooth', pan: 0 })
    expect(dieOff.frequency).toBeLessThan(100)
    expect(dieOff.duration).toBeGreaterThan(0.4)
    const newKind = planSounds([{ kind: 'newKind', species: 4 }], context)
    expect(newKind.map((voice) => voice.frequency)).toEqual([...newKind.map((voice) => voice.frequency)].sort((a, b) => a - b))
    expect(newKind).toHaveLength(3)
    const extinct = planSounds([{ kind: 'extinctKind', species: 4 }], context)
    expect(extinct).toHaveLength(2)
    expect(extinct[1]!.frequency).toBeLessThan(extinct[0]!.frequency)
  })

  it('is silent for dots that were lost or grown, and for nothing', () => {
    expect(planSounds([{ kind: 'lost', x: 1, y: 1, species: 1 }, { kind: 'grown', x: 1, y: 1, species: 1 }], context)).toEqual([])
    expect(planSounds([], context)).toEqual([])
  })

  it('caps every kind per frame, so a storm of events is a handful of sounds', () => {
    const storm: FrameEvent[] = [
      ...Array.from({ length: 200 }, () => birth()),
      ...Array.from({ length: 200 }, () => ({ kind: 'death' as const, x: 1, y: 1, species: 1, dots: 3 })),
      ...Array.from({ length: 500 }, () => ({ kind: 'hit' as const, x: 1, y: 1, species: 1 })),
    ]
    const voices = planSounds(storm, context)
    for (const kind of ['birth', 'death', 'hit']) expect(voices.filter((voice) => voice.kind === kind)).toHaveLength(VOICES_PER_KIND[kind]!)
    expect(voices.length).toBeLessThanOrEqual(8)
  })

  it('pans a sound to where it happens', () => {
    const left = planSounds([{ kind: 'birth', x: 20, y: 0, species: 1 }], context)[0]!
    const right = planSounds([{ kind: 'birth', x: 880, y: 0, species: 1 }], context)[0]!
    expect(left.pan).toBeLessThan(-0.6)
    expect(right.pan).toBeGreaterThan(0.6)
  })
})

describe('planToolSound', () => {
  it('has a sound for every tool, all of them audible and short, and the disaster is the biggest', () => {
    for (const tool of TOOLS) {
      const voices = planToolSound(tool.id, 450, context)
      expect(voices.length, tool.id).toBeGreaterThan(0)
      for (const voice of voices) {
        expect(voice.gain, tool.id).toBeGreaterThan(0)
        expect(voice.gain, tool.id).toBeLessThanOrEqual(1)
        expect(voice.duration + voice.delay, tool.id).toBeLessThan(1)
      }
    }
    const loudest = (tool: (typeof TOOLS)[number]['id']) => Math.max(...planToolSound(tool, 450, context).map((voice) => voice.gain))
    expect(loudest('smite')).toBeGreaterThan(loudest('plant'))
    expect(planToolSound('smite', 450, context).some((voice) => voice.wave === 'noise')).toBe(true)
  })

  it('puts the sound where the click was', () => {
    expect(planToolSound('plant', 10, context)[0]!.pan).toBeLessThan(-0.7)
    expect(planToolSound('plant', 890, context)[0]!.pan).toBeGreaterThan(0.7)
  })
})

describe('VoiceLimiter', () => {
  it('lets a few voices through per window and counts again in the next one', () => {
    const limiter = new VoiceLimiter()
    let allowed = 0
    for (let voice = 0; voice < 50; voice++) if (limiter.allow(1000 + voice)) allowed++
    expect(allowed).toBe(MAXIMUM_VOICES_PER_WINDOW)
    expect(limiter.allow(1000 + WINDOW_MILLISECONDS + 60)).toBe(true)
  })
})
