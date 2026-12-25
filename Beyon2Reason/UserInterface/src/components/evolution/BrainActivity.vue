<script setup lang="ts">
/**
 * The inspected organism's brain, alive: every neuron as a dot lit by its value right now, and the genome's wires bright where they carry signal.
 * The genome says what each number of `detail.activations` is (helpers/brainActivity.ts); the numbers arrive with every organism message.
 */
import { computed, onMounted, ref } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import { activationLayout, activeCount, describeNode, wireSignal, type ActivationNode } from '@/helpers/brainActivity'
import type { OrganismDetail } from '@/helpers/evolutionStats'
import { loadCatalog } from '@/services/catalogCache'
import type { DesignCatalog, Genome } from '@/services/creatureApi'

const props = defineProps<{ detail: OrganismDetail; genome: Genome | null }>()

const catalog = ref<DesignCatalog | null>(null)
onMounted(async () => {
  try {
    catalog.value = await loadCatalog()
  } catch {
    /* the diagram simply stays empty */
  }
})

const layout = computed(() => (props.genome && catalog.value ? activationLayout(props.genome, catalog.value) : null))
/** Only when the numbers and the genome agree on how many neurons there are. */
const ready = computed(() => !!layout.value && layout.value.total === props.detail.activations.length && layout.value.outputs.length > 0)
const noBrain = computed(() => !!layout.value && layout.value.outputs.length === 0)
const active = computed(() => activeCount(props.detail.activations))

const WIDTH = 330
const INPUT_COLUMNS = 6
const CELL = 12
const valueOf = (node: ActivationNode) => props.detail.activations[node.index] ?? 0

const positions = computed(() => {
  const found = new Map<number, { x: number; y: number }>()
  const current = layout.value
  if (!current) return found
  current.inputs.forEach((node, position) => found.set(node.index, { x: 12 + (position % INPUT_COLUMNS) * CELL, y: 24 + Math.floor(position / INPUT_COLUMNS) * CELL }))
  const inputRows = Math.ceil(current.inputs.length / INPUT_COLUMNS)
  const height = Math.max(inputRows * CELL + 20, current.hidden.length * 16 + 20, current.outputs.length * 22 + 20)
  const spread = (count: number, x: number, nodes: ActivationNode[]) => nodes.forEach((node, position) => found.set(node.index, { x, y: 24 + ((position + 0.5) / count) * (height - 20) }))
  spread(current.hidden.length, 190, current.hidden)
  spread(current.outputs.length, 262, current.outputs)
  return found
})
const height = computed(() => {
  const current = layout.value
  if (!current) return 60
  return Math.max(Math.ceil(current.inputs.length / INPUT_COLUMNS) * CELL + 20, current.hidden.length * 16 + 20, current.outputs.length * 22 + 20) + 28
})

const wires = computed(() =>
  (layout.value?.wires ?? []).map((wire) => {
    const signal = wireSignal(wire, props.detail.activations)
    const strength = Math.min(1, Math.abs(signal))
    return { wire, from: positions.value.get(wire.from), to: positions.value.get(wire.to), positive: signal >= 0, strength }
  }),
)

const nodeColor = (node: ActivationNode) => (node.kind === 'input' || valueOf(node) >= 0 ? 'var(--accent)' : 'var(--danger)')
const nodeOpacity = (node: ActivationNode) => 0.12 + 0.88 * Math.min(1, Math.abs(valueOf(node)))
const nodeRadius = (node: ActivationNode) => (node.kind === 'input' ? 4.2 : 5 + 2.5 * Math.min(1, Math.abs(valueOf(node))))
const outputLabel = (node: ActivationNode) => (node.typeName === 'motion' ? (node.channel === 0 ? 'thrust x' : 'thrust y') : node.typeName === 'motor' ? 'twist' : '')
const tip = (node: ActivationNode) => `${catalog.value ? describeNode(node, catalog.value) : ''}: ${valueOf(node).toFixed(2)}`
</script>

<template>
  <section class="flex flex-col gap-1.5" data-testid="brain-activity" :data-active-count="ready ? active : 0" :data-ready="ready">
    <h3 class="m-0 flex items-center gap-1.5 text-[12px] font-semibold"><AppIcon name="cpu" :size="12" class="text-accent" /> Brain activity</h3>
    <p v-if="noBrain" class="m-0 flex items-center gap-1.5 text-[11.5px] text-muted" data-testid="brain-activity-empty"><AppIcon name="info" :size="11" /> No brain: nothing here moves or turns.</p>
    <p v-else-if="!ready" class="m-0 flex items-center gap-1.5 text-[11.5px] text-muted"><AppIcon name="loader" :size="11" class="animate-spin" /> Reading the brain…</p>
    <template v-else-if="layout">
      <svg :viewBox="`0 0 ${WIDTH} ${height}`" class="block w-full rounded-lg border border-border-subtle bg-surface-muted" role="img" aria-label="The neurons of this organism's brain, lit by their values now">
        <text x="12" y="13" font-size="8.5" font-weight="700" fill="var(--muted)">SENSES</text>
        <text x="172" y="13" font-size="8.5" font-weight="700" fill="var(--muted)">THINKING</text>
        <text x="240" y="13" font-size="8.5" font-weight="700" fill="var(--muted)">DOES</text>
        <g pointer-events="none">
          <line
            v-for="(item, position) in wires"
            :key="`wire-${position}`"
            :x1="item.from?.x"
            :y1="item.from?.y"
            :x2="item.to?.x"
            :y2="item.to?.y"
            :stroke="item.positive ? 'var(--accent)' : 'var(--danger)'"
            :stroke-width="0.5 + 2.2 * item.strength"
            :stroke-opacity="0.07 + 0.85 * item.strength"
            stroke-linecap="round"
          />
        </g>
        <g v-for="node in [...layout.inputs, ...layout.hidden, ...layout.outputs]" :key="node.index">
          <circle :cx="positions.get(node.index)?.x" :cy="positions.get(node.index)?.y" :r="nodeRadius(node)" :fill="nodeColor(node)" :fill-opacity="nodeOpacity(node)" stroke="var(--border)" stroke-width="0.6">
            <title>{{ tip(node) }}</title>
          </circle>
          <text v-if="node.kind === 'output'" :x="(positions.get(node.index)?.x ?? 0) + 9" :y="(positions.get(node.index)?.y ?? 0) + 3" font-size="8.5" fill="var(--text-secondary)" pointer-events="none">{{ outputLabel(node) }}</text>
        </g>
      </svg>
      <p class="m-0 text-[10.5px] text-muted"><span class="font-semibold text-accent">Blue</span> pushes up, <span class="font-semibold text-danger">red</span> pulls down; bright wires carry signal now. {{ active }} of {{ detail.activations.length }} neurons active.</p>
    </template>
  </section>
</template>
