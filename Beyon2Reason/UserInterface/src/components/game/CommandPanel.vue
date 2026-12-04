<script setup lang="ts">
/**
 * What is selected and what it can do: one line per unit type, the structures the selected builders can place, and what a selected
 * factory can produce. Presentational: it reports clicks (`place`, `produce`, `startMoveMode`) and the parent turns them into orders.
 */
import AppIcon from '@/components/icons/AppIcon.vue'
import type { SelectionLine } from '@/helpers/buildMenu'
import type { UnitDefinitionDto } from '@/helpers/gameTypes'
import { unitIcon } from '@/helpers/unitIcons'
import { formatEta, formatProgress, queuedUnitCount, type FactoryReport } from '@/helpers/production'

const props = defineProps<{
  summary: SelectionLine[]
  definitions: UnitDefinitionDto[]
  buildOptions: UnitDefinitionDto[]
  productionOptions: UnitDefinitionDto[]
  placing: UnitDefinitionDto | null
  moveMode: boolean
  canMove: boolean
  /** What the selected factory is making now (null: it is idle or there is no report yet). */
  factoryReport?: FactoryReport | null
}>()
const emit = defineEmits<{
  place: [definition: UnitDefinitionDto]
  produce: [definition: UnitDefinitionDto, count: number]
  startMoveMode: []
  clear: []
}>()

const definitionOf = (identifier: string | null) => (identifier ? props.definitions.find((definition) => definition.identifier === identifier) : undefined)

const healthColor = (fraction: number) => (fraction > 0.5 ? 'bg-success' : fraction > 0.25 ? 'bg-warning' : 'bg-danger')
</script>

