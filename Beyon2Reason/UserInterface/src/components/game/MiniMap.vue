<script setup lang="ts">
/**
 * The whole map in a small square: metal spots, one dot per unit (by team), and the part the main view shows. Drag or click to move
 * the camera. Pointer-driven by nature, so it opts out of the keyboard/icon audits (the keyboard pans the main view with W A S D).
 * Redrawn five times a second from the newest snapshot; it never allocates per unit.
 */
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useThemeStore } from '@/stores/theme'
import type { SimFeed } from '@/helpers/simFeed'
import type { Camera } from '@/helpers/camera'
import type { GameRulesDto } from '@/helpers/gameTypes'
import { cameraRectOnMinimap, minimapToWorld } from '@/helpers/minimap'
import { metaIsDead, metaIsHidden, metaIsRadarDot, metaIsSite, metaTeam, UNIT_WORDS } from '@/helpers/snapshot'
import { fillFogImage, type FogFrame } from '@/helpers/fog'

const props = defineProps<{
  feed: SimFeed
  rules: GameRulesDto | null
  fog?: FogFrame | null
  getView: () => { camera: Camera; viewWidth: number; viewHeight: number } | null
  size?: number
}>()
const emit = defineEmits<{ moveCamera: [x: number, y: number] }>()

const canvas = ref<HTMLCanvasElement | null>(null)
const themeStore = useThemeStore()
let timer: ReturnType<typeof setInterval> | null = null
let dragging = false
const side = () => props.size ?? 168
const TEAM_COLORS = ['accent', 'danger', 'warning', 'success']

function draw() {
  const element = canvas.value
  const context = element?.getContext('2d')
  if (!element || !context) return
  const size = side()
  const dpr = window.devicePixelRatio || 1
  if (element.width !== Math.round(size * dpr)) {
    element.width = element.height = Math.round(size * dpr)
  }
  context.setTransform(dpr, 0, 0, dpr, 0, 0)
  const style = getComputedStyle(document.documentElement)
  const color = (name: string) => style.getPropertyValue(`--${name}`).trim() || '#888'
  const mapWidth = props.rules?.mapWidth ?? 4096
  const mapHeight = props.rules?.mapHeight ?? 4096

  context.fillStyle = color('surface')
  context.fillRect(0, 0, size, size)

  context.fillStyle = color('warning')
  for (const spot of props.rules?.metalSpots ?? []) context.fillRect((spot.positionX / mapWidth) * size - 1, (spot.positionY / mapHeight) * size - 1, 2, 2)

  const units = props.feed.cur?.units
  if (units) {
    const palette = TEAM_COLORS.map(color)
    for (let index = 0; index < units.count; index++) {
      const meta = units.u32[index * UNIT_WORDS + 2]!
      if (metaIsDead(meta) || metaIsHidden(meta)) continue
      context.fillStyle = palette[metaTeam(meta) & 3]!
      context.globalAlpha = metaIsSite(meta) || metaIsRadarDot(meta) ? 0.45 : 1
      context.fillRect((units.f32[index * UNIT_WORDS]! / mapWidth) * size - 1, (units.f32[index * UNIT_WORDS + 1]! / mapHeight) * size - 1, 3, 3)
    }
    context.globalAlpha = 1
  }

  drawFog(context, size)

  const view = props.getView()
  if (view && view.viewWidth > 0) {
    const rect = cameraRectOnMinimap(view.camera, view.viewWidth, view.viewHeight, mapWidth, mapHeight, size, size)
    context.lineWidth = 1.5
    context.strokeStyle = color('text')
    context.strokeRect(rect.x, rect.y, rect.width, rect.height)
  }
}

let fogCanvas: HTMLCanvasElement | null = null
let paintedFog: FogFrame | null = null

/** The same fog image as the main view, scaled to the minimap. Repainted only when a new frame arrived. */
function drawFog(context: CanvasRenderingContext2D, size: number) {
  const frame = props.fog
  if (!frame) return
  if (frame !== paintedFog) {
    fogCanvas ??= document.createElement('canvas')
    fogCanvas.width = frame.columns
    fogCanvas.height = frame.rows
    const fogContext = fogCanvas.getContext('2d')!
    const image = fogContext.createImageData(frame.columns, frame.rows)
    fillFogImage(frame.cells, image.data)
    fogContext.putImageData(image, 0, 0)
    paintedFog = frame
  }
  context.imageSmoothingEnabled = true
  context.drawImage(fogCanvas!, 0, 0, size, size)
}

function moveCameraTo(event: PointerEvent) {
  const rectangle = canvas.value!.getBoundingClientRect()
  const world = minimapToWorld(event.clientX - rectangle.left, event.clientY - rectangle.top, props.rules?.mapWidth ?? 4096, props.rules?.mapHeight ?? 4096, rectangle.width, rectangle.height)
  emit('moveCamera', world.x, world.y)
}

function onPointerDown(event: PointerEvent) {
  dragging = true
  canvas.value?.setPointerCapture(event.pointerId)
  moveCameraTo(event)
}
const onPointerMove = (event: PointerEvent) => dragging && moveCameraTo(event)
function onPointerUp(event: PointerEvent) {
  dragging = false
  if (canvas.value?.hasPointerCapture(event.pointerId)) canvas.value.releasePointerCapture(event.pointerId)
}

onMounted(() => {
  draw()
  timer = setInterval(draw, 200)
})
onBeforeUnmount(() => timer && clearInterval(timer))
watch(() => themeStore.theme, draw, { flush: 'post' }) // the colours come from the theme tokens
</script>

<template>
  <canvas
    ref="canvas"
    class="block cursor-pointer touch-none rounded-lg border border-border bg-surface shadow-card"
    :style="{ width: `${side()}px`, height: `${side()}px` }"
    data-testid="minimap"
    data-icon-exempt="pointer-driven overview map; the keyboard pans the main view with W A S D"
    role="img"
    aria-label="Minimap: click or drag to move the view"
    @pointerdown="onPointerDown"
    @pointermove="onPointerMove"
    @pointerup="onPointerUp"
    @pointercancel="onPointerUp"
  />
</template>
