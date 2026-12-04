<script setup lang="ts">
/**
 * The game view onto the world. The ground (a painted texture, with the metal spots on it) and the units are drawn with WebGL2: all
 * units in ONE instanced draw call. Every unit type has a painted sprite (see spritePainters.ts) that is tinted with the team colour
 * through a mask; the shader turns it to face the way it walks and plays its animation (treads, legs, blades, lamps), and a building site
 * builds up from the bottom. Everything else (the fog, shots, explosions and build beams, selection rings, health bars, the selection
 * box, the placing ghost, order markers, the formation being drawn) is drawn on a Canvas2D layer above it that never takes pointer events.
 * Input: left-drag box select (Shift adds), click picks, wheel zooms, middle-drag / Space+drag / WASD / arrows pan,
 * right-click asks the parent for the context menu, M then click = move. With units selected, DRAGGING with the right button (or with
 * the left button in move mode) draws a formation: a line or curve spreads the units along it, a closed loop fills its inside; on release
 * the units walk there and arrange themselves.
 * Escape is handled by the view (it must work while a panel button has the focus, not only the canvas).
 * Presentational: it does not know the stores; it reports what the person did and the parent decides what that means.
 */
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import type { SimFeed } from '@/helpers/simFeed'
import { cameraUniforms, fitCamera, pan, screenToWorld, worldToScreen, wheelFactor, zoomAt, type Camera } from '@/helpers/camera'
import { createInterpBuffer, ensureInterpCapacity, type InterpBuffer } from '@/helpers/interpolation'
import { EffectsEngine } from '@/helpers/effectsEngine'
import { buildSpriteSheet, SPRITE_QUAD_SCALE, type SpriteSheet } from '@/helpers/spriteSheet'
import { MAXIMUM_SPRITE_TYPES } from '@/helpers/spriteSpecs'
import { paintMacroTexture, paintOreSprite, paintTerrainTile, TERRAIN_TILE_WORLD_UNITS } from '@/helpers/terrain'
import { circleStroke, FORMATION_SPACING, formationFromStroke, lineStroke, simplifyStroke, type Point } from '@/helpers/formation'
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
  /** Where the effects (shots, explosions, build beams) come from; without it nothing of that is drawn. */
  effects?: EffectsEngine | null
  /** The game is running at this many ticks a second (for the projectiles' blending). */
  tickRateHz?: number
}>()
const emit = defineEmits<{
  select: [indices: number[], additive: boolean]
  place: [x: number, y: number]
  moveTo: [x: number, y: number]
  /** A formation was drawn: one place for each selected unit that can move. */
  formation: [places: Point[]]
  context: [event: MouseEvent, x: number, y: number, siteIndex: number]
  startMoveMode: []
  togglePause: []
  error: [message: string]
}>()

const MAXIMUM_TYPES = MAXIMUM_SPRITE_TYPES
const KEY_PAN_PIXELS_PER_SECOND = 700
const CLICK_PIXELS = 4
const MARKER_MILLISECONDS = 1200
const DAMAGE_BARS_MINIMUM_ZOOM = 0.2

const canvas = ref<HTMLCanvasElement | null>(null)
const overlay = ref<HTMLCanvasElement | null>(null)
const themeStore = useThemeStore()
const readout = ref({ drawn: 0, count: 0, zoom: 1, cx: 0, cy: 0, selectedX: -1, selectedY: -1, hidden: 0, radarDots: 0, projectiles: 0, particles: 0 })

