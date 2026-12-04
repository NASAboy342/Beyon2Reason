<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { tidy, type MenuItem } from '@/components/context-menu/contextMenu'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import GameCanvas from '@/components/game/GameCanvas.vue'
import ResourceBar from '@/components/game/ResourceBar.vue'
import CommandPanel from '@/components/game/CommandPanel.vue'
import MiniMap from '@/components/game/MiniMap.vue'
import { LOCAL_TEAM } from '@/helpers/gameTypes'
import { ARMY_PRESETS, formatCount } from '@/helpers/presets'
import { combineSelection } from '@/helpers/selection'
import { unitIcon } from '@/helpers/unitIcons'
import { useRoute } from 'vue-router'
import { formatSeconds } from '@/helpers/economy'
import { useGameStore } from '@/stores/game'
import { useSimStore, type SimStatus } from '@/stores/sim'

const sim = useSimStore()
const game = useGameStore()
const route = useRoute()
const numbers = new Intl.NumberFormat('en-US')
const menu = useContextMenu()
const canvas = ref<InstanceType<typeof GameCanvas> | null>(null)
let refreshTimer: ReturnType<typeof setInterval> | null = null

onMounted(async () => {
  window.addEventListener('keydown', onWindowKeydown)
  await game.load()
  await sim.start('game', { opponentAi: route.query.ai !== 'off', fogOfWar: route.query.fog !== 'off' }) // the first live connection tells the server to start a new game (?ai=off: without the AI)
  refreshTimer = setInterval(refreshSelection, 250)
})
onBeforeUnmount(() => {
  window.removeEventListener('keydown', onWindowKeydown)
  if (refreshTimer) clearInterval(refreshTimer)
  sim.stop()
  game.clearSelection()
})

function refreshSelection() {
  const units = sim.feed.cur?.units
  if (units) game.refresh(units, sim.feed.count)
}

// The world told us it dropped an order: say why, in words.
watch(() => sim.rejection, (rejection) => rejection && game.showToast(rejection.text))

const STATUS: Record<SimStatus, { icon: IconName; label: string; classes: string }> = {
  connecting: { icon: 'loader', label: 'Connecting', classes: 'border-border bg-surface-muted text-muted' },
  live: { icon: 'activity', label: 'Live', classes: 'border-success-border bg-success-bg text-success' },
  paused: { icon: 'pause', label: 'Paused', classes: 'border-accent-border bg-accent-soft text-accent' },
  reconnecting: { icon: 'loader', label: 'Reconnecting', classes: 'border-warning-border bg-warning-bg text-warning' },
  offline: { icon: 'power', label: 'Offline', classes: 'border-danger-border bg-danger-bg text-danger' },
}
const statusMeta = computed(() => STATUS[sim.status])
const hasSelection = computed(() => game.selection.indices.length > 0)
const myRespawn = computed(() => game.myEconomy?.respawnSecondsLeft ?? 0)
const rivalRespawn = computed(() => game.rivalEconomy?.respawnSecondsLeft ?? 0)

// ---- one function per action: the panel button, the key and the context-menu item all call the same thing ----
const fit = () => canvas.value?.fit()
const centerCamera = (x: number, y: number) => canvas.value?.centerOn(x, y)

function selectFromCanvas(indices: number[], additive: boolean) {
  const units = sim.feed.cur?.units
  if (!units) return
  game.cancelModes()
  game.select(combineSelection(game.selection.indices, indices, additive), units)
}

function moveTo(x: number, y: number) {
  if (game.moveSelectedTo(x, y)) canvas.value?.addOrderMarker(x, y)
}

function placeAt(x: number, y: number) {
  const definition = game.placing
  if (definition) game.buildAt(definition, x, y)
}

/** Escape works wherever the focus is in this view (the open context menu handles and stops its own Escape). */
function onWindowKeydown(event: KeyboardEvent) {
  if (event.key !== 'Escape' || event.defaultPrevented) return
  const target = event.target
  if (target instanceof HTMLElement && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName))) return
  escape()
}

