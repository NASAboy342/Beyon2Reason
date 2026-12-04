/**
 * The ground, painted at start-up with Canvas2D (no image files): a small tile that repeats, and one soft low-frequency picture stretched over
 * the whole map so the repeat is not visible. Plus the ore sprite for a metal spot. A tiny seeded random generator makes every start look the same.
 */
export const TERRAIN_TILE_SIZE = 512
export const MACRO_SIZE = 256
/** The tile covers this many world units. */
export const TERRAIN_TILE_WORLD_UNITS = 512

export function seededRandom(seed: number): () => number {
  let state = seed >>> 0
  return () => {
    state = (state + 0x6d2b79f5) >>> 0
    let value = state
    value = Math.imul(value ^ (value >>> 15), value | 1)
    value ^= value + Math.imul(value ^ (value >>> 7), value | 61)
    return ((value ^ (value >>> 14)) >>> 0) / 4294967296
  }
}

function createCanvas(width: number, height: number): HTMLCanvasElement {
  const canvas = document.createElement('canvas')
  canvas.width = width
  canvas.height = height
  return canvas
}

/** Draws `paint` at the position and, when it reaches over an edge, again on the other side, so the tile repeats without a seam. */
function paintWrapped(size: number, x: number, y: number, reach: number, paint: (x: number, y: number) => void): void {
  for (const offsetX of [-size, 0, size]) {
    for (const offsetY of [-size, 0, size]) {
      const wrappedX = x + offsetX
      const wrappedY = y + offsetY
      if (wrappedX + reach < 0 || wrappedX - reach > size || wrappedY + reach < 0 || wrappedY - reach > size) continue
      paint(wrappedX, wrappedY)
    }
  }
}

/** A seamless tile of dry, slightly mossy ground: soft patches, grit, a few stones and cracks. */
export function paintTerrainTile(): HTMLCanvasElement {
  const size = TERRAIN_TILE_SIZE
  const scale = size / 256 // the painting below is made for 256 pixels; a bigger tile gets more of everything, bigger
  const canvas = createCanvas(size, size)
  const context = canvas.getContext('2d')!
  const random = seededRandom(7)

  context.fillStyle = '#7d8870'
  context.fillRect(0, 0, size, size)

  const patches: [string, number, number][] = [
    ['rgba(138,150,112,0.10)', 24, 70],
    ['rgba(96,106,82,0.10)', 20, 60],
    ['rgba(168,154,118,0.08)', 18, 50],
    ['rgba(70,80,66,0.08)', 14, 40],
  ]
  for (const [color, count, maximumRadius] of patches) {
    for (let patch = 0; patch < count; patch++) {
      const x = random() * size
      const y = random() * size
      const radius = (14 + random() * maximumRadius) * scale
      paintWrapped(size, x, y, radius, (wrappedX, wrappedY) => {
        const gradient = context.createRadialGradient(wrappedX, wrappedY, 0, wrappedX, wrappedY, radius)
        gradient.addColorStop(0, color)
        gradient.addColorStop(1, 'rgba(0,0,0,0)')
        context.fillStyle = gradient
        context.beginPath()
        context.arc(wrappedX, wrappedY, radius, 0, Math.PI * 2)
        context.fill()
      })
    }
  }

  // grit
  for (let speck = 0; speck < 2600 * scale * scale; speck++) {
    const light = random() > 0.5
    context.fillStyle = light ? `rgba(220,215,190,${0.05 + random() * 0.1})` : `rgba(20,25,20,${0.06 + random() * 0.12})`
    context.fillRect(random() * size, random() * size, (1 + random() * 1.5) * scale * 0.6, (1 + random() * 1.5) * scale * 0.6)
  }

  // stones with a light edge on top and a shadow underneath
  for (let stone = 0; stone < 30 * scale * scale; stone++) {
    const x = random() * size
    const y = random() * size
    const radius = (1 + random() * 2.2) * scale
    const grey = 112 + Math.floor(random() * 40)
    paintWrapped(size, x, y, radius + 3, (wrappedX, wrappedY) => {
      context.fillStyle = 'rgba(0,0,0,0.22)'
      context.beginPath()
      context.ellipse(wrappedX + 1.2, wrappedY + 1.6, radius * 1.1, radius * 0.8, 0, 0, Math.PI * 2)
      context.fill()
      context.fillStyle = `rgb(${grey},${grey - 3},${grey - 12})`
      context.beginPath()
      context.ellipse(wrappedX, wrappedY, radius, radius * 0.8, 0, 0, Math.PI * 2)
      context.fill()
      context.fillStyle = 'rgba(255,255,255,0.18)'
      context.beginPath()
      context.ellipse(wrappedX - radius * 0.25, wrappedY - radius * 0.3, radius * 0.5, radius * 0.3, 0, 0, Math.PI * 2)
      context.fill()
    })
  }

  // hairline cracks
  context.strokeStyle = 'rgba(30,32,28,0.2)'
  context.lineWidth = 0.8
  for (let crack = 0; crack < 14 * scale; crack++) {
    let x = random() * size
    let y = random() * size
    paintWrapped(size, 0, 0, size, () => {
      context.beginPath()
      context.moveTo(x, y)
      for (let step = 0; step < 5; step++) {
        x += (random() - 0.5) * 22 * scale
        y += (random() - 0.5) * 22 * scale
        context.lineTo(x, y)
      }
      context.stroke()
    })
  }
  return canvas
}

