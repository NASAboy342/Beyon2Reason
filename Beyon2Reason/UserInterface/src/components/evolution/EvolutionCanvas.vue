<script setup lang="ts">
/**
 * Draws the evolution world with WebGL2 and makes it feel alive. The frame's dots are read by one instanced draw call (soft, shaded, animated
 * discs ringed by their kind); bonds are glowing quads that redden when stretched; cores get a coloured halo; photons twinkle; light sources
 * have rays and ripples; the floor drifts. On top of that, everything is derived from consecutive frames (no backend help):
 * dots are drawn between frames (smooth motion), births, deaths, hits and growth burst into particles, thrusters leave a wake, toasts announce
 * new kinds and die-offs. The camera eases, glides after a pan, can follow an organism and shakes on disasters. Hovering shows a card;
 * a minimap jumps the view; Shift + drag paints Food or Disaster. Effects can be turned down (Off / Low / Full).
 * Presentational: the frames come in as `frames` (not reactive); what the user did leaves as events. Pan: drag. Zoom: wheel.
 * A click uses the current tool at that point ('select' picks the organism under the pointer).
 * The dot grid is a decorative 2D layer over the WebGL canvas (it never takes pointer events).
 * Keys (canvas focused): B dot grid, T follow the inspected organism, Q effects level, M minimap, Space pause/resume, Enter uses the tool at the centre,
 * R reset, 0 fit, arrows pan, + / - zoom, and a letter picks a tool (see helpers/evolutionTools.ts).
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import EvolutionMinimap from '@/components/evolution/EvolutionMinimap.vue'
import EvolutionToasts, { type WorldToast } from '@/components/evolution/EvolutionToasts.vue'
import { cameraUniforms, clampZoom, fitCamera, pan, screenToWorld, worldToScreen, wheelFactor, zoomAt, type Camera } from '@/helpers/camera'
import { addShake, easeZoom, followStep, shakeOffset, stepGlide, stepShake, trackVelocity, type Glide, type Shake } from '@/helpers/cameraMotion'
import { parseCssColor } from '@/helpers/color'
import { countDotsPerCell, dotGridLayout, MINIMUM_LABEL_CELL_PIXELS, occupancyAlpha, type DotGridLayout } from '@/helpers/dotGrid'
import { playEvents, playToolEffect, speciesColor, wake } from '@/helpers/effects'
import { effectsConfig, type EffectsLevel } from '@/helpers/effectsSettings'
import { DOT_KINDS, DOT_TYPES } from '@/helpers/evolutionKinds'
import { describeOrganism, findOrganismAt, NO_ORGANISM, organismCenter, type EvolutionFrame, type OrganismSummary } from '@/helpers/evolutionFrame'
import * as shaders from '@/helpers/evolutionShaders'
import { planSounds, planToolSound } from '@/helpers/sound'
import { soundEngine } from '@/services/soundEngine'
import { PICK_RADIUS_PIXELS, SMITE_RADIUS, toolByKey, type ToolId } from '@/helpers/evolutionTools'
import { blendDots, blendFactor, BOND_FLOATS, writeBondSegments } from '@/helpers/frameBlend'
import { DotEffectTimes, FrameTracker } from '@/helpers/frameDiff'
import { ParticlePool, PARTICLE_FLOATS } from '@/helpers/particles'
import { linkProgram } from '@/helpers/webgl'
import { useThemeStore } from '@/stores/theme'

export interface EvolutionFrames {
  latest: EvolutionFrame | null
}

const props = defineProps<{
  frames: EvolutionFrames
  worldWidth: number
  worldHeight: number
  tool: ToolId
  selectedOrganismId: number | null
  /** World radius of each dot type, in wire order. */
  dotRadii: number[]
  /** Draw the dot grid over the world. */
  showGrid: boolean
  /** Side of one grid cell in world units (from the backend); 0 while unknown. */
  gridCellSize: number
  /** How much to show: Off, Low or Full. */
  effects: EffectsLevel
  /** Keep the inspected organism in the middle of the view. */
  follow: boolean
  showMinimap: boolean
  /** Play the world's sounds (the engine itself is started by the user's click on the Sound button). */
  sound: boolean
}>()
const emit = defineEmits<{
  togglePause: []
  reset: []
  pick: [organismId: number | null]
  useTool: [worldX: number, worldY: number]
  selectTool: [tool: ToolId]
  toggleGrid: []
  toggleFollow: []
  cycleEffects: []
  toggleMinimap: []
  toggleSound: []
  openSaves: []
  openCreatures: []
  /** The graphics context came back (or was rebuilt) after a loss: the caller can drop the "lost" message. */
  recovered: []
  error: [message: string]
}>()

const canvas = ref<HTMLCanvasElement | null>(null)
const themeStore = useThemeStore()
const drawnDots = ref(0)
const zoomReadout = ref(1)
const hover = ref<{ x: number; y: number } | null>(null)
const zoom = ref(1) // reactive copy for the disaster preview, refreshed with the readout
const particleReadout = ref(0)
const centerReadout = ref('450,450')
const soundsReadout = ref(0)
const hoverSummary = ref<{ id: number; summary: OrganismSummary } | null>(null)
const toasts = ref<WorldToast[]>([])
const config = computed(() => effectsConfig(props.effects))

// --- state that is NOT reactive: touched every frame ---
let gl: WebGL2RenderingContext | null = null
interface Programs {
  dot: WebGLProgram
  halo: WebGLProgram
  bond: WebGLProgram
  photon: WebGLProgram
  glow: WebGLProgram
  floor: WebGLProgram
  particle: WebGLProgram
}
let programs: Programs | null = null
let uniforms: Record<string, WebGLUniformLocation | null> = {}
let dotVao: WebGLVertexArrayObject | null = null
let haloVao: WebGLVertexArrayObject | null = null
let bondVao: WebGLVertexArrayObject | null = null
let photonVao: WebGLVertexArrayObject | null = null
let glowVao: WebGLVertexArrayObject | null = null
let floorVao: WebGLVertexArrayObject | null = null
let particleVao: WebGLVertexArrayObject | null = null
let dotBuffer: WebGLBuffer | null = null
let fxBuffer: WebGLBuffer | null = null
let bondBuffer: WebGLBuffer | null = null
let photonBuffer: WebGLBuffer | null = null
let sourceBuffer: WebGLBuffer | null = null
let particleBuffer: WebGLBuffer | null = null
let camera: Camera = { cx: 450, cy: 450, zoom: 1 }
let targetZoom = 1
let zoomAnchor = { x: 0, y: 0 }
let glide: Glide = { vx: 0, vy: 0 }
let shake: Shake = { strength: 0 }
let focus: { x: number; y: number } | null = null
let viewW = 0
let viewH = 0
let dpr = 1
let fitted = false
let raf = 0
let lastNow = 0
const startedAt = performance.now()
const gridCanvas = ref<HTMLCanvasElement | null>(null)
let gridContext: CanvasRenderingContext2D | null = null
let gridLayout: DotGridLayout | null = null
let gridCounts: Uint32Array | undefined
let gridCountsFrame: EvolutionFrame | null = null
let gridMaximumCount = 0
let gridDrawnBefore = false
const gridCellsOccupied = ref(0)
const gridDotsCounted = ref(0)
let gridLineColor = 'rgba(120,120,130,0.5)'
let gridTintColor = 'rgb(37,99,235)'
let gridTextColor = 'rgb(30,30,30)'
let resizeObserver: ResizeObserver | null = null
let readoutAt = 0
const cam = new Float32Array(4)
const typeColors = new Float32Array(36)
const typeRadii = new Float32Array(12)
let floorColor: [number, number, number] = [1, 1, 1]
let accentColor: [number, number, number] = [0.19, 0.37, 0.98]
let clearColor: [number, number, number] = [0.95, 0.95, 0.95]
let bondColor: [number, number, number] = [0.5, 0.5, 0.5]
let highlightColor: [number, number, number] = [0, 0, 0]
let isDark = false
let dragging = false
let dragMoved = 0
let lastX = 0
let lastY = 0
let lastMoveAt = 0
let brushing = false
let brushX = 0
let brushY = 0
let brushAt = 0
let hoverOrganismId = NO_ORGANISM
let hoverNeedsRefresh = false

