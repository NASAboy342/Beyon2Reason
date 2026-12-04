import type { PainterName } from './spriteSpecs'

/**
 * The paintings behind every unit type, drawn with Canvas2D at start-up (no image files). Each sprite is drawn twice: once in colour and
 * once as a mask in which only the parts that take the team colour are white. The shader tints through the mask, so one painting serves
 * every team. The sprite is centred at (0, 0), about 26 units wide in each direction, and faces +x (right); a unit that walks turns it.
 */
export type PaintMode = 'color' | 'mask'

export const SPRITE_SIZE = 64
/** Half of the area the painters use; the quad of a unit is a little bigger than its radius so this art fills the radius. */
export const SPRITE_ART_RADIUS = 26

const METAL = { dark: '#2f343c', mid: '#535b66', light: '#7d8794', bright: '#aab3bf' }
const TEAM_NEUTRAL = '#d9dee6'
const GLASS = '#5fd6ff'
const AMBER = '#ffc83d'
const HAZARD = '#e9b52f'

class Brush {
  constructor(readonly ctx: CanvasRenderingContext2D, readonly mode: PaintMode) {}

  /** Fills the shape made by `draw` with a body colour (black in the mask), with a little light from the top left. */
  body(color: string, draw: () => void, volume = true): this {
    const { ctx } = this
    ctx.beginPath()
    draw()
    ctx.fillStyle = this.mode === 'mask' ? '#000' : color
    ctx.fill()
    if (this.mode === 'color' && volume) {
      ctx.save()
      ctx.clip()
      const gradient = ctx.createLinearGradient(-SPRITE_ART_RADIUS, -SPRITE_ART_RADIUS, SPRITE_ART_RADIUS, SPRITE_ART_RADIUS)
      gradient.addColorStop(0, 'rgba(255,255,255,0.22)')
      gradient.addColorStop(0.5, 'rgba(255,255,255,0)')
      gradient.addColorStop(1, 'rgba(0,0,0,0.32)')
      ctx.fillStyle = gradient
      ctx.fillRect(-SPRITE_ART_RADIUS - 4, -SPRITE_ART_RADIUS - 4, SPRITE_ART_RADIUS * 2 + 8, SPRITE_ART_RADIUS * 2 + 8)
      ctx.restore()
    }
    return this
  }

  /** Fills a shape with the team's colour (white in the mask; the shader tints it). */
  team(draw: () => void): this {
    const { ctx } = this
    ctx.beginPath()
    draw()
    ctx.fillStyle = this.mode === 'mask' ? '#fff' : TEAM_NEUTRAL
    ctx.fill()
    return this
  }

  /** A drawing that exists only in colour (panel lines, rivets, shadows). */
  detail(draw: () => void): this {
    if (this.mode === 'color') draw()
    return this
  }

  /** A little lamp: a bright core with a soft halo (colour only; in the mask it is body). */
  lamp(x: number, y: number, radius: number, color: string): this {
    const { ctx } = this
    ctx.beginPath()
    ctx.arc(x, y, radius, 0, Math.PI * 2)
    if (this.mode === 'mask') {
      ctx.fillStyle = '#000'
      ctx.fill()
      return this
    }
    const glow = ctx.createRadialGradient(x, y, 0, x, y, radius * 2.2)
    glow.addColorStop(0, color)
    glow.addColorStop(0.45, color)
    glow.addColorStop(1, 'rgba(255,255,255,0)')
    ctx.fillStyle = glow
    ctx.beginPath()
    ctx.arc(x, y, radius * 2.2, 0, Math.PI * 2)
    ctx.fill()
    return this
  }

  shadow(radiusX: number, radiusY: number): this {
    return this.detail(() => {
      this.ctx.fillStyle = 'rgba(0,0,0,0.16)'
      this.ctx.beginPath()
      this.ctx.ellipse(2, 3, radiusX, radiusY, 0, 0, Math.PI * 2)
      this.ctx.fill()
    })
  }