const UNIT_VERT = `#version 300 es
in vec2 aCorner;
in vec2 aPos;
in uint aMeta;
in vec2 aMotion;   // the heading it faces and how far it moved in the last tick
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uZoomPx;
uniform float uTime;
uniform float uRadius[${MAXIMUM_TYPES}];
uniform vec4 uSpec[${MAXIMUM_TYPES}];   // frames, frames per second, spin rate, flags (1 faces its heading, 2 animates only while moving, 4 spins)
uniform vec3 uColors[4];
out vec2 vUv;
out vec3 vTeam;
out float vLayer;
out float vAlpha;
out float vProgress;
out float vKind;   // 0 a unit, 1 a building site, 2 a radar dot
void main() {
  if ((aMeta & 0x80020000u) != 0u) {  // a dead slot (bit 31) or an enemy in the fog (bit 17): moved outside the screen, nothing is drawn
    gl_Position = vec4(2.0, 2.0, 2.0, 1.0);
    vUv = vec2(0.0); vTeam = vec3(0.0); vLayer = 0.0; vAlpha = 0.0; vProgress = 0.0; vKind = 0.0;
    return;
  }
  uint type = min((aMeta >> 8) & 0xFFu, ${MAXIMUM_TYPES - 1}u);
  bool isRadarDot = (aMeta & 0x10000u) != 0u;       // an enemy only radar detects: a small anonymous dot
  bool isSite = (aMeta & 0x40000000u) != 0u;
  vec4 spec = uSpec[type];
  bool facesHeading = mod(spec.w, 2.0) >= 1.0;
  bool onlyWhileMoving = mod(floor(spec.w / 2.0), 2.0) >= 1.0;
  bool spins = spec.w >= 4.0;
  float moving = aMotion.y > 0.0 ? 1.0 : 0.0;

  float angle = 0.0;
  if (facesHeading && !isSite) angle = aMotion.x;
  if (spins && !isSite) angle += uTime * spec.z;
  float frame = 0.0;
  if (spec.x > 1.5 && !isSite && (!onlyWhileMoving || moving > 0.5)) {
    float phase = float(gl_InstanceID % 7) * 0.37;
    frame = mod(floor(uTime * spec.y + phase), spec.x);
  }

  float radiusPx = isRadarDot ? 4.0 : max(uRadius[type] * uZoomPx, 3.0);
  float halfSize = isRadarDot ? radiusPx : radiusPx * ${SPRITE_QUAD_SCALE.toFixed(4)};
  float c = cos(angle);
  float s = sin(angle);
  vec2 rotated = vec2(aCorner.x * c + aCorner.y * s, -aCorner.x * s + aCorner.y * c);  // world y points down: a positive heading turns clockwise on screen
  vec2 clip = (aPos - uCam.xy) * uCam.zw + rotated * halfSize * uPxToClip;
  gl_Position = vec4(clip, 0.0, 1.0);
  vUv = vec2(aCorner.x * 0.5 + 0.5, 0.5 - aCorner.y * 0.5);
  vTeam = uColors[aMeta & 3u];
  vLayer = float(type) * 4.0 + frame;
  vAlpha = 1.0;
  vProgress = float((aMeta >> 24) & 0x3Fu) / 63.0;
  vKind = isRadarDot ? 2.0 : (isSite ? 1.0 : 0.0);
}`
const UNIT_FRAG = `#version 300 es
precision mediump float;
precision mediump sampler2DArray;
in vec2 vUv;
in vec3 vTeam;
in float vLayer;
in float vAlpha;
in float vProgress;
in float vKind;
uniform sampler2DArray uBase;
uniform sampler2DArray uMask;
out vec4 outColor;
void main() {
  if (vKind > 1.5) {
    vec2 p = vUv * 2.0 - 1.0;
    if (dot(p, p) > 1.0) discard;
    outColor = vec4(vTeam, 0.75);
    return;
  }
  vec4 base = texture(uBase, vec3(vUv, vLayer));
  if (base.a < 0.02) discard;
  float teamMask = texture(uMask, vec3(vUv, vLayer)).r;
  float light = dot(base.rgb, vec3(0.3333));
  vec3 teamColor = vTeam * (0.42 + 0.95 * light);
  vec3 color = mix(base.rgb, teamColor, teamMask);
  float alpha = base.a * vAlpha;
  if (vKind > 0.5) {
    // a building site: a blueprint that turns into the real thing from the bottom up, with a bright line where the work is
    float edge = 1.0 - vProgress;
    float isBuilt = smoothstep(edge - 0.02, edge + 0.02, vUv.y);
    float scan = exp(-abs(vUv.y - edge) * 28.0) * step(0.001, vProgress);
    vec3 blueprint = mix(vec3(0.35, 0.6, 1.0), vTeam, 0.35) * (0.45 + 0.7 * light);
    color = mix(blueprint, color, isBuilt) + scan * vec3(1.0, 0.82, 0.35) * 0.7;
    alpha *= mix(0.32, 1.0, isBuilt);
  }
  outColor = vec4(color, alpha);
}`
const FLOOR_VERT = `#version 300 es
in vec2 aCorner;
uniform vec4 uCam;
uniform vec2 uWorld;
out vec2 vWorld;
void main() {
  vWorld = aCorner * uWorld;
  gl_Position = vec4((vWorld - uCam.xy) * uCam.zw, 0.0, 1.0);
}`
const FLOOR_FRAG = `#version 300 es
precision highp float;
in vec2 vWorld;
uniform sampler2D uTile;
uniform sampler2D uMacro;
uniform vec2 uWorld;
uniform float uTileWorld;
uniform vec3 uTint;
out vec4 outColor;
void main() {
  vec3 tile = texture(uTile, vWorld / uTileWorld).rgb;
  vec3 macro = texture(uMacro, vWorld / uWorld).rgb;
  vec2 toEdge = min(vWorld, uWorld - vWorld);
  float edge = smoothstep(0.0, 90.0, min(toEdge.x, toEdge.y));
  vec3 color = tile * (macro * 1.4) * uTint * mix(0.62, 1.0, edge);
  outColor = vec4(color, 1.0);
}`
const SPOT_VERT = `#version 300 es
in vec2 aCorner;
uniform vec4 uCam;
uniform vec2 uCenter;
uniform float uSize;
out vec2 vUv;
void main() {
  vUv = aCorner;
  gl_Position = vec4((uCenter + (aCorner - 0.5) * uSize - uCam.xy) * uCam.zw, 0.0, 1.0);
}`
const SPOT_FRAG = `#version 300 es
precision mediump float;
in vec2 vUv;
uniform sampler2D uOre;
out vec4 outColor;
void main() { outColor = texture(uOre, vUv); }`

