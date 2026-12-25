/**
 * What the world sounds like, as data: events and tool clicks become short "voices" (a wave, a pitch, a length, a loudness, a place in the stereo
 * picture). Nothing here touches the audio hardware (that is services/soundEngine.ts), so the choices are unit-tested: a storm of events can never be
 * deafening, and a kind always sounds like itself. Pure.
 */
import type { FrameEvent } from '@/helpers/frameDiff'
import type { ToolId } from '@/helpers/evolutionTools'

export type Wave = 'sine' | 'triangle' | 'square' | 'sawtooth' | 'noise'

export interface Voice {
  kind: string
  wave: Wave
  /** Hz (ignored for noise). */
  frequency: number
  /** The pitch glides to this over the voice's length. */
  endFrequency?: number
  /** Seconds. */
  duration: number
  /** 0..1 before the master volume. */
  gain: number
  /** -1 (left) .. 1 (right). */
  pan: number
  /** Seconds after "now" at which it starts. */
  delay: number
}

/** The master volume: low on purpose, so turning sound on is never a shock. */
export const MASTER_VOLUME = 0.25
/** Voices allowed at once in any 100 ms window, however many events arrive. */
export const MAXIMUM_VOICES_PER_WINDOW = 8
export const WINDOW_MILLISECONDS = 100
/** Voices one frame may ask for, per kind of event. */
export const VOICES_PER_KIND: Record<string, number> = { birth: 3, death: 3, hit: 2, dieOff: 1, newKind: 1, extinctKind: 1 }

const PENTATONIC = [0, 2, 4, 7, 9] // semitones: any two kinds sound good together
const MIDDLE_C = 261.63

/** The pitch of a kind: a note of the pentatonic scale, one of two octaves, from its species number. */
export function pitchOfSpecies(species: number): number {
  const semitones = PENTATONIC[species % PENTATONIC.length]! + (Math.floor(species / PENTATONIC.length) % 2) * 12
  return MIDDLE_C * Math.pow(2, semitones / 12)
}

/** World x → stereo position, kept off the extremes. */
export const panOf = (positionX: number, worldWidth: number): number => Math.max(-0.8, Math.min(0.8, (positionX / Math.max(1, worldWidth)) * 2 * 0.8 - 0.8))

export interface SoundContext {
  worldWidth: number
}

/** The voices of the events of one frame (at most `VOICES_PER_KIND` of each kind). */
export function planSounds(events: FrameEvent[], context: SoundContext): Voice[] {
  const left: Record<string, number> = { ...VOICES_PER_KIND }
  const voices: Voice[] = []
  const take = (kind: string) => (left[kind] ?? 0) > 0 && (left[kind] = left[kind]! - 1, true)
  for (const event of events) {
    switch (event.kind) {
      case 'birth':
        if (take('birth')) voices.push({ kind: 'birth', wave: 'sine', frequency: pitchOfSpecies(event.species), duration: 0.14, gain: 0.45, pan: panOf(event.x, context.worldWidth), delay: 0 })
        break
      case 'death':
        if (take('death')) {
          const start = Math.max(70, 260 - event.dots * 12)
          voices.push({ kind: 'death', wave: 'triangle', frequency: start, endFrequency: start * 0.5, duration: 0.18 + Math.min(0.25, event.dots * 0.02), gain: 0.5, pan: panOf(event.x, context.worldWidth), delay: 0 })
        }
        break
      case 'hit':
        if (take('hit')) voices.push({ kind: 'hit', wave: 'square', frequency: 900, duration: 0.03, gain: 0.1, pan: panOf(event.x, context.worldWidth), delay: 0 })
        break
      case 'dieOff':
        if (take('dieOff')) voices.push({ kind: 'dieOff', wave: 'sawtooth', frequency: 70, endFrequency: 45, duration: 0.6, gain: 0.45, pan: panOf(event.x, context.worldWidth), delay: 0 })
        break
      case 'newKind':
        if (take('newKind')) for (const [index, frequency] of [392, 493.88, 587.33].entries()) voices.push({ kind: 'newKind', wave: 'sine', frequency, duration: 0.15, gain: 0.45, pan: 0, delay: index * 0.09 })
        break
      case 'extinctKind':
        if (take('extinctKind')) for (const [index, frequency] of [330, 247].entries()) voices.push({ kind: 'extinctKind', wave: 'triangle', frequency, duration: 0.22, gain: 0.45, pan: 0, delay: index * 0.14 })
        break
      default:
        break // lost and grown dots stay silent: they happen all the time
    }
  }
  return voices
}

/** The sound of using a tool at a world x. */
export function planToolSound(tool: ToolId, positionX: number, context: SoundContext): Voice[] {
  const pan = panOf(positionX, context.worldWidth)
  const voice = (partial: Partial<Voice> & Pick<Voice, 'wave' | 'frequency' | 'duration' | 'gain'>): Voice => ({ kind: `tool-${tool}`, pan, delay: 0, ...partial })
  switch (tool) {
    case 'smite':
      return [voice({ wave: 'sine', frequency: 60, endFrequency: 35, duration: 0.7, gain: 0.8 }), voice({ wave: 'noise', frequency: 0, duration: 0.35, gain: 0.45 })]
    case 'plant':
      return [voice({ wave: 'sine', frequency: 330, endFrequency: 520, duration: 0.08, gain: 0.4 })]
    case 'grazer':
    case 'creature':
      return [voice({ wave: 'sine', frequency: 300, endFrequency: 600, duration: 0.1, gain: 0.45 })]
    case 'hunter':
      return [voice({ wave: 'triangle', frequency: 220, endFrequency: 440, duration: 0.11, gain: 0.5 })]
    case 'food':
      return [0, 0.04, 0.08].map((delay) => voice({ wave: 'square', frequency: 1400 + delay * 4000, duration: 0.03, gain: 0.12, delay }))
    case 'addSource':
      return [220, 277.18, 329.63].map((frequency) => voice({ wave: 'sine', frequency, duration: 0.5, gain: 0.3 }))
    case 'removeSource':
      return [voice({ wave: 'triangle', frequency: 400, endFrequency: 150, duration: 0.2, gain: 0.4 })]
    case 'select':
      return [voice({ wave: 'sine', frequency: 700, duration: 0.03, gain: 0.2 })]
  }
}

/** At most `MAXIMUM_VOICES_PER_WINDOW` voices in any `WINDOW_MILLISECONDS`: asks "may I play one more now?". */
export class VoiceLimiter {
  private starts: number[] = []

  allow(nowMilliseconds: number): boolean {
    this.starts = this.starts.filter((start) => nowMilliseconds - start < WINDOW_MILLISECONDS)
    if (this.starts.length >= MAXIMUM_VOICES_PER_WINDOW) return false
    this.starts.push(nowMilliseconds)
    return true
  }
}