// frame analysis: what changed since the last frame, per-dot effect times, the particles and the blended copy that is drawn
const tracker = new FrameTracker()
const dotEffects = new DotEffectTimes()
const pool = new ParticlePool(6000)
let particleData = new Float32Array(PARTICLE_FLOATS * 6000)
let processedFrame: EvolutionFrame | null = null
let blendPrevious: EvolutionFrame | null = null
let blendMatches: Int32Array | null = null
let processedAt = 0
let previousProcessedAt = 0
let renderWords = new Float32Array(0)
let renderMeta = new Uint32Array(0)
let bondSegments = new Float32Array(0)
let followCenter: { x: number; y: number } | null = null
let followFrame: EvolutionFrame | null = null
let toastCounter = 0

const seconds = (now: number) => (now - startedAt) / 1000

function readColors() {
  const css = getComputedStyle(document.documentElement)
  const token = (name: string, fallback: [number, number, number]) => parseCssColor(css.getPropertyValue(name), fallback)
  floorColor = token('--surface-subtle', [0.98, 0.98, 0.99])
  accentColor = token('--accent', [0.19, 0.37, 0.98])
  clearColor = token('--surface-muted', [0.95, 0.95, 0.95])
  bondColor = token('--muted-strong', [0.55, 0.55, 0.6])
  highlightColor = token('--text', [0.1, 0.1, 0.1])
  isDark = floorColor[0] * 0.3 + floorColor[1] * 0.59 + floorColor[2] * 0.11 < 0.4
  gridLineColor = css.getPropertyValue('--muted-strong').trim() || gridLineColor
  gridTintColor = css.getPropertyValue('--accent').trim() || gridTintColor
  gridTextColor = css.getPropertyValue('--text').trim() || gridTextColor
}

function writeTypeTables() {
  DOT_TYPES.forEach((name, index) => {
    const [r, g, b] = DOT_KINDS[name].color
    typeColors.set([r / 255, g / 255, b / 255], index * 3)
    typeRadii[index] = props.dotRadii[index] ?? 1
  })
}