<template>
  <section class="flex w-full flex-col gap-2 rounded-lg border border-border bg-surface p-3 text-[12px] shadow-card" data-testid="command-panel">
    <header class="flex items-center gap-2">
      <AppIcon name="pointer" :size="14" class="text-accent" />
      <h2 class="m-0 text-[12px] font-bold uppercase tracking-wide text-text-secondary">Selection</h2>
      <span class="ml-auto flex items-center gap-1">
        <button
          type="button"
          data-testid="move-mode"
          class="inline-flex items-center gap-1.5 rounded-md border px-2 py-1 text-[11px] font-semibold disabled:opacity-40"
          :class="moveMode ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
          :disabled="!canMove"
          :aria-pressed="moveMode"
          title="Move: then click the ground (M)"
          @click="emit('startMoveMode')"
        >
          <AppIcon name="move" :size="12" />
          Move
        </button>
        <button
          type="button"
          data-testid="clear-selection"
          class="grid h-[26px] w-[26px] place-items-center rounded-md border border-control-border bg-surface text-text-secondary hover:bg-surface-hover disabled:opacity-40"
          :disabled="summary.length === 0"
          title="Clear selection (Esc)"
          aria-label="Clear selection"
          @click="emit('clear')"
        >
          <AppIcon name="x" :size="12" />
        </button>
      </span>
    </header>

    <p v-if="summary.length === 0" class="m-0 flex items-center gap-2 text-muted" data-testid="selection-empty">
      <AppIcon name="info" :size="13" />
      Drag a box or click a unit.
    </p>
    <ul v-else class="m-0 flex list-none flex-col gap-1 p-0" data-testid="selection-lines">
      <li v-for="line in summary" :key="line.typeIndex" class="flex items-center gap-2" :data-testid="`selection-line-${line.typeIndex}`">
        <AppIcon :name="unitIcon(definitions[line.typeIndex]!)" :size="14" class="text-text-secondary" />
        <span class="font-semibold tabular-nums" data-testid="selection-count">{{ line.count }} ×</span>
        <span class="min-w-0 flex-1 truncate">{{ line.name }}</span>
        <span class="h-1.5 w-14 overflow-hidden rounded-full bg-surface-muted" :title="`Health ${(line.health * 100).toFixed(0)}%`">
          <span class="block h-full" :class="healthColor(line.health)" :style="{ width: `${line.health * 100}%` }" />
        </span>
      </li>
    </ul>

    <template v-if="buildOptions.length > 0">
      <h3 class="m-0 mt-1 flex items-center gap-2 text-[11px] font-bold uppercase tracking-wide text-muted">
        <AppIcon name="hammer" :size="12" /> Build
      </h3>
      <div class="grid grid-cols-2 gap-1.5" data-testid="build-options">
        <button
          v-for="option in buildOptions"
          :key="option.identifier"
          type="button"
          :data-testid="`build-${option.identifier}`"
          class="flex flex-col items-start gap-0.5 rounded-md border px-2 py-1.5 text-left"
          :class="placing?.identifier === option.identifier ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
          :aria-pressed="placing?.identifier === option.identifier"
          :title="`Place ${option.name}, then click the map (Esc cancels)`"
          @click="emit('place', option)"
        >
          <span class="flex items-center gap-1.5 font-semibold"><AppIcon :name="unitIcon(option)" :size="13" /> {{ option.name }}<span v-if="option.techLevel > 1" class="rounded border border-accent-border bg-accent-soft px-1 text-[9px] font-bold text-accent" title="Second tier">T{{ option.techLevel }}</span></span>
          <span class="flex items-center gap-2 text-[11px] text-muted tabular-nums">
            <span class="inline-flex items-center gap-0.5"><AppIcon name="box" :size="10" />{{ option.metalCost }}</span>
            <span class="inline-flex items-center gap-0.5"><AppIcon name="zap" :size="10" />{{ option.energyCost }}</span>
          </span>
        </button>
      </div>
    </template>

    <template v-if="productionOptions.length > 0">
      <h3 class="m-0 mt-1 flex items-center gap-2 text-[11px] font-bold uppercase tracking-wide text-muted">
        <AppIcon name="factory" :size="12" /> Produce
      </h3>
      <div
        class="flex flex-col gap-1.5 rounded-md border border-border bg-surface-muted px-2.5 py-2"
        data-testid="factory-status"
        :data-state="factoryReport ? (factoryReport.isWaitingForResources ? 'waiting' : 'working') : 'idle'"
      >
        <template v-if="factoryReport && definitionOf(factoryReport.currentUnitTypeIdentifier)">
          <div class="flex items-center gap-2">
            <AppIcon :name="unitIcon(definitionOf(factoryReport.currentUnitTypeIdentifier)!)" :size="15" class="text-accent" />
            <span class="min-w-0 flex-1 truncate font-semibold" data-testid="factory-current">{{ definitionOf(factoryReport.currentUnitTypeIdentifier)!.name }}</span>
            <span class="inline-flex items-center gap-1 text-[11px] text-muted tabular-nums" data-testid="factory-eta"><AppIcon name="clock" :size="11" />{{ formatEta(factoryReport.secondsLeft) }}</span>
          </div>
          <div
            class="h-2 overflow-hidden rounded-full bg-surface"
            role="progressbar"
            aria-label="Production progress"
            aria-valuemin="0"
            aria-valuemax="100"
            :aria-valuenow="Math.floor(factoryReport.progress * 100)"
            data-testid="factory-progress"
          >
            <span class="block h-full rounded-full transition-[width] duration-300" :class="factoryReport.isWaitingForResources ? 'bg-warning' : 'bg-accent'" :style="{ width: `${factoryReport.progress * 100}%` }" />
          </div>
          <div class="flex items-center gap-2 text-[11px] text-muted">
            <span class="tabular-nums" data-testid="factory-percent">{{ formatProgress(factoryReport.progress) }}</span>
            <span v-if="factoryReport.isWaitingForResources" class="inline-flex items-center gap-1 font-semibold text-warning" data-testid="factory-waiting"><AppIcon name="alert" :size="11" />Waiting for metal or energy</span>
            <span class="ml-auto inline-flex items-center gap-1 tabular-nums" data-testid="factory-queued"><AppIcon name="layers" :size="11" />{{ queuedUnitCount(factoryReport) }} queued</span>
          </div>
          <ul class="m-0 flex list-none flex-wrap gap-1 p-0" data-testid="factory-queue">
            <li
              v-for="(run, position) in factoryReport.queue"
              :key="position"
              class="inline-flex items-center gap-1 rounded border border-control-border bg-surface px-1.5 py-0.5 text-[11px] tabular-nums"
              :class="position === 0 ? 'border-accent-border text-accent' : 'text-text-secondary'"
            >
              <AppIcon v-if="definitionOf(run.unitTypeIdentifier)" :name="unitIcon(definitionOf(run.unitTypeIdentifier)!)" :size="11" />
              {{ run.count }} × {{ definitionOf(run.unitTypeIdentifier)?.name ?? run.unitTypeIdentifier }}
            </li>
          </ul>
        </template>
        <p v-else class="m-0 flex items-center gap-2 text-muted" data-testid="factory-idle">
          <AppIcon name="info" :size="13" />
          Idle: nothing is queued.
        </p>
      </div>
      <ul class="m-0 flex list-none flex-col gap-1 p-0" data-testid="production-options">
        <li v-for="option in productionOptions" :key="option.identifier" class="flex items-center gap-2">
          <AppIcon :name="unitIcon(option)" :size="13" class="text-text-secondary" />
          <span class="min-w-0 flex-1">
            <span class="block truncate font-semibold">{{ option.name }}<span v-if="option.techLevel > 1" class="ml-1.5 rounded border border-accent-border bg-accent-soft px-1 text-[9px] font-bold text-accent" title="Second tier">T{{ option.techLevel }}</span></span>
            <span class="flex items-center gap-2 text-[11px] text-muted tabular-nums">
              <span class="inline-flex items-center gap-0.5"><AppIcon name="box" :size="10" />{{ option.metalCost }}</span>
              <span class="inline-flex items-center gap-0.5"><AppIcon name="zap" :size="10" />{{ option.energyCost }}</span>
            </span>
          </span>
          <button
            v-for="count in [1, 5]"
            :key="count"
            type="button"
            :data-testid="`produce-${option.identifier}-${count}`"
            class="inline-flex items-center gap-1 rounded-md border border-control-border bg-surface px-2 py-1 text-[11px] font-semibold text-text-secondary hover:bg-surface-hover"
            :title="`Queue ${count} × ${option.name}`"
            :aria-label="`Queue ${count} ${option.name}`"
            @click="emit('produce', option, count)"
          >
            <AppIcon name="plus" :size="11" />{{ count }}
          </button>
        </li>
      </ul>
    </template>
  </section>
</template>
