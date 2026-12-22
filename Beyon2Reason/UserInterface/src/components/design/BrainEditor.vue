<script setup lang="ts">
/**
 * The Brain tab: a wiring diagram. Inputs (what the sensing dots tell the brain) on the left, hidden neurons in the middle, outputs
 * (what the moving dots do) on the right. Draw a wire by dragging from one port to another, or click a port and then another (Enter works the same).
 * Click a wire to set its weight. Presets wire the usual behaviours in one click. All rules live in helpers/creatureDesign.ts and brainPresets.ts.
 */
import { computed, ref } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { tidy, type MenuItem } from '@/components/context-menu/contextMenu'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import { PRESETS, presetProblem, type PresetId } from '@/helpers/brainPresets'
import { channelOfNeuron, countOfType, dotTypeById, maximumHiddenNeurons, nodeOfNeuron, portGroups, type Port } from '@/helpers/creatureDesign'
import { DOT_KINDS, type DotTypeName } from '@/helpers/evolutionKinds'
import { useCreatureDesignerStore } from '@/stores/creatureDesigner'

const store = useCreatureDesignerStore()
const menu = useContextMenu()
const catalog = computed(() => store.catalog!)
const genome = computed(() => store.genome!)

const PRESET_ICONS: Record<PresetId, IconName> = { chaseFood: 'drumstick', chaseOther: 'crosshair', fleeOther: 'move', wander: 'activity' }

// ---------------------------------------------------------------- geometry: everything is placed by arithmetic, no measuring
const PORT_RADIUS = 6
const ROW = 20
const INPUT_LEFT = 24
const MATRIX_LEFT = 92
const HIDDEN_X = 380
const OUTPUT_X = 640
const WIDTH = 760
const TOP = 16

interface PlacedPort {
  port: Port
  x: number
  y: number
  label: string
  key: string
}
interface Block {
  title: string
  icon: IconName
  y: number
  caption?: string[]
}

const layout = computed(() => {
  const ports: PlacedPort[] = []
  const inputBlocks: Block[] = []
  const outputBlocks: Block[] = []
  const className = catalog.value.classNames
  const sectorCount = catalog.value.radarSectorCount
  const groupTitle = (nodeIndex: number, name: string) => `${DOT_KINDS[name as DotTypeName].label} (dot ${nodeIndex})`
  const iconOf = (name: string) => DOT_KINDS[name as DotTypeName].icon

  let y = TOP
  for (const group of portGroups(genome.value, catalog.value, true)) {
    inputBlocks.push({ title: groupTitle(group.nodeIndex, group.typeName), icon: iconOf(group.typeName), y, caption: group.typeName === 'radar' ? className : undefined })
    y += group.typeName === 'radar' ? ROW : ROW + 8 // the title needs room above the first port
    if (group.typeName === 'radar') {
      y += ROW // the class column headers
      for (const channel of group.channels) {
        const sector = Math.floor(channel.channel / className.length)
        const classIndex = channel.channel % className.length
        ports.push({ port: { kind: 'input', id: channel.id }, x: MATRIX_LEFT + classIndex * ROW * 1.5, y: y + sector * ROW, label: `${groupTitle(group.nodeIndex, group.typeName)} · ${channel.label}`, key: `in-${channel.id}` })
      }
      y += sectorCount * ROW
    } else {
      for (const channel of group.channels) {
        ports.push({ port: { kind: 'input', id: channel.id }, x: MATRIX_LEFT + 30, y, label: `${groupTitle(group.nodeIndex, group.typeName)} · ${channel.label}`, key: `in-${channel.id}` })
        y += ROW
      }
    }
    y += ROW * 0.8
  }
  const inputsBottom = y

  y = TOP
  for (let hidden = 0; hidden < genome.value.hiddenNeuronCount; hidden++) {
    ports.push({ port: { kind: 'hidden', id: hidden }, x: HIDDEN_X, y: y + ROW, label: `Hidden neuron ${hidden + 1}`, key: `hidden-${hidden}` })
    y += ROW * 1.6
  }
  const hiddenBottom = y + ROW

  y = TOP
  for (const group of portGroups(genome.value, catalog.value, false)) {
    outputBlocks.push({ title: groupTitle(group.nodeIndex, group.typeName), icon: iconOf(group.typeName), y })
    y += ROW + 8
    for (const channel of group.channels) {
      ports.push({ port: { kind: 'output', id: channel.id }, x: OUTPUT_X, y, label: `${groupTitle(group.nodeIndex, group.typeName)} · ${channel.label}`, key: `out-${channel.id}` })
      y += ROW * 1.3
    }
    y += ROW * 0.8
  }
  return { ports, inputBlocks, outputBlocks, height: Math.max(inputsBottom, hiddenBottom, y) + TOP }
})