// --- state that is NOT reactive: touched every frame ---
let gl: WebGL2RenderingContext | null = null
let unitProgram: WebGLProgram | null = null
let floorProgram: WebGLProgram | null = null
let spotProgram: WebGLProgram | null = null
let spriteSheet: SpriteSheet | null = null
let tileTexture: WebGLTexture | null = null
let macroTexture: WebGLTexture | null = null
let oreTexture: WebGLTexture | null = null
let motionBuffer: WebGLBuffer | null = null
const floorTint = new Float32Array([1, 1, 1])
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
const teamCssColors = ['#315efb', '#b42318', '#956000', '#18794e']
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
// the formation being drawn (world coordinates)
let stroke: Point[] = []
let formationPlaces: Point[] = []
let drawingFormation = false
const drawingNow = ref(false)
let previewAt = 0
// right button: the context menu opens on release unless the button was dragged (a formation); some systems send the menu event on press
let rightDown: { x: number; y: number } | null = null
let pendingContext: MouseEvent | null = null
let pendingContextTimer: ReturnType<typeof setTimeout> | null = null
let justDrewFormation = false
const FORMATION_DRAG_PIXELS = 10
const PENDING_MENU_MILLISECONDS = 700

function readColors() {
  const style = getComputedStyle(document.documentElement)
  const token = (name: string, fallback: [number, number, number]) => parseCssColor(style.getPropertyValue(name), fallback)
  const teams = [token('--accent', [0.2, 0.4, 1]), token('--danger', [0.7, 0.1, 0.1]), token('--warning', [0.8, 0.5, 0]), token('--success', [0.1, 0.6, 0.3])]
  teams.forEach((color, index) => colors.set(color, index * 3))
  floorColor.set(token('--surface', [1, 1, 1]))
  floorTint.set(themeStore.theme === 'dark' ? [0.5, 0.54, 0.6] : [1, 1, 1])
  clearColor.set(token('--surface-muted', [0.95, 0.95, 0.95]))
  for (const name of Object.keys(css) as (keyof typeof css)[]) css[name] = style.getPropertyValue(`--${name}`).trim() || css[name]
  teamCssColors.splice(0, 4, css.accent, css.danger, css.warning, css.success)
}