  line(color: string, width: number, draw: () => void): this {
    return this.detail(() => {
      this.ctx.strokeStyle = color
      this.ctx.lineWidth = width
      this.ctx.lineCap = 'round'
      this.ctx.beginPath()
      draw()
      this.ctx.stroke()
    })
  }
}

const roundedBox = (ctx: CanvasRenderingContext2D, x: number, y: number, width: number, height: number, radius: number) => ctx.roundRect(x, y, width, height, radius)
const circle = (ctx: CanvasRenderingContext2D, x: number, y: number, radius: number) => ctx.arc(x, y, radius, 0, Math.PI * 2)

// ---------------------------------------------------------------------------------------------------- vehicles

interface TankLook {
  hullLength: number
  hullWidth: number
  turretRadius: number
  barrels: number
  barrelLength: number
  barrelWidth: number
  muzzleBrake?: boolean
  armor?: boolean
}

/** Tracks with moving links, a hull, a turret and barrels: the base of every tank. `frame` shifts the track links. */
function paintTank(brush: Brush, frame: number, look: TankLook): void {
  const { ctx } = brush
  const halfLength = look.hullLength / 2
  const halfWidth = look.hullWidth / 2
  const trackWidth = Math.max(4, look.hullWidth * 0.22)
  brush.shadow(halfLength + 2, halfWidth + 2)

  for (const side of [-1, 1]) {
    const top = side < 0 ? -halfWidth - trackWidth / 2 : halfWidth - trackWidth / 2
    brush.body(METAL.dark, () => roundedBox(ctx, -halfLength - 1, top, look.hullLength + 2, trackWidth, 2.5), false)
    brush.detail(() => {
      ctx.strokeStyle = 'rgba(255,255,255,0.28)'
      ctx.lineWidth = 1.2
      for (let link = -halfLength + (frame % 2) * 2; link < halfLength; link += 4) {
        ctx.beginPath()
        ctx.moveTo(link, top + 0.6)
        ctx.lineTo(link, top + trackWidth - 0.6)
        ctx.stroke()
      }
    })
  }

  brush.body(METAL.mid, () => roundedBox(ctx, -halfLength + 2, -halfWidth + 1, look.hullLength - 4, look.hullWidth - 2, 4))
  brush.team(() => roundedBox(ctx, -halfLength + 4, -halfWidth + 3, look.hullLength * 0.34, look.hullWidth - 6, 2.5))
  brush.line(METAL.dark, 1, () => {
    ctx.moveTo(-halfLength + 2, 0)
    ctx.lineTo(halfLength - 2, 0)
  })
  if (look.armor) {
    brush.body(METAL.light, () => roundedBox(ctx, halfLength * 0.1, -halfWidth + 3, halfLength * 0.8, look.hullWidth - 6, 3))
  }

  for (let barrel = 0; barrel < look.barrels; barrel++) {
    const offset = look.barrels === 1 ? 0 : (barrel - (look.barrels - 1) / 2) * (look.barrelWidth + 1.2)
    brush.body(METAL.dark, () => roundedBox(ctx, 2, offset - look.barrelWidth / 2, look.barrelLength, look.barrelWidth, 1.2))
    if (look.muzzleBrake) brush.body(METAL.light, () => roundedBox(ctx, look.barrelLength - 3, offset - look.barrelWidth * 0.9, 5, look.barrelWidth * 1.8, 1.2), false)
  }
  brush.body(METAL.light, () => circle(ctx, 0, 0, look.turretRadius))
  brush.team(() => circle(ctx, -look.turretRadius * 0.2, 0, look.turretRadius * 0.55))
  brush.lamp(look.turretRadius * 0.5, -look.turretRadius * 0.45, 1.3, AMBER)
}

