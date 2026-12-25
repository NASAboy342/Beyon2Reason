<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { tidy, type MenuItem } from '@/components/context-menu/contextMenu'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import EvolutionCanvas from '@/components/evolution/EvolutionCanvas.vue'
import EvolutionStatsPanel from '@/components/evolution/EvolutionStatsPanel.vue'
import OrganismInspector from '@/components/evolution/OrganismInspector.vue'
import EvolutionSavesDialog from '@/components/evolution/EvolutionSavesDialog.vue'
import CreaturesDialog from '@/components/evolution/CreaturesDialog.vue'
import { useRouter } from 'vue-router'
import { useCreatureDesignerStore } from '@/stores/creatureDesigner'
import type { CreatureInfo } from '@/services/creatureApi'
import { defaultSaveName } from '@/helpers/evolutionStats'
import { DOT_KINDS, DOT_TYPES } from '@/helpers/evolutionKinds'
import { findSourceAt } from '@/helpers/evolutionFrame'
import { SPEEDS, TOOLS, type ToolId } from '@/helpers/evolutionTools'
import { EFFECTS_LABEL } from '@/helpers/effectsSettings'
import { RouterLink } from 'vue-router'
import { useEvolutionStore, type EvolutionStatus } from '@/stores/evolution'

const evolution = useEvolutionStore()
const menu = useContextMenu()
const canvas = ref<InstanceType<typeof EvolutionCanvas> | null>(null)
const numbers = new Intl.NumberFormat('en-US')
const savesOpen = ref(false)
const creaturesOpen = ref(false)
const router = useRouter()

/** Use = pick it in the Creature tool, switch to the tool and close, so the next click drops it. */
function useCreature(creature: CreatureInfo) {
  evolution.selectCreature(creature.id)
  evolution.setTool('creature')
  creaturesOpen.value = false
  continued.value = `“${creature.name}” is ready: click the world to drop it.`
  setTimeout(() => (continued.value = null), 4500)
}

async function editCreature(creature: CreatureInfo) {
  creaturesOpen.value = false
  const designer = useCreatureDesignerStore()
  await router.push('/design')
  await designer.init()
  await designer.refreshLibrary() // designs saved from the simulation since the designer was last open
  designer.openCreature(creature.id)
}
const continued = ref<string | null>(null)

/** Continue brings a save back in place of the world: close the dialog so the result is in view, and say what happened above the world. */
async function continueSave(save: Parameters<typeof evolution.loadSave>[0]) {
  if (!(await evolution.loadSave(save))) return
  savesOpen.value = false
  continued.value = evolution.notice?.text ?? null
  setTimeout(() => (continued.value = null), 4500)
}

onMounted(() => {
  evolution.start()
  void evolution.refreshCreatures() // so the context menu and the Creature tool know the designs from the first click
})
onBeforeUnmount(() => evolution.stop())

const STATUS: Record<EvolutionStatus, { icon: IconName; label: string; classes: string }> = {
  connecting: { icon: 'loader', label: 'Connecting', classes: 'border-border bg-surface-muted text-muted' },
  live: { icon: 'activity', label: 'Live', classes: 'border-success-border bg-success-bg text-success' },
  paused: { icon: 'pause', label: 'Paused', classes: 'border-accent-border bg-accent-soft text-accent' },
  reconnecting: { icon: 'loader', label: 'Reconnecting', classes: 'border-warning-border bg-warning-bg text-warning' },
  offline: { icon: 'power', label: 'Offline', classes: 'border-danger-border bg-danger-bg text-danger' },
}
const statusMeta = computed(() => STATUS[evolution.status])
const dotRadii = computed(() => DOT_TYPES.map((name) => evolution.info?.dotRadii[name] ?? 1))

// One function per action: the toolbar button, the key and the context-menu item all call the same thing.
const fit = () => canvas.value?.fit()
const chooseTool = (tool: ToolId) => evolution.setTool(tool)
const selectedCreatureName = computed(() => evolution.creatures.find((creature) => creature.id === evolution.selectedCreatureId)?.name ?? null)
const toolLabel = (tool: ToolId) => TOOLS.find((t) => t.id === tool)!

/** The right-click shortcut for "Save as design": the default name, and a line above the world that says how it went. */
async function saveFromMenu(organismId: number) {
  const name = `Evolved #${organismId}`
  try {
    const saved = await evolution.saveOrganismAsDesign(organismId, name)
    continued.value = `Saved “${saved}” as a design. It is in the Creature tool and the designer.`
  } catch (caught) {
    evolution.setError(caught instanceof Error ? caught.message : String(caught))
  }
  setTimeout(() => (continued.value = null), 4500)
}

