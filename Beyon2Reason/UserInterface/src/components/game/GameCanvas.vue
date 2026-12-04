<script setup lang="ts">
/**
 * The game view onto the world. Units are drawn with WebGL2 in ONE instanced draw call (the size of a unit comes from its type,
 * dead slots are not drawn, building sites are faded); everything else (metal spots, selection rings, health bars, the selection
 * box, the placing ghost, order markers) is drawn on a Canvas2D layer above it that never takes pointer events.
 * Input: left-drag box select (Shift adds), click picks, wheel zooms, middle-drag / Space+drag / WASD / arrows pan,
 * right-click asks the parent for the context menu (no direct right-click order: the menu is the way), M then click = move.
 * Escape is handled by the view (it must work while a panel button has the focus, not only the canvas).
 * Presentational: it does not know the stores; it reports what the person did and the parent decides what that means.
 */
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import type { SimFeed } from '@/helpers/simFeed'
import { cameraUniforms, fitCamera, pan, screenToWorld, worldToScreen, wheelFactor, zoomAt, type Camera } from '@/helpers/camera'
import { createInterpBuffer, ensureInterpCapacity, type InterpBuffer } from '@/helpers/interpolation'
import { parseCssColor } from '@/helpers/color'
import { linkProgram } from '@/helpers/webgl'
import { metaFraction, metaIsDead, metaIsHidden, metaIsRadarDot, metaIsSite, metaUnitType, UNIT_WORDS } from '@/helpers/snapshot'
import { fillFogImage, type FogFrame } from '@/helpers/fog'
import { pickOwnSiteAt, pickUnitAt, unitsInBox } from '@/helpers/selection'
import type { GameRulesDto, UnitDefinitionDto } from '@/helpers/gameTypes'
import { useThemeStore } from '@/stores/theme'

const props = defineProps<{
  feed: SimFeed
  definitions: UnitDefinitionDto[]
  rules: GameRulesDto | null
  /** What the viewer's team knows of the map; null draws no fog. */
  fog?: FogFrame | null
  selected: number[]
  placing: UnitDefinitionDto | null
  moveMode: boolean
  team: number
}>()
const emit = defineEmits<{
  select: [indices: number[], additive: boolean]
  place: [x: number, y: number]
  moveTo: [x: number, y: number]
  context: [event: MouseEvent, x: number, y: number, siteIndex: number]
  startMoveMode: []
  togglePause: []
  error: [message: string]
}>()

const MAXIMUM_TYPES = 32
const KEY_PAN_PIXELS_PER_SECOND = 700
const CLICK_PIXELS = 4
const MARKER_MILLISECONDS = 1200
const DAMAGE_BARS_MINIMUM_ZOOM = 0.2

const canvas = ref<HTMLCanvasElement | null>(null)
const overlay = ref<HTMLCanvasElement | null>(null)
const themeStore = useThemeStore()
const readout = ref({ drawn: 0, count: 0, zoom: 1, cx: 0, cy: 0, selectedX: -1, selectedY: -1, hidden: 0, radarDots: 0 })