function refreshRadii() {
  radii.fill(0)
  radiusOfType = props.definitions.map((definition) => definition.radius)
  radiusOfType.forEach((radius, index) => {
    if (index < MAXIMUM_TYPES) radii[index] = radius
  })
  buildSprites()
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
    spotProgram = linkProgram(gl, SPOT_VERT, SPOT_FRAG)
  } catch (caught) {
    emit('error', `Renderer setup failed: ${caught instanceof Error ? caught.message : String(caught)}`)
    gl = null
    return
  }
  uniforms = {
    uCam: gl.getUniformLocation(unitProgram, 'uCam'),
    uPxToClip: gl.getUniformLocation(unitProgram, 'uPxToClip'),
    uZoomPx: gl.getUniformLocation(unitProgram, 'uZoomPx'),
    uTime: gl.getUniformLocation(unitProgram, 'uTime'),
    uSpec: gl.getUniformLocation(unitProgram, 'uSpec'),
    uBase: gl.getUniformLocation(unitProgram, 'uBase'),
    uMask: gl.getUniformLocation(unitProgram, 'uMask'),
    uRadius: gl.getUniformLocation(unitProgram, 'uRadius'),
    uColors: gl.getUniformLocation(unitProgram, 'uColors'),
    fCam: gl.getUniformLocation(floorProgram, 'uCam'),
    fWorld: gl.getUniformLocation(floorProgram, 'uWorld'),
    fTile: gl.getUniformLocation(floorProgram, 'uTile'),
    fMacro: gl.getUniformLocation(floorProgram, 'uMacro'),
    fTileWorld: gl.getUniformLocation(floorProgram, 'uTileWorld'),
    fTint: gl.getUniformLocation(floorProgram, 'uTint'),
    sCam: gl.getUniformLocation(spotProgram, 'uCam'),
    sCenter: gl.getUniformLocation(spotProgram, 'uCenter'),
    sSize: gl.getUniformLocation(spotProgram, 'uSize'),
    sOre: gl.getUniformLocation(spotProgram, 'uOre'),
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
  motionBuffer = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, motionBuffer)
  const aMotion = gl.getAttribLocation(unitProgram, 'aMotion')
  gl.enableVertexAttribArray(aMotion)
  gl.vertexAttribPointer(aMotion, 2, gl.FLOAT, false, 8, 0)
  gl.vertexAttribDivisor(aMotion, 1)

  floorVao = gl.createVertexArray()
  gl.bindVertexArray(floorVao)
  const floorCorners = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, floorCorners)
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0, 0, 1, 0, 0, 1, 1, 1]), gl.STATIC_DRAW)
  const floorCorner = gl.getAttribLocation(floorProgram, 'aCorner')
  gl.enableVertexAttribArray(floorCorner)
  gl.vertexAttribPointer(floorCorner, 2, gl.FLOAT, false, 0, 0)
  gl.bindVertexArray(null)

  tileTexture = uploadImageTexture(paintTerrainTile(), true)
  macroTexture = uploadImageTexture(paintMacroTexture(), false)
  oreTexture = uploadImageTexture(paintOreSprite(), true, true)
  gl.enable(gl.BLEND)
  gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA)
  readColors()
  refreshRadii()
}

