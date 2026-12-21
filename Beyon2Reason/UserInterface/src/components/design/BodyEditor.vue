<script setup lang="ts">
/**
 * The Body tab: a palette of dot types (drag a bar onto a highlighted place, or click a bar and then a place, or focus a bar and press Enter),
 * the drawing of the body (pan with a drag, zoom with the wheel) and an inspector for the selected dot. Every edit goes through the designer
 * store, which keeps the rules of helpers/creatureDesign.ts. Every action here is also in a right-click menu.
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { shortcut, tidy, type MenuItem } from '@/components/context-menu/contextMenu'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import { DOT_KINDS, type DotTypeName } from '@/helpers/evolutionKinds'
import { dotTypeById, nearestFreeSlot, radiansToDegrees, slotsAround, subtreeOf, mirrorIndexOf, type Slot } from '@/helpers/creatureDesign'
import type { DesignDotType } from '@/services/creatureApi'
import { useCreatureDesignerStore } from '@/stores/creatureDesigner'

const store = useCreatureDesignerStore()
const menu = useContextMenu()

const catalog = computed(() => store.catalog!)
const genome = computed(() => store.genome!)
const placeable = computed(() => catalog.value.dotTypes.filter((type) => type.placeable))
const kindOf = (type: DesignDotType) => DOT_KINDS[type.name as DotTypeName]
const colorOf = (name: string) => `rgb(${DOT_KINDS[name as DotTypeName].color.join(' ')})`
const typeOfDot = (index: number) => dotTypeById(catalog.value, genome.value.body[index]!.dotType)
const labelOf = (name: string) => DOT_KINDS[name as DotTypeName].label

// ---------------------------------------------------------------- view (pan / zoom / fit)
const frame = ref<HTMLElement | null>(null)
const canvas = ref<SVGSVGElement | null>(null)
const size = ref({ width: 640, height: 420 })
const view = ref({ scale: 30, x: 320, y: 210 })
let resizeObserver: ResizeObserver | null = null

function fit() {
  const placed = store.layout
  if (placed.length === 0) return
  const minimumX = Math.min(...placed.map((dot) => dot.x - dot.radius))
  const maximumX = Math.max(...placed.map((dot) => dot.x + dot.radius))
  const minimumY = Math.min(...placed.map((dot) => dot.y - dot.radius))
  const maximumY = Math.max(...placed.map((dot) => dot.y + dot.radius))
  const scale = Math.min(48, Math.max(8, Math.min((size.value.width - 220) / (maximumX - minimumX), (size.value.height - 220) / (maximumY - minimumY))))
  view.value = { scale, x: size.value.width / 2 - ((minimumX + maximumX) / 2) * scale, y: size.value.height / 2 - ((minimumY + maximumY) / 2) * scale }
}

/** After an edit: when a dot ended up outside the visible area, fit the whole body again (otherwise leave the view alone). */
function keepInView() {
  const outside = store.layout.some((dot) => {
    const screenX = view.value.x + dot.x * view.value.scale
    const screenY = view.value.y + dot.y * view.value.scale
    return screenX < 30 || screenY < 30 || screenX > size.value.width - 30 || screenY > size.value.height - 30
  })
  if (outside) fit()
}

onMounted(() => {
  resizeObserver = new ResizeObserver(() => {
    if (!frame.value) return
    size.value = { width: frame.value.clientWidth, height: frame.value.clientHeight }
  })
  if (frame.value) resizeObserver.observe(frame.value)
  size.value = { width: frame.value?.clientWidth ?? 640, height: frame.value?.clientHeight ?? 420 }
  fit()
})
onBeforeUnmount(() => {
  resizeObserver?.disconnect()
  stopListening()
})
watch(() => store.currentId, () => nextTick(fit))
watch(() => store.layout, () => nextTick(keepInView))

const worldTransform = computed(() => `translate(${view.value.x} ${view.value.y}) scale(${view.value.scale})`)

function toDesign(clientX: number, clientY: number): { x: number; y: number } {
  const box = canvas.value!.getBoundingClientRect()
  return { x: (clientX - box.left - view.value.x) / view.value.scale, y: (clientY - box.top - view.value.y) / view.value.scale }
}