function onPick(organismId: number | null) {
  evolution.inspect(organismId)
}

function onUseTool(worldX: number, worldY: number) {
  evolution.useToolAt(evolution.tool, worldX, worldY)
  canvas.value?.playEffect(evolution.tool, worldX, worldY)
}

/** The world point of a right-click; the keyboard menu key sends no coordinates, so it means the middle of the view. */
function worldPointOf(event: MouseEvent): { x: number; y: number } {
  const element = canvas.value!.canvas as HTMLCanvasElement | null
  const box = element!.getBoundingClientRect()
  const fromKeyboard = event.clientX === 0 && event.clientY === 0
  return canvas.value!.toWorld(fromKeyboard ? box.left + box.width / 2 : event.clientX, fromKeyboard ? box.top + box.height / 2 : event.clientY)
}

function openMenu(event: MouseEvent) {
  const point = worldPointOf(event)
  const frame = evolution.frames.latest
  const organismId = canvas.value!.organismAt(event.clientX, event.clientY)
  const nearSource = frame ? findSourceAt(frame, point.x, point.y, 25) !== null : false
  const at = (tool: ToolId) => () => {
    evolution.useToolAt(tool, point.x, point.y)
    canvas.value?.playEffect(tool, point.x, point.y)
  }
  menu.open(
    event,
    tidy([
      organismId !== null && { id: 'save-design', label: `Save organism #${organismId} as a design`, icon: 'save', run: () => void saveFromMenu(organismId) },
      organismId !== null && { id: 'inspect', label: `Inspect organism #${organismId}`, icon: 'eye', shortcut: 'V', run: () => evolution.inspect(organismId) },
      { id: 'add-source', label: 'Place entropy source here', icon: 'sun', shortcut: 'E', separatorBefore: organismId !== null, run: at('addSource') },
      { id: 'remove-source', label: 'Remove nearest source', icon: 'x', shortcut: 'X', disabled: !nearSource, run: at('removeSource') },
      { id: 'drop-plant', label: 'Drop a plant here', icon: 'leaf', shortcut: 'P', separatorBefore: true, run: at('plant') },
      { id: 'drop-grazer', label: 'Drop a grazer here', icon: 'bug', shortcut: 'G', run: at('grazer') },
      { id: 'drop-hunter', label: 'Drop a hunter here', icon: 'skull', shortcut: 'H', run: at('hunter') },
      {
        id: 'drop-creature',
        label: selectedCreatureName.value ? `Drop “${selectedCreatureName.value}” here` : 'Drop a designed creature here',
        icon: 'bot',
        shortcut: 'C',
        disabled: !selectedCreatureName.value,
        run: at('creature'),
      },
      { id: 'drop-food', label: 'Drop food here', icon: 'drumstick', shortcut: 'F', run: at('food') },
      { id: 'smite', label: 'Disaster here', icon: 'flame', shortcut: 'D', danger: true, run: at('smite') },
      { id: 'pause', label: evolution.paused ? 'Resume' : 'Pause', icon: evolution.paused ? 'play' : 'pause', shortcut: 'Space', separatorBefore: true, run: () => evolution.togglePause() },
      { id: 'save', label: 'Save world', icon: 'save', run: () => evolution.saveWorld(defaultSaveName()) },
      { id: 'creatures', label: 'My creatures…', icon: 'bot', shortcut: 'L', run: () => (creaturesOpen.value = true) },
      { id: 'saves', label: 'Saved worlds…', icon: 'folder', shortcut: 'W', run: () => (savesOpen.value = true) },
      { id: 'reset', label: 'New world', icon: 'refresh', shortcut: 'R', run: () => evolution.reset() },
      { id: 'follow', label: evolution.follow ? 'Stop following' : 'Follow the inspected organism', icon: 'target', shortcut: 'T', separatorBefore: true, disabled: !evolution.follow && evolution.selectedOrganismId === null, run: () => evolution.toggleFollow() },
      { id: 'effects', label: `${EFFECTS_LABEL[evolution.effects]}: change`, icon: 'wand', shortcut: 'Q', run: () => evolution.cycleEffects() },
      { id: 'sound', label: evolution.sound ? 'Turn the sound off' : 'Turn the sound on', icon: evolution.sound ? 'volumeX' : 'volume2', shortcut: 'S', run: () => void evolution.toggleSound() },
      { id: 'minimap', label: evolution.showMinimap ? 'Hide the map' : 'Show the map', icon: 'map', shortcut: 'M', run: () => evolution.toggleMinimap() },
      { id: 'grid', label: evolution.showDotGrid ? 'Hide dot grid' : 'Show dot grid', icon: 'hash', shortcut: 'B', run: () => evolution.toggleDotGrid() },
      { id: 'fit', label: 'Fit view', icon: 'maximize', shortcut: '0', run: fit },
    ]) as MenuItem[],
  )
}
</script>