function escape() {
  if (game.placing || game.moveMode) game.cancelModes()
  else game.clearSelection()
}

function menuItems(x: number, y: number, siteIndex: number): MenuItem[] {
  return tidy([
    { id: 'move', label: 'Move here', icon: 'move', shortcut: 'M', disabled: !hasSelection.value, run: () => moveTo(x, y) },
    { id: 'line', label: 'Line formation here', icon: 'minus', disabled: !hasSelection.value, run: () => canvas.value?.arrangeSelected('line', x, y) },
    { id: 'circle', label: 'Circle formation here', icon: 'ring', disabled: !hasSelection.value, run: () => canvas.value?.arrangeSelected('circle', x, y) },
    siteIndex >= 0 && {
      id: 'assist',
      label: 'Assist construction',
      icon: 'users',
      disabled: !hasSelection.value,
      run: () => game.assist(siteIndex),
    },
    ...game.buildOptions.map((definition, position) => ({
      id: `build-${definition.identifier}`,
      label: `Build ${definition.name} here`,
      icon: unitIcon(definition),
      separatorBefore: position === 0,
      run: () => game.buildAt(definition, x, y),
    })),
    ...game.productionOptions.map((definition, position) => ({
      id: `produce-${definition.identifier}`,
      label: `Produce ${definition.name}`,
      icon: unitIcon(definition),
      separatorBefore: position === 0,
      run: () => game.produce(definition, 1),
    })),
    ...ARMY_PRESETS.map((unitsPerTeam, position) => ({
      id: `armies-${unitsPerTeam}`,
      label: `Stress test: ${formatCount(unitsPerTeam)} units per side`,
      icon: 'flame',
      separatorBefore: position === 0,
      run: () => game.spawnArmies(unitsPerTeam),
    })),
    { id: 'pause', label: sim.paused ? 'Resume' : 'Pause', icon: sim.paused ? 'play' : 'pause', shortcut: 'P', separatorBefore: true, run: () => sim.togglePause() },
    { id: 'fit', label: 'Fit view', icon: 'maximize', shortcut: 'F', run: fit },
    { id: 'fog', label: sim.fogOfWar ? 'Turn fog of war off (new game)' : 'Turn fog of war on (new game)', icon: 'eye', separatorBefore: true, run: () => sim.startNewGame(sim.opponentAi, !sim.fogOfWar) },
    { id: 'opponent', label: sim.opponentAi ? 'Make the opponent idle (new game)' : 'Let the AI play the opponent (new game)', icon: 'bot', run: () => sim.startNewGame(!sim.opponentAi, sim.fogOfWar) },
    { id: 'clear', label: 'Clear selection', icon: 'x', shortcut: 'Esc', disabled: !hasSelection.value, run: () => game.clearSelection() },
  ])
}

function openMenu(event: MouseEvent, x: number, y: number, siteIndex: number) {
  menu.open(event, menuItems(x, y, siteIndex))
}
</script>