function zoomAt(factor: number, clientX?: number, clientY?: number) {
  const box = canvas.value!.getBoundingClientRect()
  const pointX = (clientX ?? box.left + box.width / 2) - box.left
  const pointY = (clientY ?? box.top + box.height / 2) - box.top
  const scale = Math.min(80, Math.max(6, view.value.scale * factor))
  const ratio = scale / view.value.scale
  view.value = { scale, x: pointX - (pointX - view.value.x) * ratio, y: pointY - (pointY - view.value.y) * ratio }
}

const onWheel = (event: WheelEvent) => zoomAt(Math.pow(1.0015, -event.deltaY), event.clientX, event.clientY)

let panning: { startX: number; startY: number; originX: number; originY: number } | null = null
function onBackgroundPointerDown(event: PointerEvent) {
  if (event.button !== 0 || !(event.target as Element).hasAttribute('data-background')) return
  panning = { startX: event.clientX, startY: event.clientY, originX: view.value.x, originY: view.value.y }
  window.addEventListener('pointermove', onPanMove)
  window.addEventListener('pointerup', onPanEnd, { once: true })
}
function onPanMove(event: PointerEvent) {
  if (!panning) return
  view.value = { ...view.value, x: panning.originX + event.clientX - panning.startX, y: panning.originY + event.clientY - panning.startY }
}
function onPanEnd() {
  panning = null
  window.removeEventListener('pointermove', onPanMove)
}

// ---------------------------------------------------------------- places (ghost slots)
const armedType = computed(() => (store.armedType === null ? null : catalog.value.dotTypes.find((type) => type.id === store.armedType) ?? null))
const drag = ref<{ typeId: number; x: number; y: number; moved: boolean } | null>(null)
const dropTarget = ref<string | null>(null)

/** The type that would be placed: the one being dragged, else the armed one. */
const placingType = computed(() => (drag.value ? catalog.value.dotTypes.find((type) => type.id === drag.value!.typeId) ?? null : armedType.value))

interface Ghost extends Slot {
  parent: number
  radius: number
  key: string
}

const ghosts = computed<Ghost[]>(() => {
  const radius = placingType.value?.radius ?? 1
  const parents = placingType.value ? genome.value.body.map((_, index) => index) : [store.selectedNode]
  const all = parents.flatMap((parent) =>
    slotsAround(genome.value.body, store.layout, parent, catalog.value, radius)
      .filter((slot) => slot.state === 'free')
      .map((slot) => ({ ...slot, parent, radius, key: `${parent}:${slot.slot}` })),
  )
  // Two dots can offer the same place (it is next to both): draw it once, for the first of them.
  return all.filter((ghost, position) => !all.slice(0, position).some((earlier) => Math.hypot(earlier.x - ghost.x, earlier.y - ghost.y) < radius * 0.8))
})

function place(parent: number, angle: number, typeId: number) {
  if (store.addDotAt(parent, angle, typeId)) store.notice = null
}

function onGhostClick(ghost: Ghost) {
  if (store.armedType === null) {
    store.error = 'Pick a dot type in the palette first, then click a highlighted place (or drag the type onto it).'
    return
  }
  place(ghost.parent, ghost.angle, store.armedType)
}

function onDotClick(index: number) {
  if (store.armedType !== null && placingType.value) {
    const slots = slotsAround(genome.value.body, store.layout, index, catalog.value, placingType.value.radius)
    const spot = slots.find((slot) => slot.state === 'free')
    if (spot) {
      place(index, spot.angle, store.armedType)
      return
    }
    store.error = 'There is no free place around that dot.'
  }
  store.selectedNode = index
  store.selectedWire = null
}

function addToSelected(typeId: number) {
  const type = catalog.value.dotTypes.find((candidate) => candidate.id === typeId)!
  const slot = slotsAround(genome.value.body, store.layout, store.selectedNode, catalog.value, type.radius).find((candidate) => candidate.state === 'free')
  if (!slot) {
    store.error = 'There is no free place around the selected dot: select another dot.'
    return
  }
  place(store.selectedNode, slot.angle, typeId)
}

// ---------------------------------------------------------------- dragging a palette bar
/** Time stamp of the pointer-up that ended the last bar drag: the click the browser may send in the same burst must not also arm the bar. */
let lastDragEndStamp = -1000
let dragOrigin = { x: 0, y: 0 }