function initGl() {
  const element = canvas.value
  if (!element) return
  gl = element.getContext('webgl2', { antialias: false, alpha: false, powerPreference: 'high-performance' })
  if (!gl) {
    emit('error', 'WebGL2 is not available in this window.')
    return
  }
  try {
    programs = {
      dot: linkProgram(gl, shaders.DOT_VERT, shaders.DOT_FRAG),
      halo: linkProgram(gl, shaders.HALO_VERT, shaders.HALO_FRAG),
      bond: linkProgram(gl, shaders.BOND_VERT, shaders.BOND_FRAG),
      photon: linkProgram(gl, shaders.PHOTON_VERT, shaders.PHOTON_FRAG),
      glow: linkProgram(gl, shaders.GLOW_VERT, shaders.GLOW_FRAG),
      floor: linkProgram(gl, shaders.FLOOR_VERT, shaders.FLOOR_FRAG),
      particle: linkProgram(gl, shaders.PARTICLE_VERT, shaders.PARTICLE_FRAG),
    }
  } catch (e) {
    emit('error', `Renderer setup failed: ${e instanceof Error ? e.message : String(e)}`)
    gl = null
    return
  }
  const at = (program: WebGLProgram, name: string) => gl!.getUniformLocation(program, name)
  uniforms = {
    dotCam: at(programs.dot, 'uCam'), dotPx: at(programs.dot, 'uPxToClip'), dotZoom: at(programs.dot, 'uZoom'), dotRadii: at(programs.dot, 'uRadii'),
    dotSelected: at(programs.dot, 'uSelected'), dotHover: at(programs.dot, 'uHover'), dotColors: at(programs.dot, 'uTypeColors'), dotHighlight: at(programs.dot, 'uHighlight'),
    dotTime: at(programs.dot, 'uTime'), dotAnim: at(programs.dot, 'uAnim'),
    haloCam: at(programs.halo, 'uCam'), haloPx: at(programs.halo, 'uPxToClip'), haloZoom: at(programs.halo, 'uZoom'), haloCore: at(programs.halo, 'uCoreRadius'),
    haloSelected: at(programs.halo, 'uSelected'), haloHover: at(programs.halo, 'uHover'), haloTime: at(programs.halo, 'uTime'), haloAnim: at(programs.halo, 'uAnim'), haloStrength: at(programs.halo, 'uStrength'),
    bondCam: at(programs.bond, 'uCam'), bondPx: at(programs.bond, 'uPxToClip'), bondZoom: at(programs.bond, 'uZoom'), bondColor: at(programs.bond, 'uColor'), bondTime: at(programs.bond, 'uTime'), bondAnim: at(programs.bond, 'uAnim'),
    photonCam: at(programs.photon, 'uCam'), photonSize: at(programs.photon, 'uPointSize'), photonColor: at(programs.photon, 'uColor'), photonTime: at(programs.photon, 'uTime'), photonAnim: at(programs.photon, 'uAnim'),
    glowCam: at(programs.glow, 'uCam'), glowPx: at(programs.glow, 'uPxToClip'), glowRadius: at(programs.glow, 'uRadiusPixels'), glowColor: at(programs.glow, 'uColor'), glowTime: at(programs.glow, 'uTime'), glowAnim: at(programs.glow, 'uAnim'),
    floorCam: at(programs.floor, 'uCam'), floorWorld: at(programs.floor, 'uWorld'), floorColor: at(programs.floor, 'uFloor'), floorAccent: at(programs.floor, 'uAccent'),
    floorTime: at(programs.floor, 'uTime'), floorAnim: at(programs.floor, 'uAnim'), floorDark: at(programs.floor, 'uDark'),
    particleCam: at(programs.particle, 'uCam'), particlePx: at(programs.particle, 'uPxToClip'), particleZoom: at(programs.particle, 'uZoom'), particleDark: at(programs.particle, 'uDark'),
  }

  const quad = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, quad)
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW)
  const unitQuad = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, unitQuad)
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0, 0, 1, 0, 0, 1, 1, 1]), gl.STATIC_DRAW)

  dotBuffer = gl.createBuffer()
  fxBuffer = gl.createBuffer()
  bondBuffer = gl.createBuffer()
  photonBuffer = gl.createBuffer()
  sourceBuffer = gl.createBuffer()
  particleBuffer = gl.createBuffer()

  /** Wires `name` of `program` to `buffer` (per instance when `divisor` is 1). */
  const attribute = (program: WebGLProgram, name: string, buffer: WebGLBuffer | null, size: number, stride: number, offset: number, divisor = 0, integer = false) => {
    const location = gl!.getAttribLocation(program, name)
    if (location < 0) return
    gl!.bindBuffer(gl!.ARRAY_BUFFER, buffer)
    gl!.enableVertexAttribArray(location)
    if (integer) gl!.vertexAttribIPointer(location, size, gl!.UNSIGNED_INT, stride, offset)
    else gl!.vertexAttribPointer(location, size, gl!.FLOAT, false, stride, offset)
    gl!.vertexAttribDivisor(location, divisor)
  }

  // dots: the frame's dot records (stride 20: x y, angle, meta, organism) plus two effect times per dot
  dotVao = gl.createVertexArray()
  gl.bindVertexArray(dotVao)
  attribute(programs.dot, 'aCorner', quad, 2, 0, 0)
  attribute(programs.dot, 'aPos', dotBuffer, 2, 20, 0, 1)
  attribute(programs.dot, 'aAngle', dotBuffer, 1, 20, 8, 1)
  attribute(programs.dot, 'aMeta', dotBuffer, 1, 20, 12, 1, true)
  attribute(programs.dot, 'aOrganism', dotBuffer, 1, 20, 16, 1, true)
  attribute(programs.dot, 'aFx', fxBuffer, 2, 8, 0, 1)

  haloVao = gl.createVertexArray()
  gl.bindVertexArray(haloVao)
  attribute(programs.halo, 'aCorner', quad, 2, 0, 0)
  attribute(programs.halo, 'aPos', dotBuffer, 2, 20, 0, 1)
  attribute(programs.halo, 'aMeta', dotBuffer, 1, 20, 12, 1, true)
  attribute(programs.halo, 'aOrganism', dotBuffer, 1, 20, 16, 1, true)

  bondVao = gl.createVertexArray()
  gl.bindVertexArray(bondVao)
  attribute(programs.bond, 'aCorner', quad, 2, 0, 0)
  attribute(programs.bond, 'aSegment', bondBuffer, 4, BOND_FLOATS * 4, 0, 1)
  attribute(programs.bond, 'aStretch', bondBuffer, 1, BOND_FLOATS * 4, 16, 1)

  photonVao = gl.createVertexArray()
  gl.bindVertexArray(photonVao)
  attribute(programs.photon, 'aPos', photonBuffer, 2, 0, 0)

  glowVao = gl.createVertexArray()
  gl.bindVertexArray(glowVao)
  attribute(programs.glow, 'aCorner', quad, 2, 0, 0)
  attribute(programs.glow, 'aPos', sourceBuffer, 2, 0, 0, 1)

  floorVao = gl.createVertexArray()
  gl.bindVertexArray(floorVao)
  attribute(programs.floor, 'aCorner', unitQuad, 2, 0, 0)

  particleVao = gl.createVertexArray()
  gl.bindVertexArray(particleVao)
  attribute(programs.particle, 'aCorner', quad, 2, 0, 0)
  attribute(programs.particle, 'aBody', particleBuffer, 4, PARTICLE_FLOATS * 4, 0, 1)
  attribute(programs.particle, 'aColor', particleBuffer, 4, PARTICLE_FLOATS * 4, 16, 1)
  attribute(programs.particle, 'aKind', particleBuffer, 1, PARTICLE_FLOATS * 4, 32, 1)
  gl.bindVertexArray(null)

  processedFrame = null // a new context has empty buffers: upload the current frame again
  bufferCapacities.clear()
  readColors()
  writeTypeTables()
}

/**
 * Writes `data` into a GPU buffer. The buffer keeps its storage between frames and only grows (by half again) when the data no longer fits:
 * calling bufferData with a new size 30 times a second for hours makes the GPU allocate and free memory all the time, which is a
 * suspect for the graphics context being lost in a long-running window.
 */
const bufferCapacities = new Map<WebGLBuffer, number>()
function writeBuffer(target: number, buffer: WebGLBuffer | null, data: ArrayBufferView) {
  if (!gl || !buffer) return
  gl.bindBuffer(target, buffer)
  const capacity = bufferCapacities.get(buffer) ?? 0
  if (data.byteLength > capacity) {
    const grown = Math.max(1024, Math.ceil(data.byteLength * 1.5))
    gl.bufferData(target, grown, gl.DYNAMIC_DRAW)
    bufferCapacities.set(buffer, grown)
  }
  if (data.byteLength > 0) gl.bufferSubData(target, 0, data)
}

function resize() {
  const element = canvas.value
  if (!element) return
  dpr = window.devicePixelRatio || 1
  viewW = element.clientWidth
  viewH = element.clientHeight
  if (viewW === 0 || viewH === 0) return
  element.width = Math.round(viewW * dpr)
  element.height = Math.round(viewH * dpr)
  if (gridCanvas.value) {
    gridCanvas.value.width = element.width
    gridCanvas.value.height = element.height
  }
  if (!fitted) fit()
}

/** The whole world in view. */
function fit() {
  if (viewW === 0 || viewH === 0) return
  camera = fitCamera(props.worldWidth, props.worldHeight, viewW, viewH)
  targetZoom = camera.zoom
  focus = null
  glide = { vx: 0, vy: 0 }
  fitted = true
  zoom.value = camera.zoom
}

/** The world point under a pointer event or a client position. */
function toWorld(clientX: number, clientY: number): { x: number; y: number } {
  const box = canvas.value!.getBoundingClientRect()
  return screenToWorld(camera, clientX - box.left, clientY - box.top, viewW, viewH)
}

/** The organism under a client position, within the picking distance (for the right-click menu). */
function organismAt(clientX: number, clientY: number): number | null {
  const frame = props.frames.latest
  if (!frame) return null
  const point = toWorld(clientX, clientY)
  return findOrganismAt(frame, point.x, point.y, PICK_RADIUS_PIXELS / camera.zoom)
}

