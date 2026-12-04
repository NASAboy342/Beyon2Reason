import type { Camera } from './camera'
import {
  EFFECT_WORDS, EVENT_DEATH, EVENT_IMPACT, EVENT_MUZZLE_FLASH,
  effectIsSplash, effectKind, effectTeam, type EffectsFrame,
} from './effects'
import { seededRandom } from './terrain'

/**
 * Everything that makes a fight and a build visible: the projectiles in flight, muzzle flashes, impacts, explosions with smoke and debris,
 * and the beams of builders. It is fed with the server's effects frames (see effects.ts) and draws onto the Canvas2D layer above the units.
 * Purely decorative: a frame that never arrives just means fewer sparks. Not reactive on purpose (touched every frame).
 */
const MAXIMUM_PARTICLES = 2500
/** Below this zoom (the whole map on screen) only explosions are drawn: a flash of a rifle is less than a pixel there. */
const DETAIL_ZOOM = 0.08
const FULL_DETAIL_ZOOM = 0.25
const FAST_PROJECTILE_SPEED = 700

type ParticleKind = 'flash' | 'ring' | 'spark' | 'smoke' | 'fire' | 'debris'

interface Particle {
  kind: ParticleKind
  x: number
  y: number
  vx: number
  vy: number
  born: number
  life: number
  /** World units: the size at the end for a growing particle. */
  size: number
  team: number
  /** A rotation for debris, a direction angle for a flash. */
  angle: number
}

const glowCache = new Map<string, HTMLCanvasElement>()
/** A soft round glow of one colour, painted once and drawn many times (cheaper than a gradient for every particle). */
function glowSprite(color: string): HTMLCanvasElement {
  let sprite = glowCache.get(color)
  if (sprite) return sprite
  sprite = document.createElement('canvas')
  sprite.width = sprite.height = 64
  const context = sprite.getContext('2d')!
  const gradient = context.createRadialGradient(32, 32, 0, 32, 32, 32)
  gradient.addColorStop(0, 'rgba(255,255,255,1)')
  gradient.addColorStop(0.25, color)
  gradient.addColorStop(1, 'rgba(0,0,0,0)')
  context.fillStyle = gradient
  context.fillRect(0, 0, 64, 64)
  glowCache.set(color, sprite)
  return sprite
}

let smokeSprite: HTMLCanvasElement | null = null
function smokeTexture(): HTMLCanvasElement {
  if (smokeSprite) return smokeSprite
  smokeSprite = document.createElement('canvas')
  smokeSprite.width = smokeSprite.height = 64
  const context = smokeSprite.getContext('2d')!
  const random = seededRandom(5)
  for (let puff = 0; puff < 7; puff++) {
    const x = 32 + (random() - 0.5) * 22
    const y = 32 + (random() - 0.5) * 22
    const radius = 12 + random() * 10
    const gradient = context.createRadialGradient(x, y, 0, x, y, radius)
    gradient.addColorStop(0, 'rgba(70,70,74,0.5)')
    gradient.addColorStop(1, 'rgba(70,70,74,0)')
    context.fillStyle = gradient
    context.beginPath()
    context.arc(x, y, radius, 0, Math.PI * 2)
    context.fill()
  }
  return smokeSprite
}

export interface EffectsDrawing {
  context: CanvasRenderingContext2D
  camera: Camera
  viewWidth: number
  viewHeight: number
  /** performance.now() */
  now: number
  tickRateHz: number
  /** CSS colour of every team, by team index. */
  teamColors: string[]
  /** World radius of every unit type (to put a muzzle flash at the barrel, not in the middle). */
  radiusOfType: number[]
}

export class EffectsEngine {
  private frame: EffectsFrame | null = null
  private frameArrival = 0
  private readonly particles: Particle[] = []
  /** Zoom at the time of the last frame: events are spawned with the detail that can be seen. */
  private zoom = 1
  private radiusOfType: number[] = []

  /** Counts for the tests and the readout. */
  get particleCount(): number {
    return this.particles.length
  }
  get projectileCount(): number {
    return this.frame?.projectileCount ?? 0
  }

  setViewZoom(zoom: number, radiusOfType: number[]): void {
    this.zoom = zoom
    this.radiusOfType = radiusOfType
  }

  push(frame: EffectsFrame, now: number): void {
    this.frame = frame
    this.frameArrival = now
    const first = frame.projectileCount * EFFECT_WORDS
    for (let index = 0; index < frame.eventCount; index++) {
      const word = first + index * EFFECT_WORDS
      this.spawnForEvent(frame, word, now)
    }
  }

  clear(): void {
    this.frame = null
    this.particles.length = 0
  }

  private add(particle: Particle): void {
    if (this.particles.length < MAXIMUM_PARTICLES) this.particles.push(particle)
  }

