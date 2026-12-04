<script setup lang="ts">
/** Metal, energy and kills of the local team. Presentational: the numbers come in, nothing leaves. */
import { computed } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import { formatAmount, formatRate, netEnergyPerSecond, resourceState, type ResourceState, type TeamEconomy } from '@/helpers/economy'

const props = defineProps<{ economy: TeamEconomy | null }>()

const metalNet = computed(() => props.economy?.metalIncomePerSecond ?? 0)
const energyNet = computed(() => (props.economy ? netEnergyPerSecond(props.economy) : 0))
const metalState = computed<ResourceState>(() => (props.economy ? resourceState(props.economy.metal, props.economy.metalStorage, metalNet.value) : 'ok'))
const energyState = computed<ResourceState>(() => (props.economy ? resourceState(props.economy.energy, props.economy.energyStorage, energyNet.value) : 'ok'))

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

    <div class="flex items-center gap-3 rounded-lg border border-border bg-surface px-3 py-2" data-testid="kills-card">
      <AppIcon name="target" :size="18" class="text-text-secondary" />
      <div>
        <div class="text-[11px] font-semibold uppercase tracking-wide text-muted">Kills</div>
        <div class="text-[15px] font-bold tabular-nums" data-testid="kills">{{ economy?.kills ?? 0 }}</div>
      </div>
    </div>
  </div>
</template>