function onBarPointerDown(event: PointerEvent, typeId: number) {
  if (event.button !== 0) return
  dragOrigin = { x: event.clientX, y: event.clientY }
  drag.value = { typeId, x: event.clientX, y: event.clientY, moved: false }
  window.addEventListener('pointermove', onDragMove)
  window.addEventListener('pointerup', onDragEnd, { once: true })
}

function onDragMove(event: PointerEvent) {
  if (!drag.value) return
  drag.value = { ...drag.value, x: event.clientX, y: event.clientY, moved: drag.value.moved || Math.hypot(event.clientX - dragOrigin.x, event.clientY - dragOrigin.y) > 5 }
  if (!drag.value.moved) return
  const element = document.elementFromPoint(event.clientX, event.clientY)
  const slot = element?.closest('[data-slot-key]')
  const dot = element?.closest('[data-dot-index]')
  dropTarget.value = slot ? `slot:${slot.getAttribute('data-slot-key')}` : dot ? `dot:${dot.getAttribute('data-dot-index')}` : null
}

function onDragEnd(event: PointerEvent) {
  stopListening()
  const finished = drag.value
  drag.value = null
  dropTarget.value = null
  if (!finished?.moved) return
  lastDragEndStamp = event.timeStamp

  const element = document.elementFromPoint(event.clientX, event.clientY)
  const slotElement = element?.closest('[data-slot-key]')
  const dotElement = element?.closest('[data-dot-index]')
  if (slotElement) {
    const [parent, slot] = slotElement.getAttribute('data-slot-key')!.split(':').map(Number) as [number, number]
    const ghost = ghosts.value.find((candidate) => candidate.parent === parent && candidate.slot === slot)
    if (ghost) place(parent, ghost.angle, finished.typeId)
  } else if (dotElement) {
    const parent = Number(dotElement.getAttribute('data-dot-index'))
    const type = catalog.value.dotTypes.find((candidate) => candidate.id === finished.typeId)!
    const point = toDesign(event.clientX, event.clientY)
    const slot = nearestFreeSlot(slotsAround(genome.value.body, store.layout, parent, catalog.value, type.radius), point.x, point.y)
    if (slot) place(parent, slot.angle, finished.typeId)
    else store.error = 'There is no free place around that dot.'
  } else {
    store.error = 'Drop the dot type on a dot or on one of the highlighted places.'
  }
}

function stopListening() {
  window.removeEventListener('pointermove', onDragMove)
  window.removeEventListener('pointermove', onPanMove)
}

function onBarClick(event: MouseEvent, typeId: number) {
  if (Math.abs(event.timeStamp - lastDragEndStamp) < 20) return
  // A keyboard activation (Enter on a focused bar) has no pointer: it adds the dot to the selected dot's next free place right away.
  if (event.detail === 0) addToSelected(typeId)
  else store.armedType = store.armedType === typeId ? null : typeId
}

// ---------------------------------------------------------------- keyboard on the drawing
function onCanvasKeys(event: KeyboardEvent) {
  if (event.key === 'Delete' || event.key === 'Backspace') {
    event.preventDefault()
    removeSelected()
  } else if (event.key === 'Escape') {
    store.armedType = null
  } else if (event.key === '0') fit()
  else if (event.key === '+' || event.key === '=') zoomAt(1.2)
  else if (event.key === '-') zoomAt(1 / 1.2)
}

// ---------------------------------------------------------------- the selected dot
const selected = computed(() => typeOfDot(store.selectedNode))
const selectedGene = computed(() => genome.value.body[store.selectedNode]!)
const isCore = computed(() => store.selectedNode === 0)
const branchSize = computed(() => subtreeOf(genome.value.body, store.selectedNode).length)
const confirmingRemove = ref(false)
const canMirror = computed(() => {
  const index = store.selectedNode
  return index > 0 && mirrorIndexOf(genome.value.body, index) !== index
})

function removeSelected() {
  if (isCore.value) {
    store.error = 'The core cannot be removed.'
    return
  }
  if (branchSize.value > 1 && !confirmingRemove.value) {
    confirmingRemove.value = true
    return
  }
  confirmingRemove.value = false
  store.removeNode(store.selectedNode)
}
watch(() => store.selectedNode, () => (confirmingRemove.value = false))

