<script setup lang="ts">
/**
 * Draws the evolution world with WebGL2. The dot buffer of the frame is uploaded as it is (20 bytes per dot) and read by one instanced draw
 * call: a disc per dot, filled by its type, ringed by its kind (species), with a notch that shows which way it faces. Bonds are one
 * LINES draw over the same buffer (an element buffer of dot index pairs), photons one POINTS draw, entropy sources a glowing quad.
 * Presentational: the frames come in as `frames` (not reactive); what the user did leaves as events. Pan: drag. Zoom: wheel.
 * A click uses the current tool at that point ('select' picks the organism under the pointer).
 * The dot grid is a decorative 2D layer over the WebGL canvas (it never takes pointer events): cell lines, a tint by how many dots a cell holds,
 * and the count when the cell is big enough on screen. Keys (canvas focused): B shows/hides it, Space pause/resume, Enter uses the tool at the centre of the view, R reset, 0 fit, arrows pan, + / - zoom,
 * and a letter picks a tool (see helpers/evolutionTools.ts).
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { cameraUniforms, fitCamera, pan, screenToWorld, worldToScreen, wheelFactor, zoomAt, type Camera } from '@/helpers/camera'
import { parseCssColor } from '@/helpers/color'
import { countDotsPerCell, dotGridLayout, MINIMUM_LABEL_CELL_PIXELS, occupancyAlpha, type DotGridLayout } from '@/helpers/dotGrid'
import { DOT_KINDS, DOT_TYPES } from '@/helpers/evolutionKinds'
import { findOrganismAt, NO_ORGANISM, type EvolutionFrame } from '@/helpers/evolutionFrame'
import { PICK_RADIUS_PIXELS, SMITE_RADIUS, toolByKey, type ToolId } from '@/helpers/evolutionTools'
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
}>()
const emit = defineEmits<{
  togglePause: []
  reset: []
  pick: [organismId: number | null]
  useTool: [worldX: number, worldY: number]
  selectTool: [tool: ToolId]
  toggleGrid: []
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

const DOT_VERT = `#version 300 es
in vec2 aCorner;
in vec2 aPos;
in float aAngle;
in uint aMeta;
in uint aOrganism;
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uZoom;
uniform float uRadii[12];
uniform uint uSelected;
out vec2 vCorner;
flat out uint vMeta;
flat out float vSelected;
out float vAngle;
void main() {
  uint type = aMeta & 31u;
  float selected = (aOrganism == uSelected) ? 1.0 : 0.0;
  float radiusPixels = max(uRadii[type] * uZoom, 1.5) * (1.0 + 0.35 * selected);
  vec2 clip = (aPos - uCam.xy) * uCam.zw + aCorner * radiusPixels * uPxToClip;
  gl_Position = vec4(clip, 0.0, 1.0);
  vCorner = aCorner;
  vMeta = aMeta;
  vSelected = selected;
  vAngle = aAngle;
}`
const DOT_FRAG = `#version 300 es
precision mediump float;
in vec2 vCorner;
flat in uint vMeta;
flat in float vSelected;
in float vAngle;
uniform vec3 uTypeColors[12];
uniform vec3 uHighlight;
out vec4 outColor;
vec3 hsl2rgb(float h, float s, float l) {
  vec3 rgb = clamp(abs(mod(h * 6.0 + vec3(0.0, 4.0, 2.0), 6.0) - 3.0) - 1.0, 0.0, 1.0);
  return l + s * (rgb - 0.5) * (1.0 - abs(2.0 * l - 1.0));
}
void main() {
  float distance = length(vCorner);
  if (distance > 1.0) discard;
  uint type = vMeta & 31u;
  float healthSteps = float((vMeta >> 5) & 7u);
  bool loose = ((vMeta >> 8) & 1u) == 1u;
  vec3 fill = uTypeColors[type] * (0.55 + 0.45 * healthSteps / 7.0);
  if (loose) {
    outColor = vec4(fill * 0.85, distance > 0.8 ? 0.5 : 0.8);
    return;
  }
  float species = float((vMeta >> 16) & 65535u);
  vec3 ring = hsl2rgb(fract(species * 0.381966), 0.75, 0.5);
  vec3 color = fill;
  if (distance > 0.66) {
    color = ring;
  } else {
    float c = cos(vAngle);
    float s = sin(vAngle);
    vec2 local = vec2(c * vCorner.x + s * vCorner.y, -s * vCorner.x + c * vCorner.y);
    if (local.x > 0.2 && abs(local.y) < 0.16) color = fill * 0.45;
  }
  if (vSelected > 0.5 && distance > 0.86) color = uHighlight;
  outColor = vec4(color, 1.0);
}`
const BOND_VERT = `#version 300 es
in vec2 aPos;
uniform vec4 uCam;
void main() { gl_Position = vec4((aPos - uCam.xy) * uCam.zw, 0.0, 1.0); }`
const BOND_FRAG = `#version 300 es
precision mediump float;
uniform vec4 uColor;
out vec4 outColor;
void main() { outColor = uColor; }`
const PHOTON_VERT = `#version 300 es
in vec2 aPos;
uniform vec4 uCam;
uniform float uPointSize;
void main() {
  gl_Position = vec4((aPos - uCam.xy) * uCam.zw, 0.0, 1.0);
  gl_PointSize = uPointSize;
}`
const PHOTON_FRAG = `#version 300 es
precision mediump float;
uniform vec4 uColor;
out vec4 outColor;
void main() { outColor = uColor; }`
const GLOW_VERT = `#version 300 es
in vec2 aCorner;
in vec2 aPos;
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uRadiusPixels;
out vec2 vCorner;
void main() {
  gl_Position = vec4((aPos - uCam.xy) * uCam.zw + aCorner * uRadiusPixels * uPxToClip, 0.0, 1.0);
  vCorner = aCorner;
}`
const GLOW_FRAG = `#version 300 es
precision mediump float;
in vec2 vCorner;
uniform vec3 uColor;
out vec4 outColor;
void main() {
  float distance = length(vCorner);
  if (distance > 1.0) discard;
  float core = smoothstep(0.22, 0.12, distance);
  float halo = pow(1.0 - distance, 2.0) * 0.5;
  outColor = vec4(mix(uColor, vec3(0.95, 0.5, 0.05), core), clamp(core + halo, 0.0, 1.0));
}`
const FLOOR_VERT = `#version 300 es
in vec2 aCorner;
uniform vec4 uCam;
uniform vec2 uWorld;
void main() { gl_Position = vec4((aCorner * uWorld - uCam.xy) * uCam.zw, 0.0, 1.0); }`
const FLOOR_FRAG = `#version 300 es
precision mediump float;
uniform vec3 uFloor;
out vec4 outColor;
void main() { outColor = vec4(uFloor, 1.0); }`

// --- state that is NOT reactive: touched every frame ---
let gl: WebGL2RenderingContext | null = null
interface Programs {
  dot: WebGLProgram
  bond: WebGLProgram
  photon: WebGLProgram
  glow: WebGLProgram
  floor: WebGLProgram
}
let programs: Programs | null = null
let uniforms: Record<string, WebGLUniformLocation | null> = {}
let dotVao: WebGLVertexArrayObject | null = null
let bondVao: WebGLVertexArrayObject | null = null
let photonVao: WebGLVertexArrayObject | null = null
let glowVao: WebGLVertexArrayObject | null = null
let floorVao: WebGLVertexArrayObject | null = null
let dotBuffer: WebGLBuffer | null = null
let bondIndexBuffer: WebGLBuffer | null = null
let photonBuffer: WebGLBuffer | null = null
let sourceBuffer: WebGLBuffer | null = null
let uploadedFrame: EvolutionFrame | null = null
let camera: Camera = { cx: 450, cy: 450, zoom: 1 }
let viewW = 0
let viewH = 0
let dpr = 1
let fitted = false
let raf = 0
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
let clearColor: [number, number, number] = [0.95, 0.95, 0.95]
let bondColor: [number, number, number] = [0.5, 0.5, 0.5]
let highlightColor: [number, number, number] = [0, 0, 0]
let dragging = false
let dragMoved = 0
let lastX = 0
let lastY = 0

function readColors() {
  const css = getComputedStyle(document.documentElement)
  const token = (name: string, fallback: [number, number, number]) => parseCssColor(css.getPropertyValue(name), fallback)
  floorColor = token('--surface-subtle', [0.98, 0.98, 0.99])
  clearColor = token('--surface-muted', [0.95, 0.95, 0.95])
  bondColor = token('--muted-strong', [0.55, 0.55, 0.6])
  highlightColor = token('--text', [0.1, 0.1, 0.1])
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
      dot: linkProgram(gl, DOT_VERT, DOT_FRAG),
      bond: linkProgram(gl, BOND_VERT, BOND_FRAG),
      photon: linkProgram(gl, PHOTON_VERT, PHOTON_FRAG),
      glow: linkProgram(gl, GLOW_VERT, GLOW_FRAG),
      floor: linkProgram(gl, FLOOR_VERT, FLOOR_FRAG),
    }
  } catch (e) {
    emit('error', `Renderer setup failed: ${e instanceof Error ? e.message : String(e)}`)
    gl = null
    return
  }
  const at = (program: WebGLProgram, name: string) => gl!.getUniformLocation(program, name)
  uniforms = {
    dotCam: at(programs.dot, 'uCam'), dotPx: at(programs.dot, 'uPxToClip'), dotZoom: at(programs.dot, 'uZoom'), dotRadii: at(programs.dot, 'uRadii'),
    dotSelected: at(programs.dot, 'uSelected'), dotColors: at(programs.dot, 'uTypeColors'), dotHighlight: at(programs.dot, 'uHighlight'),
    bondCam: at(programs.bond, 'uCam'), bondColor: at(programs.bond, 'uColor'),
    photonCam: at(programs.photon, 'uCam'), photonSize: at(programs.photon, 'uPointSize'), photonColor: at(programs.photon, 'uColor'),
    glowCam: at(programs.glow, 'uCam'), glowPx: at(programs.glow, 'uPxToClip'), glowRadius: at(programs.glow, 'uRadiusPixels'), glowColor: at(programs.glow, 'uColor'),
    floorCam: at(programs.floor, 'uCam'), floorWorld: at(programs.floor, 'uWorld'), floorColor: at(programs.floor, 'uFloor'),
  }

  const quad = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, quad)
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW)
  const unitQuad = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, unitQuad)
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0, 0, 1, 0, 0, 1, 1, 1]), gl.STATIC_DRAW)

  dotBuffer = gl.createBuffer()
  bondIndexBuffer = gl.createBuffer()
  photonBuffer = gl.createBuffer()
  sourceBuffer = gl.createBuffer()

  // dots: the frame's dot records read as they are (stride 20: x y, angle, meta, organism)
  dotVao = gl.createVertexArray()
  gl.bindVertexArray(dotVao)
  gl.bindBuffer(gl.ARRAY_BUFFER, quad)
  const corner = gl.getAttribLocation(programs.dot, 'aCorner')
  gl.enableVertexAttribArray(corner)
  gl.vertexAttribPointer(corner, 2, gl.FLOAT, false, 0, 0)
  gl.bindBuffer(gl.ARRAY_BUFFER, dotBuffer)
  const position = gl.getAttribLocation(programs.dot, 'aPos')
  gl.enableVertexAttribArray(position)
  gl.vertexAttribPointer(position, 2, gl.FLOAT, false, 20, 0)
  gl.vertexAttribDivisor(position, 1)
  const angle = gl.getAttribLocation(programs.dot, 'aAngle')
  gl.enableVertexAttribArray(angle)
  gl.vertexAttribPointer(angle, 1, gl.FLOAT, false, 20, 8)
  gl.vertexAttribDivisor(angle, 1)
  const meta = gl.getAttribLocation(programs.dot, 'aMeta')
  gl.enableVertexAttribArray(meta)
  gl.vertexAttribIPointer(meta, 1, gl.UNSIGNED_INT, 20, 12)
  gl.vertexAttribDivisor(meta, 1)
  const organism = gl.getAttribLocation(programs.dot, 'aOrganism')
  gl.enableVertexAttribArray(organism)
  gl.vertexAttribIPointer(organism, 1, gl.UNSIGNED_INT, 20, 16)
  gl.vertexAttribDivisor(organism, 1)

  // bonds: lines between two dots of the same buffer
  bondVao = gl.createVertexArray()
  gl.bindVertexArray(bondVao)
  gl.bindBuffer(gl.ARRAY_BUFFER, dotBuffer)
  const bondPosition = gl.getAttribLocation(programs.bond, 'aPos')
  gl.enableVertexAttribArray(bondPosition)
  gl.vertexAttribPointer(bondPosition, 2, gl.FLOAT, false, 20, 0)
  gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, bondIndexBuffer)

  photonVao = gl.createVertexArray()
  gl.bindVertexArray(photonVao)
  gl.bindBuffer(gl.ARRAY_BUFFER, photonBuffer)
  const photonPosition = gl.getAttribLocation(programs.photon, 'aPos')
  gl.enableVertexAttribArray(photonPosition)
  gl.vertexAttribPointer(photonPosition, 2, gl.FLOAT, false, 0, 0)

  glowVao = gl.createVertexArray()
  gl.bindVertexArray(glowVao)
  gl.bindBuffer(gl.ARRAY_BUFFER, quad)
  const glowCorner = gl.getAttribLocation(programs.glow, 'aCorner')
  gl.enableVertexAttribArray(glowCorner)
  gl.vertexAttribPointer(glowCorner, 2, gl.FLOAT, false, 0, 0)
  gl.bindBuffer(gl.ARRAY_BUFFER, sourceBuffer)
  const glowPosition = gl.getAttribLocation(programs.glow, 'aPos')
  gl.enableVertexAttribArray(glowPosition)
  gl.vertexAttribPointer(glowPosition, 2, gl.FLOAT, false, 0, 0)
  gl.vertexAttribDivisor(glowPosition, 1)

  floorVao = gl.createVertexArray()
  gl.bindVertexArray(floorVao)
  gl.bindBuffer(gl.ARRAY_BUFFER, unitQuad)
  const floorCorner = gl.getAttribLocation(programs.floor, 'aCorner')
  gl.enableVertexAttribArray(floorCorner)
  gl.vertexAttribPointer(floorCorner, 2, gl.FLOAT, false, 0, 0)
  gl.bindVertexArray(null)

  uploadedFrame = null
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

function upload(frame: EvolutionFrame) {
  if (!gl) return
  writeBuffer(gl.ARRAY_BUFFER, dotBuffer, frame.dotWords)
  writeBuffer(gl.ELEMENT_ARRAY_BUFFER, bondIndexBuffer, frame.bonds)
  writeBuffer(gl.ARRAY_BUFFER, photonBuffer, frame.photons)
  writeBuffer(gl.ARRAY_BUFFER, sourceBuffer, frame.sources)
  uploadedFrame = frame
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

defineExpose({ fit, toWorld, organismAt, canvas })

function draw(now: number) {
  raf = requestAnimationFrame(draw)
  if (!gl || !programs || viewW === 0) return

  gl.viewport(0, 0, canvas.value!.width, canvas.value!.height)
  gl.disable(gl.BLEND)
  gl.clearColor(clearColor[0], clearColor[1], clearColor[2], 1)
  gl.clear(gl.COLOR_BUFFER_BIT)
  cameraUniforms(camera, viewW, viewH, cam)

  gl.useProgram(programs.floor)
  gl.uniform4fv(uniforms.floorCam!, cam)
  gl.uniform2f(uniforms.floorWorld!, props.worldWidth, props.worldHeight)
  gl.uniform3f(uniforms.floorColor!, floorColor[0], floorColor[1], floorColor[2])
  gl.bindVertexArray(floorVao)
  gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4)

  const frame = props.frames.latest
  if (frame) {
    if (frame !== uploadedFrame) upload(frame)
    gl.enable(gl.BLEND)
    gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA)

    if (frame.header.sourceCount > 0) {
      gl.useProgram(programs.glow)
      gl.uniform4fv(uniforms.glowCam!, cam)
      gl.uniform2f(uniforms.glowPx!, 2 / (viewW * dpr), 2 / (viewH * dpr))
      gl.uniform1f(uniforms.glowRadius!, Math.max(10, 16 * camera.zoom) * dpr)
      gl.uniform3f(uniforms.glowColor!, 1, 0.72, 0.2)
      gl.bindVertexArray(glowVao)
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, frame.header.sourceCount)
    }

    if (frame.header.bondCount > 0) {
      gl.useProgram(programs.bond)
      gl.uniform4fv(uniforms.bondCam!, cam)
      gl.uniform4f(uniforms.bondColor!, bondColor[0], bondColor[1], bondColor[2], 0.85)
      gl.bindVertexArray(bondVao)
      gl.drawElements(gl.LINES, frame.header.bondCount * 2, gl.UNSIGNED_INT, 0)
    }

    if (frame.header.dotCount > 0) {
      gl.useProgram(programs.dot)
      gl.uniform4fv(uniforms.dotCam!, cam)
      gl.uniform2f(uniforms.dotPx!, 2 / (viewW * dpr), 2 / (viewH * dpr))
      gl.uniform1f(uniforms.dotZoom!, camera.zoom * dpr)
      gl.uniform1fv(uniforms.dotRadii!, typeRadii)
      gl.uniform1ui(uniforms.dotSelected!, props.selectedOrganismId ?? NO_ORGANISM)
      gl.uniform3fv(uniforms.dotColors!, typeColors)
      gl.uniform3f(uniforms.dotHighlight!, highlightColor[0], highlightColor[1], highlightColor[2])
      gl.bindVertexArray(dotVao)
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, frame.header.dotCount)
    }

    if (frame.header.photonCount > 0) {
      gl.useProgram(programs.photon)
      gl.uniform4fv(uniforms.photonCam!, cam)
      gl.uniform1f(uniforms.photonSize!, Math.max(1.5, camera.zoom * 0.9) * dpr)
      gl.uniform4f(uniforms.photonColor!, 0.96, 0.66, 0.12, 0.85)
      gl.bindVertexArray(photonVao)
      gl.drawArrays(gl.POINTS, 0, frame.header.photonCount)
    }
  }
  gl.bindVertexArray(null)
  drawGrid(frame)

  if (now - readoutAt > 250) {
    readoutAt = now
    drawnDots.value = frame?.header.dotCount ?? 0
    zoomReadout.value = camera.zoom
    zoom.value = camera.zoom
  }
}

// --- input ---
function onPointerDown(event: PointerEvent) {
  if (event.button !== 0) return // a right-click opens the menu; it must not start a drag
  dragging = true
  dragMoved = 0
  lastX = event.clientX
  lastY = event.clientY
  canvas.value?.setPointerCapture(event.pointerId)
}
function onPointerMove(event: PointerEvent) {
  const box = canvas.value!.getBoundingClientRect()
  hover.value = { x: event.clientX - box.left, y: event.clientY - box.top }
  if (!dragging) return
  dragMoved += Math.abs(event.clientX - lastX) + Math.abs(event.clientY - lastY)
  camera = pan(camera, event.clientX - lastX, event.clientY - lastY)
  lastX = event.clientX
  lastY = event.clientY
}
function onPointerUp(event: PointerEvent) {
  const wasClick = dragging && dragMoved < 5 && event.type === 'pointerup'
  dragging = false
  if (canvas.value?.hasPointerCapture(event.pointerId)) canvas.value.releasePointerCapture(event.pointerId)
  if (wasClick) clickAt(event.clientX, event.clientY)
}
function onPointerLeave() {
  hover.value = null
}

function clickAt(clientX: number, clientY: number) {
  const point = toWorld(clientX, clientY)
  if (props.tool === 'select') {
    const frame = props.frames.latest
    emit('pick', frame ? findOrganismAt(frame, point.x, point.y, PICK_RADIUS_PIXELS / camera.zoom) : null)
  } else {
    emit('useTool', point.x, point.y)
  }
}

function onWheel(event: WheelEvent) {
  camera = zoomAt(camera, wheelFactor(event.deltaMode === 1 ? event.deltaY * 16 : event.deltaY), event.offsetX, event.offsetY, viewW, viewH)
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
  else if (key === 'ArrowLeft') camera = pan(camera, 60, 0)
  else if (key === 'ArrowRight') camera = pan(camera, -60, 0)
  else if (key === 'ArrowUp') camera = pan(camera, 0, 60)
  else if (key === 'ArrowDown') camera = pan(camera, 0, -60)
  else if (key === '+' || key === '=') camera = zoomAt(camera, 1.25, viewW / 2, viewH / 2, viewW, viewH)
  else if (key === '-') camera = zoomAt(camera, 0.8, viewW / 2, viewH / 2, viewW, viewH)
  else {
    const picked = toolByKey(key)
    if (picked) emit('selectTool', picked.id)
  }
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

const previewDiameter = computed(() => SMITE_RADIUS * 2 * zoom.value)
const cursorClass = computed(() => (props.tool === 'select' ? 'cursor-crosshair' : 'cursor-cell'))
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
      aria-label="Evolution world. Space pauses, Enter uses the chosen tool at the centre, R resets, 0 fits the view, B shows or hides the dot grid, arrows pan, plus and minus zoom, letters pick a tool, drag to pan, scroll to zoom."
      :data-drawn-dots="drawnDots"
      :data-zoom="zoomReadout.toFixed(3)"
      :data-tool="tool"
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
  </div>
</template>