<template>
  <section class="flex h-[calc(100vh-7rem)] min-h-[480px] flex-col gap-3" data-testid="game-view">
    <div class="flex flex-wrap items-center gap-x-4 gap-y-2">
      <h1 class="m-0 flex items-center gap-2 text-[20px] font-bold tracking-tight">
        <AppIcon name="game" :size="18" class="text-accent" />
        Game
      </h1>
      <span class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-[11px] font-semibold" :class="statusMeta.classes" data-testid="game-status" :data-status="sim.status">
        <AppIcon :name="statusMeta.icon" :size="12" :class="statusMeta.icon === 'loader' ? 'animate-spin' : ''" />
        {{ statusMeta.label }}
      </span>
      <div class="ml-auto flex flex-wrap items-center gap-2">
        <div class="flex items-center gap-1.5" role="group" aria-label="Stress test: units per side" data-testid="armies-group">
          <button
            v-for="unitsPerTeam in ARMY_PRESETS"
            :key="unitsPerTeam"
            type="button"
            :data-testid="`armies-${unitsPerTeam}`"
            class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover"
            :title="`Stress test: ${numbers.format(unitsPerTeam)} units for each side march at each other`"
            @click="game.spawnArmies(unitsPerTeam)"
          >
            <AppIcon name="flame" :size="13" />
            {{ formatCount(unitsPerTeam) }}
          </button>
        </div>
        <button
          type="button"
          data-testid="game-pause"
          class="inline-flex items-center gap-2 rounded-lg border border-control-border bg-surface px-3 py-1.5 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
          @click="sim.togglePause()"
        >
          <AppIcon :name="sim.paused ? 'play' : 'pause'" :size="14" />
          {{ sim.paused ? 'Resume' : 'Pause' }}
        </button>
        <button
          type="button"
          data-testid="opponent-toggle"
          class="inline-flex items-center gap-2 rounded-lg border border-control-border bg-surface px-3 py-1.5 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
          :aria-pressed="sim.opponentAi"
          :title="sim.opponentAi ? 'An AI plays the other side. Click for an idle rival (starts a new game).' : 'The other side is idle. Click to let an AI play it (starts a new game).'"
          @click="sim.startNewGame(!sim.opponentAi, sim.fogOfWar)"
        >
          <AppIcon name="bot" :size="14" />
          Opponent: {{ sim.opponentAi ? 'AI' : 'Idle' }}
        </button>
        <button
          type="button"
          data-testid="fog-toggle"
          class="inline-flex items-center gap-2 rounded-lg border border-control-border bg-surface px-3 py-1.5 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
          :aria-pressed="sim.fogOfWar"
          :title="sim.fogOfWar ? 'Fog of war is on: you only see what your units see (radar shows dots). Click to turn it off (starts a new game).' : 'Fog of war is off: you see everything. Click to turn it on (starts a new game).'"
          @click="sim.startNewGame(sim.opponentAi, !sim.fogOfWar)"
        >
          <AppIcon name="eye" :size="14" />
          Fog: {{ sim.fogOfWar ? 'On' : 'Off' }}
        </button>
        <button
          type="button"
          data-testid="game-restart"
          class="inline-flex items-center gap-2 rounded-lg border border-control-border bg-surface px-3 py-1.5 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
          title="Start a new game"
          @click="sim.reset()"
        >
          <AppIcon name="refresh" :size="14" />
          New game
        </button>
        <button
          type="button"
          data-testid="game-fit"
          class="grid h-[34px] w-[34px] place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
          title="Fit the map (F)"
          aria-label="Fit the map"
          @click="fit"
        >
          <AppIcon name="maximize" :size="15" />
        </button>
      </div>
    </div>

    <ResourceBar :economy="game.myEconomy" :rival="game.rivalEconomy" />

    <p v-if="sim.error || game.loadError" class="m-0 flex items-center gap-2 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-[13px] text-danger" role="alert" data-testid="game-error">
      <AppIcon name="alert" :size="14" />
      <span class="min-w-0 flex-1">{{ sim.error ?? game.loadError }}</span>
      <button
        v-if="sim.error"
        type="button"
        class="grid h-6 w-6 place-items-center rounded-md hover:bg-danger-border"
        title="Dismiss"
        aria-label="Dismiss"
        data-testid="game-error-dismiss"
        @click="sim.clearError()"
      >
        <AppIcon name="x" :size="13" />
      </button>
    </p>

    <div class="flex min-h-0 flex-1 gap-3" data-testid="game-stage">
      <!-- The panel has its own column: it never covers the map (the commander starts at the left edge). -->
      <aside class="flex w-[290px] shrink-0 flex-col overflow-y-auto" data-testid="command-dock">
        <CommandPanel
          :summary="game.summary"
          :definitions="game.definitions"
          :build-options="game.buildOptions"
          :production-options="game.productionOptions"
          :placing="game.placing"
          :move-mode="game.moveMode"
          :can-move="hasSelection"
          :factory-report="game.factoryReport"
          @place="game.startPlacing($event)"
          @produce="game.produce"
          @start-move-mode="game.startMoveMode()"
          @clear="game.clearSelection()"
        />
      </aside>

      <div class="relative min-h-0 min-w-0 flex-1" data-testid="game-map">
        <GameCanvas
          ref="canvas"
          :feed="sim.feed"
          :definitions="game.definitions"
          :rules="game.rules"
          :fog="sim.fog"
          :selected="game.selection.indices"
          :placing="game.placing"
          :move-mode="game.moveMode"
          :team="LOCAL_TEAM"
          :effects="sim.effects"
          :tick-rate-hz="sim.tickRateHz"
          @select="selectFromCanvas"
          @place="placeAt"
          @move-to="moveTo"
          @formation="game.moveSelectedInFormation"
          @context="openMenu"
          @start-move-mode="game.startMoveMode()"
          @toggle-pause="sim.togglePause()"
          @error="sim.setError"
        />

        <div class="absolute bottom-3 right-3">
          <MiniMap :feed="sim.feed" :rules="game.rules" :fog="sim.fog" :get-view="() => canvas?.getView() ?? null" @move-camera="centerCamera" />
        </div>

        <div class="pointer-events-none absolute left-1/2 top-14 flex -translate-x-1/2 flex-col items-center gap-1.5">
          <p v-if="myRespawn > 0" class="m-0 flex items-center gap-2 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-[13px] font-semibold text-danger shadow-card" role="status" data-testid="respawn-banner">
            <AppIcon name="alert" :size="14" />
            Your Commander fell: it returns in {{ formatSeconds(myRespawn) }}
          </p>
          <p v-if="rivalRespawn > 0" class="m-0 flex items-center gap-2 rounded-lg border border-success-border bg-success-bg px-3 py-1.5 text-[12px] font-semibold text-success shadow-card" role="status" data-testid="rival-respawn-banner">
            <AppIcon name="target" :size="13" />
            The rival Commander fell: it returns in {{ formatSeconds(rivalRespawn) }}
          </p>
        </div>

        <!-- Decorative: it never takes pointer events. The same numbers as the Simulation view: how the whole stack copes. -->
        <dl
          class="pointer-events-none absolute left-3 top-3 m-0 grid grid-cols-[auto_auto] gap-x-4 gap-y-0.5 rounded-lg border border-border bg-surface/85 px-3 py-2 text-[12px] shadow-card backdrop-blur"
          data-testid="game-stats"
        >
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="layers" :size="12" /> Units</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="game-stat-units">{{ numbers.format(sim.count) }}</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="clock" :size="12" /> Server tick</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" :class="sim.budgetPct > 100 ? 'text-danger' : ''" data-testid="game-stat-tick-ms">{{ sim.serverTickMs.toFixed(2) }} ms</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="percent" :size="12" /> Of budget</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" :class="sim.budgetPct > 100 ? 'text-danger' : ''" data-testid="game-stat-budget">{{ sim.budgetPct.toFixed(0) }}%</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="activity" :size="12" /> Snapshots</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="game-stat-snapshots">{{ sim.snapshotsPerSec.toFixed(0) }}/s</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="download" :size="12" /> Data</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="game-stat-mbps">{{ sim.mbPerSec.toFixed(1) }} MB/s</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="zap" :size="12" /> Render</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="game-stat-fps">{{ sim.fps.toFixed(0) }} fps</dd>
        </dl>

        <p
          v-if="game.toast"
          class="absolute left-1/2 top-3 m-0 flex -translate-x-1/2 items-center gap-2 rounded-lg border border-warning-border bg-warning-bg px-3 py-2 text-[13px] text-warning shadow-card"
          role="status"
          data-testid="order-toast"
        >
          <AppIcon name="alert" :size="14" />
          {{ game.toast.text }}
        </p>

        <p class="pointer-events-none absolute bottom-3 left-3 m-0 hidden items-center gap-2 rounded-md bg-surface/80 px-2.5 py-1 text-[11px] text-muted xl:flex" data-testid="game-hints">
          <AppIcon name="info" :size="12" />
          Drag: select · M: move · Right-drag: draw a formation · W A S D: pan · Wheel: zoom · Right-click: menu · Esc: cancel
        </p>
      </div>
    </div>

    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" label="Game" @close="menu.close" />
  </section>
</template>