const UNIT_VERT = `#version 300 es
in vec2 aCorner;
in vec2 aPos;
in uint aMeta;
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uZoomPx;
uniform float uRadius[${MAXIMUM_TYPES}];
uniform vec3 uColors[4];
out vec4 vColor;
out vec2 vCorner;
void main() {
  if ((aMeta & 0x80020000u) != 0u) {  // a dead slot (bit 31) or an enemy in the fog (bit 17): moved outside the screen, nothing is drawn
    gl_Position = vec4(2.0, 2.0, 2.0, 1.0);
    vColor = vec4(0.0);
    vCorner = vec2(0.0);
    return;
  }
  uint type = min((aMeta >> 8) & 0xFFu, ${MAXIMUM_TYPES - 1}u);
  bool isRadarDot = (aMeta & 0x10000u) != 0u;       // an enemy only radar detects: a small anonymous dot
  float radiusPx = isRadarDot ? 4.0 : max(uRadius[type] * uZoomPx, 3.0);
  vec2 clip = (aPos - uCam.xy) * uCam.zw + aCorner * radiusPx * uPxToClip;
  gl_Position = vec4(clip, 0.0, 1.0);
  float alpha = isRadarDot ? 0.7 : ((aMeta & 0x40000000u) != 0u ? 0.4 : 1.0);  // a radar dot and a site are drawn faded
  vColor = vec4(uColors[aMeta & 3u], alpha);
  vCorner = aCorner;
}`
const UNIT_FRAG = `#version 300 es
precision mediump float;
in vec4 vColor;
in vec2 vCorner;
out vec4 outColor;
void main() {
  if (dot(vCorner, vCorner) > 1.0) discard;
  outColor = vColor;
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
let unitProgram: WebGLProgram | null = null
let floorProgram: WebGLProgram | null = null
let unitVao: WebGLVertexArrayObject | null = null
let floorVao: WebGLVertexArrayObject | null = null
let instanceBuffer: WebGLBuffer | null = null
let instanceCapacity = 0
let interp: InterpBuffer = createInterpBuffer(256)
let drawnCount = 0
let camera: Camera = { cx: 2048, cy: 2048, zoom: 0.2 }
let viewW = 0
let viewH = 0
let dpr = 1
let fitted = false
let raf = 0
let lastFrameAt = 0
let readoutAt = 0
let resizeObserver: ResizeObserver | null = null
let uniforms: Record<string, WebGLUniformLocation | null> = {}
const cam = new Float32Array(4)
const colors = new Float32Array(12)
const radii = new Float32Array(MAXIMUM_TYPES)
const floorColor = new Float32Array(3)
const clearColor = new Float32Array(3)
const css = { accent: '#315efb', success: '#18794e', warning: '#956000', danger: '#b42318', text: '#20242b', surface: '#ffffff' }

let fogCanvas: HTMLCanvasElement | null = null
let selectedSet = new Set<number>()
let radiusOfType: number[] = []
let panning = false
let spaceHeld = false
let leftDown: { x: number; y: number; shift: boolean } | null = null
let boxEnd: { x: number; y: number } | null = null
let lastX = 0
let lastY = 0
let pointer: { x: number; y: number } | null = null
const heldKeys = new Set<string>()
const orderMarkers: { x: number; y: number; at: number }[] = []

function readColors() {
  const style = getComputedStyle(document.documentElement)
  const token = (name: string, fallback: [number, number, number]) => parseCssColor(style.getPropertyValue(name), fallback)
  const teams = [token('--accent', [0.2, 0.4, 1]), token('--danger', [0.7, 0.1, 0.1]), token('--warning', [0.8, 0.5, 0]), token('--success', [0.1, 0.6, 0.3])]
  teams.forEach((color, index) => colors.set(color, index * 3))
  floorColor.set(token('--surface', [1, 1, 1]))
  clearColor.set(token('--surface-muted', [0.95, 0.95, 0.95]))
  for (const name of Object.keys(css) as (keyof typeof css)[]) css[name] = style.getPropertyValue(`--${name}`).trim() || css[name]
}

function refreshRadii() {
  radii.fill(0)
  radiusOfType = props.definitions.map((definition) => definition.radius)
  radiusOfType.forEach((radius, index) => {
    if (index < MAXIMUM_TYPES) radii[index] = radius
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
    unitProgram = linkProgram(gl, UNIT_VERT, UNIT_FRAG)
    floorProgram = linkProgram(gl, FLOOR_VERT, FLOOR_FRAG)
  } catch (caught) {
    emit('error', `Renderer setup failed: ${caught instanceof Error ? caught.message : String(caught)}`)
    gl = null
    return
  }
  uniforms = {
    uCam: gl.getUniformLocation(unitProgram, 'uCam'),
    uPxToClip: gl.getUniformLocation(unitProgram, 'uPxToClip'),
    uZoomPx: gl.getUniformLocation(unitProgram, 'uZoomPx'),
    uRadius: gl.getUniformLocation(unitProgram, 'uRadius'),
    uColors: gl.getUniformLocation(unitProgram, 'uColors'),
    fCam: gl.getUniformLocation(floorProgram, 'uCam'),
    fWorld: gl.getUniformLocation(floorProgram, 'uWorld'),
    fColor: gl.getUniformLocation(floorProgram, 'uFloor'),
  }

  const corners = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, corners)
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW)
  unitVao = gl.createVertexArray()
  gl.bindVertexArray(unitVao)
  const aCorner = gl.getAttribLocation(unitProgram, 'aCorner')
  gl.enableVertexAttribArray(aCorner)
  gl.vertexAttribPointer(aCorner, 2, gl.FLOAT, false, 0, 0)
  instanceBuffer = gl.createBuffer()
  instanceCapacity = 0
  gl.bindBuffer(gl.ARRAY_BUFFER, instanceBuffer)
  const aPos = gl.getAttribLocation(unitProgram, 'aPos')
  gl.enableVertexAttribArray(aPos)
  gl.vertexAttribPointer(aPos, 2, gl.FLOAT, false, 12, 0)
  gl.vertexAttribDivisor(aPos, 1)
  const aMeta = gl.getAttribLocation(unitProgram, 'aMeta')
  gl.enableVertexAttribArray(aMeta)
  gl.vertexAttribIPointer(aMeta, 1, gl.UNSIGNED_INT, 12, 8)
  gl.vertexAttribDivisor(aMeta, 1)

  floorVao = gl.createVertexArray()
  gl.bindVertexArray(floorVao)
  const floorCorners = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, floorCorners)
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0, 0, 1, 0, 0, 1, 1, 1]), gl.STATIC_DRAW)
  const floorCorner = gl.getAttribLocation(floorProgram, 'aCorner')
  gl.enableVertexAttribArray(floorCorner)
  gl.vertexAttribPointer(floorCorner, 2, gl.FLOAT, false, 0, 0)
  gl.bindVertexArray(null)

  gl.enable(gl.BLEND)
  gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA)
  readColors()
  refreshRadii()
}

const mapWidth = () => props.rules?.mapWidth ?? 4096
const mapHeight = () => props.rules?.mapHeight ?? 4096

function resize() {
  const element = canvas.value
  const overlayElement = overlay.value
  if (!element || !overlayElement) return
  dpr = window.devicePixelRatio || 1
  viewW = element.clientWidth
  viewH = element.clientHeight
  if (viewW === 0 || viewH === 0) return
  element.width = overlayElement.width = Math.round(viewW * dpr)
  element.height = overlayElement.height = Math.round(viewH * dpr)
  if (!fitted) fit()
}

function fit() {
  if (viewW === 0 || viewH === 0) return
  camera = fitCamera(mapWidth(), mapHeight(), viewW, viewH)
  fitted = true
}

const centerOn = (x: number, y: number) => (camera = { ...camera, cx: x, cy: y })
const getView = () => ({ camera, viewWidth: viewW, viewHeight: viewH })
/** A ring that fades out where a move order was given. */
const addOrderMarker = (x: number, y: number) => orderMarkers.push({ x, y, at: performance.now() })
/** The current frame's units (positions blended between the last two snapshots), for picking by the parent. */
const getFrame = () => ({ buffer: interp, count: drawnCount })
defineExpose({ fit, centerOn, getView, addOrderMarker, getFrame })

// ---------------------------------------------------------------------------------------------------- drawing

function drawUnits(now: number) {
  const feed = props.feed
  interp = ensureInterpCapacity(interp, feed.count)
  drawnCount = feed.frame(now, interp)

  gl!.viewport(0, 0, canvas.value!.width, canvas.value!.height)
  gl!.clearColor(clearColor[0]!, clearColor[1]!, clearColor[2]!, 1)
  gl!.clear(gl!.COLOR_BUFFER_BIT)
  cameraUniforms(camera, viewW, viewH, cam)

  gl!.useProgram(floorProgram)
  gl!.uniform4fv(uniforms.fCam!, cam)
  gl!.uniform2f(uniforms.fWorld!, mapWidth(), mapHeight())
  gl!.uniform3fv(uniforms.fColor!, floorColor)
  gl!.bindVertexArray(floorVao)
  gl!.drawArrays(gl!.TRIANGLE_STRIP, 0, 4)

  if (drawnCount > 0) {
    gl!.bindVertexArray(unitVao)
    gl!.bindBuffer(gl!.ARRAY_BUFFER, instanceBuffer)
    if (interp.capacity > instanceCapacity) {
      gl!.bufferData(gl!.ARRAY_BUFFER, interp.capacity * 12, gl!.DYNAMIC_DRAW)
      instanceCapacity = interp.capacity
    }
    gl!.bufferSubData(gl!.ARRAY_BUFFER, 0, interp.f32, 0, drawnCount * 3)
    gl!.useProgram(unitProgram)
    gl!.uniform4fv(uniforms.uCam!, cam)
    gl!.uniform2f(uniforms.uPxToClip!, 2 / (viewW * dpr), 2 / (viewH * dpr))
    gl!.uniform1f(uniforms.uZoomPx!, camera.zoom * dpr)
    gl!.uniform1fv(uniforms.uRadius!, radii)
    gl!.uniform3fv(uniforms.uColors!, colors)
    gl!.drawArraysInstanced(gl!.TRIANGLE_STRIP, 0, 4, drawnCount)
  }
  gl!.bindVertexArray(null)
}

function radiusPixels(typeIndex: number): number {
  return Math.max((radiusOfType[typeIndex] ?? 0) * camera.zoom, 3)
}

function drawOverlay(now: number) {
  const context = overlay.value?.getContext('2d')
  if (!context) return
  context.setTransform(dpr, 0, 0, dpr, 0, 0)
  context.clearRect(0, 0, viewW, viewH)

  drawFog(context)
  drawMetalSpots(context)
  drawBarsAndRings(context)
  drawOrderMarkers(context, now)
  drawPlacingGhost(context)
  drawSelectionBox(context)
}

/** The fog is a small image (one pixel per 32-unit cell) scaled over the map, so its edges are soft. It is repainted when a new frame arrives. */
function paintFogImage(frame: FogFrame | null | undefined) {
  if (!frame) {
    fogCanvas = null
    return
  }
  fogCanvas ??= document.createElement('canvas')
  fogCanvas.width = frame.columns
  fogCanvas.height = frame.rows
  const context = fogCanvas.getContext('2d')!
  const image = context.createImageData(frame.columns, frame.rows)
  fillFogImage(frame.cells, image.data)
  context.putImageData(image, 0, 0)
}

function drawFog(context: CanvasRenderingContext2D) {
  if (!fogCanvas) return
  const topLeft = worldToScreen(camera, 0, 0, viewW, viewH)
  const bottomRight = worldToScreen(camera, mapWidth(), mapHeight(), viewW, viewH)
  context.imageSmoothingEnabled = true
  context.imageSmoothingQuality = 'high'
  context.drawImage(fogCanvas, topLeft.x, topLeft.y, bottomRight.x - topLeft.x, bottomRight.y - topLeft.y)
}

function drawMetalSpots(context: CanvasRenderingContext2D) {
  const spots = props.rules?.metalSpots ?? []
  context.lineWidth = 1.5
  context.strokeStyle = css.warning
  context.globalAlpha = 0.8
  for (const spot of spots) {
    const screen = worldToScreen(camera, spot.positionX, spot.positionY, viewW, viewH)
    if (screen.x < -20 || screen.y < -20 || screen.x > viewW + 20 || screen.y > viewH + 20) continue
    const size = Math.max(4, 14 * camera.zoom)
    context.beginPath()
    context.moveTo(screen.x, screen.y - size)
    context.lineTo(screen.x + size, screen.y)
    context.lineTo(screen.x, screen.y + size)
    context.lineTo(screen.x - size, screen.y)
    context.closePath()
    context.stroke()
  }
  context.globalAlpha = 1
}

function drawBarsAndRings(context: CanvasRenderingContext2D) {
  const f32 = interp.f32
  const u32 = interp.u32
  // Zoomed far out (tens of thousands of units on screen) a damage bar is a smudge and thousands of them cost frame time: only sites and selected units keep theirs.
  const showDamageBars = camera.zoom >= DAMAGE_BARS_MINIMUM_ZOOM
  for (let index = 0; index < drawnCount; index++) {
    const meta = u32[index * UNIT_WORDS + 2]!
    if (metaIsDead(meta) || metaIsHidden(meta) || metaIsRadarDot(meta)) continue
    const selectedNow = selectedSet.has(index)
    const isSite = metaIsSite(meta)
    const fraction = metaFraction(meta)
    if (!selectedNow && !isSite && (fraction >= 1 || !showDamageBars)) continue

    const screen = worldToScreen(camera, f32[index * UNIT_WORDS]!, f32[index * UNIT_WORDS + 1]!, viewW, viewH)
    if (screen.x < -30 || screen.y < -30 || screen.x > viewW + 30 || screen.y > viewH + 30) continue
    const radius = radiusPixels(metaUnitType(meta))

    if (selectedNow) {
      context.lineWidth = 2
      context.strokeStyle = css.accent
      context.beginPath()
      context.arc(screen.x, screen.y, radius + 3, 0, Math.PI * 2)
      context.stroke()
    }
    if (isSite || fraction < 1) {
      const width = Math.max(14, radius * 2)
      const left = screen.x - width / 2
      const top = screen.y - radius - 8
      context.fillStyle = css.text
      context.globalAlpha = 0.35
      context.fillRect(left, top, width, 4)
      context.globalAlpha = 1
      context.fillStyle = isSite ? css.warning : fraction > 0.5 ? css.success : fraction > 0.25 ? css.warning : css.danger
      context.fillRect(left, top, width * fraction, 4)
    }
  }
}

function drawOrderMarkers(context: CanvasRenderingContext2D, now: number) {
  for (let position = orderMarkers.length - 1; position >= 0; position--) {
    const marker = orderMarkers[position]!
    const age = (now - marker.at) / MARKER_MILLISECONDS
    if (age >= 1) {
      orderMarkers.splice(position, 1)
      continue
    }
    const screen = worldToScreen(camera, marker.x, marker.y, viewW, viewH)
    context.globalAlpha = 1 - age
    context.lineWidth = 2
    context.strokeStyle = css.success
    context.beginPath()
    context.arc(screen.x, screen.y, 6 + age * 16, 0, Math.PI * 2)
    context.stroke()
  }
  context.globalAlpha = 1
}

function drawPlacingGhost(context: CanvasRenderingContext2D) {
  if (!props.placing || !pointer) return
  const radius = Math.max(props.placing.radius * camera.zoom, 6)
  context.setLineDash([5, 4])
  context.lineWidth = 2
  context.strokeStyle = css.accent
  context.fillStyle = css.accent
  context.globalAlpha = 0.18
  context.beginPath()
  context.arc(pointer.x, pointer.y, radius, 0, Math.PI * 2)
  context.fill()
  context.globalAlpha = 1
  context.stroke()
  context.setLineDash([])
}

function drawSelectionBox(context: CanvasRenderingContext2D) {
  if (!leftDown || !boxEnd) return
  context.lineWidth = 1
  context.strokeStyle = css.accent
  context.fillStyle = css.accent
  context.globalAlpha = 0.12
  context.fillRect(leftDown.x, leftDown.y, boxEnd.x - leftDown.x, boxEnd.y - leftDown.y)
  context.globalAlpha = 1
  context.strokeRect(leftDown.x, leftDown.y, boxEnd.x - leftDown.x, boxEnd.y - leftDown.y)
}

function applyHeldKeys(seconds: number) {
  if (heldKeys.size === 0) return
  const horizontal = (heldKeys.has('d') || heldKeys.has('arrowright') ? 1 : 0) - (heldKeys.has('a') || heldKeys.has('arrowleft') ? 1 : 0)
  const vertical = (heldKeys.has('s') || heldKeys.has('arrowdown') ? 1 : 0) - (heldKeys.has('w') || heldKeys.has('arrowup') ? 1 : 0)
  if (horizontal === 0 && vertical === 0) return
  // pan() moves the world with the pointer, so panning "right" means dragging the world to the left
  camera = pan(camera, -horizontal * KEY_PAN_PIXELS_PER_SECOND * seconds, -vertical * KEY_PAN_PIXELS_PER_SECOND * seconds)
}

function updateReadout(now: number) {
  if (now - readoutAt < 250) return
  readoutAt = now
  const first = props.selected[0]
  const hasFirst = first !== undefined && first < drawnCount
  let hidden = 0
  let radarDots = 0
  for (let index = 0; index < drawnCount; index++) {
    const meta = interp.u32[index * UNIT_WORDS + 2]!
    if (metaIsHidden(meta)) hidden++
    else if (metaIsRadarDot(meta)) radarDots++
  }
  readout.value = {
    drawn: drawnCount,
    count: props.feed.count,
    zoom: camera.zoom,
    cx: camera.cx,
    cy: camera.cy,
    selectedX: hasFirst ? interp.f32[first * UNIT_WORDS]! : -1,
    selectedY: hasFirst ? interp.f32[first * UNIT_WORDS + 1]! : -1,
    hidden,
    radarDots,
  }
}

function frame(now: number) {
  raf = requestAnimationFrame(frame)
  if (!gl || !unitProgram || viewW === 0) return
  const seconds = lastFrameAt === 0 ? 0 : Math.min(0.1, (now - lastFrameAt) / 1000)
  lastFrameAt = now
  applyHeldKeys(seconds)
  drawUnits(now)
  drawOverlay(now)
  props.feed.stats.recordFrame(now)
  updateReadout(now)
}

// ---------------------------------------------------------------------------------------------------- input

const toWorld = (screenX: number, screenY: number) => screenToWorld(camera, screenX, screenY, viewW, viewH)
const minimumPickRadius = () => 7 / camera.zoom

function onPointerDown(event: PointerEvent) {
  canvas.value?.focus()
  lastX = event.clientX
  lastY = event.clientY
  if (event.button === 1 || (event.button === 0 && spaceHeld)) {
    panning = true
    canvas.value?.setPointerCapture(event.pointerId)
    event.preventDefault()
    return
  }
  if (event.button !== 0) return // a right-click is for the context menu
  leftDown = { x: event.offsetX, y: event.offsetY, shift: event.shiftKey }
  boxEnd = null
  canvas.value?.setPointerCapture(event.pointerId)
}

function onPointerMove(event: PointerEvent) {
  pointer = { x: event.offsetX, y: event.offsetY }
  if (panning) {
    camera = pan(camera, event.clientX - lastX, event.clientY - lastY)
    lastX = event.clientX
    lastY = event.clientY
    return
  }
  if (leftDown && !props.placing && !props.moveMode) {
    const moved = Math.hypot(event.offsetX - leftDown.x, event.offsetY - leftDown.y) > CLICK_PIXELS
    boxEnd = moved ? { x: event.offsetX, y: event.offsetY } : null
  }
}

function onPointerUp(event: PointerEvent) {
  if (canvas.value?.hasPointerCapture(event.pointerId)) canvas.value.releasePointerCapture(event.pointerId)
  if (panning) {
    panning = false
    return
  }
  const down = leftDown
  const box = boxEnd
  leftDown = null
  boxEnd = null
  if (!down || event.button !== 0) return

  const world = toWorld(event.offsetX, event.offsetY)
  if (props.placing) return emit('place', world.x, world.y)
  if (props.moveMode) return emit('moveTo', world.x, world.y)

  if (box) {
    const first = toWorld(down.x, down.y)
    emit('select', unitsInBox(interp, drawnCount, first.x, first.y, world.x, world.y, props.team), down.shift)
    return
  }
  const picked = pickUnitAt(interp, drawnCount, world.x, world.y, props.team, radiusOfType, minimumPickRadius())
  emit('select', picked >= 0 ? [picked] : [], down.shift)
}

function onPointerLeave() {
  pointer = null
}

function onWheel(event: WheelEvent) {
  camera = zoomAt(camera, wheelFactor(event.deltaMode === 1 ? event.deltaY * 16 : event.deltaY), event.offsetX, event.offsetY, viewW, viewH)
}

function onContextMenu(event: MouseEvent) {
  // The keyboard (ContextMenu key, Shift+F10) sends no pointer position: use the middle of the view then.
  const fromKeyboard = event.clientX === 0 && event.clientY === 0
  const world = fromKeyboard ? { x: camera.cx, y: camera.cy } : toWorld(event.offsetX, event.offsetY)
  const siteIndex = pickOwnSiteAt(interp, drawnCount, world.x, world.y, props.team, radiusOfType, minimumPickRadius())
  emit('context', event, world.x, world.y, siteIndex)
}

function onKeydown(event: KeyboardEvent) {
  if (event.ctrlKey || event.metaKey || event.altKey) return
  const key = event.key.toLowerCase()
  if (key === ' ') {
    spaceHeld = true
    event.preventDefault()
  } else if (['w', 'a', 's', 'd', 'arrowup', 'arrowdown', 'arrowleft', 'arrowright'].includes(key)) {
    heldKeys.add(key)
    event.preventDefault()
  } else if (key === 'm') emit('startMoveMode')
  else if (key === 'f') fit()
  else if (key === 'p') emit('togglePause')
}

function onKeyup(event: KeyboardEvent) {
  const key = event.key.toLowerCase()
  if (key === ' ') spaceHeld = false
  heldKeys.delete(key)
}

function onBlur() {
  spaceHeld = false
  heldKeys.clear()
}

function onContextLost(event: Event) {
  event.preventDefault()
  cancelAnimationFrame(raf)
  gl = null
  emit('error', 'The graphics context was lost. Waiting for it to come back…')
}

function onContextRestored() {
  initGl()
  if (gl) raf = requestAnimationFrame(frame)
}

onMounted(() => {
  const element = canvas.value!
  element.addEventListener('webglcontextlost', onContextLost)
  element.addEventListener('webglcontextrestored', onContextRestored)
  initGl()
  resizeObserver = new ResizeObserver(resize)
  resizeObserver.observe(element)
  resize()
  if (gl) raf = requestAnimationFrame(frame)
})

onBeforeUnmount(() => {
  cancelAnimationFrame(raf)
  resizeObserver?.disconnect()
  const element = canvas.value
  element?.removeEventListener('webglcontextlost', onContextLost)
  element?.removeEventListener('webglcontextrestored', onContextRestored)
  gl?.getExtension('WEBGL_lose_context')?.loseContext()
  gl = null
})

watch(() => props.selected, (indices) => (selectedSet = new Set(indices)), { immediate: true })
watch(() => props.definitions, refreshRadii)
watch(() => props.fog, paintFogImage, { immediate: true })
watch(() => props.rules, () => {
  fitted = false
  resize()
})
watch(() => themeStore.theme, () => readColors(), { flush: 'post' })
</script>

<template>
  <div class="relative h-full w-full">
    <canvas
      ref="canvas"
      class="block h-full w-full touch-none rounded-card bg-surface-muted outline-none focus-visible:ring-2 focus-visible:ring-accent"
      :class="placing || moveMode ? 'cursor-crosshair' : 'cursor-default'"
      data-testid="game-canvas"
      tabindex="0"
      role="application"
      aria-label="Game view. Drag to select units, M then click to move, W A S D or arrow keys pan, scroll zooms, F fits the map, Escape cancels, right-click opens the menu."
      :data-drawn-units="readout.drawn"
      :data-unit-count="readout.count"
      :data-camera-cx="readout.cx.toFixed(1)"
      :data-camera-cy="readout.cy.toFixed(1)"
      :data-camera-zoom="readout.zoom.toFixed(5)"
      :data-selected-count="selected.length"
      :data-selected-x="readout.selectedX.toFixed(1)"
      :data-selected-y="readout.selectedY.toFixed(1)"
      :data-hidden-units="readout.hidden"
      :data-radar-dots="readout.radarDots"
      :data-fog="fog ? 'on' : 'off'"
      :data-placing="placing?.identifier ?? ''"
      :data-move-mode="moveMode"
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="onPointerUp"
      @pointercancel="onPointerUp"
      @pointerleave="onPointerLeave"
      @wheel.prevent="onWheel"
      @contextmenu="onContextMenu"
      @keydown="onKeydown"
      @keyup="onKeyup"
      @blur="onBlur"
    />
    <!-- Drawn above the canvas but decorative: it never takes pointer events. -->
    <canvas ref="overlay" class="pointer-events-none absolute inset-0 h-full w-full rounded-card" aria-hidden="true" />
  </div>
</template>