const portByKey = (kind: Port['kind'], id: number) => layout.value.ports.find((candidate) => candidate.port.kind === kind && candidate.port.id === id)
const portKey = (port: Port) => `${port.kind}-${port.id}`

interface PlacedWire {
  index: number
  path: string
  weight: number
  width: number
  hasEnds: boolean
}

const wires = computed<PlacedWire[]>(() =>
  genome.value.connections.map((connection, index) => {
    const from = portByKey(connection.sourceIsHidden ? 'hidden' : 'input', connection.sourceId)
    const to = portByKey(connection.targetIsOutput ? 'output' : 'hidden', connection.targetId)
    const width = Math.min(6, 1 + Math.abs(connection.weight) * 0.5)
    if (!from || !to) return { index, path: '', weight: connection.weight, width, hasEnds: false }
    return { index, path: curve(from.x, from.y, to.x, to.y), weight: connection.weight, width, hasEnds: true }
  }),
)

function curve(fromX: number, fromY: number, toX: number, toY: number): string {
  const reach = Math.max(50, Math.abs(toX - fromX) / 2)
  return `M ${fromX} ${fromY} C ${fromX + reach} ${fromY}, ${toX - reach} ${toY}, ${toX} ${toY}`
}

const usedPorts = computed(() => {
  const used = new Set<string>()
  for (const connection of genome.value.connections) {
    used.add(`${connection.sourceIsHidden ? 'hidden' : 'input'}-${connection.sourceId}`)
    used.add(`${connection.targetIsOutput ? 'output' : 'hidden'}-${connection.targetId}`)
  }
  return used
})

// ---------------------------------------------------------------- drawing a wire
const svg = ref<SVGSVGElement | null>(null)
const dragging = ref<{ from: PlacedPort; x: number; y: number; moved: boolean } | null>(null)
const hoverKey = ref<string | null>(null)
/** Time stamp of the pointer-up that ended the last wire drag: the click the browser may send in the same burst must not also start a wire. */
let lastDragEndStamp = -1000

function pointOf(event: PointerEvent): { x: number; y: number } {
  // The drawing scales to the width of its frame: convert from screen pixels back to drawing units.
  const box = svg.value!.getBoundingClientRect()
  const unitsPerPixel = WIDTH / box.width
  return { x: (event.clientX - box.left) * unitsPerPixel, y: (event.clientY - box.top) * unitsPerPixel }
}

function onPortPointerDown(event: PointerEvent, placed: PlacedPort) {
  if (event.button !== 0) return
  dragging.value = { from: placed, ...pointOf(event), moved: false }
  window.addEventListener('pointermove', onDragMove)
  window.addEventListener('pointerup', onDragEnd, { once: true })
}

function portUnder(event: PointerEvent): PlacedPort | null {
  const key = document.elementFromPoint(event.clientX, event.clientY)?.closest('[data-port-key]')?.getAttribute('data-port-key')
  return layout.value.ports.find((candidate) => candidate.key === key) ?? null
}

