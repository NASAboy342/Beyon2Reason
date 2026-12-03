<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { tidy, type MenuItem } from '@/components/context-menu/contextMenu'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import SimCanvas from '@/components/sim/SimCanvas.vue'
import { COUNT_PRESETS, formatCount } from '@/helpers/presets'
import { useSimStore, type SimStatus } from '@/stores/sim'

const sim = useSimStore()
const menu = useContextMenu()
const canvas = ref<InstanceType<typeof SimCanvas> | null>(null)
const numbers = new Intl.NumberFormat('en-US')

onMounted(() => sim.start())
onBeforeUnmount(() => sim.stop())

const STATUS: Record<SimStatus, { icon: IconName; label: string; classes: string }> = {
  connecting: { icon: 'loader', label: 'Connecting', classes: 'border-border bg-surface-muted text-muted' },
  live: { icon: 'activity', label: 'Live', classes: 'border-success-border bg-success-bg text-success' },
  paused: { icon: 'pause', label: 'Paused', classes: 'border-accent-border bg-accent-soft text-accent' },
  reconnecting: { icon: 'loader', label: 'Reconnecting', classes: 'border-warning-border bg-warning-bg text-warning' },
  offline: { icon: 'power', label: 'Offline', classes: 'border-danger-border bg-danger-bg text-danger' },
}
const statusMeta = computed(() => STATUS[sim.status])

const over = computed(() => sim.budgetPct > 100)

// One function per action: the toolbar button, the key and the context-menu item all call the same thing.
const fit = () => canvas.value?.fit()

function menuItems(): MenuItem[] {
  return tidy([
    { id: 'pause', label: sim.paused ? 'Resume' : 'Pause', icon: sim.paused ? 'play' : 'pause', shortcut: 'Space', run: () => sim.togglePause() },
    { id: 'reset', label: 'Reset', icon: 'refresh', shortcut: 'R', run: () => sim.reset() },
    { id: 'fit', label: 'Fit view', icon: 'maximize', shortcut: 'F', run: fit },
    ...COUNT_PRESETS.map((n, i) => ({
      id: `count-${n}`,
      label: `Set ${formatCount(n)} units`,
      icon: 'layers',
      separatorBefore: i === 0,
      disabled: sim.count === n,
      run: () => sim.setCount(n),
    })),
  ])
}
</script>

<template>
  <section class="flex h-[calc(100vh-7rem)] min-h-[440px] flex-col gap-3" data-testid="simulation-view">
    <div class="flex flex-wrap items-center gap-x-4 gap-y-2">
      <h1 class="m-0 flex items-center gap-2 text-[20px] font-bold tracking-tight">
        <AppIcon name="network" :size="18" class="text-accent" />
        Simulation
      </h1>
      <span
        class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-[11px] font-semibold"
        :class="statusMeta.classes"
        data-testid="sim-status"
        :data-status="sim.status"
      >
        <AppIcon :name="statusMeta.icon" :size="12" :class="statusMeta.icon === 'loader' ? 'animate-spin' : ''" />
        {{ statusMeta.label }}
      </span>
    </div>

    <div class="flex flex-wrap items-center gap-2" data-testid="sim-controls">
      <button
        type="button"
        data-testid="pause-toggle"
        class="inline-flex items-center gap-2 rounded-lg bg-accent px-3.5 py-2 text-[13px] font-semibold text-on-accent hover:bg-accent-hover"
        @click="sim.togglePause()"
      >
        <AppIcon :name="sim.paused ? 'play' : 'pause'" :size="14" />
        {{ sim.paused ? 'Resume' : 'Pause' }}
      </button>
      <button
        type="button"
        data-testid="reset"
        class="inline-flex items-center gap-2 rounded-lg border border-control-border bg-surface px-3.5 py-2 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
        @click="sim.reset()"
      >
        <AppIcon name="refresh" :size="14" />
        Reset
      </button>
      <button
        type="button"
        data-testid="fit"
        class="grid h-[34px] w-[34px] place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
        title="Fit view"
        aria-label="Fit view"
        @click="fit"
      >
        <AppIcon name="maximize" :size="15" />
      </button>

      <span class="mx-1 h-5 w-px bg-border" aria-hidden="true" />

      <div class="flex flex-wrap items-center gap-1.5" role="group" aria-label="Number of units">
        <button
          v-for="n in COUNT_PRESETS"
          :key="n"
          type="button"
          :data-testid="`count-${n}`"
          :aria-pressed="sim.count === n"
          class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
          :class="
            sim.count === n
              ? 'border-accent-border bg-accent-soft text-accent'
              : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'
          "
          @click="sim.setCount(n)"
        >
          <AppIcon name="layers" :size="13" />
          {{ formatCount(n) }}
        </button>
      </div>
    </div>

    <p
      v-if="sim.error"
      class="m-0 flex items-center gap-2 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-[13px] text-danger"
      role="alert"
      data-testid="sim-error"
    >
      <AppIcon name="alert" :size="14" />
      <span class="min-w-0 flex-1">{{ sim.error }}</span>
      <button
        type="button"
        class="grid h-6 w-6 place-items-center rounded-md hover:bg-danger-border"
        title="Dismiss"
        aria-label="Dismiss"
        data-testid="sim-error-dismiss"
        @click="sim.clearError()"
      >
        <AppIcon name="x" :size="13" />
      </button>
    </p>

    <div class="relative min-h-0 flex-1" data-testid="sim-stage">
      <SimCanvas
        ref="canvas"
        :feed="sim.feed"
        :world-width="sim.worldWidth"
        :world-height="sim.worldHeight"
        @toggle-pause="sim.togglePause()"
        @reset="sim.reset()"
        @error="sim.setError"
        @contextmenu="menu.open($event, menuItems())"
      />

      <!-- Decorative layer over the canvas: it must never take pointer events (drag, wheel, right-click go to the canvas). -->
      <dl
        class="pointer-events-none absolute left-3 top-3 m-0 grid grid-cols-[auto_auto] gap-x-4 gap-y-0.5 rounded-lg border border-border bg-surface/85 px-3 py-2 text-[12px] shadow-card backdrop-blur"
        data-testid="sim-stats"
      >
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="layers" :size="12" /> Units</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="stat-units">{{ numbers.format(sim.count) }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="clock" :size="12" /> Server tick</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" :class="over ? 'text-danger' : ''" data-testid="stat-tick-ms">
          {{ sim.serverTickMs.toFixed(2) }} ms
        </dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="percent" :size="12" /> Of budget</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" :class="over ? 'text-danger' : ''" data-testid="stat-budget">
          {{ sim.budgetPct.toFixed(0) }}%
        </dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="hash" :size="12" /> Tick</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="stat-tick">{{ numbers.format(sim.tick) }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="activity" :size="12" /> Snapshots</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="stat-snapshots">{{ sim.snapshotsPerSec.toFixed(0) }}/s</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="download" :size="12" /> Data</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="stat-mbps">{{ sim.mbPerSec.toFixed(1) }} MB/s</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="zap" :size="12" /> Render</dt>
        <dd class="m-0 text-right font-semibold tabular-nums" data-testid="stat-fps">{{ sim.fps.toFixed(0) }} fps</dd>
      </dl>
    </div>

    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" label="Simulation" @close="menu.close" />
  </section>
</template>