/** The effect of using a tool at a world point (the view calls it for clicks and for the right-click menu alike). */
function playEffect(tool: ToolId, worldX: number, worldY: number) {
  if (props.sound) soundEngine.play(planToolSound(tool, worldX, { worldWidth: props.worldWidth }))
  if (config.value.particleLimit === 0) return
  const jolt = playToolEffect(pool, tool, worldX, worldY, SMITE_RADIUS)
  if (jolt > 0 && config.value.shake) shake = addShake(shake, jolt)
}

/** Draws (or clears) the dot grid layer. Counts are recomputed only when a new frame has arrived. */
function drawGrid(frame: EvolutionFrame | null) {
  const layer = gridCanvas.value
  if (!layer) return
  gridContext ??= layer.getContext('2d')
  const context = gridContext
  if (!context) return
  if (!props.showGrid) {
    if (gridDrawnBefore) context.clearRect(0, 0, layer.width, layer.height)
    gridDrawnBefore = false
    return
  }
  gridDrawnBefore = true
  context.setTransform(1, 0, 0, 1, 0, 0)
  context.clearRect(0, 0, layer.width, layer.height)
  if (!gridLayout || gridLayout.cellSize !== props.gridCellSize) gridLayout = dotGridLayout(props.worldWidth, props.worldHeight, props.gridCellSize)
  const layout = gridLayout
  if (!layout) return
  if (frame && frame !== gridCountsFrame) {
    gridCounts = countDotsPerCell(frame.dotWords, frame.header.dotCount, layout, gridCounts)
    gridCountsFrame = frame
    gridMaximumCount = 0
    let occupied = 0
    let counted = 0
    for (const count of gridCounts) {
      if (count > gridMaximumCount) gridMaximumCount = count
      if (count > 0) occupied++
      counted += count
    }
    gridCellsOccupied.value = occupied
    gridDotsCounted.value = counted
  }

  context.setTransform(dpr, 0, 0, dpr, 0, 0)
  const origin = worldToScreen(camera, 0, 0, viewW, viewH)
  const cellPixels = layout.cellSize * camera.zoom
  const right = origin.x + layout.columns * cellPixels
  const bottom = origin.y + layout.rows * cellPixels
  const worldRight = origin.x + props.worldWidth * camera.zoom
  const worldBottom = origin.y + props.worldHeight * camera.zoom

  const firstColumn = Math.max(0, Math.floor(-origin.x / cellPixels))
  const lastColumn = Math.min(layout.columns - 1, Math.ceil((viewW - origin.x) / cellPixels))
  const firstRow = Math.max(0, Math.floor(-origin.y / cellPixels))
  const lastRow = Math.min(layout.rows - 1, Math.ceil((viewH - origin.y) / cellPixels))

  if (gridCounts) {
    context.fillStyle = gridTintColor
    for (let row = firstRow; row <= lastRow; row++) {
      for (let column = firstColumn; column <= lastColumn; column++) {
        const count = gridCounts[row * layout.columns + column]!
        if (count === 0) continue
        context.globalAlpha = occupancyAlpha(count, gridMaximumCount)
        context.fillRect(origin.x + column * cellPixels, origin.y + row * cellPixels, Math.min(cellPixels, worldRight - (origin.x + column * cellPixels)), Math.min(cellPixels, worldBottom - (origin.y + row * cellPixels)))
      }
    }
  }

  context.globalAlpha = 0.55
  context.strokeStyle = gridLineColor
  context.lineWidth = 1
  context.beginPath()
  for (let column = firstColumn; column <= lastColumn + 1; column++) {
    const x = Math.round(origin.x + column * cellPixels) + 0.5
    context.moveTo(x, Math.max(0, origin.y))
    context.lineTo(x, Math.min(viewH, Math.min(bottom, worldBottom)))
  }
  for (let row = firstRow; row <= lastRow + 1; row++) {
    const y = Math.round(origin.y + row * cellPixels) + 0.5
    context.moveTo(Math.max(0, origin.x), y)
    context.lineTo(Math.min(viewW, Math.min(right, worldRight)), y)
  }
  context.stroke()

  if (gridCounts && cellPixels >= MINIMUM_LABEL_CELL_PIXELS) {
    context.globalAlpha = 0.9
    context.fillStyle = gridTextColor
    context.font = '600 11px system-ui, sans-serif'
    context.textAlign = 'left'
    context.textBaseline = 'top'
    for (let row = firstRow; row <= lastRow; row++) {
      for (let column = firstColumn; column <= lastColumn; column++) {
        const count = gridCounts[row * layout.columns + column]!
        if (count > 0) context.fillText(String(count), origin.x + column * cellPixels + 3, origin.y + row * cellPixels + 2)
      }
    }
  }
  context.globalAlpha = 1
}

defineExpose({ fit, toWorld, organismAt, canvas, playEffect })

// ---------------------------------------------------------------- what the new frame tells
function pushToast(toast: Omit<WorldToast, 'id'>) {
  const id = ++toastCounter
  toasts.value = [...toasts.value, { ...toast, id }].slice(-4)
  setTimeout(() => (toasts.value = toasts.value.filter((candidate) => candidate.id !== id)), 5200)
}

const swatchOf = (species: number) => {
  const [r, g, b] = speciesColor(species)
  return `rgb(${Math.round(r * 255)} ${Math.round(g * 255)} ${Math.round(b * 255)})`
}

function processFrame(frame: EvolutionFrame, now: number) {
  const before = tracker.previousFrame
  const previousCount = before?.header.dotCount ?? 0
  const diff = tracker.update(frame)
  dotEffects.update(diff, frame.header.dotCount, previousCount, seconds(now))
  blendPrevious = diff.reloaded ? null : before
  blendMatches = diff.reloaded ? null : diff.matches
  previousProcessedAt = processedAt
  processedAt = now
  if (diff.reloaded) {
    pool.clear()
    toasts.value = []
  }

  const fx = new Float32Array(frame.header.dotCount * 2)
  for (let dotIndex = 0; dotIndex < frame.header.dotCount; dotIndex++) {
    fx[dotIndex * 2] = dotEffects.hit[dotIndex]!
    fx[dotIndex * 2 + 1] = dotEffects.born[dotIndex]!
  }
  writeBuffer(gl!.ARRAY_BUFFER, fxBuffer, fx)
  writeBuffer(gl!.ARRAY_BUFFER, photonBuffer, frame.photons)
  writeBuffer(gl!.ARRAY_BUFFER, sourceBuffer, frame.sources)

  const settings = config.value
  if (before && !diff.reloaded) {
    if (props.sound) soundEngine.play(planSounds(diff.events, { worldWidth: props.worldWidth }))
    if (settings.particleLimit > 0) {
      const jolt = playEvents(pool, diff.events)
      if (jolt > 0 && settings.shake) shake = addShake(shake, jolt)
      if (settings.wakes) emitWakes(frame, before, diff.matches)
    }
    if (settings.toasts) {
      for (const event of diff.events) {
        if (event.kind === 'newKind') pushToast({ icon: 'star', text: 'A new kind appeared', swatch: swatchOf(event.species), tone: 'good' })
        else if (event.kind === 'extinctKind') pushToast({ icon: 'skull', text: 'A kind went extinct', swatch: swatchOf(event.species), tone: 'bad' })
        else if (event.kind === 'dieOff') pushToast({ icon: 'flame', text: `Die-off: ${event.count} lost at once`, tone: 'bad' })
      }
    }
  }
  hoverNeedsRefresh = true
}

