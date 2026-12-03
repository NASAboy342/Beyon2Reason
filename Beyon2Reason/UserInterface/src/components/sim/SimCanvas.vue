<script setup lang="ts">
/**
 * Draws the simulation with WebGL2: one instanced draw call for all units (a small quad per unit), plus one for the world's
 * floor. Each frame: blend the last two snapshots into a preallocated buffer, upload it with ONE bufferSubData, draw.
 * Nothing in the frame loop allocates. Pan: drag. Zoom: wheel. Keys (canvas focused): Space / Enter pause-resume, R reset, F fit.
 * Presentational: the data comes in as `feed`; pause / reset leave as events; problems leave as `error`.
 */
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import type { SimFeed } from '@/helpers/simFeed'
import { cameraUniforms, fitCamera, pan, wheelFactor, zoomAt, type Camera } from '@/helpers/camera'
import { createInterpBuffer, ensureInterpCapacity, type InterpBuffer } from '@/helpers/interpolation'
import { parseCssColor } from '@/helpers/color'
import { useThemeStore } from '@/stores/theme'

const props = defineProps<{ feed: SimFeed; worldWidth: number; worldHeight: number }>()
const emit = defineEmits<{ togglePause: []; reset: []; error: [message: string] }>()

const canvas = ref<HTMLCanvasElement | null>(null)
const drawnUnits = ref(0) // for the data-* readout (updated a few times a second, not every frame)
const zoomReadout = ref(1)
const themeStore = useThemeStore()

const UNIT_VERT = `#version 300 es
in vec2 aCorner;
in vec2 aPos;
in uint aMeta;
uniform vec4 uCam;        // centre.xy, scale.xy (clip units per world unit, Y flipped)
uniform vec2 uPxToClip;   // 2/width, 2/height in device pixels
uniform float uRadiusPx;
uniform vec3 uColors[4];
out vec3 vColor;
out vec2 vCorner;
void main() {
  vec2 clip = (aPos - uCam.xy) * uCam.zw + aCorner * uRadiusPx * uPxToClip;
  gl_Position = vec4(clip, 0.0, 1.0);
  vColor = uColors[aMeta & 3u];
  vCorner = aCorner;
}`
const UNIT_FRAG = `#version 300 es
precision mediump float;
in vec3 vColor;
in vec2 vCorner;
out vec4 outColor;
void main() {
  if (dot(vCorner, vCorner) > 1.0) discard;
  outColor = vec4(vColor, 1.0);
}`
const FLOOR_VERT = `#version 300 es
in vec2 aCorner;          // 0..1
uniform vec4 uCam;
uniform vec2 uWorld;
void main() {
  gl_Position = vec4((aCorner * uWorld - uCam.xy) * uCam.zw, 0.0, 1.0);
}`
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
let interp: InterpBuffer = createInterpBuffer(1024)
let camera: Camera = { cx: 2048, cy: 2048, zoom: 0.2 }
let viewW = 0
let viewH = 0
let dpr = 1
let fitted = false
let raf = 0
let resizeObserver: ResizeObserver | null = null
const cam = new Float32Array(4)
const colors = new Float32Array(12)
const floorColor = new Float32Array(3)
const clearColor = new Float32Array(3)
let uniforms: Record<string, WebGLUniformLocation | null> = {}
let dragging = false
let lastX = 0
let lastY = 0
let readoutAt = 0

function compile(type: number, source: string): WebGLShader {
  const shader = gl!.createShader(type)!
  gl!.shaderSource(shader, source)
  gl!.compileShader(shader)
  if (!gl!.getShaderParameter(shader, gl!.COMPILE_STATUS)) throw new Error(gl!.getShaderInfoLog(shader) ?? 'shader compile failed')
  return shader
}

function link(vert: string, frag: string): WebGLProgram {
  const program = gl!.createProgram()!
  gl!.attachShader(program, compile(gl!.VERTEX_SHADER, vert))
  gl!.attachShader(program, compile(gl!.FRAGMENT_SHADER, frag))
  gl!.linkProgram(program)
  if (!gl!.getProgramParameter(program, gl!.LINK_STATUS)) throw new Error(gl!.getProgramInfoLog(program) ?? 'program link failed')
  return program
}

