/**
 * What the world's events look like: each event becomes a few particles (and sometimes a screen shake). Pure over a ParticlePool, so it is tested.
 * Colours follow the kind (species) hue the dot shader uses for the ring, so a birth or a death shows whose it was.
 */
import { hslToRgb } from '@/helpers/evolutionKinds'
import type { FrameEvent } from '@/helpers/frameDiff'
import { PARTICLE_KIND, type ParticlePool } from '@/helpers/particles'
import type { ToolId } from '@/helpers/evolutionTools'

export type Rgb = readonly [number, number, number]

/** The colour of a kind: the hue the dot shader gives its ring (golden-angle spread of the species id). */
export function speciesColor(species: number): Rgb {
  const hue = ((species * 0.381966) % 1) * 360
  return hslToRgb(hue, 0.8, 0.58)
}

export const WHITE: Rgb = [1, 1, 1]
const RED: Rgb = [1, 0.28, 0.2]
const GREEN: Rgb = [0.4, 0.95, 0.45]
const GOLD: Rgb = [1, 0.75, 0.25]
const FIRE: Rgb = [1, 0.5, 0.12]

const TAU = Math.PI * 2
/** Sprite sizes below are written like dot radii at a glance; a sprite is drawn this much of that (a spark next to a dot should be a fleck, not a boulder). */
const SPRITE_SCALE = 0.45

/** Particles flying out in all directions. */
export function burst(pool: ParticlePool, x: number, y: number, options: { count: number; speed: number; life: number; size: number; color: Rgb; kind?: number; drag?: number; alpha?: number; spread?: number }): void {
  for (let index = 0; index < options.count; index++) {
    const angle = pool.rand() * TAU
    const speed = options.speed * (0.35 + pool.rand() * 0.65)
    pool.emit({
      x: x + Math.cos(angle) * (options.spread ?? 0),
      y: y + Math.sin(angle) * (options.spread ?? 0),
      vx: Math.cos(angle) * speed,
      vy: Math.sin(angle) * speed,
      life: options.life * (0.6 + pool.rand() * 0.8),
      size0: options.size * SPRITE_SCALE,
      size1: options.size * SPRITE_SCALE * 0.2,
      color: options.color,
      alpha: options.alpha ?? 1,
      kind: options.kind ?? PARTICLE_KIND.glow,
      drag: options.drag ?? 2.4,
    })
  }
}

/** An expanding ring. */
export function ring(pool: ParticlePool, x: number, y: number, options: { radius: number; life: number; color: Rgb; alpha?: number; startRadius?: number }): void {
  pool.emit({ x, y, life: options.life, size0: options.startRadius ?? options.radius * 0.15, size1: options.radius, color: options.color, alpha: options.alpha ?? 0.9, kind: PARTICLE_KIND.ring, drag: 0 })
}

export interface EventBudget {
  hit: number
  lost: number
  grown: number
  birth: number
  death: number
}

export const DEFAULT_BUDGET: EventBudget = { hit: 40, lost: 25, grown: 25, birth: 30, death: 30 }

/** Plays the events of one frame. Returns the screen shake they ask for (pixels). */
export function playEvents(pool: ParticlePool, events: FrameEvent[], budget: EventBudget = DEFAULT_BUDGET): number {
  const left = { ...budget }
  let shake = 0
  for (const event of events) {
    switch (event.kind) {
      case 'birth':
        if (left.birth-- <= 0) break
        ring(pool, event.x, event.y, { radius: 9, life: 0.7, color: speciesColor(event.species) })
        burst(pool, event.x, event.y, { count: 7, speed: 18, life: 0.7, size: 2.2, color: speciesColor(event.species) })
        break
      case 'death': {
        if (left.death-- <= 0) break
        const colour = speciesColor(event.species)
        ring(pool, event.x, event.y, { radius: 8 + Math.min(10, event.dots), life: 0.55, color: WHITE, alpha: 0.7 })
        burst(pool, event.x, event.y, { count: Math.min(26, 6 + event.dots * 2), speed: 38, life: 0.9, size: 2.4, color: colour, kind: PARTICLE_KIND.shard })
        burst(pool, event.x, event.y, { count: 5, speed: 7, life: 1.8, size: 3.4, color: colour, drag: 0.8, alpha: 0.7 }) // slow motes that linger
        break
      }
      case 'hit':
        if (left.hit-- <= 0) break
        burst(pool, event.x, event.y, { count: 4, speed: 30, life: 0.35, size: 1.6, color: RED, kind: PARTICLE_KIND.shard })
        burst(pool, event.x, event.y, { count: 2, speed: 14, life: 0.3, size: 1.8, color: WHITE })
        break
      case 'lost':
        if (left.lost-- <= 0) break
        ring(pool, event.x, event.y, { radius: 4, life: 0.35, color: RED, alpha: 0.8 })
        burst(pool, event.x, event.y, { count: 6, speed: 34, life: 0.5, size: 2, color: RED, kind: PARTICLE_KIND.shard })
        break
      case 'grown':
        if (left.grown-- <= 0) break
        pool.emit({ x: event.x, y: event.y, life: 0.5, size0: 0.6, size1: 2.2, color: GREEN, alpha: 0.9, kind: PARTICLE_KIND.plus, drag: 0 })
        burst(pool, event.x, event.y, { count: 3, speed: 12, life: 0.5, size: 1.5, color: GREEN })
        break
      case 'dieOff':
        ring(pool, event.x, event.y, { radius: 70, life: 1.1, color: RED, alpha: 0.6 })
        shake += Math.min(8, 2 + event.count * 0.4)
        break
      case 'newKind':
      case 'extinctKind':
        break
    }
  }
  return shake
}