/** A thruster that moved leaves a few sparks behind it. */
function emitWakes(frame: EvolutionFrame, before: EvolutionFrame, matches: Int32Array) {
  let budget = 50
  for (let dotIndex = 0; dotIndex < frame.header.dotCount && budget > 0; dotIndex++) {
    if ((frame.dotMeta[dotIndex * 5 + 3]! & 31) !== 8) continue // motion dots
    const previousIndex = matches[dotIndex]!
    if (previousIndex < 0) continue
    const x = frame.dotWords[dotIndex * 5]!
    const y = frame.dotWords[dotIndex * 5 + 1]!
    const moved = Math.hypot(x - before.dotWords[previousIndex * 5]!, y - before.dotWords[previousIndex * 5 + 1]!)
    if (moved < 0.45) continue
    budget--
    wake(pool, x, y, frame.dotWords[dotIndex * 5 + 2]!, [1, 0.72, 0.35])
  }
}

function ensureRenderBuffers(frame: EvolutionFrame) {
  const words = frame.header.dotCount * 5
  if (renderWords.length < words) {
    renderWords = new Float32Array(Math.ceil(words * 1.3))
    renderMeta = new Uint32Array(renderWords.buffer)
  }
  const bondFloats = frame.header.bondCount * BOND_FLOATS
  if (bondSegments.length < bondFloats) bondSegments = new Float32Array(Math.ceil(bondFloats * 1.3))
}

/** Camera motion for this animation frame: eased zoom, the glide after a pan, following, the shake. Returns the shake in screen pixels. */
function moveCamera(dt: number): { x: number; y: number } {
  if (viewW === 0) return { x: 0, y: 0 }
  if (Math.abs(targetZoom - camera.zoom) > 1e-6) camera = easeZoom(camera, targetZoom, zoomAnchor.x, zoomAnchor.y, viewW, viewH, dt)
  if (!dragging && (glide.vx !== 0 || glide.vy !== 0)) {
    const step = stepGlide(camera, glide, dt)
    camera = step.camera
    glide = step.glide
  }
  if (props.follow && props.selectedOrganismId !== null) {
    const frame = props.frames.latest
    if (frame && frame !== followFrame) {
      followFrame = frame
      followCenter = organismCenter(frame, props.selectedOrganismId) // once per new frame, also right after Follow was switched on while paused
    }
  } else {
    followFrame = null
    followCenter = null
  }
  if (props.follow && followCenter) camera = followStep(camera, followCenter.x, followCenter.y, dt)
  else if (focus) {
    camera = followStep(camera, focus.x, focus.y, dt)
    if (Math.hypot(camera.cx - focus.x, camera.cy - focus.y) < 0.3) focus = null
  }
  shake = stepShake(shake, dt)
  return shake.strength > 0 && config.value.shake ? shakeOffset(shake, Math.random(), Math.random()) : { x: 0, y: 0 }
}