  private spawnForEvent(frame: EffectsFrame, word: number, now: number): void {
    const x = frame.f32[word]!
    const y = frame.f32[word + 1]!
    const a = frame.f32[word + 2]!
    const b = frame.f32[word + 3]!
    const meta = frame.u32[word + 4]!
    const team = effectTeam(meta)
    const kind = effectKind(meta)
    const detail = this.zoom >= FULL_DETAIL_ZOOM ? 1 : this.zoom >= DETAIL_ZOOM ? 0.5 : 0
    const random = seededRandom(Math.floor(x * 7 + y * 13 + frame.tick * 31 + word))

    if (kind === EVENT_MUZZLE_FLASH && detail > 0) {
      const radius = this.radiusOfType[(meta >>> 16) & 0xff] ?? 10
      this.add({ kind: 'flash', x: x + a * radius * 0.9, y: y + b * radius * 0.9, vx: 0, vy: 0, born: now, life: 110, size: 9 + radius * 0.35, team, angle: Math.atan2(b, a) })
    } else if (kind === EVENT_IMPACT && detail > 0) {
      const splash = a
      this.add({ kind: 'ring', x, y, vx: 0, vy: 0, born: now, life: splash > 0 ? 420 : 240, size: Math.max(9, splash), team, angle: 0 })
      this.add({ kind: 'flash', x, y, vx: 0, vy: 0, born: now, life: 150, size: Math.max(10, splash * 0.7), team, angle: 0 })
      const sparks = splash > 0 ? Math.round(7 * detail) : Math.round(3 * detail)
      for (let spark = 0; spark < sparks; spark++) {
        const angle = random() * Math.PI * 2
        const speed = 50 + random() * 130
        this.add({ kind: 'spark', x, y, vx: Math.cos(angle) * speed, vy: Math.sin(angle) * speed, born: now, life: 260 + random() * 260, size: 1, team, angle })
      }
      if (splash > 0) this.add({ kind: 'smoke', x, y, vx: (random() - 0.5) * 10, vy: -8, born: now, life: 900, size: splash * 0.9, team, angle: 0 })
    } else if (kind === EVENT_DEATH) {
      const radius = a
      const isStructure = b >= 1
      const scale = isStructure ? 2.4 : 1.8
      this.add({ kind: 'fire', x, y, vx: 0, vy: 0, born: now, life: isStructure ? 750 : 520, size: radius * scale + 10, team, angle: 0 })
      this.add({ kind: 'ring', x, y, vx: 0, vy: 0, born: now, life: 520, size: radius * scale + 24, team, angle: 0 })
      const puffs = Math.round((isStructure ? 6 : 3) * Math.max(detail, 0.34))
      for (let puff = 0; puff < puffs; puff++) {
        this.add({ kind: 'smoke', x: x + (random() - 0.5) * radius, y: y + (random() - 0.5) * radius, vx: (random() - 0.5) * 18, vy: -6 - random() * 14, born: now, life: 1100 + random() * 900, size: radius * (0.9 + random() * 0.8) + 8, team, angle: 0 })
      }
      const bits = Math.round((isStructure ? 14 : 8) * detail)
      for (let bit = 0; bit < bits; bit++) {
        const angle = random() * Math.PI * 2
        const speed = 40 + random() * 150
        this.add({ kind: 'debris', x, y, vx: Math.cos(angle) * speed, vy: Math.sin(angle) * speed, born: now, life: 500 + random() * 500, size: 1.5 + random() * 2.5, team, angle: random() * 6 })
      }
    }
  }

  draw(drawing: EffectsDrawing): void {
    const { context } = drawing
    this.drawBeams(drawing)
    this.drawProjectiles(drawing)
    this.drawParticles(drawing)
    context.globalAlpha = 1
    context.globalCompositeOperation = 'source-over'
  }

  private teamColor(drawing: EffectsDrawing, team: number): string {
    return drawing.teamColors[team % drawing.teamColors.length] ?? '#ffffff'
  }

