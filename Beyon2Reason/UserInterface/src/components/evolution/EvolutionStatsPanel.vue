<script setup lang="ts">
/**
 * What the population is doing: counts, the population curves, how many organisms have each ability, and the biggest kinds.
 * Presentational: the statistics and their history come in as props.
 */
import { computed } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import LineChart, { type ChartSeries } from '@/components/charts/LineChart.vue'
import { DOT_KINDS, DOT_TYPES, hslToRgb, speciesHue, type DotTypeName } from '@/helpers/evolutionKinds'
import { formatDuration, type EvolutionStats, type HistoryPoint } from '@/helpers/evolutionStats'

const props = defineProps<{ stats: EvolutionStats | null; history: HistoryPoint[] }>()

const numbers = new Intl.NumberFormat('en-US')

const series = computed<ChartSeries[]>(() => [
  { id: 'organisms', name: 'Organisms', color: 'var(--accent)', points: props.history.map((p) => ({ x: p.seconds, y: p.organisms })), width: 2 },
  { id: 'leaves', name: 'With leaves', color: 'var(--success)', points: props.history.map((p) => ({ x: p.seconds, y: p.leaves })) },
  { id: 'mouths', name: 'With mouths', color: 'var(--danger)', points: props.history.map((p) => ({ x: p.seconds, y: p.mouths })) },
  { id: 'brains', name: 'With brains', color: 'var(--warning)', points: props.history.map((p) => ({ x: p.seconds, y: p.brains })), dashed: true },
])

const abilityMax = computed(() => Math.max(1, ...DOT_TYPES.map((name) => props.stats?.organismsWith[name] ?? 0)))
const swatch = (speciesId: number): string => {
  const [r, g, b] = hslToRgb(speciesHue(speciesId), 0.75, 0.5)
  return `rgb(${Math.round(r * 255)} ${Math.round(g * 255)} ${Math.round(b * 255)})`
}
const dotColor = (name: DotTypeName): string => `rgb(${DOT_KINDS[name].color.join(' ')})`
const deaths = computed(() => (props.stats ? props.stats.deathsByEating + props.stats.deathsByStarvation + props.stats.deathsByAge : 0))
</script>

<template>
  <section class="flex flex-col gap-3 rounded-card border border-border bg-surface p-3 shadow-card" data-testid="evolution-stats">
    <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold">
      <AppIcon name="activity" :size="14" class="text-accent" />
      Population
      <span v-if="stats" class="ml-auto flex items-center gap-1 text-[11px] font-normal text-muted" data-testid="stat-time">
        <AppIcon name="clock" :size="11" /> {{ formatDuration(stats.seconds) }}
      </span>
    </h2>

    <dl v-if="stats" class="m-0 grid grid-cols-3 gap-2 text-[12px]">
      <div class="rounded-lg bg-surface-muted px-2.5 py-1.5" data-testid="stat-organisms">
        <dt class="flex items-center gap-1 text-muted"><AppIcon name="dna" :size="11" /> Alive</dt>
        <dd class="m-0 text-[15px] font-semibold tabular-nums">{{ numbers.format(stats.organisms) }}</dd>
      </div>
      <div class="rounded-lg bg-surface-muted px-2.5 py-1.5" data-testid="stat-species">
        <dt class="flex items-center gap-1 text-muted"><AppIcon name="split" :size="11" /> Kinds</dt>
        <dd class="m-0 text-[15px] font-semibold tabular-nums">{{ stats.species }}</dd>
      </div>
      <div class="rounded-lg bg-surface-muted px-2.5 py-1.5" data-testid="stat-generation">
        <dt class="flex items-center gap-1 text-muted"><AppIcon name="layers" :size="11" /> Generation</dt>
        <dd class="m-0 text-[15px] font-semibold tabular-nums">{{ stats.maximumGeneration }}</dd>
      </div>
      <div class="rounded-lg bg-surface-muted px-2.5 py-1.5" data-testid="stat-births">
        <dt class="flex items-center gap-1 text-muted"><AppIcon name="plus" :size="11" /> Births</dt>
        <dd class="m-0 text-[15px] font-semibold tabular-nums">{{ numbers.format(stats.births) }}</dd>
      </div>
      <div class="rounded-lg bg-surface-muted px-2.5 py-1.5" data-testid="stat-mutants">
        <dt class="flex items-center gap-1 text-muted"><AppIcon name="shuffle" :size="11" /> Mutants</dt>
        <dd class="m-0 text-[15px] font-semibold tabular-nums">{{ numbers.format(stats.mutatedBirths) }}</dd>
      </div>
      <div class="rounded-lg bg-surface-muted px-2.5 py-1.5" data-testid="stat-deaths" :title="`${stats.deathsByEating} eaten, ${stats.deathsByStarvation} starved, ${stats.deathsByAge} of old age`">
        <dt class="flex items-center gap-1 text-muted"><AppIcon name="skull" :size="11" /> Deaths</dt>
        <dd class="m-0 text-[15px] font-semibold tabular-nums">{{ numbers.format(deaths) }}</dd>
      </div>
    </dl>
    <p v-else class="m-0 flex items-center gap-2 text-[12px] text-muted"><AppIcon name="loader" :size="12" class="animate-spin" /> Waiting for the first report…</p>

    <div class="h-[150px]" data-testid="population-chart">
      <LineChart
        :series="series"
        :x-format="(x) => formatDuration(x)"
        :y-format="(y) => String(Math.round(y))"
        empty-text="The curves appear as time passes."
      />
    </div>

    <template v-if="stats">
      <h3 class="m-0 flex items-center gap-2 text-[12px] font-semibold text-text-secondary"><AppIcon name="sliders" :size="12" /> Organisms with</h3>
      <ul class="m-0 flex list-none flex-col gap-1 p-0 text-[12px]" data-testid="ability-bars">
        <li v-for="name in DOT_TYPES.filter((n) => n !== 'core')" :key="name" class="grid grid-cols-[96px_1fr_36px] items-center gap-2" :data-testid="`ability-${name}`">
          <span class="flex items-center gap-1.5 text-muted"><AppIcon :name="DOT_KINDS[name].icon" :size="11" /> {{ DOT_KINDS[name].label }}</span>
          <span class="h-2 overflow-hidden rounded-full bg-surface-muted">
            <span class="block h-full rounded-full" :style="{ width: `${(stats.organismsWith[name] / abilityMax) * 100}%`, background: dotColor(name) }" />
          </span>
          <span class="text-right tabular-nums">{{ stats.organismsWith[name] }}</span>
        </li>
      </ul>

      <h3 class="m-0 flex items-center gap-2 text-[12px] font-semibold text-text-secondary"><AppIcon name="split" :size="12" /> Biggest kinds</h3>
      <ul class="m-0 flex list-none flex-col gap-1 p-0 text-[12px]" data-testid="species-list">
        <li v-for="kind in stats.topSpecies" :key="kind.speciesId" class="flex items-center gap-2" :data-testid="`species-${kind.speciesId}`">
          <span class="h-3 w-3 shrink-0 rounded-full border border-border" :style="{ background: swatch(kind.speciesId) }" />
          <span class="font-semibold tabular-nums">#{{ kind.speciesId }}</span>
          <span class="tabular-nums text-muted">{{ kind.population }} alive</span>
          <span class="ml-auto flex items-center gap-1 text-muted" :title="`generation ${kind.maximumGeneration}`">
            <AppIcon name="dna" :size="11" /> {{ kind.dotsPerOrganism }} dots
          </span>
        </li>
      </ul>
    </template>
  </section>
</template>