function draw(now: number) {
  raf = requestAnimationFrame(draw)
  if (!gl || !programs || viewW === 0) return
  const dt = Math.min(0.1, Math.max(0, (now - lastNow) / 1000))
  lastNow = now
  const settings = config.value
  const time = settings.animation ? seconds(now) : 0
  const animate = settings.animation ? 1 : 0

  const frame = props.frames.latest
  if (frame && frame !== processedFrame) {
    processFrame(frame, now)
    processedFrame = frame
  }
  const jolt = moveCamera(dt)
  pool.setLimit(settings.particleLimit)
  pool.step(dt)

  gl.viewport(0, 0, canvas.value!.width, canvas.value!.height)
  gl.disable(gl.BLEND)
  gl.clearColor(clearColor[0], clearColor[1], clearColor[2], 1)
  gl.clear(gl.COLOR_BUFFER_BIT)
  cameraUniforms(camera, viewW, viewH, cam)
  cam[0] = cam[0]! + jolt.x / camera.zoom
  cam[1] = cam[1]! + jolt.y / camera.zoom
  const pxToClipX = 2 / (viewW * dpr)
  const pxToClipY = 2 / (viewH * dpr)
  const zoomPixels = camera.zoom * dpr

  gl.useProgram(programs.floor)
  gl.uniform4fv(uniforms.floorCam!, cam)
  gl.uniform2f(uniforms.floorWorld!, props.worldWidth, props.worldHeight)
  gl.uniform3f(uniforms.floorColor!, floorColor[0], floorColor[1], floorColor[2])
  gl.uniform3f(uniforms.floorAccent!, accentColor[0], accentColor[1], accentColor[2])
  gl.uniform1f(uniforms.floorTime!, time)
  gl.uniform1f(uniforms.floorAnim!, animate)
  gl.uniform1f(uniforms.floorDark!, isDark ? 1 : 0)
  gl.bindVertexArray(floorVao)
  gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4)

  const lightBlend = () => gl!.blendFunc(gl!.SRC_ALPHA, isDark ? gl!.ONE : gl!.ONE_MINUS_SRC_ALPHA)
  if (frame) {
    ensureRenderBuffers(frame)
    const paused = frame.header.paused
    const amount = settings.interpolation && !paused ? blendFactor(now, processedAt, previousProcessedAt) : 1
    blendDots(renderWords, frame, blendPrevious, blendMatches, amount)
    writeBuffer(gl.ARRAY_BUFFER, dotBuffer, renderWords.subarray(0, frame.header.dotCount * 5))
    writeBondSegments(bondSegments, renderWords, renderMeta, frame.bonds, frame.header.bondCount, typeRadii)
    writeBuffer(gl.ARRAY_BUFFER, bondBuffer, bondSegments.subarray(0, frame.header.bondCount * BOND_FLOATS))

    gl.enable(gl.BLEND)
    gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA)

    if (frame.header.sourceCount > 0) {
      gl.useProgram(programs.glow)
      gl.uniform4fv(uniforms.glowCam!, cam)
      gl.uniform2f(uniforms.glowPx!, pxToClipX, pxToClipY)
      gl.uniform1f(uniforms.glowRadius!, Math.max(14, 26 * camera.zoom) * dpr)
      gl.uniform3f(uniforms.glowColor!, 1, 0.72, 0.2)
      gl.uniform1f(uniforms.glowTime!, time)
      gl.uniform1f(uniforms.glowAnim!, animate)
      gl.bindVertexArray(glowVao)
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, frame.header.sourceCount)
    }

    if (settings.halos && frame.header.dotCount > 0) {
      lightBlend()
      gl.useProgram(programs.halo)
      gl.uniform4fv(uniforms.haloCam!, cam)
      gl.uniform2f(uniforms.haloPx!, pxToClipX, pxToClipY)
      gl.uniform1f(uniforms.haloZoom!, zoomPixels)
      gl.uniform1f(uniforms.haloCore!, typeRadii[0]!)
      gl.uniform1ui(uniforms.haloSelected!, props.selectedOrganismId ?? NO_ORGANISM)
      gl.uniform1ui(uniforms.haloHover!, hoverOrganismId)
      gl.uniform1f(uniforms.haloTime!, time)
      gl.uniform1f(uniforms.haloAnim!, animate)
      gl.uniform1f(uniforms.haloStrength!, (isDark ? 0.34 : 0.26) + 0.45 * Math.min(1, Math.max(0, 1 - camera.zoom / 2.2)))
      gl.bindVertexArray(haloVao)
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, frame.header.dotCount)
      gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA)
    }

    if (frame.header.bondCount > 0) {
      gl.useProgram(programs.bond)
      gl.uniform4fv(uniforms.bondCam!, cam)
      gl.uniform2f(uniforms.bondPx!, pxToClipX, pxToClipY)
      gl.uniform1f(uniforms.bondZoom!, zoomPixels)
      gl.uniform3f(uniforms.bondColor!, bondColor[0], bondColor[1], bondColor[2])
      gl.uniform1f(uniforms.bondTime!, time)
      gl.uniform1f(uniforms.bondAnim!, animate)
      gl.bindVertexArray(bondVao)
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, frame.header.bondCount)
    }

    if (frame.header.dotCount > 0) {
      gl.useProgram(programs.dot)
      gl.uniform4fv(uniforms.dotCam!, cam)
      gl.uniform2f(uniforms.dotPx!, pxToClipX, pxToClipY)
      gl.uniform1f(uniforms.dotZoom!, zoomPixels)
      gl.uniform1fv(uniforms.dotRadii!, typeRadii)
      gl.uniform1ui(uniforms.dotSelected!, props.selectedOrganismId ?? NO_ORGANISM)
      gl.uniform1ui(uniforms.dotHover!, hoverOrganismId)
      gl.uniform3fv(uniforms.dotColors!, typeColors)
      gl.uniform3f(uniforms.dotHighlight!, highlightColor[0], highlightColor[1], highlightColor[2])
      gl.uniform1f(uniforms.dotTime!, time)
      gl.uniform1f(uniforms.dotAnim!, animate)
      gl.bindVertexArray(dotVao)
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, frame.header.dotCount)
    }

    if (frame.header.photonCount > 0) {
      lightBlend()
      gl.useProgram(programs.photon)
      gl.uniform4fv(uniforms.photonCam!, cam)
      gl.uniform1f(uniforms.photonSize!, Math.max(2.2, camera.zoom * 1.6) * dpr)
      gl.uniform4f(uniforms.photonColor!, 0.96, 0.66, 0.12, isDark ? 0.9 : 0.85)
      gl.uniform1f(uniforms.photonTime!, time)
      gl.uniform1f(uniforms.photonAnim!, animate)
      gl.bindVertexArray(photonVao)
      gl.drawArrays(gl.POINTS, 0, frame.header.photonCount)
      gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA)
    }
  }

  const particleCount = pool.count > 0 ? pool.write(particleData) : 0
  if (particleCount > 0) {
    gl.enable(gl.BLEND)
    lightBlend()
    writeBuffer(gl.ARRAY_BUFFER, particleBuffer, particleData.subarray(0, particleCount * PARTICLE_FLOATS))
    gl.useProgram(programs.particle)
    gl.uniform4fv(uniforms.particleCam!, cam)
    gl.uniform2f(uniforms.particlePx!, pxToClipX, pxToClipY)
    gl.uniform1f(uniforms.particleZoom!, zoomPixels)
    gl.uniform1f(uniforms.particleDark!, isDark ? 1 : 0)
    gl.bindVertexArray(particleVao)
    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, particleCount)
  }
  gl.bindVertexArray(null)
  drawGrid(frame)

  if (now - readoutAt > 250) {
    readoutAt = now
    drawnDots.value = frame?.header.dotCount ?? 0
    zoomReadout.value = camera.zoom
    zoom.value = camera.zoom
    particleReadout.value = pool.count
    centerReadout.value = `${Math.round(camera.cx)},${Math.round(camera.cy)}`
    soundsReadout.value = soundEngine.scheduled
    refreshHover()
  }
}

/** Keeps the hover card's numbers current (the organism may have grown or lost a dot). */
function refreshHover() {
  const frame = props.frames.latest
  if (hoverOrganismId === NO_ORGANISM || !frame) {
    if (hoverSummary.value) hoverSummary.value = null
    return
  }
  if (!hoverNeedsRefresh && hoverSummary.value?.id === hoverOrganismId) return
  hoverNeedsRefresh = false
  const summary = describeOrganism(frame, hoverOrganismId)
  hoverSummary.value = summary ? { id: hoverOrganismId, summary } : null
}

// ---------------------------------------------------------------- input
const BRUSH_TOOLS: ToolId[] = ['food', 'smite']