/** A painted canvas as a texture: repeating (the ground tile) or clamped, with mipmaps so it stays calm when zoomed out. */
function uploadImageTexture(image: HTMLCanvasElement, repeat: boolean, premultiplied = false): WebGLTexture {
  const context = gl!
  const texture = context.createTexture()!
  context.bindTexture(context.TEXTURE_2D, texture)
  context.pixelStorei(context.UNPACK_FLIP_Y_WEBGL, false)
  context.pixelStorei(context.UNPACK_PREMULTIPLY_ALPHA_WEBGL, premultiplied)
  context.texImage2D(context.TEXTURE_2D, 0, context.RGBA, context.RGBA, context.UNSIGNED_BYTE, image)
  context.generateMipmap(context.TEXTURE_2D)
  context.texParameteri(context.TEXTURE_2D, context.TEXTURE_MIN_FILTER, context.LINEAR_MIPMAP_LINEAR)
  context.texParameteri(context.TEXTURE_2D, context.TEXTURE_MAG_FILTER, context.LINEAR)
  const wrap = repeat ? context.REPEAT : context.CLAMP_TO_EDGE
  context.texParameteri(context.TEXTURE_2D, context.TEXTURE_WRAP_S, wrap)
  context.texParameteri(context.TEXTURE_2D, context.TEXTURE_WRAP_T, wrap)
  return texture
}

