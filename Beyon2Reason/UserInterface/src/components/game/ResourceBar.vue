<script setup lang="ts">
/** Metal, energy and kills of the local team. Presentational: the numbers come in, nothing leaves. */
import { computed } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import { dominanceStanding, formatAmount, formatDominance, formatRate, netEnergyPerSecond, resourceState, type Leader, type ResourceState, type TeamEconomy } from '@/helpers/economy'

const props = defineProps<{ economy: TeamEconomy | null; rival: TeamEconomy | null }>()

const metalNet = computed(() => props.economy?.metalIncomePerSecond ?? 0)
const energyNet = computed(() => (props.economy ? netEnergyPerSecond(props.economy) : 0))
const metalState = computed<ResourceState>(() => (props.economy ? resourceState(props.economy.metal, props.economy.metalStorage, metalNet.value) : 'ok'))
const energyState = computed<ResourceState>(() => (props.economy ? resourceState(props.economy.energy, props.economy.energyStorage, energyNet.value) : 'ok'))

const standing = computed(() => dominanceStanding(props.economy?.dominance ?? 0, props.rival?.dominance ?? 0))
const LEADER_LABEL: Record<Leader, string> = { you: 'You lead', rival: 'Rival leads', even: 'Even' }

const STATE_CLASSES: Record<ResourceState, string> = {
  ok: 'border-border bg-surface',
  full: 'border-border bg-surface',
  empty: 'border-danger-border bg-danger-bg',
}
const STATE_HINT: Record<ResourceState, string> = { ok: '', full: 'Storage is full: income is wasted', empty: 'Empty: building stalls' }
const STOCK_CLASSES: Record<ResourceState, string> = { ok: '', full: 'text-warning', empty: 'text-danger' }
</script>

<template>
  <div class="flex flex-wrap items-stretch gap-2" data-testid="resource-bar">
    <div class="flex min-w-[190px] items-center gap-3 rounded-lg border px-3 py-2" :class="STATE_CLASSES[metalState]" :title="STATE_HINT[metalState]" data-testid="metal-card" :data-state="metalState">
      <AppIcon name="box" :size="18" class="text-text-secondary" />
      <div class="min-w-0">
        <div class="text-[11px] font-semibold uppercase tracking-wide text-muted">Metal</div>
        <div class="text-[15px] font-bold tabular-nums">
          <span :class="STOCK_CLASSES[metalState]" data-testid="metal-stock">{{ economy ? formatAmount(economy.metal) : '–' }}</span>
          <span class="text-[12px] font-medium text-muted"> / <span data-testid="metal-storage">{{ economy ? formatAmount(economy.metalStorage) : '–' }}</span></span>
        </div>
      </div>
      <div class="ml-auto text-[12px] font-semibold tabular-nums" :class="metalNet < 0 ? 'text-danger' : 'text-success'" data-testid="metal-income">
        {{ economy ? formatRate(metalNet) : '' }}
      </div>
    </div>

    <div class="flex min-w-[190px] items-center gap-3 rounded-lg border px-3 py-2" :class="STATE_CLASSES[energyState]" :title="STATE_HINT[energyState]" data-testid="energy-card" :data-state="energyState">
      <AppIcon name="zap" :size="18" class="text-text-secondary" />
      <div class="min-w-0">
        <div class="text-[11px] font-semibold uppercase tracking-wide text-muted">Energy</div>
        <div class="text-[15px] font-bold tabular-nums">
          <span :class="STOCK_CLASSES[energyState]" data-testid="energy-stock">{{ economy ? formatAmount(economy.energy) : '–' }}</span>
          <span class="text-[12px] font-medium text-muted"> / <span data-testid="energy-storage">{{ economy ? formatAmount(economy.energyStorage) : '–' }}</span></span>
        </div>
      </div>
      <div class="ml-auto text-[12px] font-semibold tabular-nums" :class="energyNet < 0 ? 'text-danger' : 'text-success'" data-testid="energy-net">
        {{ economy ? formatRate(energyNet) : '' }}
      </div>
    </div>

    <div class="flex min-w-[250px] items-center gap-3 rounded-lg border border-border bg-surface px-3 py-2" data-testid="dominance-card" :data-leader="standing.leader">
      <AppIcon name="flag" :size="18" class="text-text-secondary" />
      <div class="min-w-0 flex-1">
        <div class="flex items-center gap-2 text-[11px] font-semibold uppercase tracking-wide text-muted">
          Dominance
          <span class="rounded-full border border-border px-1.5 py-px text-[10px] normal-case tracking-normal" data-testid="top-dog">{{ LEADER_LABEL[standing.leader] }}</span>
        </div>
        <div class="flex items-baseline gap-2 text-[15px] font-bold tabular-nums">
          <span class="text-accent" data-testid="dominance" title="Your Dominance">{{ economy ? formatDominance(economy.dominance) : '–' }}</span>
          <span class="text-[11px] font-medium text-muted">vs</span>
          <span class="text-danger" data-testid="rival-dominance" title="The rival's Dominance">{{ rival ? formatDominance(rival.dominance) : '–' }}</span>
        </div>
        <div class="mt-1 flex h-1.5 overflow-hidden rounded-full bg-danger" aria-hidden="true">
          <div class="h-full bg-accent" :style="{ width: `${standing.yourShare * 100}%` }" />
        </div>
      </div>
      <div class="text-right text-[11px] text-muted" title="Metal spots you hold">
        <AppIcon name="box" :size="11" class="inline" /> <span class="font-semibold tabular-nums text-text-secondary" data-testid="spots-held">{{ economy?.metalSpotsHeld ?? 0 }}</span>
      </div>
    </div>

    <div class="flex items-center gap-3 rounded-lg border border-border bg-surface px-3 py-2" data-testid="kills-card">
      <AppIcon name="target" :size="18" class="text-text-secondary" />
      <div>
        <div class="text-[11px] font-semibold uppercase tracking-wide text-muted">Kills</div>
        <div class="text-[15px] font-bold tabular-nums" data-testid="kills">{{ economy?.kills ?? 0 }}</div>
      </div>
    </div>
  </div>
</template>