function onPointerDown(event: PointerEvent) {
  if (event.button !== 0) return // a right-click opens the menu; it must not start a drag
  glide = { vx: 0, vy: 0 }
  focus = null
  canvas.value?.setPointerCapture(event.pointerId)
  const box = canvas.value!.getBoundingClientRect()
  if (event.shiftKey && BRUSH_TOOLS.includes(props.tool)) {
    brushing = true
    const point = toWorld(event.clientX, event.clientY)
    brushX = event.clientX - box.left
    brushY = event.clientY - box.top
    brushAt = event.timeStamp
    emit('useTool', point.x, point.y)
    return
  }
  dragging = true
  dragMoved = 0
  lastX = event.clientX
  lastY = event.clientY
  lastMoveAt = event.timeStamp
}
function onPointerMove(event: PointerEvent) {
  const box = canvas.value!.getBoundingClientRect()
  hover.value = { x: event.clientX - box.left, y: event.clientY - box.top }
  if (brushing) {
    const moved = Math.hypot(hover.value.x - brushX, hover.value.y - brushY)
    if (moved >= 14 || (moved >= 6 && event.timeStamp - brushAt >= 90)) {
      brushX = hover.value.x
      brushY = hover.value.y
      brushAt = event.timeStamp
      const point = toWorld(event.clientX, event.clientY)
      emit('useTool', point.x, point.y)
    }
    return
  }
  if (!dragging) {
    updateHover(event.clientX, event.clientY)
    return
  }
  const dx = event.clientX - lastX
  const dy = event.clientY - lastY
  dragMoved += Math.abs(dx) + Math.abs(dy)
  camera = pan(camera, dx, dy)
  glide = trackVelocity(glide, dx, dy, (event.timeStamp - lastMoveAt) / 1000)
  if (dragMoved > 5 && props.follow) emit('toggleFollow') // dragging the view takes it away from the organism
  lastX = event.clientX
  lastY = event.clientY
  lastMoveAt = event.timeStamp
}
function onPointerUp(event: PointerEvent) {
  const wasClick = dragging && dragMoved < 5 && event.type === 'pointerup'
  if (dragging && dragMoved < 5) glide = { vx: 0, vy: 0 } // a click does not fling the world
  if (event.timeStamp - lastMoveAt > 90) glide = { vx: 0, vy: 0 } // the pointer rested before letting go
  dragging = false
  brushing = false
  if (canvas.value?.hasPointerCapture(event.pointerId)) canvas.value.releasePointerCapture(event.pointerId)
  if (wasClick) clickAt(event.clientX, event.clientY)
}
function onPointerLeave() {
  hover.value = null
  hoverOrganismId = NO_ORGANISM
  hoverSummary.value = null
}

/** The organism under the pointer lights up and gets a card. */
function updateHover(clientX: number, clientY: number) {
  const frame = props.frames.latest
  const id = frame ? organismAt(clientX, clientY) : null
  const next = id ?? NO_ORGANISM
  if (next === hoverOrganismId) return
  hoverOrganismId = next
  hoverNeedsRefresh = true
  refreshHover()
}

function clickAt(clientX: number, clientY: number) {
  const point = toWorld(clientX, clientY)
  if (props.tool === 'select') {
    const frame = props.frames.latest
    playEffect('select', point.x, point.y)
    emit('pick', frame ? findOrganismAt(frame, point.x, point.y, PICK_RADIUS_PIXELS / camera.zoom) : null)
  } else {
    emit('useTool', point.x, point.y)
  }
}

function onWheel(event: WheelEvent) {
  const factor = wheelFactor(event.deltaMode === 1 ? event.deltaY * 16 : event.deltaY)
  targetZoom = clampZoom(targetZoom * factor)
  zoomAnchor = { x: event.offsetX, y: event.offsetY }
  if (!config.value.animation) camera = zoomAt(camera, targetZoom / camera.zoom, event.offsetX, event.offsetY, viewW, viewH) // no easing when effects are off
}
function zoomBy(factor: number) {
  targetZoom = clampZoom(targetZoom * factor)
  zoomAnchor = { x: viewW / 2, y: viewH / 2 }
  if (!config.value.animation) camera = zoomAt(camera, targetZoom / camera.zoom, viewW / 2, viewH / 2, viewW, viewH)
}
function onKeydown(event: KeyboardEvent) {
  if (event.ctrlKey || event.metaKey || event.altKey) return
  const key = event.key
  if (key === ' ') {
    event.preventDefault()
    emit('togglePause')
  } else if (key === 'Enter') {
    // The keyboard has no pointer: Enter uses the tool at the middle of the view.
    event.preventDefault()
    const middle = screenToWorld(camera, viewW / 2, viewH / 2, viewW, viewH)
    if (props.tool === 'select') {
      const frame = props.frames.latest
      emit('pick', frame ? findOrganismAt(frame, middle.x, middle.y, 60 / camera.zoom) : null)
    } else emit('useTool', middle.x, middle.y)
  } else if (key === 'r' || key === 'R') emit('reset')
  else if (key === '0') fit()
  else if (key === 'b' || key === 'B') emit('toggleGrid')
  else if (key === 't' || key === 'T') emit('toggleFollow')
  else if (key === 'q' || key === 'Q') emit('cycleEffects')
  else if (key === 'm' || key === 'M') emit('toggleMinimap')
  else if (key === 's' || key === 'S') emit('toggleSound')
  else if (key === 'w' || key === 'W') emit('openSaves')
  else if (key === 'l' || key === 'L') emit('openCreatures')
  else if (key === 'ArrowLeft') camera = pan(camera, 60, 0)
  else if (key === 'ArrowRight') camera = pan(camera, -60, 0)
  else if (key === 'ArrowUp') camera = pan(camera, 0, 60)
  else if (key === 'ArrowDown') camera = pan(camera, 0, -60)
  else if (key === '+' || key === '=') zoomBy(1.25)
  else if (key === '-') zoomBy(0.8)
  else {
    const picked = toolByKey(key)
    if (picked) emit('selectTool', picked.id)
  }
}

function onMinimapCenter(worldX: number, worldY: number) {
  if (props.follow) emit('toggleFollow')
  focus = { x: worldX, y: worldY }
}
function onMinimapCenterWorld() {
  focus = { x: props.worldWidth / 2, y: props.worldHeight / 2 }
}

/**
 * A lost graphics context normally comes back by itself (`webglcontextrestored`). In a long-running desktop window it sometimes does not:
 * then the canvas stays blank for good. So after a short wait the canvas element is replaced (`canvasKey`), which asks the browser for a
 * brand-new context; this is tried a few times, then it gives up with a message.
 */
const RESTORE_WAIT_MILLISECONDS = 1500
const MAXIMUM_REBUILD_ATTEMPTS = 5
const canvasKey = ref(0)
let restoreTimer: ReturnType<typeof setTimeout> | undefined
let rebuildAttempts = 0

function onContextLost(event: Event) {
  event.preventDefault()
  cancelAnimationFrame(raf)
  gl = null
  emit('error', 'The graphics context was lost. Waiting for it to come back…')
  clearTimeout(restoreTimer)
  restoreTimer = setTimeout(rebuildCanvas, RESTORE_WAIT_MILLISECONDS)
}

function onContextRestored() {
  clearTimeout(restoreTimer)
  initGl()
  if (gl) {
    rebuildAttempts = 0
    raf = requestAnimationFrame(draw)
    emit('recovered')
  }
}

/** Replaces the canvas element so the browser creates a fresh WebGL context for it. */
async function rebuildCanvas() {
  if (gl) return // it came back in the meantime
  rebuildAttempts++
  if (rebuildAttempts > MAXIMUM_REBUILD_ATTEMPTS) {
    emit('error', 'The graphics context could not be recovered. Reload the window (⌘R) to draw the world again.')
    return
  }
  cancelAnimationFrame(raf)
  canvasKey.value++
  await nextTick()
  startRenderer()
  if (gl) {
    rebuildAttempts = 0
    emit('recovered')
  } else restoreTimer = setTimeout(rebuildCanvas, RESTORE_WAIT_MILLISECONDS)
}