function onDragMove(event: PointerEvent) {
  if (!dragging.value) return
  const point = pointOf(event)
  dragging.value = { ...dragging.value, ...point, moved: dragging.value.moved || Math.hypot(point.x - dragging.value.from.x, point.y - dragging.value.from.y) > 6 }
  hoverKey.value = portUnder(event)?.key ?? null
}

function onDragEnd(event: PointerEvent) {
  window.removeEventListener('pointermove', onDragMove)
  const finished = dragging.value
  dragging.value = null
  hoverKey.value = null
  if (!finished?.moved) return
  lastDragEndStamp = event.timeStamp
  const target = portUnder(event)
  if (target && target.key !== finished.from.key) store.connect(finished.from.port, target.port)
  else if (!target) store.error = 'Drop the wire on a port.'
}

/** Click (or Enter) on a port: the first one starts a wire, the second ends it. */
function onPortClick(placed: PlacedPort, event?: MouseEvent) {
  if (event && Math.abs(event.timeStamp - lastDragEndStamp) < 20) return
  const pending = store.pendingPort
  if (!pending) {
    store.pendingPort = placed.port
    return
  }
  if (portKey(pending) === placed.key) {
    store.pendingPort = null
    return
  }
  const from = pending
  store.pendingPort = null
  store.connect(from, placed.port)
}

function selectWire(index: number) {
  store.selectedWire = index
  store.pendingPort = null
}

// ---------------------------------------------------------------- the selected wire
const wire = computed(() => (store.selectedWire === null ? null : genome.value.connections[store.selectedWire] ?? null))
const limit = computed(() => catalog.value.limits.maximumConnectionWeight)

function endLabel(id: number, hidden: boolean, output: boolean): string {
  if (hidden) return `Hidden neuron ${id + 1}`
  const node = nodeOfNeuron(catalog.value, id)
  const type = dotTypeById(catalog.value, genome.value.body[node]!.dotType)
  const group = portGroups(genome.value, catalog.value, !output).find((candidate) => candidate.nodeIndex === node)
  const channel = group?.channels.find((candidate) => candidate.channel === channelOfNeuron(catalog.value, id))
  return `${DOT_KINDS[type.name as DotTypeName].label} (dot ${node}) · ${channel?.label ?? ''}`
}
const wireFrom = computed(() => (wire.value ? endLabel(wire.value.sourceId, wire.value.sourceIsHidden, false) : ''))
const wireTo = computed(() => (wire.value ? endLabel(wire.value.targetId, !wire.value.targetIsOutput, true) : ''))

function onWeightInput(event: Event) {
  if (store.selectedWire !== null) store.setWireWeight(store.selectedWire, Number((event.target as HTMLInputElement).value))
}

// ---------------------------------------------------------------- numbers
const hasBrain = computed(() => countOfType(genome.value, catalog.value, 'brain') > 0)
const hiddenLimit = computed(() => maximumHiddenNeurons(genome.value, catalog.value))
const presetReason = (id: PresetId) => presetProblem(id, genome.value, catalog.value)
const hasAnyPort = computed(() => layout.value.ports.length > 0)

// ---------------------------------------------------------------- right-click menus
const presetItems = (): MenuItem[] =>
  PRESETS.map((preset, position) => ({
    id: `preset-${preset.id}`,
    label: preset.label,
    icon: PRESET_ICONS[preset.id],
    disabled: presetReason(preset.id) !== null,
    separatorBefore: position === 0,
    run: () => store.usePreset(preset.id),
  }))

function wireMenu(event: MouseEvent, index: number) {
  selectWire(index)
  menu.open(event, [
    { id: 'flip', label: 'Flip the sign', icon: 'shuffle', run: () => store.setWireWeight(index, -genome.value.connections[index]!.weight) },
    { id: 'reset', label: 'Set weight to 1', icon: 'refresh', run: () => store.setWireWeight(index, 1) },
    { id: 'delete', label: 'Delete this wire', icon: 'trash', shortcut: 'Del', danger: true, separatorBefore: true, run: () => store.deleteWire(index) },
  ])
}

