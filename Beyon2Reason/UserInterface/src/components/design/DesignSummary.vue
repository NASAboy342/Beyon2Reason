<script setup lang="ts">
/** The right-hand summary: what this creature is made of, what it costs, and what looks wrong. Reads the designer store only. */
import { computed } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import { DOT_KINDS, type DotTypeName } from '@/helpers/evolutionKinds'
import { useCreatureDesignerStore } from '@/stores/creatureDesigner'

const store = useCreatureDesignerStore()
const stats = computed(() => store.stats!)
const limit = computed(() => store.catalog!.limits.maximumBodyDots)
const colorOf = (name: string) => `rgb(${DOT_KINDS[name as DotTypeName].color.join(' ')})`
const WARNING_ICON: Record<string, IconName> = { error: 'alert', warning: 'alert', info: 'info' }
const WARNING_CLASS: Record<string, string> = {
  error: 'border-danger-border bg-danger-bg text-danger',
  warning: 'border-warning-border bg-warning-bg text-warning',
  info: 'border-border bg-surface-muted text-text-secondary',
}
</script>

<template>
  <aside class="flex min-h-0 flex-col gap-3 overflow-y-auto" data-testid="design-summary">
    <section class="flex flex-col gap-2 rounded-card border border-border bg-surface p-3 shadow-card">
      <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold"><AppIcon name="list" :size="14" class="text-accent" /> Summary</h2>
      <dl class="m-0 grid grid-cols-[auto_auto] gap-x-3 gap-y-1 text-[12px]">
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="circle" :size="12" /> Dots</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="summary-dots">{{ stats.dotCount }} / {{ limit }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="hammer" :size="12" /> Build cost</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="summary-cost" title="Energy the core pays to grow every dot after itself">{{ stats.buildCost.toFixed(1) }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="database" :size="12" /> Energy held</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="summary-capacity">{{ stats.energyCapacity.toFixed(0) }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="clock" :size="12" /> Upkeep</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="summary-upkeep" title="Energy per second the dots cost by existing; thrust, torque and neurons come on top">{{ stats.upkeepPerSecond.toFixed(3) }} /s</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="network" :size="12" /> Hidden neurons</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="summary-hidden">{{ stats.hiddenNeurons }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="plug" :size="12" /> Wires</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="summary-wires">{{ stats.connections }}</dd>
      </dl>
      <ul class="m-0 flex list-none flex-col gap-1 border-t border-border-subtle p-0 pt-2 text-[12px]" data-testid="summary-types">
        <li v-for="entry in stats.byType" :key="entry.name" class="flex items-center gap-2" :data-testid="`summary-type-${entry.name}`">
          <span class="h-3 w-3 shrink-0 rounded-full border border-border" :style="{ background: colorOf(entry.name) }" />
          <AppIcon :name="DOT_KINDS[entry.name as DotTypeName].icon" :size="12" class="text-muted" />
          <span class="flex-1">{{ DOT_KINDS[entry.name as DotTypeName].label }}</span>
          <span class="font-semibold tabular-nums">{{ entry.count }}</span>
        </li>
      </ul>
    </section>

    <section class="flex flex-col gap-2 rounded-card border border-border bg-surface p-3 shadow-card" data-testid="design-warnings">
      <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold"><AppIcon name="flag" :size="14" class="text-accent" /> Check</h2>
      <p v-if="store.warnings.length === 0" class="m-0 flex items-center gap-2 text-[12px] text-success" data-testid="warnings-none"><AppIcon name="check" :size="13" /> Nothing looks wrong.</p>
      <ul v-else class="m-0 flex list-none flex-col gap-1.5 p-0">
        <li
          v-for="warning in store.warnings"
          :key="warning.id"
          class="flex items-start gap-2 rounded-lg border px-2.5 py-1.5 text-[12px] leading-snug"
          :class="WARNING_CLASS[warning.level]"
          :data-testid="`warning-${warning.id}`"
        >
          <AppIcon :name="WARNING_ICON[warning.level]!" :size="13" class="mt-0.5" />
          <span>{{ warning.text }}</span>
        </li>
      </ul>
    </section>
  </aside>
</template>