const angleDegrees = computed(() => Math.round(radiansToDegrees(selectedGene.value.angle) * 10) / 10)
function onAngleChange(event: Event) {
  const input = event.target as HTMLInputElement
  const value = Number(input.value)
  if (!Number.isFinite(value) || !store.setNodeAngleDegrees(store.selectedNode, value)) input.value = String(angleDegrees.value)
}
function onTypeChange(event: Event) {
  const typeId = Number((event.target as HTMLSelectElement).value)
  store.setNodeType(store.selectedNode, typeId)
}

// ---------------------------------------------------------------- right-click menus
function addItems(parent: number, angle: number | null): MenuItem[] {
  return placeable.value.map((type) => {
    const slot =
      angle === null
        ? slotsAround(genome.value.body, store.layout, parent, catalog.value, type.radius).find((candidate) => candidate.state === 'free')
        : null
    return {
      id: `add-${type.name}`,
      label: `Add ${kindOf(type).label}`,
      icon: kindOf(type).icon,
      disabled: angle === null && !slot,
      run: () => place(parent, angle ?? slot!.angle, type.id),
    }
  })
}

function dotMenu(event: MouseEvent, index: number) {
  store.selectedNode = index
  store.selectedWire = null
  menu.open(
    event,
    tidy([
      ...addItems(index, null),
      { id: 'duplicate', label: 'Duplicate branch', icon: 'copy', disabled: index === 0, separatorBefore: true, run: () => store.duplicateNode(index) },
      { id: 'mirror', label: 'Mirror branch', icon: 'flipHorizontal', disabled: index === 0 || mirrorIndexOf(genome.value.body, index) === index, run: () => store.mirrorNode(index) },
      { id: 'delete', label: subtreeOf(genome.value.body, index).length > 1 ? 'Delete with what hangs on it' : 'Delete', icon: 'trash', shortcut: 'Del', danger: true, disabled: index === 0, separatorBefore: true, run: () => store.removeNode(index) },
    ]),
  )
}

function ghostMenu(event: MouseEvent, ghost: Ghost) {
  menu.open(event, tidy(addItems(ghost.parent, ghost.angle).map((item) => ({ ...item, label: `${item.label} here` }))))
}

function backgroundMenu(event: MouseEvent) {
  menu.open(
    event,
    tidy([
      { id: 'undo', label: 'Undo', icon: 'undo', shortcut: shortcut('Z'), disabled: !store.canUndo, run: () => store.undo() },
      { id: 'redo', label: 'Redo', icon: 'redo', shortcut: shortcut('Shift+Z'), disabled: !store.canRedo, run: () => store.redo() },
      { id: 'mirror-toggle', label: store.mirror ? 'Mirror placement: turn off' : 'Mirror placement: turn on', icon: 'flipHorizontal', separatorBefore: true, run: () => (store.mirror = !store.mirror) },
      { id: 'select-core', label: 'Select the core', icon: 'target', run: () => (store.selectedNode = 0) },
      { id: 'fit', label: 'Fit view', icon: 'maximize', shortcut: '0', separatorBefore: true, run: fit },
    ]),
  )
}

const dotLabel = (index: number) => `Dot ${index}: ${labelOf(typeOfDot(index).name)}`
defineExpose({ fit })
</script>