/** What a click with a tool looks like at that point. Returns the screen shake it asks for (pixels). */
export function playToolEffect(pool: ParticlePool, tool: ToolId, x: number, y: number, smiteRadius: number): number {
  switch (tool) {
    case 'select':
      ring(pool, x, y, { radius: 6, life: 0.4, color: WHITE, alpha: 0.8 })
      return 0
    case 'plant':
      ring(pool, x, y, { radius: 12, life: 0.7, color: GREEN })
      burst(pool, x, y, { count: 12, speed: 22, life: 0.8, size: 2, color: GREEN })
      return 0
    case 'grazer':
    case 'hunter':
    case 'creature':
      ring(pool, x, y, { radius: 16, life: 0.8, color: tool === 'hunter' ? RED : [0.4, 0.8, 1] })
      ring(pool, x, y, { radius: 9, life: 0.55, color: WHITE, alpha: 0.7 })
      burst(pool, x, y, { count: 16, speed: 30, life: 0.8, size: 2.2, color: tool === 'hunter' ? RED : [0.4, 0.8, 1], spread: 8, drag: 3 })
      return 0
    case 'food':
      burst(pool, x, y, { count: 14, speed: 26, life: 0.7, size: 1.8, color: [1, 0.9, 0.55] })
      return 0
    case 'addSource':
      ring(pool, x, y, { radius: 40, life: 1.1, color: GOLD })
      ring(pool, x, y, { radius: 22, life: 0.8, color: WHITE, alpha: 0.6 })
      burst(pool, x, y, { count: 26, speed: 40, life: 1.1, size: 2.4, color: GOLD, kind: PARTICLE_KIND.plus })
      return 3
    case 'removeSource':
      for (let index = 0; index < 3; index++) ring(pool, x, y, { radius: 6, life: 0.5 + index * 0.1, color: GOLD, startRadius: 30 - index * 6, alpha: 0.7 })
      burst(pool, x, y, { count: 14, speed: 20, life: 0.7, size: 2, color: GOLD })
      return 0
    case 'smite':
      ring(pool, x, y, { radius: smiteRadius * 1.25, life: 0.7, color: FIRE, alpha: 0.95 })
      ring(pool, x, y, { radius: smiteRadius * 0.7, life: 0.45, color: WHITE, alpha: 0.9 })
      burst(pool, x, y, { count: 48, speed: smiteRadius * 2.2, life: 1.1, size: 3, color: FIRE, spread: smiteRadius * 0.2, drag: 2.2 })
      burst(pool, x, y, { count: 22, speed: smiteRadius * 1.4, life: 1.3, size: 2.4, color: RED, kind: PARTICLE_KIND.shard })
      return 14
  }
}

/** A thruster's wake: a few soft sparks left behind a moving dot. */
export function wake(pool: ParticlePool, x: number, y: number, angle: number, color: Rgb): void {
  const spread = (pool.rand() - 0.5) * 0.6
  const speed = 6 + pool.rand() * 8
  pool.emit({
    x: x - Math.cos(angle) * 1.2,
    y: y - Math.sin(angle) * 1.2,
    vx: -Math.cos(angle + spread) * speed,
    vy: -Math.sin(angle + spread) * speed,
    life: 0.5 + pool.rand() * 0.3,
    size0: 0.7,
    size1: 0.2,
    color,
    alpha: 0.55,
    drag: 3,
  })
}