function portMenu(event: MouseEvent, placed: PlacedPort) {
  const touching = genome.value.connections.flatMap((connection, index) =>
    (!connection.sourceIsHidden && placed.port.kind === 'input' && connection.sourceId === placed.port.id) ||
    (connection.sourceIsHidden && placed.port.kind === 'hidden' && connection.sourceId === placed.port.id) ||
    (connection.targetIsOutput && placed.port.kind === 'output' && connection.targetId === placed.port.id) ||
    (!connection.targetIsOutput && placed.port.kind === 'hidden' && connection.targetId === placed.port.id)
      ? [index]
      : [],
  )
  const pending = store.pendingPort
  menu.open(
    event,
    tidy([
      pending && portKey(pending) !== placed.key
        ? { id: 'finish', label: 'Finish the wire here', icon: 'plug', run: () => onPortClick(placed) }
        : { id: 'start', label: pending ? 'Cancel the wire' : 'Start a wire here', icon: 'plug', run: () => (store.pendingPort = pending ? null : placed.port) },
      {
        id: 'remove-wires',
        label: `Delete its ${touching.length} wire${touching.length === 1 ? '' : 's'}`,
        icon: 'trash',
        danger: true,
        disabled: touching.length === 0,
        separatorBefore: true,
        run: () => {
          let next = genome.value
          for (const index of [...touching].reverse()) next = { ...next, connections: next.connections.filter((_, position) => position !== index) }
          store.change(next)
          store.selectedWire = null
        },
      },
    ]),
  )
}

function backgroundMenu(event: MouseEvent) {
  menu.open(
    event,
    tidy([
      { id: 'add-hidden', label: 'Add a hidden neuron', icon: 'plus', disabled: genome.value.hiddenNeuronCount >= hiddenLimit.value, run: () => store.addHidden() },
      { id: 'remove-hidden', label: 'Remove the last hidden neuron', icon: 'minus', disabled: genome.value.hiddenNeuronCount === 0, run: () => store.removeHidden() },
      ...presetItems(),
      { id: 'clear', label: 'Clear the brain', icon: 'eraser', danger: true, disabled: genome.value.connections.length === 0, separatorBefore: true, run: () => store.clearBrain() },
    ]),
  )
}