  /** A builder working on a site: a beam from the builder to the site, with dots that run along it and sparks where the work happens. */
  private drawBeams(drawing: EffectsDrawing): void {
    const frame = this.frame
    if (!frame || frame.beamCount === 0) return
    const { context, camera, viewWidth, viewHeight, now } = drawing
    const first = (frame.projectileCount + frame.eventCount) * EFFECT_WORDS
    context.globalCompositeOperation = 'lighter'
    for (let index = 0; index < frame.beamCount; index++) {
      const word = first + index * EFFECT_WORDS
      const fromX = (frame.f32[word]! - camera.cx) * camera.zoom + viewWidth / 2
      const fromY = (frame.f32[word + 1]! - camera.cy) * camera.zoom + viewHeight / 2
      const toX = (frame.f32[word + 2]! - camera.cx) * camera.zoom + viewWidth / 2
      const toY = (frame.f32[word + 3]! - camera.cy) * camera.zoom + viewHeight / 2
      if ((fromX < -50 && toX < -50) || (fromX > viewWidth + 50 && toX > viewWidth + 50) || (fromY < -50 && toY < -50) || (fromY > viewHeight + 50 && toY > viewHeight + 50)) continue

      const color = this.teamColor(drawing, effectTeam(frame.u32[word + 4]!))
      context.strokeStyle = color
      context.globalAlpha = 0.55
      context.lineWidth = Math.max(1.2, 2 * Math.sqrt(camera.zoom))
      context.beginPath()
      context.moveTo(fromX, fromY)
      context.lineTo(toX, toY)
      context.stroke()

      // dots running from the builder to the site
      const glow = glowSprite(color)
      const dotSize = Math.max(5, 9 * Math.sqrt(camera.zoom))
      for (let dot = 0; dot < 4; dot++) {
        const along = (now / 700 + dot / 4 + index * 0.13) % 1
        context.globalAlpha = 0.9
        context.drawImage(glow, fromX + (toX - fromX) * along - dotSize / 2, fromY + (toY - fromY) * along - dotSize / 2, dotSize, dotSize)
      }
      // the work at the site
      const pulse = 0.7 + 0.3 * Math.sin(now / 90 + index)
      const siteSize = Math.max(10, 26 * Math.sqrt(camera.zoom)) * pulse
      context.globalAlpha = 0.85
      context.drawImage(glow, toX - siteSize / 2, toY - siteSize / 2, siteSize, siteSize)
      if (Math.random() < 0.2 && this.zoom >= DETAIL_ZOOM) {
        const angle = Math.random() * Math.PI * 2
        this.add({ kind: 'spark', x: frame.f32[word + 2]!, y: frame.f32[word + 3]!, vx: Math.cos(angle) * 60, vy: Math.sin(angle) * 60 - 20, born: now, life: 300 + Math.random() * 200, size: 1, team: effectTeam(frame.u32[word + 4]!), angle })
      }
    }
  }

  private drawProjectiles(drawing: EffectsDrawing): void {
    const frame = this.frame
    if (!frame || frame.projectileCount === 0) return
    const { context, camera, viewWidth, viewHeight, now, tickRateHz } = drawing
    // the units are drawn one tick behind (see interpolation.ts): a projectile at tick T is drawn from where it was a tick ago to where it is
    const interval = 1000 / Math.max(1, tickRateHz)
    const alpha = Math.min(1, Math.max(0, (now - this.frameArrival) / interval))
    const backward = (alpha - 1) / Math.max(1, tickRateHz)
    context.globalCompositeOperation = 'lighter'
    context.lineCap = 'round'

    for (let index = 0; index < frame.projectileCount; index++) {
      const word = index * EFFECT_WORDS
      const velocityX = frame.f32[word + 2]!
      const velocityY = frame.f32[word + 3]!
      const x = ((frame.f32[word]! + velocityX * backward) - camera.cx) * camera.zoom + viewWidth / 2
      const y = ((frame.f32[word + 1]! + velocityY * backward) - camera.cy) * camera.zoom + viewHeight / 2
      if (x < -40 || y < -40 || x > viewWidth + 40 || y > viewHeight + 40) continue

      const meta = frame.u32[word + 4]!
      const speed = Math.hypot(velocityX, velocityY)
      const directionX = speed > 0 ? velocityX / speed : 1
      const directionY = speed > 0 ? velocityY / speed : 0
      const color = this.teamColor(drawing, effectTeam(meta))

      if (effectIsSplash(meta) || speed < 500) {
        // a shell: a hot core with a fading trail
        const trail = Math.max(6, 22 * camera.zoom)
        const gradient = context.createLinearGradient(x, y, x - directionX * trail, y - directionY * trail)
        gradient.addColorStop(0, color)
        gradient.addColorStop(1, 'rgba(0,0,0,0)')
        context.strokeStyle = gradient
        context.globalAlpha = 0.8
        context.lineWidth = Math.max(2, 4 * Math.sqrt(camera.zoom))
        context.beginPath()
        context.moveTo(x, y)
        context.lineTo(x - directionX * trail, y - directionY * trail)
        context.stroke()
        const size = Math.max(7, 14 * Math.sqrt(camera.zoom))
        context.globalAlpha = 1
        context.drawImage(glowSprite(color), x - size / 2, y - size / 2, size, size)
      } else {
        // a bolt: a long thin streak (the faster, the longer), white inside and coloured outside
        const length = Math.max(10, (speed >= FAST_PROJECTILE_SPEED ? 48 : 28) * camera.zoom)
        context.globalAlpha = 0.9
        context.strokeStyle = color
        context.lineWidth = Math.max(2, 3.4 * Math.sqrt(camera.zoom))
        context.beginPath()
        context.moveTo(x, y)
        context.lineTo(x - directionX * length, y - directionY * length)
        context.stroke()
        context.globalAlpha = 1
        context.strokeStyle = '#ffffff'
        context.lineWidth = Math.max(2, 2.2 * Math.sqrt(camera.zoom))
        context.beginPath()
        context.moveTo(x, y)
        context.lineTo(x - directionX * length * 0.7, y - directionY * length * 0.7)
        context.stroke()
      }
    }
  }