function paintRaider(brush: Brush, frame: number): void {
  const { ctx } = brush
  brush.shadow(18, 11)
  // four wheels whose spokes turn with the frame
  for (const [x, y] of [[-11, -10], [11, -10], [-11, 10], [11, 10]] as const) {
    brush.body(METAL.dark, () => roundedBox(ctx, x - 5, y - 3, 10, 6, 2.5), false)
    brush.detail(() => {
      ctx.strokeStyle = 'rgba(255,255,255,0.35)'
      ctx.lineWidth = 1.2
      ctx.beginPath()
      ctx.moveTo(x - 3 + frame * 3, y - 2.5)
      ctx.lineTo(x - 3 + frame * 3, y + 2.5)
      ctx.moveTo(x + 2 - frame * 3, y - 2.5)
      ctx.lineTo(x + 2 - frame * 3, y + 2.5)
      ctx.stroke()
    })
  }
  brush.body(METAL.mid, () => {
    ctx.moveTo(-15, -7)
    ctx.lineTo(8, -8)
    ctx.lineTo(17, -3)
    ctx.lineTo(17, 3)
    ctx.lineTo(8, 8)
    ctx.lineTo(-15, 7)
    ctx.closePath()
  })
  brush.team(() => roundedBox(ctx, -13, -4, 12, 8, 2))
  brush.body(METAL.dark, () => roundedBox(ctx, 6, -1.2, 15, 2.4, 1))
  brush.body(METAL.light, () => circle(ctx, 3, 0, 4.2))
  brush.lamp(9, -4.5, 1.2, GLASS)
}

function paintConstructor(brush: Brush, frame: number, advanced: boolean): void {
  const { ctx } = brush
  const scale = advanced ? 1.15 : 1
  ctx.save()
  ctx.scale(scale, scale)
  brush.shadow(19, 13)
  for (const side of [-1, 1]) {
    brush.body(METAL.dark, () => roundedBox(ctx, -17, side * 11 - 3.5, 34, 7, 3), false)
    brush.detail(() => {
      ctx.strokeStyle = 'rgba(255,255,255,0.28)'
      ctx.lineWidth = 1.2
      for (let link = -16 + (frame % 2) * 2; link < 17; link += 4) {
        ctx.beginPath()
        ctx.moveTo(link, side * 11 - 3)
        ctx.lineTo(link, side * 11 + 3)
        ctx.stroke()
      }
    })
  }
  brush.body(HAZARD, () => roundedBox(ctx, -15, -9, 28, 18, 4))
  brush.team(() => roundedBox(ctx, -13, -7, 10, 14, 2))
  brush.line(METAL.dark, 1.2, () => {
    for (let stripe = 0; stripe < 3; stripe++) {
      ctx.moveTo(1 + stripe * 3, -8)
      ctx.lineTo(-2 + stripe * 3, 8)
    }
  })
  brush.body(METAL.mid, () => roundedBox(ctx, 2, -6, 9, 12, 3))
  brush.body('#274a5d', () => roundedBox(ctx, 5, -4.5, 5, 9, 2), false)
  // the crane: an arm with a nozzle and a lamp
  brush.body(METAL.dark, () => roundedBox(ctx, 8, -1.6, 17, 3.2, 1.4))
  brush.body(METAL.light, () => circle(ctx, 25, 0, 2.6))
  brush.lamp(25, 0, 1.4, AMBER)
  if (advanced) {
    brush.body(METAL.dark, () => roundedBox(ctx, 8, 4.5, 14, 2.6, 1.2))
    brush.line(METAL.light, 1.2, () => {
      ctx.moveTo(-8, -9)
      ctx.lineTo(-8, -17)
    })
    brush.lamp(-8, -17, 1.6, GLASS)
  }
  ctx.restore()
}

