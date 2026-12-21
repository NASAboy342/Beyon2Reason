<script setup lang="ts">
/**
 * The whole world drawn small: a dot for every organism in its kind's colour, the light sources, and a rectangle for the part the camera shows.
 * Press or drag on it to move the camera there; Enter (focused) centres the world. Redrawn ten times a second from the same frames the renderer uses.
 */
import { onBeforeUnmount, onMounted, ref } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import { minimapToWorld, viewportOnMinimap } from '@/helpers/minimap'
import { speciesColor } from '@/helpers/effects'
import { dotOrganism, metaDotType, metaSpecies, NO_ORGANISM, type EvolutionFrame } from '@/helpers/evolutionFrame'
import type { Camera } from '@/helpers/camera'

export interface MinimapView {
  camera: Camera
  width: number
  height: number
}

const props = defineProps<{ frames: { latest: EvolutionFrame | null }; worldWidth: number; worldHeight: number; getView: () => MinimapView }>()
const emit = defineEmits<{ center: [worldX: number, worldY: number]; centerWorld: [] }>()

const SIZE = 168
const canvas = ref<HTMLCanvasElement | null>(null)
let timer: ReturnType<typeof setInterval> | undefined
let dragging = false

function colourOf(species: number): string {
  const [red, green, blue] = speciesColor(species)
  return `rgb(${Math.round(red * 255)} ${Math.round(green * 255)} ${Math.round(blue * 255)})`
}

function draw() {
  const element = canvas.value
  const context = element?.getContext('2d')
  if (!element || !context) return
  const scale = window.devicePixelRatio || 1
  const width = Math.round(SIZE * scale)
  const height = Math.round(((SIZE * props.worldHeight) / props.worldWidth) * scale)
  if (element.width !== width || element.height !== height) {
    element.width = width
    element.height = height
  }
  context.setTransform(scale, 0, 0, scale, 0, 0)
  const mapWidth = width / scale
  const mapHeight = height / scale
  const css = getComputedStyle(document.documentElement)
  context.clearRect(0, 0, mapWidth, mapHeight)
  context.fillStyle = css.getPropertyValue('--surface').trim() || '#fff'
  context.globalAlpha = 0.92
  context.fillRect(0, 0, mapWidth, mapHeight)
  context.globalAlpha = 1

  const frame = props.frames.latest
  if (frame) {
    for (let sourceIndex = 0; sourceIndex < frame.header.sourceCount; sourceIndex++) {
      const x = (frame.sources[sourceIndex * 2]! / props.worldWidth) * mapWidth
      const y = (frame.sources[sourceIndex * 2 + 1]! / props.worldHeight) * mapHeight
      context.fillStyle = 'rgba(255,184,51,0.55)'
      context.beginPath()
      context.arc(x, y, 6, 0, Math.PI * 2)
      context.fill()
    }
    for (let dotIndex = 0; dotIndex < frame.header.dotCount; dotIndex++) {
      const meta = frame.dotMeta[dotIndex * 5 + 3]!
      if (dotOrganism(frame, dotIndex) === NO_ORGANISM || metaDotType(meta) !== 0) continue // one dot per organism: its core
      context.fillStyle = colourOf(metaSpecies(meta))
      context.fillRect((frame.dotWords[dotIndex * 5]! / props.worldWidth) * mapWidth - 1, (frame.dotWords[dotIndex * 5 + 1]! / props.worldHeight) * mapHeight - 1, 2.4, 2.4)
    }
  }

  const view = props.getView()
  const rect = viewportOnMinimap(view.camera, view.width, view.height, props.worldWidth, props.worldHeight, mapWidth, mapHeight)
  context.strokeStyle = css.getPropertyValue('--accent').trim() || '#315efb'
  context.lineWidth = 1.5
  context.strokeRect(rect.x + 0.5, rect.y + 0.5, rect.width, rect.height)
}

function centerOn(event: PointerEvent) {
  const box = canvas.value!.getBoundingClientRect()
  const point = minimapToWorld(event.clientX - box.left, event.clientY - box.top, props.worldWidth, props.worldHeight, box.width, box.height)
  emit('center', point.x, point.y)
}

function onPointerDown(event: PointerEvent) {
  if (event.button !== 0) return
  dragging = true
  canvas.value?.setPointerCapture(event.pointerId)
  centerOn(event)
}
function onPointerMove(event: PointerEvent) {
  if (dragging) centerOn(event)
}
function onPointerUp(event: PointerEvent) {
  dragging = false
  if (canvas.value?.hasPointerCapture(event.pointerId)) canvas.value.releasePointerCapture(event.pointerId)
}

onMounted(() => {
  draw()
  timer = setInterval(draw, 100)
})
onBeforeUnmount(() => clearInterval(timer))
</script>

<template>
  <div class="absolute bottom-3 right-3 flex flex-col gap-1 rounded-lg border border-border bg-surface/85 p-1.5 shadow-card backdrop-blur" data-testid="minimap">
    <p class="m-0 flex items-center gap-1.5 px-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted"><AppIcon name="map" :size="11" /> Map</p>
    <canvas
      ref="canvas"
      class="block cursor-crosshair rounded-md outline-none focus-visible:ring-2 focus-visible:ring-accent"
      :style="{ width: `${SIZE}px` }"
      data-testid="minimap-canvas"
      data-icon-exempt="a map you press or drag to move the camera; Enter centres the world"
      tabindex="0"
      role="button"
      aria-label="Map of the world. Press or drag to move the view there, Enter centres the world."
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="onPointerUp"
      @pointercancel="onPointerUp"
      @keydown.enter.space.prevent.stop="emit('centerWorld')"
    />
  </div>
</template>
