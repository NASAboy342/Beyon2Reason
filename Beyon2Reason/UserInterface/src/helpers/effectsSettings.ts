/** How much the renderer shows: Off draws the plain world, Low keeps the cheap effects, Full is everything. Remembered between visits. */
export type EffectsLevel = 'off' | 'low' | 'full'

export const EFFECTS_LEVELS: EffectsLevel[] = ['off', 'low', 'full']
export const EFFECTS_STORAGE_KEY = 'beyon2reason-effects'

export interface EffectsConfig {
  /** Particles alive at once (0 = none). */
  particleLimit: number
  /** Soft glow under every organism. */
  halos: boolean
  /** Animated detail on the dots, the floor and the light sources. */
  animation: boolean
  /** Draw between frames. */
  interpolation: boolean
  /** Screen shake on disasters. */
  shake: boolean
  /** Messages about new kinds and die-offs. */
  toasts: boolean
  /** Thrusters leave a wake. */
  wakes: boolean
}

const CONFIGS: Record<EffectsLevel, EffectsConfig> = {
  off: { particleLimit: 0, halos: false, animation: false, interpolation: false, shake: false, toasts: false, wakes: false },
  low: { particleLimit: 1200, halos: false, animation: true, interpolation: true, shake: false, toasts: true, wakes: false },
  full: { particleLimit: 6000, halos: true, animation: true, interpolation: true, shake: true, toasts: true, wakes: true },
}

export const effectsConfig = (level: EffectsLevel): EffectsConfig => CONFIGS[level]

export function parseEffectsLevel(text: string | null | undefined): EffectsLevel {
  return text === 'off' || text === 'low' || text === 'full' ? text : 'full'
}

/** Off → Low → Full → Off. */
export const nextEffectsLevel = (level: EffectsLevel): EffectsLevel => EFFECTS_LEVELS[(EFFECTS_LEVELS.indexOf(level) + 1) % EFFECTS_LEVELS.length]!

export const EFFECTS_LABEL: Record<EffectsLevel, string> = { off: 'Effects off', low: 'Effects low', full: 'Effects full' }