function paintCommander(brush: Brush, frame: number): void {
  const { ctx } = brush
  brush.shadow(17, 15)
  // two feet that swing with the frame
  const swing = frame === 0 ? 4 : -4
  for (const side of [-1, 1]) {
    brush.body(METAL.dark, () => roundedBox(ctx, -7 + side * swing, side * 10 - 4, 14, 8, 3))
    brush.team(() => roundedBox(ctx, -4 + side * swing, side * 10 - 1.5, 6, 3, 1))
  }
  brush.body(METAL.mid, () => roundedBox(ctx, -11, -11, 20, 22, 6))
  brush.team(() => roundedBox(ctx, -10, -9, 6, 18, 2.5)) // back plate
  // shoulders and the laser arm
  brush.body(METAL.light, () => circle(ctx, 0, -12, 5))
  brush.body(METAL.light, () => circle(ctx, 0, 12, 5))
  brush.team(() => circle(ctx, 0, -12, 2.6))
  brush.team(() => circle(ctx, 0, 12, 2.6))
  brush.body(METAL.dark, () => roundedBox(ctx, 4, 9, 21, 4.2, 1.6))
  brush.lamp(25, 11, 1.8, '#ff5d4a')
  // head with a visor
  brush.body(METAL.bright, () => circle(ctx, 5, 0, 6.2))
  brush.body('#14323f', () => roundedBox(ctx, 6, -4.5, 5, 9, 2.4), false)
  brush.lamp(9.5, 0, 1.6, GLASS)
}

// ---------------------------------------------------------------------------------------------------- structures

function paintSolar(brush: Brush, frame: number): void {
  const { ctx } = brush
  brush.shadow(24, 24)
  brush.body(METAL.dark, () => roundedBox(ctx, -23, -23, 46, 46, 5))
  for (let column = 0; column < 2; column++) {
    for (let row = 0; row < 3; row++) {
      const x = -20 + column * 20
      const y = -20 + row * 13.5
      brush.body('#1f4f7a', () => roundedBox(ctx, x, y, 18.5, 12, 1.5), false)
      brush.detail(() => {
        ctx.strokeStyle = 'rgba(160,215,255,0.45)'
        ctx.lineWidth = 0.8
        ctx.beginPath()
        ctx.moveTo(x + 9.2, y)
        ctx.lineTo(x + 9.2, y + 12)
        ctx.moveTo(x, y + 6)
        ctx.lineTo(x + 18.5, y + 6)
        ctx.stroke()
      })
    }
  }
  brush.detail(() => {
    // a band of light sliding over the panels
    const slide = -22 + frame * 14
    const band = ctx.createLinearGradient(slide, -22, slide + 14, 22)
    band.addColorStop(0, 'rgba(255,255,255,0)')
    band.addColorStop(0.5, 'rgba(255,255,255,0.38)')
    band.addColorStop(1, 'rgba(255,255,255,0)')
    ctx.fillStyle = band
    ctx.fillRect(-22, -22, 44, 44)
  })
  brush.team(() => roundedBox(ctx, -23, 19.5, 46, 3.5, 1.5))
  brush.team(() => roundedBox(ctx, -23, -23, 3.5, 12, 1.5))
}

function paintWindTurbine(brush: Brush): void {
  const { ctx } = brush
  brush.shadow(13, 13)
  brush.body(METAL.mid, () => circle(ctx, 0, 0, 9))
  for (let blade = 0; blade < 3; blade++) {
    const angle = (blade * Math.PI * 2) / 3
    ctx.save()
    ctx.rotate(angle)
    brush.body('#e6ebf2', () => {
      ctx.moveTo(4, -3)
      ctx.quadraticCurveTo(16, -5, 25, -1)
      ctx.lineTo(25, 1.4)
      ctx.quadraticCurveTo(15, 3, 4, 3)
      ctx.closePath()
    })
    brush.team(() => {
      ctx.moveTo(18, -3)
      ctx.lineTo(25, -1)
      ctx.lineTo(25, 1.4)
      ctx.lineTo(18, 1.2)
      ctx.closePath()
    })
    ctx.restore()
  }
  brush.body(METAL.light, () => circle(ctx, 0, 0, 5))
  brush.team(() => circle(ctx, 0, 0, 2.6))
}