<template>
  <section class="flex h-[calc(100vh-7rem)] min-h-[520px] flex-col gap-3" data-testid="evolution-view">
    <div class="flex flex-wrap items-center gap-x-4 gap-y-2">
      <h1 class="m-0 flex items-center gap-2 text-[20px] font-bold tracking-tight">
        <AppIcon name="dna" :size="18" class="text-accent" />
        Evolution
      </h1>
      <span
        class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-[11px] font-semibold"
        :class="statusMeta.classes"
        data-testid="evolution-status"
        :data-status="evolution.status"
      >
        <AppIcon :name="statusMeta.icon" :size="12" :class="statusMeta.icon === 'loader' ? 'animate-spin' : ''" />
        {{ statusMeta.label }}
      </span>
    </div>

    <div class="flex flex-wrap items-center gap-2" data-testid="evolution-controls">
      <button
        type="button"
        data-testid="pause-toggle"
        class="inline-flex items-center gap-2 rounded-lg bg-accent px-3.5 py-2 text-[13px] font-semibold text-on-accent hover:bg-accent-hover"
        @click="evolution.togglePause()"
      >
        <AppIcon :name="evolution.paused ? 'play' : 'pause'" :size="14" />
        {{ evolution.paused ? 'Resume' : 'Pause' }}
      </button>
      <button
        type="button"
        data-testid="reset"
        class="inline-flex items-center gap-2 rounded-lg border border-control-border bg-surface px-3.5 py-2 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
        @click="evolution.reset()"
      >
        <AppIcon name="refresh" :size="14" />
        New world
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

      <button
        type="button"
        data-testid="creatures-open"
        class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-3 py-2 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
        title="Load one of your saved creatures to drop into the world (L)"
        @click="creaturesOpen = true"
      >
        <AppIcon name="bot" :size="14" />
        My creatures
        <span class="rounded-full bg-surface-muted px-1.5 text-[11px] text-muted" data-testid="creatures-total">{{ evolution.creatures.length }}</span>
      </button>
      <button
        type="button"
        data-testid="saves-open"
        class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-3 py-2 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
        title="Save this world, or continue one you saved (W)"
        @click="savesOpen = true"
      >
        <AppIcon name="save" :size="14" />
        Saved worlds
        <span class="rounded-full bg-surface-muted px-1.5 text-[11px] text-muted" data-testid="saves-count">{{ evolution.saves.length }}</span>
      </button>
      <button
        type="button"
        data-testid="effects-toggle"
        :data-level="evolution.effects"
        class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
        :class="evolution.effects === 'off' ? 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover' : 'border-accent-border bg-accent-soft text-accent'"
        :title="`Visual effects: ${evolution.effects}. Off draws the plain world, Low keeps the cheap effects, Full is everything (Q)`"
        :aria-label="`${EFFECTS_LABEL[evolution.effects]}. Press to change.`"
        @click="evolution.cycleEffects()"
      >
        <AppIcon name="wand" :size="13" />
        {{ EFFECTS_LABEL[evolution.effects] }}
      </button>
      <button
        type="button"
        data-testid="sound-toggle"
        :aria-pressed="evolution.sound"
        class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
        :class="evolution.sound ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
        title="Play the world's sounds: births, deaths, new kinds, disasters (S). Off by default."
        @click="evolution.toggleSound()"
      >
        <AppIcon :name="evolution.sound ? 'volume2' : 'volumeX'" :size="13" />
        Sound
      </button>
      <button
        type="button"
        data-testid="follow-toggle"
        :aria-pressed="evolution.follow"
        class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
        :class="evolution.follow ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
        title="Keep the inspected organism in the middle of the view (T)"
        @click="evolution.toggleFollow()"
      >
        <AppIcon name="target" :size="13" />
        Follow
      </button>
      <button
        type="button"
        data-testid="minimap-toggle"
        :aria-pressed="evolution.showMinimap"
        class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
        :class="evolution.showMinimap ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
        title="Show the map of the world (M)"
        @click="evolution.toggleMinimap()"
      >
        <AppIcon name="map" :size="13" />
        Map
      </button>
      <button
        type="button"
        data-testid="grid-toggle"
        :aria-pressed="evolution.showDotGrid"
        class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
        :class="evolution.showDotGrid ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
        title="Show the dot grid: the cells the physics sorts dots into, with the number of dots in each (B)"
        @click="evolution.toggleDotGrid()"
      >
        <AppIcon name="hash" :size="13" />
        Dot grid
      </button>

      <span class="mx-1 h-5 w-px bg-border" aria-hidden="true" />

      <div class="flex items-center gap-1.5" role="group" aria-label="Speed">
        <button
          v-for="speed in SPEEDS"
          :key="speed"
          type="button"
          :data-testid="`speed-${speed}`"
          :aria-pressed="evolution.speed === speed"
          class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
          :class="evolution.speed === speed ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
          :title="`${speed}× speed`"
          @click="evolution.setSpeed(speed)"
        >
          <AppIcon name="zap" :size="12" />
          {{ speed }}×
        </button>
      </div>

      <span class="mx-1 h-5 w-px bg-border" aria-hidden="true" />

      <div class="flex flex-wrap items-center gap-1.5" role="group" aria-label="Tool">
        <button
          v-for="tool in TOOLS"
          :key="tool.id"
          type="button"
          :data-testid="`tool-${tool.id}`"
          :aria-pressed="evolution.tool === tool.id"
          class="inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[12px] font-semibold"
          :class="
            evolution.tool === tool.id
              ? tool.id === 'smite'
                ? 'border-danger-border bg-danger-bg text-danger'
                : 'border-accent-border bg-accent-soft text-accent'
              : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'
          "
          :title="`${tool.hint} (${tool.key.toUpperCase()})`"
          @click="chooseTool(tool.id)"
        >
          <AppIcon :name="tool.icon" :size="13" />
          {{ tool.label }}
        </button>
      </div>

      <div v-if="evolution.tool === 'creature'" class="flex items-center gap-2" data-testid="creature-picker">
        <label v-if="evolution.creatures.length > 0" class="relative">
          <span class="sr-only">Creature to drop</span>
          <AppIcon name="bot" :size="13" class="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 text-muted" />
          <select
            data-testid="creature-select"
            :value="evolution.selectedCreatureId ?? ''"
            class="h-[34px] min-w-[180px] appearance-none rounded-lg border border-control-border bg-surface pl-8 pr-8 text-[12px] font-semibold outline-none focus-visible:ring-2 focus-visible:ring-accent"
            @change="evolution.selectCreature(($event.target as HTMLSelectElement).value || null)"
          >
            <option v-for="creature in evolution.creatures" :key="creature.id" :value="creature.id">{{ creature.name }}</option>
          </select>
          <AppIcon name="chevron-down" :size="12" class="pointer-events-none absolute right-2.5 top-1/2 -translate-y-1/2 text-muted" />
        </label>
        <p v-else class="m-0 inline-flex items-center gap-2 text-[12px] text-muted" data-testid="creature-empty">
          <AppIcon name="info" :size="13" /> No designed creature yet.
          <RouterLink to="/design" data-testid="creature-design-link" class="inline-flex items-center gap-1 font-semibold text-accent">
            <AppIcon name="pencilLine" :size="12" /> Design one
          </RouterLink>
        </p>
      </div>
    </div>

    <p
      v-if="continued"
      class="m-0 flex items-center gap-2 rounded-lg border border-success-border bg-success-bg px-3 py-2 text-[13px] text-success"
      role="status"
      data-testid="evolution-notice"
    >
      <AppIcon name="check" :size="14" />
      {{ continued }}
    </p>
    <p
      v-if="evolution.error"
      class="m-0 flex items-center gap-2 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-[13px] text-danger"
      role="alert"
      data-testid="evolution-error"
    >
      <AppIcon name="alert" :size="14" />
      <span class="min-w-0 flex-1">{{ evolution.error }}</span>
      <button
        type="button"
        class="grid h-6 w-6 place-items-center rounded-md hover:bg-danger-border"
        title="Dismiss"
        aria-label="Dismiss"
        data-testid="evolution-error-dismiss"
        @click="evolution.clearError()"
      >
        <AppIcon name="x" :size="13" />
      </button>
    </p>

    <div class="grid min-h-0 flex-1 grid-cols-[minmax(0,1fr)_340px] gap-3">
      <div class="relative min-h-0" data-testid="evolution-stage">
        <EvolutionCanvas
          ref="canvas"
          :frames="evolution.frames"
          :world-width="evolution.worldWidth"
          :world-height="evolution.worldHeight"
          :tool="evolution.tool"
          :selected-organism-id="evolution.selectedOrganismId"
          :dot-radii="dotRadii"
          :show-grid="evolution.showDotGrid"
          :grid-cell-size="evolution.info?.gridCellSize ?? 0"
          :effects="evolution.effects"
          :follow="evolution.follow"
          :show-minimap="evolution.showMinimap"
          :sound="evolution.sound"
          @toggle-pause="evolution.togglePause()"
          @reset="evolution.reset()"
          @pick="onPick"
          @use-tool="onUseTool"
          @select-tool="chooseTool"
          @toggle-grid="evolution.toggleDotGrid()"
          @toggle-follow="evolution.toggleFollow()"
          @cycle-effects="evolution.cycleEffects()"
          @toggle-minimap="evolution.toggleMinimap()"
          @toggle-sound="evolution.toggleSound()"
          @open-saves="savesOpen = true"
          @open-creatures="creaturesOpen = true"
          @recovered="evolution.clearError()"
          @error="evolution.setError"
          @contextmenu="openMenu"
        />

        <!-- Decorative layer over the canvas: it must never take pointer events (drag, wheel, right-click go to the canvas). -->
        <dl
          class="pointer-events-none absolute left-3 top-3 m-0 grid grid-cols-[auto_auto] gap-x-4 gap-y-0.5 rounded-lg border border-border bg-surface/85 px-3 py-2 text-[12px] shadow-card backdrop-blur"
          data-testid="evolution-overlay"
        >
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="circle" :size="12" /> Dots</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="overlay-dots">{{ numbers.format(evolution.dotCount) }}</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="sun" :size="12" /> Photons</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="overlay-photons">{{ numbers.format(evolution.photonCount) }}</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="clock" :size="12" /> Server tick</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="overlay-tick-ms">{{ evolution.serverTickMs.toFixed(2) }} ms</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="hash" :size="12" /> Tick</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="overlay-tick">{{ numbers.format(evolution.tick) }}</dd>
          <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="activity" :size="12" /> Frames</dt>
          <dd class="m-0 text-right font-semibold tabular-nums" data-testid="overlay-fps">{{ evolution.framesPerSecond.toFixed(0) }}/s</dd>
        </dl>
        <p
          class="pointer-events-none absolute bottom-3 left-3 m-0 inline-flex items-center gap-1.5 rounded-full border border-border bg-surface/85 px-2.5 py-1 text-[11px] text-muted backdrop-blur"
          data-testid="tool-hint"
        >
          <AppIcon :name="toolLabel(evolution.tool).icon" :size="12" />
          {{ toolLabel(evolution.tool).label }}: {{ toolLabel(evolution.tool).hint }}
        </p>
      </div>

      <aside class="flex min-h-0 flex-col gap-3 overflow-y-auto pr-1" data-testid="evolution-side">
        <OrganismInspector
          v-if="evolution.selectedOrganismId !== null"
          :organism-id="evolution.selectedOrganismId"
          :detail="evolution.organism"
          @close="evolution.inspect(null)"
        />
        <EvolutionStatsPanel :stats="evolution.stats" :history="evolution.history" />
        <section class="flex flex-col gap-1.5 rounded-card border border-border bg-surface p-3 shadow-card" data-testid="evolution-legend">
          <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold"><AppIcon name="list" :size="14" class="text-accent" /> Dots</h2>
          <ul class="m-0 flex list-none flex-col gap-1 p-0 text-[12px]">
            <li v-for="name in DOT_TYPES" :key="name" class="flex items-center gap-2" :data-testid="`legend-${name}`">
              <span class="h-3 w-3 shrink-0 rounded-full border border-border" :style="{ background: `rgb(${DOT_KINDS[name].color.join(' ')})` }" />
              <AppIcon :name="DOT_KINDS[name].icon" :size="12" class="text-muted" />
              <span class="font-semibold">{{ DOT_KINDS[name].label }}</span>
              <span class="min-w-0 truncate text-muted" :title="DOT_KINDS[name].does">{{ DOT_KINDS[name].does }}</span>
            </li>
          </ul>
        </section>
      </aside>
    </div>

    <CreaturesDialog
      :open="creaturesOpen"
      :creatures="evolution.creatures"
      :selected-id="evolution.selectedCreatureId"
      :busy="false"
      @close="creaturesOpen = false"
      @use="useCreature"
      @edit="editCreature"
      @delete="evolution.deleteCreature($event.id)"
    />
    <EvolutionSavesDialog
      :open="savesOpen"
      :saves="evolution.saves"
      :busy="evolution.savesBusy"
      :notice="evolution.notice?.text ?? null"
      @close="savesOpen = false"
      @save="evolution.saveWorld($event)"
      @load="continueSave($event)"
      @delete="evolution.deleteSave($event)"
    />
    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" label="Evolution" @close="menu.close" />
  </section>
</template>