function readColors() {
  const css = getComputedStyle(document.documentElement)
  const token = (name: string, fallback: [number, number, number]) => parseCssColor(css.getPropertyValue(name), fallback)
  const teams = [token('--accent', [0.2, 0.4, 1]), token('--success', [0.1, 0.6, 0.3]), token('--warning', [0.8, 0.5, 0]), token('--danger', [0.7, 0.1, 0.1])]
  teams.forEach((c, i) => colors.set(c, i * 3))
  floorColor.set(token('--surface', [1, 1, 1]))
  clearColor.set(token('--surface-muted', [0.95, 0.95, 0.95]))
}

function initGl() {
  const el = canvas.value
  if (!el) return
  gl = el.getContext('webgl2', { antialias: false, alpha: false, powerPreference: 'high-performance' })
  if (!gl) {
    emit('error', 'WebGL2 is not available in this window.')
    return
  }
  try {
    unitProgram = link(UNIT_VERT, UNIT_FRAG)
    floorProgram = link(FLOOR_VERT, FLOOR_FRAG)
  } catch (e) {
    emit('error', `Renderer setup failed: ${e instanceof Error ? e.message : String(e)}`)
    gl = null
    return
  }
  uniforms = {
    uCam: gl.getUniformLocation(unitProgram, 'uCam'),
    uPxToClip: gl.getUniformLocation(unitProgram, 'uPxToClip'),
    uRadiusPx: gl.getUniformLocation(unitProgram, 'uRadiusPx'),
    uColors: gl.getUniformLocation(unitProgram, 'uColors'),
    fCam: gl.getUniformLocation(floorProgram, 'uCam'),
    fWorld: gl.getUniformLocation(floorProgram, 'uWorld'),
    fColor: gl.getUniformLocation(floorProgram, 'uFloor'),
  }

  // Unit VAO: per-vertex quad corner + per-instance (x, y, meta) read straight from the interleaved snapshot layout (stride 12).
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

  // Floor VAO: the world rectangle.
  floorVao = gl.createVertexArray()
  gl.bindVertexArray(floorVao)
  const floorCorners = gl.createBuffer()
  gl.bindBuffer(gl.ARRAY_BUFFER, floorCorners)
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0, 0, 1, 0, 0, 1, 1, 1]), gl.STATIC_DRAW)
  const fCorner = gl.getAttribLocation(floorProgram, 'aCorner')
  gl.enableVertexAttribArray(fCorner)
  gl.vertexAttribPointer(fCorner, 2, gl.FLOAT, false, 0, 0)
  gl.bindVertexArray(null)

  readColors()
}

function resize() {
  const el = canvas.value
  if (!el) return
  dpr = window.devicePixelRatio || 1
  viewW = el.clientWidth
  viewH = el.clientHeight
  if (viewW === 0 || viewH === 0) return
  el.width = Math.round(viewW * dpr)
  el.height = Math.round(viewH * dpr)
  if (!fitted) fit()
}

/** The whole world in view. */
function fit() {
  if (viewW === 0 || viewH === 0) return
  camera = fitCamera(props.worldWidth, props.worldHeight, viewW, viewH)
  fitted = true
}
defineExpose({ fit })

function draw(now: number) {
  raf = requestAnimationFrame(draw)
  if (!gl || !unitProgram || viewW === 0) return

  const feed = props.feed
  interp = ensureInterpCapacity(interp, feed.count)
  const n = feed.frame(now, interp)

  gl.viewport(0, 0, canvas.value!.width, canvas.value!.height)
  gl.clearColor(clearColor[0]!, clearColor[1]!, clearColor[2]!, 1)
  gl.clear(gl.COLOR_BUFFER_BIT)
  cameraUniforms(camera, viewW, viewH, cam)

  gl.useProgram(floorProgram)
  gl.uniform4fv(uniforms.fCam!, cam)
  gl.uniform2f(uniforms.fWorld!, props.worldWidth, props.worldHeight)
  gl.uniform3fv(uniforms.fColor!, floorColor)
  gl.bindVertexArray(floorVao)
  gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4)

  if (n > 0) {
    gl.bindVertexArray(unitVao)
    gl.bindBuffer(gl.ARRAY_BUFFER, instanceBuffer)
    if (interp.capacity > instanceCapacity) {
      gl.bufferData(gl.ARRAY_BUFFER, interp.capacity * 12, gl.DYNAMIC_DRAW) // grows only when the unit count grows
      instanceCapacity = interp.capacity
    }
    gl.bufferSubData(gl.ARRAY_BUFFER, 0, interp.f32, 0, n * 3)

    gl.useProgram(unitProgram)
    gl.uniform4fv(uniforms.uCam!, cam)
    gl.uniform2f(uniforms.uPxToClip!, 2 / (viewW * dpr), 2 / (viewH * dpr))
    // A unit is ~4 world units wide; keep it at least ~1.2 CSS px so a zoomed-out million units stays visible, and at most 7 px.
    gl.uniform1f(uniforms.uRadiusPx!, Math.min(7, Math.max(1.2, 2 * camera.zoom)) * dpr)
    gl.uniform3fv(uniforms.uColors!, colors)
    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, n)
  }
  gl.bindVertexArray(null)

  feed.stats.recordFrame(now)
  if (now - readoutAt > 250) {
    readoutAt = now
    drawnUnits.value = n
    zoomReadout.value = camera.zoom
  }
}