function paintExtractor(brush: Brush, frame: number, advanced: boolean): void {
  const { ctx } = brush
  const half = advanced ? 25 : 21
  brush.shadow(half + 1, half + 1)
  brush.body(METAL.dark, () => roundedBox(ctx, -half, -half, half * 2, half * 2, 6))
  brush.body(METAL.mid, () => circle(ctx, 0, 0, half - 5))
  brush.team(() => {
    for (const [x, y] of [[-1, -1], [1, -1], [-1, 1], [1, 1]] as const) roundedBox(ctx, x * (half - 6) - 3, y * (half - 6) - 3, 6, 6, 1.5)
  })
  // the pump: the drum pulses in four steps and the ore glows
  const pulse = [0, 1.5, 2.8, 1.5][frame % 4]!
  brush.body(METAL.light, () => circle(ctx, 0, 0, 9 - pulse * 0.4))
  brush.body(METAL.dark, () => circle(ctx, 0, 0, 5.2 + pulse * 0.3))
  brush.lamp(0, 0, 2.4 + pulse * 0.3, AMBER)
  if (advanced) {
    for (const [x, y] of [[-1, -1], [1, -1], [-1, 1], [1, 1]] as const) {
      brush.body(METAL.light, () => circle(ctx, x * 14, y * 14, 3.8))
      brush.lamp(x * 14, y * 14, 1.2, AMBER)
    }
  }
}

function paintConverter(brush: Brush, frame: number): void {
  const { ctx } = brush
  brush.shadow(22, 22)
  brush.body(METAL.dark, () => roundedBox(ctx, -21, -21, 42, 42, 5))
  brush.body(METAL.mid, () => roundedBox(ctx, -18, -18, 36, 36, 4))
  for (const [x, y] of [[-8.5, -8.5], [8.5, -8.5], [-8.5, 8.5], [8.5, 8.5]] as const) {
    brush.body(METAL.light, () => circle(ctx, x, y, 6.4))
    brush.body('#b27d36', () => circle(ctx, x, y, 3.8), false)
  }
  brush.team(() => roundedBox(ctx, -21, -4, 3.5, 8, 1))
  brush.team(() => roundedBox(ctx, 17.5, -4, 3.5, 8, 1))
  brush.line('#8fe9ff', 1.6, () => {
    // a spark that jumps between the coils: a different zigzag in each frame
    const zigzags = [
      [[-8.5, -8.5], [-2, -3], [2, -9], [8.5, -8.5]],
      [[8.5, -8.5], [3, -2], [9, 3], [8.5, 8.5]],
      [[8.5, 8.5], [2, 3], [-3, 9], [-8.5, 8.5]],
      [[-8.5, 8.5], [-3, 2], [-9, -3], [-8.5, -8.5]],
    ][frame % 4]!
    zigzags.forEach(([x, y], index) => (index === 0 ? ctx.moveTo(x!, y!) : ctx.lineTo(x!, y!)))
  })
}

