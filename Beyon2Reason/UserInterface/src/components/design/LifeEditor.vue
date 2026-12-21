<script setup lang="ts">
/** The Life tab: the five settings every copy inherits (and may mutate). Ranges come from the backend catalog. */
import { computed } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import { useCreatureDesignerStore, type LifeSetting } from '@/stores/creatureDesigner'

const store = useCreatureDesignerStore()
const catalog = computed(() => store.catalog!)
const genome = computed(() => store.genome!)

interface Row {
  setting: LifeSetting
  label: string
  icon: IconName
  step: number
  unit: string
  help: string
  format: (value: number) => string
}

const ROWS: Row[] = [
  { setting: 'reproductionFraction', label: 'Fullness before copying', icon: 'database', step: 0.01, unit: '', help: 'How full its energy must be before it copies itself. Low = breeds early and often, high = waits until it is well fed.', format: (value) => `${Math.round(value * 100)} %` },
  { setting: 'reproductionCooldownSeconds', label: 'Rest between copies', icon: 'clock', step: 1, unit: 's', help: 'Seconds it waits after a copy before the next one.', format: (value) => `${Math.round(value)} s` },
  { setting: 'offspringEnergy', label: 'Energy given to a child', icon: 'zap', step: 0.1, unit: '', help: 'Energy the newborn starts with. Too little and it starves before it grows up; too much drains the parent.', format: (value) => value.toFixed(1) },
  { setting: 'dispersalDistance', label: 'How far a child lands', icon: 'move', step: 0.5, unit: '', help: 'Distance from the parent where the child appears. Plants want to spread; herds stay close.', format: (value) => value.toFixed(1) },
  { setting: 'mutationChance', label: 'Mutation chance', icon: 'dna', step: 0.01, unit: '', help: 'Chance that a child is a changed copy (body, brain or these settings) instead of an exact one. Evolution needs some, a stable design needs little.', format: (value) => `${Math.round(value * 100)} %` },
]

const rangeOf = (setting: LifeSetting) => catalog.value.lifeLimits[setting]
const onInput = (setting: LifeSetting, event: Event) => store.setLife(setting, Number((event.target as HTMLInputElement).value))
</script>

<template>
  <section class="flex flex-col gap-3 overflow-y-auto" data-testid="life-editor">
    <article v-for="row in ROWS" :key="row.setting" class="flex flex-col gap-1.5 rounded-card border border-border bg-surface p-3 shadow-card" :data-testid="`life-${row.setting}`">
      <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold">
        <AppIcon :name="row.icon" :size="14" class="text-accent" />
        {{ row.label }}
        <span class="ml-auto font-bold tabular-nums" :data-testid="`life-value-${row.setting}`">{{ row.format(genome[row.setting]) }}</span>
      </h2>
      <input
        type="range"
        :data-testid="`life-slider-${row.setting}`"
        :aria-label="row.label"
        :min="rangeOf(row.setting).minimum"
        :max="rangeOf(row.setting).maximum"
        :step="row.step"
        :value="genome[row.setting]"
        class="w-full accent-[var(--accent)]"
        @input="onInput(row.setting, $event)"
      />
      <p class="m-0 text-[12px] leading-snug text-muted">{{ row.help }}</p>
    </article>
  </section>
</template>