// --- input ---
function onPointerDown(e: PointerEvent) {
  if (e.button !== 0) return // a right-click opens the menu; it must not start a drag
  dragging = true
  lastX = e.clientX
  lastY = e.clientY
  canvas.value?.setPointerCapture(e.pointerId)
}
function onPointerMove(e: PointerEvent) {
  if (!dragging) return
  camera = pan(camera, e.clientX - lastX, e.clientY - lastY)
  lastX = e.clientX
  lastY = e.clientY
}
function onPointerUp(e: PointerEvent) {
  dragging = false
  if (canvas.value?.hasPointerCapture(e.pointerId)) canvas.value.releasePointerCapture(e.pointerId)
}
function onWheel(e: WheelEvent) {
  camera = zoomAt(camera, wheelFactor(e.deltaMode === 1 ? e.deltaY * 16 : e.deltaY), e.offsetX, e.offsetY, viewW, viewH)
}
function onKeydown(e: KeyboardEvent) {
  if (e.ctrlKey || e.metaKey || e.altKey) return
  if (e.key === ' ' || e.key === 'Enter') {
    e.preventDefault()
    emit('togglePause')
  } else if (e.key === 'r' || e.key === 'R') emit('reset')
  else if (e.key === 'f' || e.key === 'F') fit()
}

function onContextLost(e: Event) {
  e.preventDefault()
  cancelAnimationFrame(raf)
  gl = null
  emit('error', 'The graphics context was lost. Waiting for it to come back…')
}
function onContextRestored() {
  initGl()
  if (gl) raf = requestAnimationFrame(draw)
}

onMounted(() => {
  const el = canvas.value!
  el.addEventListener('webglcontextlost', onContextLost)
  el.addEventListener('webglcontextrestored', onContextRestored)
  initGl()
  resizeObserver = new ResizeObserver(resize)
  resizeObserver.observe(el)
  resize()
  if (gl) raf = requestAnimationFrame(draw)
})

onBeforeUnmount(() => {
  cancelAnimationFrame(raf)
  resizeObserver?.disconnect()
  const el = canvas.value
  el?.removeEventListener('webglcontextlost', onContextLost)
  el?.removeEventListener('webglcontextrestored', onContextRestored)
  gl?.getExtension('WEBGL_lose_context')?.loseContext()
  gl = null
})

// The theme changes the CSS variables; read them again after Vue applied the new data-theme.
watch(() => themeStore.theme, () => readColors(), { flush: 'post' })
</script>

<template>
  <canvas
    ref="canvas"
    class="block h-full w-full touch-none rounded-card bg-surface-muted outline-none focus-visible:ring-2 focus-visible:ring-accent"
    data-testid="sim-canvas"
    tabindex="0"
    role="application"
    aria-label="Simulation view. Space pauses or resumes, R resets, F fits the view, drag to pan, scroll to zoom."
    :data-drawn-units="drawnUnits"
    :data-zoom="zoomReadout.toFixed(3)"
    @pointerdown="onPointerDown"
    @pointermove="onPointerMove"
    @pointerup="onPointerUp"
    @pointercancel="onPointerUp"
    @wheel.prevent="onWheel"
    @keydown="onKeydown"
  />
</template>