/** Paints the sprites of all unit types (after the unit definitions arrived, or the graphics context came back). */
function buildSprites() {
  if (!gl || props.definitions.length === 0) return
  spriteSheet = buildSpriteSheet(gl, props.definitions)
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
/** The menu's "line / circle formation here": the same arrangement as a drawn one, around a point. */
function arrangeSelected(shape: 'line' | 'circle', x: number, y: number) {
  const movers = selectedMovers()
  if (movers.count === 0) return
  const center = { x, y }
  const outline = shape === 'line' ? lineStroke(center, movers.center, movers.count) : circleStroke(center, movers.count)
  finishFormationWith(formationFromStroke(outline, movers.count, movers.center, { width: mapWidth(), height: mapHeight() }))
}
defineExpose({ fit, centerOn, getView, addOrderMarker, getFrame, arrangeSelected })

// ---------------------------------------------------------------------------------------------------- drawing

let motionCapacity = 0

function drawUnits(now: number, seconds: number) {
  const feed = props.feed
  interp = ensureInterpCapacity(interp, feed.count)
  drawnCount = feed.frame(now, interp)
  feed.turnHeadings(seconds)

  gl!.viewport(0, 0, canvas.value!.width, canvas.value!.height)
  gl!.clearColor(clearColor[0]!, clearColor[1]!, clearColor[2]!, 1)
  gl!.clear(gl!.COLOR_BUFFER_BIT)
  cameraUniforms(camera, viewW, viewH, cam)

  // the ground
  gl!.useProgram(floorProgram)
  gl!.uniform4fv(uniforms.fCam!, cam)
  gl!.uniform2f(uniforms.fWorld!, mapWidth(), mapHeight())
  gl!.uniform1f(uniforms.fTileWorld!, TERRAIN_TILE_WORLD_UNITS)
  gl!.uniform3fv(uniforms.fTint!, floorTint)
  gl!.activeTexture(gl!.TEXTURE0)
  gl!.bindTexture(gl!.TEXTURE_2D, tileTexture)
  gl!.uniform1i(uniforms.fTile!, 0)
  gl!.activeTexture(gl!.TEXTURE1)
  gl!.bindTexture(gl!.TEXTURE_2D, macroTexture)
  gl!.uniform1i(uniforms.fMacro!, 1)
  gl!.bindVertexArray(floorVao)
  gl!.drawArrays(gl!.TRIANGLE_STRIP, 0, 4)

  drawMetalSpots()

  if (drawnCount > 0 && spriteSheet) {
    gl!.bindVertexArray(unitVao)
    gl!.bindBuffer(gl!.ARRAY_BUFFER, instanceBuffer)
    if (interp.capacity > instanceCapacity) {
      gl!.bufferData(gl!.ARRAY_BUFFER, interp.capacity * 12, gl!.DYNAMIC_DRAW)
      instanceCapacity = interp.capacity
    }
    gl!.bufferSubData(gl!.ARRAY_BUFFER, 0, interp.f32, 0, drawnCount * 3)
    gl!.bindBuffer(gl!.ARRAY_BUFFER, motionBuffer)
    const motion = feed.motion.shown
    if (motion.length > motionCapacity) {
      gl!.bufferData(gl!.ARRAY_BUFFER, motion.byteLength, gl!.DYNAMIC_DRAW)
      motionCapacity = motion.length
    }
    gl!.bufferSubData(gl!.ARRAY_BUFFER, 0, motion, 0, drawnCount * 2)

    gl!.useProgram(unitProgram)
    gl!.uniform4fv(uniforms.uCam!, cam)
    gl!.uniform2f(uniforms.uPxToClip!, 2 / (viewW * dpr), 2 / (viewH * dpr))
    gl!.uniform1f(uniforms.uZoomPx!, camera.zoom * dpr)
    gl!.uniform1f(uniforms.uTime!, (now / 1000) % 3600)
    gl!.uniform1fv(uniforms.uRadius!, radii)
    gl!.uniform4fv(uniforms.uSpec!, spriteSheet.specs)
    gl!.uniform3fv(uniforms.uColors!, colors)
    gl!.activeTexture(gl!.TEXTURE2)
    gl!.bindTexture(gl!.TEXTURE_2D_ARRAY, spriteSheet.base)
    gl!.uniform1i(uniforms.uBase!, 2)
    gl!.activeTexture(gl!.TEXTURE3)
    gl!.bindTexture(gl!.TEXTURE_2D_ARRAY, spriteSheet.mask)
    gl!.uniform1i(uniforms.uMask!, 3)
    gl!.drawArraysInstanced(gl!.TRIANGLE_STRIP, 0, 4, drawnCount)
  }
  gl!.bindVertexArray(null)
}

/** The ore of the metal spots lies on the ground, under the units (an extractor stands on top of it). */
function drawMetalSpots() {
  const spots = props.rules?.metalSpots ?? []
  if (spots.length === 0 || !spotProgram) return
  gl!.useProgram(spotProgram)
  gl!.uniform4fv(uniforms.sCam!, cam)
  gl!.activeTexture(gl!.TEXTURE0)
  gl!.bindTexture(gl!.TEXTURE_2D, oreTexture)
  gl!.uniform1i(uniforms.sOre!, 0)
  gl!.uniform1f(uniforms.sSize!, 64)
  gl!.bindVertexArray(floorVao)
  for (const spot of spots) {
    gl!.uniform2f(uniforms.sCenter!, spot.positionX, spot.positionY)
    gl!.drawArrays(gl!.TRIANGLE_STRIP, 0, 4)
  }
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
  drawEffects(context, now)
  drawBarsAndRings(context)
  drawOrderMarkers(context, now)
  drawFormationPreview(context)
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

function drawEffects(context: CanvasRenderingContext2D, now: number) {
  const engine = props.effects
  if (!engine) return
  engine.setViewZoom(camera.zoom, radiusOfType)
  engine.draw({ context, camera, viewWidth: viewW, viewHeight: viewH, now, tickRateHz: props.tickRateHz ?? 30, teamColors: teamCssColors, radiusOfType })
}

// ---- drawing a formation ----

/** How many of the selected units can walk, and where their middle is. */
function selectedMovers(): { count: number; center: Point } {
  let count = 0
  let sumX = 0
  let sumY = 0
  for (const index of props.selected) {
    if (index >= drawnCount) continue
    const meta = interp.u32[index * UNIT_WORDS + 2]!
    if (metaIsDead(meta) || metaIsHidden(meta) || metaIsSite(meta)) continue
    if ((props.definitions[metaUnitType(meta)]?.speed ?? 0) <= 0) continue
    count++
    sumX += interp.f32[index * UNIT_WORDS]!
    sumY += interp.f32[index * UNIT_WORDS + 1]!
  }
  return { count, center: { x: sumX / Math.max(1, count), y: sumY / Math.max(1, count) } }
}

function refreshFormationPreview() {
  const movers = selectedMovers()
  formationPlaces = formationFromStroke(simplifyStroke(stroke, 8 / camera.zoom), movers.count, movers.center, { width: mapWidth(), height: mapHeight() })
}

function beginFormation(screenX: number, screenY: number) {
  if (selectedMovers().count === 0) return
  stroke = [toWorld(screenX, screenY)]
  formationPlaces = []
  drawingFormation = true
  drawingNow.value = true
}

function extendFormation(screenX: number, screenY: number) {
  const point = toWorld(screenX, screenY)
  const last = stroke[stroke.length - 1]!
  if (Math.hypot(point.x - last.x, point.y - last.y) < 5 / camera.zoom || stroke.length >= 600) return
  stroke.push(point)
  const now = performance.now()
  if (now - previewAt > 40) {
    previewAt = now
    refreshFormationPreview()
  }
}

function cancelFormation() {
  drawingFormation = false
  drawingNow.value = false
  stroke = []
  formationPlaces = []
}

function finishFormationWith(places: Point[]) {
  cancelFormation()
  if (places.length === 0) return
  emit('formation', places)
  const step = Math.max(1, Math.floor(places.length / 40))
  for (let index = 0; index < places.length; index += step) addOrderMarker(places[index]!.x, places[index]!.y)
}

function finishFormation() {
  refreshFormationPreview()
  finishFormationWith(formationPlaces)
}

function drawFormationPreview(context: CanvasRenderingContext2D) {
  if (!drawingFormation || stroke.length === 0) return
  context.lineWidth = 2
  context.strokeStyle = css.accent
  context.setLineDash([6, 5])
  context.globalAlpha = 0.9
  context.beginPath()
  stroke.forEach((point, index) => {
    const screen = worldToScreen(camera, point.x, point.y, viewW, viewH)
    if (index === 0) context.moveTo(screen.x, screen.y)
    else context.lineTo(screen.x, screen.y)
  })
  context.stroke()
  context.setLineDash([])
  context.fillStyle = css.accent
  const dot = Math.max(3, (FORMATION_SPACING / 2 - 4) * camera.zoom)
  for (const place of formationPlaces) {
    const screen = worldToScreen(camera, place.x, place.y, viewW, viewH)
    context.globalAlpha = 0.35
    context.beginPath()
    context.arc(screen.x, screen.y, dot, 0, Math.PI * 2)
    context.fill()
    context.globalAlpha = 0.95
    context.stroke()
  }
  context.globalAlpha = 1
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
    projectiles: props.effects?.projectileCount ?? 0,
    particles: props.effects?.particleCount ?? 0,
  }
}

function frame(now: number) {
  raf = requestAnimationFrame(frame)
  if (!gl || !unitProgram || viewW === 0) return
  const seconds = lastFrameAt === 0 ? 0 : Math.min(0.1, (now - lastFrameAt) / 1000)
  lastFrameAt = now
  applyHeldKeys(seconds)
  drawUnits(now, seconds)
  drawOverlay(now)
  props.feed.stats.recordFrame(now)
  updateReadout(now)
}

// ---------------------------------------------------------------------------------------------------- input

const toWorld = (screenX: number, screenY: number) => screenToWorld(camera, screenX, screenY, viewW, viewH)
const minimumPickRadius = () => 7 / camera.zoom

function clearPendingContext() {
  pendingContext = null
  if (pendingContextTimer) clearTimeout(pendingContextTimer)
  pendingContextTimer = null
}

function flushPendingContext() {
  const event = pendingContext
  clearPendingContext()
  if (!event || drawingFormation) return
  const world = toWorld(event.offsetX, event.offsetY)
  emit('context', event, world.x, world.y, pickOwnSiteAt(interp, drawnCount, world.x, world.y, props.team, radiusOfType, minimumPickRadius()))
}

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
  if (event.button === 2) {
    // a click opens the context menu on release; a drag with units selected draws a formation
    rightDown = { x: event.offsetX, y: event.offsetY }
    justDrewFormation = false
    canvas.value?.setPointerCapture(event.pointerId)
    return
  }
  if (event.button !== 0) return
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
  if (rightDown && (event.buttons & 2) !== 0) {
    if (!drawingFormation && Math.hypot(event.offsetX - rightDown.x, event.offsetY - rightDown.y) > FORMATION_DRAG_PIXELS) {
      clearPendingContext()
      beginFormation(rightDown.x, rightDown.y)
    }
    if (drawingFormation) extendFormation(event.offsetX, event.offsetY)
    return
  }
  if (leftDown && props.moveMode && !props.placing) {
    // in move mode a drag draws a formation, a click is a single destination
    if (!drawingFormation && Math.hypot(event.offsetX - leftDown.x, event.offsetY - leftDown.y) > FORMATION_DRAG_PIXELS) beginFormation(leftDown.x, leftDown.y)
    if (drawingFormation) extendFormation(event.offsetX, event.offsetY)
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
  if (event.button === 2) {
    const drew = drawingFormation
    rightDown = null
    if (drew) {
      justDrewFormation = true // a system that sends the menu event after the release must not open the menu now
      extendFormation(event.offsetX, event.offsetY)
      finishFormation()
    } else if (pendingContext) {
      flushPendingContext()
    }
    return
  }
  const down = leftDown
  const box = boxEnd
  leftDown = null
  boxEnd = null
  if (!down || event.button !== 0) return

  if (drawingFormation) {
    extendFormation(event.offsetX, event.offsetY)
    return finishFormation()
  }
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
  // The keyboard (ContextMenu key, Shift+F10) sends no pointer position: use the middle of the view then. It opens at once.
  const fromKeyboard = event.clientX === 0 && event.clientY === 0
  if (fromKeyboard) {
    const siteIndex = pickOwnSiteAt(interp, drawnCount, camera.cx, camera.cy, props.team, radiusOfType, minimumPickRadius())
    emit('context', event, camera.cx, camera.cy, siteIndex)
    return
  }
  event.preventDefault()
  if (justDrewFormation) return
  if (rightDown) {
    // The button is still down (some systems send this event on press): wait to see whether it becomes a drag.
    pendingContext = event
    pendingContextTimer = setTimeout(flushPendingContext, PENDING_MENU_MILLISECONDS)
    return
  }
  pendingContext = event
  flushPendingContext()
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
  else if (key === 'escape') cancelFormation()
}

function onKeyup(event: KeyboardEvent) {
  const key = event.key.toLowerCase()
  if (key === ' ') spaceHeld = false
  heldKeys.delete(key)
}

function onBlur() {
  spaceHeld = false
  heldKeys.clear()
  cancelFormation()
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
  clearPendingContext()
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
      aria-label="Game view. Drag to select units, M then click to move, drag with the right mouse button to draw a formation, W A S D or arrow keys pan, scroll zooms, F fits the map, Escape cancels, right-click opens the menu."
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
      :data-projectiles="readout.projectiles"
      :data-effect-particles="readout.particles"
      :data-drawing-formation="drawingNow"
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