<template>
  <div class="grid min-h-0 flex-1 grid-cols-[190px_minmax(0,1fr)] gap-3" data-testid="body-editor">
    <!-- palette -->
    <section class="flex min-h-0 flex-col gap-2 overflow-y-auto rounded-card border border-border bg-surface p-2.5 shadow-card" data-testid="palette">
      <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold">
        <AppIcon name="box" :size="14" class="text-accent" />
        Dot types
        <span class="ml-auto text-[11px] font-normal text-muted" data-testid="dot-count">{{ genome.body.length }} / {{ catalog.limits.maximumBodyDots }}</span>
      </h2>
      <p class="m-0 text-[10.5px] leading-snug text-muted" title="Enter on a focused bar adds it to the selected dot">Drag a bar onto a highlighted place, or click it and then a dot.</p>
      <button
        type="button"
        data-testid="mirror-toggle"
        :aria-pressed="store.mirror"
        class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
        :class="store.mirror ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
        title="Mirror placement: every dot you add also gets its twin on the other side of the body"
        @click="store.mirror = !store.mirror"
      >
        <AppIcon name="flipHorizontal" :size="13" />
        Mirror placement
      </button>
      <ul class="m-0 flex list-none flex-col gap-1 p-0">
        <li v-for="type in placeable" :key="type.id">
          <button
            type="button"
            :data-testid="`palette-${type.name}`"
            :aria-pressed="store.armedType === type.id"
            class="flex w-full touch-none select-none items-center gap-2 rounded-lg border px-2 py-1 text-left hover:bg-surface-hover"
            :class="store.armedType === type.id ? 'border-accent-border bg-accent-soft' : 'border-border-subtle bg-surface-muted'"
            :title="`${type.description}\nBuild cost ${type.buildCost}, upkeep ${type.upkeepPerSecond.toFixed(4)}/s`"
            @pointerdown="onBarPointerDown($event, type.id)"
            @click="onBarClick($event, type.id)"
          >
            <span class="grid h-6 w-6 shrink-0 place-items-center rounded-full border border-border" :style="{ background: colorOf(type.name) }">
              <AppIcon :name="kindOf(type).icon" :size="12" class="text-black/70" />
            </span>
            <span class="min-w-0 flex-1">
              <span class="block truncate text-[12px] font-semibold">{{ kindOf(type).label }}</span>
              <span class="block truncate text-[10.5px] text-muted">
                cost {{ type.buildCost }}<template v-if="type.inputChannels"> · {{ type.inputChannels }} in</template><template v-if="type.outputChannels"> · {{ type.outputChannels }} out</template>
              </span>
            </span>
          </button>
        </li>
      </ul>
    </section>

    <!-- drawing + inspector -->
    <div class="flex min-h-0 flex-col gap-2">
      <div
        ref="frame"
        class="relative min-h-0 flex-1 overflow-hidden rounded-card border border-border bg-surface-subtle"
        data-testid="body-canvas-frame"
        tabindex="0"
        aria-label="Body drawing. Delete removes the selected dot, Escape puts the chosen dot type down, 0 fits the view, plus and minus zoom, drag the background to pan, scroll to zoom."
        @keydown="onCanvasKeys"
      >
        <svg
          ref="canvas"
          class="absolute inset-0 h-full w-full"
          :class="drag?.moved ? 'cursor-grabbing' : store.armedType !== null ? 'cursor-copy' : 'cursor-grab'"
          data-testid="body-canvas"
          :data-dot-count="genome.body.length"
          :data-armed="store.armedType ?? ''"
          @wheel.prevent="onWheel"
          @pointerdown="onBackgroundPointerDown"
          @contextmenu="backgroundMenu"
        >
          <rect data-background x="0" y="0" width="100%" height="100%" fill="transparent" />
          <g :transform="worldTransform">
            <line
              v-for="(gene, index) in genome.body"
              v-show="index > 0"
              :key="`bond-${index}`"
              :x1="store.layout[gene.parentIndex]?.x ?? 0"
              :y1="store.layout[gene.parentIndex]?.y ?? 0"
              :x2="store.layout[index]!.x"
              :y2="store.layout[index]!.y"
              stroke="var(--muted-strong)"
              stroke-width="0.3"
              stroke-linecap="round"
              pointer-events="none"
            />

            <g
              v-for="ghost in ghosts"
              :key="ghost.key"
              :data-slot-key="ghost.key"
              :data-testid="`slot-${ghost.parent}-${ghost.slot}`"
              data-icon-exempt="a place in the drawing: it is activated like the dot type bars (drop or click)"
              tabindex="0"
              role="button"
              :aria-label="`Free place ${ghost.slot + 1} around dot ${ghost.parent}`"
              class="cursor-pointer outline-none"
              @click.stop="onGhostClick(ghost)"
              @keydown.enter.space.prevent.stop="onGhostClick(ghost)"
              @contextmenu.prevent.stop="ghostMenu($event, ghost)"
            >
              <circle
                :cx="ghost.x"
                :cy="ghost.y"
                :r="ghost.radius * 0.9"
                fill="var(--accent-soft)"
                :fill-opacity="dropTarget === `slot:${ghost.key}` ? 1 : 0.45"
                stroke="var(--accent)"
                stroke-width="0.18"
                stroke-dasharray="0.5 0.4"
              />
              <path :d="`M ${ghost.x - 0.35} ${ghost.y} H ${ghost.x + 0.35} M ${ghost.x} ${ghost.y - 0.35} V ${ghost.y + 0.35}`" stroke="var(--accent)" stroke-width="0.18" stroke-linecap="round" />
            </g>

            <g
              v-for="(gene, index) in genome.body"
              :key="`dot-${index}`"
              :data-dot-index="index"
              :data-testid="`dot-${index}`"
              :data-type="typeOfDot(index).name"
              :data-selected="store.selectedNode === index"
              data-icon-exempt="a dot of the drawing: its type is shown by colour and by the inspector's icon"
              tabindex="0"
              role="button"
              :aria-label="dotLabel(index)"
              :aria-pressed="store.selectedNode === index"
              class="cursor-pointer outline-none [&:focus-visible>circle:first-child]:stroke-[var(--accent)]"
              @click.stop="onDotClick(index)"
              @keydown.enter.space.prevent.stop="onDotClick(index)"
              @contextmenu.prevent.stop="dotMenu($event, index)"
            >
              <circle
                :cx="store.layout[index]!.x"
                :cy="store.layout[index]!.y"
                :r="store.layout[index]!.radius"
                :fill="colorOf(typeOfDot(index).name)"
                :stroke="store.selectedNode === index ? 'var(--accent)' : dropTarget === `dot:${index}` ? 'var(--success)' : 'var(--text-secondary)'"
                :stroke-width="store.selectedNode === index || dropTarget === `dot:${index}` ? 0.3 : 0.12"
              />
              <line
                :x1="store.layout[index]!.x"
                :y1="store.layout[index]!.y"
                :x2="store.layout[index]!.x + Math.cos(store.layout[index]!.worldAngle) * store.layout[index]!.radius * 0.85"
                :y2="store.layout[index]!.y + Math.sin(store.layout[index]!.worldAngle) * store.layout[index]!.radius * 0.85"
                stroke="rgba(0,0,0,0.45)"
                stroke-width="0.22"
                stroke-linecap="round"
                pointer-events="none"
              />
              <text
                :x="store.layout[index]!.x"
                :y="store.layout[index]!.y + 0.3"
                text-anchor="middle"
                font-size="0.85"
                font-weight="700"
                fill="rgba(0,0,0,0.6)"
                pointer-events="none"
              >
                {{ index }}
              </text>
            </g>
          </g>
        </svg>

        <div class="absolute left-2 top-2 flex items-center gap-1.5">
          <button
            type="button"
            data-testid="body-fit"
            class="grid h-7 w-7 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
            title="Fit view (0)"
            aria-label="Fit view"
            @click="fit"
          >
            <AppIcon name="maximize" :size="14" />
          </button>
          <button
            type="button"
            data-testid="body-zoom-in"
            class="grid h-7 w-7 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
            title="Zoom in (+)"
            aria-label="Zoom in"
            @click="zoomAt(1.2)"
          >
            <AppIcon name="plus" :size="14" />
          </button>
          <button
            type="button"
            data-testid="body-zoom-out"
            class="grid h-7 w-7 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
            title="Zoom out (−)"
            aria-label="Zoom out"
            @click="zoomAt(1 / 1.2)"
          >
            <AppIcon name="minus" :size="14" />
          </button>
        </div>
        <p
          v-if="armedType"
          class="pointer-events-none absolute bottom-2 left-2 m-0 inline-flex items-center gap-1.5 rounded-full border border-accent-border bg-accent-soft px-2.5 py-1 text-[11px] font-semibold text-accent"
          data-testid="armed-hint"
        >
          <AppIcon :name="DOT_KINDS[armedType.name as DotTypeName].icon" :size="12" />
          Placing {{ labelOf(armedType.name) }}: click a dot or a highlighted place. Escape stops.
        </p>
      </div>

      <!-- inspector of the selected dot -->
      <section class="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-card border border-border bg-surface px-3 py-2 shadow-card" data-testid="dot-inspector">
        <div class="flex min-w-0 items-center gap-2">
          <span class="grid h-7 w-7 shrink-0 place-items-center rounded-full border border-border" :style="{ background: colorOf(selected.name) }">
            <AppIcon :name="DOT_KINDS[selected.name as DotTypeName].icon" :size="13" class="text-black/70" />
          </span>
          <div class="min-w-0">
            <p class="m-0 text-[13px] font-semibold" data-testid="inspector-title">Dot {{ store.selectedNode }} · {{ labelOf(selected.name) }}</p>
            <p class="m-0 max-w-[260px] truncate text-[11px] text-muted" :title="selected.description">{{ selected.description }}</p>
          </div>
        </div>

        <label class="relative">
          <span class="sr-only">Type of the selected dot</span>
          <AppIcon name="box" :size="13" class="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 text-muted" />
          <select
            data-testid="inspector-type"
            :disabled="isCore"
            :value="selectedGene.dotType"
            class="h-[32px] appearance-none rounded-lg border border-control-border bg-surface pl-8 pr-7 text-[12px] outline-none focus-visible:ring-2 focus-visible:ring-accent disabled:opacity-50"
            @change="onTypeChange"
          >
            <option v-if="isCore" :value="selectedGene.dotType">Core</option>
            <option v-for="type in placeable" :key="type.id" :value="type.id">{{ labelOf(type.name) }}</option>
          </select>
          <AppIcon name="chevron-down" :size="12" class="pointer-events-none absolute right-2.5 top-1/2 -translate-y-1/2 text-muted" />
        </label>

        <label class="relative">
          <span class="sr-only">Angle in degrees around its parent</span>
          <AppIcon name="refresh" :size="13" class="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 text-muted" />
          <input
            data-testid="inspector-angle"
            type="number"
            step="15"
            :disabled="isCore"
            :value="angleDegrees"
            title="Angle in degrees around its parent (0 = straight ahead of the parent's facing)"
            class="h-[32px] w-[96px] rounded-lg border border-control-border bg-surface pl-8 pr-1 text-[12px] outline-none focus-visible:ring-2 focus-visible:ring-accent disabled:opacity-50"
            @change="onAngleChange"
          />
        </label>

        <div class="ml-auto flex items-center gap-1.5">
          <button
            type="button"
            data-testid="inspector-duplicate"
            :disabled="isCore"
            class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover disabled:opacity-50"
            title="Copy this dot and what hangs on it to the next free place of its parent"
            @click="store.duplicateNode(store.selectedNode)"
          >
            <AppIcon name="copy" :size="13" />
            Duplicate
          </button>
          <button
            type="button"
            data-testid="inspector-mirror"
            :disabled="!canMirror"
            class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover disabled:opacity-50"
            title="Copy this dot and what hangs on it to the other side of the body"
            @click="store.mirrorNode(store.selectedNode)"
          >
            <AppIcon name="flipHorizontal" :size="13" />
            Mirror
          </button>
          <button
            type="button"
            data-testid="inspector-delete"
            :disabled="isCore"
            class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold disabled:opacity-50"
            :class="confirmingRemove ? 'border-danger-border bg-danger-bg text-danger' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
            :title="confirmingRemove ? `Press again: removes ${branchSize} dots` : 'Delete this dot (Del)'"
            @click="removeSelected"
            @blur="confirmingRemove = false"
          >
            <AppIcon name="trash" :size="13" />
            {{ confirmingRemove ? `Remove ${branchSize} dots?` : 'Delete' }}
          </button>
        </div>
      </section>
    </div>

    <!-- the dot type bar being dragged -->
    <div
      v-if="drag?.moved"
      class="pointer-events-none fixed z-50 flex items-center gap-2 rounded-lg border border-accent-border bg-surface px-2 py-1 text-[12px] font-semibold shadow-card"
      :style="{ left: `${drag.x + 10}px`, top: `${drag.y + 10}px` }"
      data-testid="drag-ghost"
    >
      <AppIcon :name="DOT_KINDS[dotTypeById(catalog, drag.typeId).name as DotTypeName].icon" :size="13" />
      {{ labelOf(dotTypeById(catalog, drag.typeId).name) }}
    </div>
    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" label="Body" @close="menu.close" />
  </div>
</template>