  private drawParticles(drawing: EffectsDrawing): void {
    const { context, camera, viewWidth, viewHeight, now } = drawing
    const smoke = smokeTexture()
    // smoke is drawn first (normal blending), light effects on top (additive)
    for (const pass of ['smoke', 'light'] as const) {
      context.globalCompositeOperation = pass === 'smoke' ? 'source-over' : 'lighter'
      for (const particle of this.particles) {
        const age = (now - particle.born) / particle.life
        if (age < 0 || age >= 1 || (particle.kind === 'smoke') !== (pass === 'smoke')) continue
        const seconds = (now - particle.born) / 1000
        const x = (particle.x + particle.vx * seconds - camera.cx) * camera.zoom + viewWidth / 2
        const y = (particle.y + particle.vy * seconds - camera.cy) * camera.zoom + viewHeight / 2
        if (x < -80 || y < -80 || x > viewWidth + 80 || y > viewHeight + 80) continue
        const color = this.teamColor(drawing, particle.team)

        switch (particle.kind) {
          case 'smoke': {
            const size = Math.max(8, particle.size * camera.zoom * (1 + age * 1.4) * 2)
            context.globalAlpha = 0.55 * (1 - age)
            context.drawImage(smoke, x - size / 2, y - size / 2, size, size)
            break
          }
          case 'flash': {
            const size = Math.max(8, particle.size * camera.zoom * 2.6 * (1 - age * 0.5))
            context.globalAlpha = 0.75 * (1 - age)
            context.drawImage(glowSprite('#ffd27a'), x - size / 2, y - size / 2, size, size)
            break
          }
          case 'fire': {
            const size = Math.max(14, particle.size * camera.zoom * 2.4 * (0.45 + age * 0.75))
            context.globalAlpha = 0.7 * (1 - age * age)
            context.drawImage(glowSprite(age < 0.35 ? '#ffb347' : '#ff5a2a'), x - size / 2, y - size / 2, size, size)
            const core = size * 0.3 * (1 - age)
            context.globalAlpha = 0.8 * (1 - age)
            context.drawImage(glowSprite('#ffffff'), x - core / 2, y - core / 2, core, core)
            break
          }
          case 'ring': {
            context.globalAlpha = 0.9 * (1 - age)
            context.strokeStyle = age < 0.5 ? '#ffe2a8' : color
            context.lineWidth = Math.max(1.5, 3 * (1 - age) * Math.sqrt(camera.zoom))
            context.beginPath()
            context.arc(x, y, Math.max(3, particle.size * camera.zoom * (0.25 + age * 0.75)), 0, Math.PI * 2)
            context.stroke()
            break
          }
          case 'spark': {
            const tail = Math.max(3, 0.05 * camera.zoom * Math.hypot(particle.vx, particle.vy))
            const directionX = particle.vx / (Math.hypot(particle.vx, particle.vy) || 1)
            const directionY = particle.vy / (Math.hypot(particle.vx, particle.vy) || 1)
            context.globalAlpha = 1 - age
            context.strokeStyle = age < 0.4 ? '#fff0b8' : '#ff9a3c'
            context.lineWidth = Math.max(1, 1.6 * Math.sqrt(camera.zoom))
            context.beginPath()
            context.moveTo(x, y)
            context.lineTo(x - directionX * tail, y - directionY * tail)
            context.stroke()
            break
          }
          case 'debris': {
            const size = Math.max(1.5, particle.size * camera.zoom * 1.6)
            context.globalAlpha = 1 - age
            context.fillStyle = age < 0.3 ? '#ffb347' : '#6a5a48'
            context.save()
            context.translate(x, y)
            context.rotate(particle.angle + seconds * 8)
            context.fillRect(-size / 2, -size / 2, size, size * 0.7)
            context.restore()
            break
          }
          default:
            break
        }
      }
    }
    // forget what has faded away (backwards, so removing does not skip anyone)
    for (let index = this.particles.length - 1; index >= 0; index--) {
      if (now - this.particles[index]!.born >= this.particles[index]!.life) this.particles.splice(index, 1)
    }
  }
}