function onKeys(event: KeyboardEvent) {
  if ((event.key === 'Delete' || event.key === 'Backspace') && store.selectedWire !== null) {
    event.preventDefault()
    store.deleteWire(store.selectedWire)
  } else if (event.key === 'Escape') store.pendingPort = null
}
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col gap-2" data-testid="brain-editor" @keydown="onKeys">
    <!-- toolbar -->
    <div class="flex flex-wrap items-center gap-1.5" data-testid="brain-toolbar">
      <span class="inline-flex items-center gap-1.5 text-[12px] font-semibold text-text-secondary"><AppIcon name="wand" :size="13" class="text-accent" /> Presets</span>
      <button
        v-for="preset in PRESETS"
        :key="preset.id"
        type="button"
        :data-testid="`preset-${preset.id}`"
        :disabled="presetReason(preset.id) !== null"
        class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover disabled:opacity-50"
        :title="presetReason(preset.id) ?? preset.hint"
        @click="store.usePreset(preset.id)"
      >
        <AppIcon :name="PRESET_ICONS[preset.id]" :size="13" />
        {{ preset.label }}
      </button>
      <button
        type="button"
        data-testid="brain-clear"
        :disabled="genome.connections.length === 0 && genome.hiddenNeuronCount === 0"
        class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover disabled:opacity-50"
        title="Remove every wire and hidden neuron (undo brings them back)"
        @click="store.clearBrain()"
      >
        <AppIcon name="eraser" :size="13" />
        Clear
      </button>

      <span class="mx-1 h-5 w-px bg-border" aria-hidden="true" />

      <span class="inline-flex items-center gap-1.5 text-[12px] font-semibold text-text-secondary"><AppIcon name="network" :size="13" class="text-accent" /> Hidden</span>
      <button
        type="button"
        data-testid="hidden-remove"
        :disabled="genome.hiddenNeuronCount === 0"
        class="grid h-[30px] w-[30px] place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover disabled:opacity-50"
        title="Remove the last hidden neuron"
        aria-label="Remove the last hidden neuron"
        @click="store.removeHidden()"
      >
        <AppIcon name="minus" :size="13" />
      </button>
      <span class="min-w-[44px] text-center text-[12px] font-semibold tabular-nums" data-testid="hidden-count" :title="`Allowed: ${catalog.hiddenNeuronsPerBrainDot} for each brain dot, at most ${catalog.limits.maximumHiddenNeurons}`">
        {{ genome.hiddenNeuronCount }} / {{ hiddenLimit }}
      </span>
      <button
        type="button"
        data-testid="hidden-add"
        :disabled="genome.hiddenNeuronCount >= hiddenLimit"
        class="grid h-[30px] w-[30px] place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover disabled:opacity-50"
        :title="hasBrain ? 'Add a hidden neuron' : 'Hidden neurons need a brain dot (Body tab)'"
        aria-label="Add a hidden neuron"
        @click="store.addHidden()"
      >
        <AppIcon name="plus" :size="13" />
      </button>
      <span class="ml-auto text-[11px] text-muted" data-testid="wire-count">{{ genome.connections.length }} / {{ catalog.limits.maximumConnections }} wires</span>
    </div>

    <p v-if="!hasBrain" class="m-0 flex items-center gap-2 rounded-lg border border-warning-border bg-warning-bg px-3 py-1.5 text-[12px] text-warning" data-testid="brain-no-brain">
      <AppIcon name="alert" :size="13" /> No brain dot yet: add one in the Body tab, or the wires below do nothing and motion dots move at random.
    </p>
    <p v-if="store.pendingPort" class="m-0 flex items-center gap-2 rounded-lg border border-accent-border bg-accent-soft px-3 py-1.5 text-[12px] text-accent" data-testid="brain-pending">
      <AppIcon name="plug" :size="13" /> Wire started: click (or press Enter on) the port it should end at. Escape cancels.
    </p>

    <div class="flex min-h-0 flex-1 flex-col gap-2">
      <div class="min-h-0 flex-1 overflow-auto rounded-card border border-border bg-surface-subtle" data-testid="brain-canvas-frame">
        <p v-if="!hasAnyPort" class="m-0 flex items-center gap-2 p-4 text-[12px] text-muted" data-testid="brain-empty">
          <AppIcon name="info" :size="13" /> This body has no sensing or moving dots yet. Add a radar, a touch sensor or a motion dot in the Body tab.
        </p>
        <svg
          v-else
          ref="svg"
          :viewBox="`0 0 ${WIDTH} ${layout.height}`"
          class="block h-auto w-full min-w-[480px]"
          data-testid="brain-canvas"
          @contextmenu="backgroundMenu"
        >
          <text :x="INPUT_LEFT" y="10" font-size="10" font-weight="700" fill="var(--muted)" pointer-events="none">INPUTS · what it senses</text>
          <text :x="HIDDEN_X - 40" y="10" font-size="10" font-weight="700" fill="var(--muted)" pointer-events="none">HIDDEN · thinking</text>
          <text :x="OUTPUT_X - 60" y="10" font-size="10" font-weight="700" fill="var(--muted)" pointer-events="none">OUTPUTS · what it does</text>

          <g pointer-events="none" font-size="11" fill="var(--text-secondary)">
            <template v-for="block in layout.inputBlocks" :key="`ib-${block.y}`">
              <text :x="INPUT_LEFT" :y="block.y + 14" font-weight="600">{{ block.title }}</text>
              <template v-if="block.caption">
                <text v-for="(name, position) in block.caption" :key="name" :x="MATRIX_LEFT + position * ROW * 1.5" :y="block.y + ROW + 12" font-size="8.5" text-anchor="middle">{{ name === 'ownBody' ? 'own' : name === 'otherKind' ? 'other' : name }}</text>
                <text v-for="sector in catalog.radarSectorCount" :key="sector" :x="MATRIX_LEFT - 18" :y="block.y + ROW * 2 + (sector - 1) * ROW + 4" font-size="9" text-anchor="end">sector {{ sector }}</text>
              </template>
            </template>
            <template v-for="placed in layout.ports.filter((candidate) => candidate.port.kind === 'input' && !candidate.label.includes('sector'))" :key="`il-${placed.key}`">
              <text :x="placed.x - 12" :y="placed.y + 4" text-anchor="end" font-size="10.5">{{ placed.label.split(' · ').pop() }}</text>
            </template>
            <template v-for="block in layout.outputBlocks" :key="`ob-${block.y}`">
              <text :x="OUTPUT_X - 60" :y="block.y + 14" font-weight="600">{{ block.title }}</text>
            </template>
            <template v-for="placed in layout.ports.filter((candidate) => candidate.port.kind === 'output')" :key="`ol-${placed.key}`">
              <text :x="placed.x + 12" :y="placed.y + 4" font-size="10.5">{{ placed.label.split(' · ').pop() }}</text>
            </template>
            <template v-for="placed in layout.ports.filter((candidate) => candidate.port.kind === 'hidden')" :key="`hl-${placed.key}`">
              <text :x="placed.x - 12" :y="placed.y + 4" text-anchor="end" font-size="10.5">#{{ placed.port.id + 1 }}</text>
            </template>
          </g>

          <!-- wires (below the ports) -->
          <g>
            <template v-for="placedWire in wires" :key="`wire-${placedWire.index}`">
              <g
                v-if="placedWire.hasEnds"
                :data-testid="`wire-${placedWire.index}`"
                :data-weight="placedWire.weight"
                :data-selected="store.selectedWire === placedWire.index"
                data-icon-exempt="a wire of the diagram: select it to edit its weight in the panel"
                tabindex="0"
                role="button"
                :aria-label="`Wire ${placedWire.index + 1}, weight ${placedWire.weight}`"
                class="cursor-pointer outline-none [&:focus-visible>path:last-child]:stroke-[var(--accent)]"
                @click.stop="selectWire(placedWire.index)"
                @keydown.enter.space.prevent.stop="selectWire(placedWire.index)"
                @contextmenu.prevent.stop="wireMenu($event, placedWire.index)"
              >
                <path :d="placedWire.path" fill="none" stroke="transparent" stroke-width="12" />
                <path
                  :d="placedWire.path"
                  fill="none"
                  :stroke="placedWire.weight >= 0 ? 'var(--accent)' : 'var(--danger)'"
                  :stroke-width="placedWire.width"
                  :stroke-opacity="store.selectedWire === placedWire.index ? 1 : 0.55"
                  :stroke-dasharray="store.selectedWire === placedWire.index ? '6 3' : undefined"
                  stroke-linecap="round"
                />
              </g>
            </template>
            <path
              v-if="dragging?.moved"
              :d="curve(dragging.from.x, dragging.from.y, dragging.x, dragging.y)"
              fill="none"
              stroke="var(--warning)"
              stroke-width="2.5"
              stroke-dasharray="5 4"
              pointer-events="none"
              data-testid="wire-preview"
            />
          </g>

          <!-- ports -->
          <g
            v-for="placed in layout.ports"
            :key="placed.key"
            :data-port-key="placed.key"
            :data-testid="`port-${placed.key}`"
            data-icon-exempt="a port of the diagram: drag from it, or click it and then another port (Enter works too)"
            tabindex="0"
            role="button"
            :aria-label="`${placed.label}${store.pendingPort && portKey(store.pendingPort) === placed.key ? ' (wire started here)' : ''}`"
            :aria-pressed="!!store.pendingPort && portKey(store.pendingPort) === placed.key"
            class="cursor-crosshair outline-none [&:focus-visible>circle:first-child]:stroke-[var(--accent)] [&:focus-visible>circle:first-child]:stroke-[3]"
            @pointerdown.stop="onPortPointerDown($event, placed)"
            @click.stop="onPortClick(placed, $event)"
            @keydown.enter.space.prevent.stop="onPortClick(placed)"
            @contextmenu.prevent.stop="portMenu($event, placed)"
          >
            <title>{{ placed.label }}</title>
            <circle
              :cx="placed.x"
              :cy="placed.y"
              :r="hoverKey === placed.key ? PORT_RADIUS + 2 : PORT_RADIUS"
              :fill="store.pendingPort && portKey(store.pendingPort) === placed.key ? 'var(--warning)' : usedPorts.has(placed.key) ? 'var(--accent)' : 'var(--surface)'"
              :stroke="hoverKey === placed.key ? 'var(--success)' : 'var(--text-secondary)'"
              stroke-width="1.5"
            />
          </g>
        </svg>
      </div>

      <!-- the selected wire -->
      <aside class="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-card border border-border bg-surface px-3 py-2 shadow-card" data-testid="wire-panel">
        <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold"><AppIcon name="sliders" :size="14" class="text-accent" /> Wire</h2>
        <template v-if="wire">
          <p class="m-0 w-full text-[11.5px] leading-snug text-text-secondary" data-testid="wire-ends"><b>{{ wireFrom }}</b> → <b>{{ wireTo }}</b></p>
          <label class="relative">
            <span class="sr-only">Weight of the selected wire</span>
            <AppIcon name="sliders" :size="13" class="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 text-muted" />
            <input
              data-testid="wire-weight"
              type="number"
              step="0.1"
              :min="-limit"
              :max="limit"
              :value="Math.round(wire.weight * 100) / 100"
              class="h-[32px] w-[96px] rounded-lg border border-control-border bg-surface pl-8 pr-1 text-[13px] outline-none focus-visible:ring-2 focus-visible:ring-accent"
              @input="onWeightInput"
            />
          </label>
          <input
            data-testid="wire-weight-slider"
            type="range"
            step="0.1"
            :min="-limit"
            :max="limit"
            :value="wire.weight"
            aria-label="Weight slider"
            title="Positive (blue) pushes the output up, negative (red) pulls it down. Thicker = stronger. The sum goes through tanh."
            class="w-[180px] accent-[var(--accent)]"
            @input="onWeightInput"
          />
          <button
            type="button"
            data-testid="wire-flip"
            class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover"
            @click="store.setWireWeight(store.selectedWire!, -wire.weight)"
          >
            <AppIcon name="shuffle" :size="13" />
            Flip sign
          </button>
          <button
            type="button"
            data-testid="wire-delete"
            class="inline-flex items-center gap-1.5 rounded-lg border border-danger-border bg-danger-bg px-2.5 py-1.5 text-[12px] font-semibold text-danger"
            @click="store.deleteWire(store.selectedWire!)"
          >
            <AppIcon name="trash" :size="13" />
            Delete
          </button>
        </template>
        <p v-else class="m-0 flex min-w-0 flex-1 items-center gap-2 text-[12px] leading-snug text-muted" data-testid="wire-panel-empty">
          <AppIcon name="info" :size="13" />
          Drag from a port to another to draw a wire (an input or hidden neuron → a hidden neuron or an output). Click a wire to change its weight.
        </p>
      </aside>
    </div>

    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" label="Brain" @close="menu.close" />
  </div>
</template>