function paintVehiclePlant(brush: Brush, frame: number, advanced: boolean): void {
  const { ctx } = brush
  const halfWidth = advanced ? 40 : 34
  const halfHeight = advanced ? 30 : 26
  ctx.save()
  ctx.scale(26 / halfWidth, 26 / halfHeight) // the plant is wider than a unit sprite's art: fit it into the art box
  brush.shadow(halfWidth + 2, halfHeight + 2)
  brush.body(METAL.dark, () => roundedBox(ctx, -halfWidth, -halfHeight, halfWidth * 2, halfHeight * 2, 6))
  brush.body(METAL.mid, () => roundedBox(ctx, -halfWidth + 4, -halfHeight + 4, halfWidth * 2 - 8, halfHeight * 2 - 8, 4))
  brush.detail(() => {
    // roof ridges
    ctx.strokeStyle = 'rgba(0,0,0,0.25)'
    ctx.lineWidth = 1.4
    ctx.beginPath()
    for (let ridge = -halfWidth + 12; ridge < halfWidth - 8; ridge += 10) {
      ctx.moveTo(ridge, -halfHeight + 6)
      ctx.lineTo(ridge, halfHeight - 12)
    }
    ctx.stroke()
  })
  brush.team(() => roundedBox(ctx, -halfWidth + 4, -halfHeight + 4, halfWidth * 2 - 8, 5, 2))
  // the bay at the bottom (units come out below the plant): a door and a conveyor of chevrons that move with the frame
  const bayWidth = advanced ? 30 : 22
  brush.body('#161a1f', () => roundedBox(ctx, -bayWidth / 2, halfHeight - 12, bayWidth, 12, 2), false)
  brush.detail(() => {
    ctx.strokeStyle = AMBER
    ctx.lineWidth = 1.6
    ctx.beginPath()
    for (let chevron = 0; chevron < 3; chevron++) {
      const y = halfHeight - 10 + ((chevron + frame / 4) % 3) * 3.4
      ctx.moveTo(-5, y)
      ctx.lineTo(0, y + 2)
      ctx.lineTo(5, y)
    }
    ctx.stroke()
  })
  for (let lamp = 0; lamp < 4; lamp++) {
    brush.lamp(-halfWidth + 9 + lamp * ((halfWidth * 2 - 18) / 3), halfHeight - 16, 1.4, lamp === frame ? AMBER : '#5b4a22')
  }
  if (advanced) {
    brush.body(METAL.light, () => circle(ctx, halfWidth - 14, -halfHeight + 18, 7))
    brush.lamp(halfWidth - 14, -halfHeight + 18, 2, GLASS)
  }
  ctx.restore()
}

function paintNanoTurret(brush: Brush, frame: number): void {
  const { ctx } = brush
  brush.shadow(16, 16)
  brush.body(METAL.dark, () => {
    for (let corner = 0; corner < 6; corner++) {
      const angle = (corner * Math.PI) / 3 + Math.PI / 6
      if (corner === 0) ctx.moveTo(Math.cos(angle) * 17, Math.sin(angle) * 17)
      else ctx.lineTo(Math.cos(angle) * 17, Math.sin(angle) * 17)
    }
    ctx.closePath()
  })
  brush.team(() => circle(ctx, 0, 0, 12.5))
  brush.body(METAL.mid, () => circle(ctx, 0, 0, 10.5))
  brush.body(METAL.light, () => circle(ctx, 0, 0, 6.2))
  const pulse = [1, 1.7, 2.4, 1.7][frame % 4]!
  brush.lamp(0, 0, pulse + 1.4, '#7ff0ff')
  brush.line('#7ff0ff', 1.2, () => circle(ctx, 0, 0, 8 + pulse))
}

function paintRadar(brush: Brush): void {
  const { ctx } = brush
  brush.shadow(17, 17)
  brush.body(METAL.dark, () => circle(ctx, 0, 0, 14))
  brush.team(() => circle(ctx, 0, 0, 9))
  brush.body(METAL.mid, () => circle(ctx, 0, 0, 7))
  // the dish: a half ellipse on an arm, it turns because the sprite turns
  brush.body(METAL.dark, () => roundedBox(ctx, 0, -1.6, 12, 3.2, 1))
  brush.body(METAL.bright, () => {
    ctx.ellipse(18, 0, 6.5, 14, 0, -Math.PI / 2, Math.PI / 2)
    ctx.closePath()
  })
  brush.body(METAL.light, () => {
    ctx.ellipse(18, 0, 3.5, 9, 0, -Math.PI / 2, Math.PI / 2)
    ctx.closePath()
  }, false)
  brush.lamp(0, 0, 2, '#ff5d4a')
}