/** Sets up the context, the size watching and the draw loop for the canvas element that is on the page now. */
function startRenderer() {
  const element = canvas.value
  if (!element) return
  initGl()
  resizeObserver?.disconnect()
  resizeObserver = new ResizeObserver(resize)
  resizeObserver.observe(element)
  resize()
  gridContext = null // a new element has a new 2D layer too
  if (gl) raf = requestAnimationFrame(draw)
}

onMounted(startRenderer)

onBeforeUnmount(() => {
  clearTimeout(restoreTimer)
  cancelAnimationFrame(raf)
  resizeObserver?.disconnect()
  gl?.getExtension('WEBGL_lose_context')?.loseContext()
  gl = null
})

// The theme changes the CSS variables; read them again after Vue applied the new data-theme.
watch(() => themeStore.theme, () => readColors(), { flush: 'post' })
watch(() => props.dotRadii, () => writeTypeTables())
watch(() => props.effects, (level) => {
  if (level === 'off') {
    pool.clear()
    toasts.value = []
  }
})
watch(() => props.follow, () => (followFrame = null))
watch(() => props.selectedOrganismId, (id) => {
  if (id === null && props.follow) emit('toggleFollow')
  followFrame = null
})

const previewDiameter = computed(() => SMITE_RADIUS * 2 * zoom.value)
const cursorClass = computed(() => (props.tool === 'select' ? 'cursor-crosshair' : 'cursor-cell'))
const hoverCardStyle = computed(() => {
  const point = hover.value
  if (!point) return {}
  const flip = point.x > viewW - 230
  return { left: `${flip ? point.x - 224 : point.x + 16}px`, top: `${Math.max(8, Math.min(point.y + 12, viewH - 120))}px` }
})
const abilities = computed(() => {
  const summary = hoverSummary.value?.summary
  if (!summary) return []
  return DOT_TYPES.map((name, index) => ({ name, count: summary.byType[index] ?? 0 })).filter((entry) => entry.count > 0 && entry.name !== 'fat')
})
const hoverSwatch = computed(() => (hoverSummary.value ? swatchOf(hoverSummary.value.summary.species) : 'transparent'))
const getMinimapView = () => ({ camera, width: viewW, height: viewH })
</script>

<template>
  <div class="relative h-full w-full overflow-hidden rounded-card">
    <canvas
      ref="canvas"
      :key="canvasKey"
      class="block h-full w-full touch-none rounded-card bg-surface-muted outline-none focus-visible:ring-2 focus-visible:ring-accent"
      :class="cursorClass"
      data-testid="evolution-canvas"
      tabindex="0"
      role="application"
      aria-label="Evolution world. Space pauses, Enter uses the chosen tool at the centre, R resets, 0 fits the view, B shows or hides the dot grid, T follows the inspected organism, Q changes the effects level, M shows or hides the map, S turns the sound on or off, W opens the saved worlds, L opens my creatures, arrows pan, plus and minus zoom, letters pick a tool, drag to pan, scroll to zoom, Shift and drag paints with Food or Disaster."
      :data-drawn-dots="drawnDots"
      :data-zoom="zoomReadout.toFixed(3)"
      :data-tool="tool"
      :data-effects="effects"
      :data-follow="follow"
      :data-particles="particleReadout"
      :data-center="centerReadout"
      :data-sound="sound ? 'on' : 'off'"
      :data-sounds="soundsReadout"
      @webglcontextlost="onContextLost"
      @webglcontextrestored="onContextRestored"
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="onPointerUp"
      @pointercancel="onPointerUp"
      @pointerleave="onPointerLeave"
      @wheel.prevent="onWheel"
      @keydown="onKeydown"
    />
    <!-- The dot grid: decorative, it must never take pointer events (drag, wheel and clicks go to the canvas below). -->
    <canvas
      v-show="showGrid"
      ref="gridCanvas"
      class="pointer-events-none absolute inset-0 h-full w-full rounded-card"
      aria-hidden="true"
      data-testid="dotgrid-overlay"
      :data-cells-occupied="gridCellsOccupied"
      :data-dots-counted="gridDotsCounted"
    />
    <!-- The disaster preview: decorative, it must never take pointer events. -->
    <div
      v-if="tool === 'smite' && hover"
      class="pointer-events-none absolute rounded-full border-2 border-danger bg-danger-bg/40"
      :style="{ width: `${previewDiameter}px`, height: `${previewDiameter}px`, left: `${hover.x - previewDiameter / 2}px`, top: `${hover.y - previewDiameter / 2}px` }"
      data-testid="smite-preview"
    />
    <!-- The tool's cursor: a ring that breathes where the click will land. Decorative. -->
    <div
      v-else-if="tool !== 'select' && hover && effects !== 'off'"
      class="pointer-events-none absolute h-7 w-7 animate-pulse rounded-full border-2 border-accent bg-accent-soft/40"
      :style="{ left: `${hover.x - 14}px`, top: `${hover.y - 14}px` }"
      data-testid="tool-cursor"
    />
    <!-- The organism under the pointer: what it is made of. Decorative. -->
    <div
      v-if="hoverSummary && hover"
      class="pointer-events-none absolute z-10 flex w-[208px] flex-col gap-1.5 rounded-lg border border-border bg-surface/95 px-2.5 py-2 text-[12px] shadow-card backdrop-blur"
      :style="hoverCardStyle"
      data-testid="hover-card"
    >
      <p class="m-0 flex items-center gap-2 font-semibold">
        <span class="h-3 w-3 shrink-0 rounded-full border border-border" :style="{ background: hoverSwatch }" data-testid="hover-swatch" />
        <AppIcon name="dna" :size="12" class="text-muted" />
        Organism #{{ hoverSummary.id }}
        <span class="ml-auto font-normal text-muted" data-testid="hover-dots">{{ hoverSummary.summary.dots }} dots</span>
      </p>
      <ul class="m-0 flex list-none flex-wrap gap-1 p-0">
        <li v-for="entry in abilities" :key="entry.name" class="inline-flex items-center gap-1 rounded-full border border-border-subtle bg-surface-muted px-1.5 py-0.5 text-[11px]" :title="DOT_KINDS[entry.name].label">
          <AppIcon :name="DOT_KINDS[entry.name].icon" :size="11" />
          {{ entry.count }}
        </li>
      </ul>
    </div>
    <EvolutionToasts v-if="config.toasts" :toasts="toasts" />
    <EvolutionMinimap
      v-if="showMinimap"
      :frames="frames"
      :world-width="worldWidth"
      :world-height="worldHeight"
      :get-view="getMinimapView"
      @center="onMinimapCenter"
      @center-world="onMinimapCenterWorld"
    />
  </div>
</template>