/** One soft picture over the whole map: broad lighter and darker areas (multiplied onto the tile) so the repeat does not show. */
export function paintMacroTexture(): HTMLCanvasElement {
  const canvas = createCanvas(MACRO_SIZE, MACRO_SIZE)
  const context = canvas.getContext('2d')!
  const random = seededRandom(31)
  context.fillStyle = '#c8c8c8'
  context.fillRect(0, 0, MACRO_SIZE, MACRO_SIZE)
  for (let patch = 0; patch < 90; patch++) {
    const x = random() * MACRO_SIZE
    const y = random() * MACRO_SIZE
    const radius = 18 + random() * 60
    const light = random() > 0.45
    const gradient = context.createRadialGradient(x, y, 0, x, y, radius)
    gradient.addColorStop(0, light ? 'rgba(255,255,255,0.3)' : 'rgba(40,40,40,0.28)')
    gradient.addColorStop(1, 'rgba(0,0,0,0)')
    context.fillStyle = gradient
    context.beginPath()
    context.arc(x, y, radius, 0, Math.PI * 2)
    context.fill()
  }
  return canvas
}

/** The mark of a metal spot: a shallow crater with ore crystals. */
export function paintOreSprite(size = 96): HTMLCanvasElement {
  const canvas = createCanvas(size, size)
  const context = canvas.getContext('2d')!
  const middle = size / 2
  const random = seededRandom(99)

  const crater = context.createRadialGradient(middle, middle, size * 0.05, middle, middle, size * 0.46)
  crater.addColorStop(0, 'rgba(40,34,24,0.7)')
  crater.addColorStop(0.7, 'rgba(60,52,38,0.45)')
  crater.addColorStop(1, 'rgba(0,0,0,0)')
  context.fillStyle = crater
  context.beginPath()
  context.arc(middle, middle, size * 0.46, 0, Math.PI * 2)
  context.fill()

  for (let crystal = 0; crystal < 11; crystal++) {
    const angle = random() * Math.PI * 2
    const reach = random() * size * 0.26
    const x = middle + Math.cos(angle) * reach
    const y = middle + Math.sin(angle) * reach
    const height = size * (0.07 + random() * 0.09)
    const lean = (random() - 0.5) * 0.8
    context.fillStyle = 'rgba(0,0,0,0.3)'
    context.beginPath()
    context.ellipse(x + 2, y + 2, height * 0.5, height * 0.3, 0, 0, Math.PI * 2)
    context.fill()
    const gradient = context.createLinearGradient(x - height * 0.4, y, x + height * 0.4, y)
    gradient.addColorStop(0, '#9c6a14')
    gradient.addColorStop(0.5, '#ffd25a')
    gradient.addColorStop(1, '#c98a1d')
    context.fillStyle = gradient
    context.beginPath()
    context.moveTo(x - height * 0.32, y)
    context.lineTo(x + lean * height - height * 0.05, y - height)
    context.lineTo(x + lean * height + height * 0.12, y - height * 0.92)
    context.lineTo(x + height * 0.32, y)
    context.closePath()
    context.fill()
    context.fillStyle = 'rgba(255,255,255,0.55)'
    context.fillRect(x + lean * height - height * 0.05, y - height, 1.4, 1.4)
  }
  return canvas
}