function paintFusion(brush: Brush, frame: number): void {
  const { ctx } = brush
  brush.shadow(24, 24)
  brush.body(METAL.dark, () => {
    for (let corner = 0; corner < 8; corner++) {
      const angle = (corner * Math.PI) / 4 + Math.PI / 8
      if (corner === 0) ctx.moveTo(Math.cos(angle) * 25, Math.sin(angle) * 25)
      else ctx.lineTo(Math.cos(angle) * 25, Math.sin(angle) * 25)
    }
    ctx.closePath()
  })
  brush.body(METAL.mid, () => circle(ctx, 0, 0, 19))
  for (let segment = 0; segment < 4; segment++) {
    brush.team(() => {
      const start = segment * (Math.PI / 2) + 0.2
      ctx.arc(0, 0, 21.5, start, start + Math.PI / 2 - 0.4)
      ctx.arc(0, 0, 17.5, start + Math.PI / 2 - 0.4, start, true)
      ctx.closePath()
    })
  }
  brush.body('#101923', () => circle(ctx, 0, 0, 11), false)
  const core = [3, 4.5, 6, 4.5][frame % 4]!
  brush.lamp(0, 0, core, '#8aa8ff')
  brush.lamp(0, 0, core * 0.45, '#ffffff')
}

function paintGenericBuilding(brush: Brush): void {
  const { ctx } = brush
  brush.shadow(22, 22)
  brush.body(METAL.dark, () => roundedBox(ctx, -22, -22, 44, 44, 6))
  brush.body(METAL.mid, () => roundedBox(ctx, -18, -18, 36, 36, 4))
  brush.team(() => roundedBox(ctx, -18, 13, 36, 5, 2))
  brush.lamp(0, 0, 3, AMBER)
}

export interface Painter {
  (brush: Brush, frame: number): void
}

const PAINTERS: Record<PainterName, Painter> = {
  commander: paintCommander,
  constructor: (brush, frame) => paintConstructor(brush, frame, false),
  advancedConstructor: (brush, frame) => paintConstructor(brush, frame, true),
  raider: paintRaider,
  assaultTank: (brush, frame) => paintTank(brush, frame, { hullLength: 38, hullWidth: 26, turretRadius: 8.5, barrels: 2, barrelLength: 24, barrelWidth: 2.6 }),
  artilleryTank: (brush, frame) => paintTank(brush, frame, { hullLength: 42, hullWidth: 24, turretRadius: 7.5, barrels: 1, barrelLength: 26, barrelWidth: 5.4, muzzleBrake: true }),
  heavyTank: (brush, frame) => paintTank(brush, frame, { hullLength: 46, hullWidth: 34, turretRadius: 11.5, barrels: 2, barrelLength: 30, barrelWidth: 3.8, muzzleBrake: true, armor: true }),
  solarCollector: paintSolar,
  windTurbine: (brush) => paintWindTurbine(brush),
  metalExtractor: (brush, frame) => paintExtractor(brush, frame, false),
  advancedMetalExtractor: (brush, frame) => paintExtractor(brush, frame, true),
  energyConverter: paintConverter,
  vehiclePlant: (brush, frame) => paintVehiclePlant(brush, frame, false),
  advancedVehiclePlant: (brush, frame) => paintVehiclePlant(brush, frame, true),
  nanoTurret: paintNanoTurret,
  radarTower: (brush) => paintRadar(brush),
  fusionReactor: paintFusion,
  genericBuilding: (brush) => paintGenericBuilding(brush),
  genericVehicle: (brush, frame) => paintTank(brush, frame, { hullLength: 34, hullWidth: 22, turretRadius: 7, barrels: 1, barrelLength: 20, barrelWidth: 3 }),
}

/** Paints one frame of one sprite into a `SPRITE_SIZE` square canvas context (cleared first), in colour or as the team mask. */
export function paintSprite(context: CanvasRenderingContext2D, painter: PainterName, frame: number, mode: PaintMode): void {
  context.clearRect(0, 0, SPRITE_SIZE, SPRITE_SIZE)
  context.save()
  context.translate(SPRITE_SIZE / 2, SPRITE_SIZE / 2)
  context.lineJoin = 'round'
  PAINTERS[painter](new Brush(context, mode), frame)
  context.restore()
}
