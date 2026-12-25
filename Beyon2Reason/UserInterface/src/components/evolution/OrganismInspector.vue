<script setup lang="ts">
/** The organism the user clicked: who it is, how it is doing and what its genome says. Presentational. */
import { computed, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import AppIcon from '@/components/icons/AppIcon.vue'
import { DOT_KINDS, DOT_TYPES, hslToRgb, speciesHue } from '@/helpers/evolutionKinds'
import { formatDuration, type OrganismDetail } from '@/helpers/evolutionStats'
import BrainActivity from '@/components/evolution/BrainActivity.vue'
import { useEvolutionStore } from '@/stores/evolution'

const props = defineProps<{ organismId: number; detail: OrganismDetail | null }>()
const emit = defineEmits<{ close: [] }>()
const evolution = useEvolutionStore()

// Keeping this organism as a design: a small form (name, then Save) and what came of it.
const naming = ref(false)
const designName = ref('')
const saving = ref(false)
const result = ref<{ ok: boolean; text: string } | null>(null)
const defaultName = () => `Evolved #${props.organismId}`

watch(() => props.organismId, () => {
  naming.value = false
  result.value = null
})

function openForm() {
  designName.value = defaultName()
  result.value = null
  naming.value = true
}

async function saveDesign() {
  saving.value = true
  try {
    const savedName = await evolution.saveOrganismAsDesign(props.organismId, designName.value)
    result.value = { ok: true, text: `Saved “${savedName}”. It is in the Creature tool and the designer now.` }
    naming.value = false
  } catch (caught) {
    result.value = { ok: false, text: caught instanceof Error ? caught.message : String(caught) }
  } finally {
    saving.value = false
  }
}

const energyPercent = computed(() => (props.detail && props.detail.energyCapacity > 0 ? Math.min(100, (props.detail.energy / props.detail.energyCapacity) * 100) : 0))
const swatch = computed(() => {
  const [r, g, b] = hslToRgb(speciesHue(props.detail?.speciesId ?? 0), 0.75, 0.5)
  return `rgb(${Math.round(r * 255)} ${Math.round(g * 255)} ${Math.round(b * 255)})`
})
const bodyEntries = computed(() => DOT_TYPES.filter((name) => (props.detail?.body[name] ?? 0) > 0).map((name) => ({ name, count: props.detail!.body[name]! })))
</script>

<template>
  <section class="flex flex-col gap-2 rounded-card border border-accent-border bg-surface p-3 shadow-card" data-testid="organism-inspector">
    <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold">
      <AppIcon name="eye" :size="14" class="text-accent" />
      Organism #{{ organismId }}
      <span v-if="detail?.found" class="h-3 w-3 rounded-full border border-border" :style="{ background: swatch }" :title="`kind #${detail.speciesId}`" />
      <button
        type="button"
        class="ml-auto grid h-6 w-6 place-items-center rounded-md text-muted hover:bg-surface-hover"
        title="Stop inspecting"
        aria-label="Stop inspecting"
        data-testid="inspector-close"
        @click="emit('close')"
      >
        <AppIcon name="x" :size="13" />
      </button>
    </h2>

    <p v-if="!detail" class="m-0 flex items-center gap-2 text-[12px] text-muted"><AppIcon name="loader" :size="12" class="animate-spin" /> Asking the world…</p>
    <p v-else-if="!detail.found" class="m-0 flex items-center gap-2 text-[12px] text-warning" data-testid="inspector-gone">
      <AppIcon name="skull" :size="12" /> This organism is gone.
    </p>
    <template v-else>
      <div class="flex items-center gap-2 text-[12px]" data-testid="inspector-energy">
        <AppIcon name="zap" :size="12" class="text-warning" />
        <span class="h-2 flex-1 overflow-hidden rounded-full bg-surface-muted"><span class="block h-full rounded-full bg-warning" :style="{ width: `${energyPercent}%` }" /></span>
        <span class="tabular-nums text-muted">{{ detail.energy.toFixed(1) }} / {{ detail.energyCapacity.toFixed(0) }}</span>
      </div>
      <dl class="m-0 grid grid-cols-2 gap-x-3 gap-y-0.5 text-[12px]">
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="split" :size="11" /> Kind</dt>
        <dd class="m-0 text-right tabular-nums" data-testid="inspector-kind">#{{ detail.speciesId }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="layers" :size="11" /> Generation</dt>
        <dd class="m-0 text-right tabular-nums" data-testid="inspector-generation">{{ detail.generation }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="clock" :size="11" /> Age</dt>
        <dd class="m-0 text-right tabular-nums">{{ formatDuration(detail.ageSeconds) }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="plus" :size="11" /> Children</dt>
        <dd class="m-0 text-right tabular-nums">{{ detail.children }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="circle" :size="11" /> Dots</dt>
        <dd class="m-0 text-right tabular-nums" data-testid="inspector-dots">{{ detail.liveDots }}<span v-if="detail.missingDots" class="text-danger"> ({{ detail.missingDots }} missing)</span></dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="cpu" :size="11" /> Brain</dt>
        <dd class="m-0 text-right tabular-nums" data-testid="inspector-brain">
          <template v-if="detail.outputNeurons > 0">{{ detail.inputNeurons }}→{{ detail.hiddenNeurons }}→{{ detail.outputNeurons }}, {{ detail.connections }} links<span v-if="!detail.hasWorkingBrain" class="text-danger"> (off)</span></template>
          <template v-else>none</template>
        </dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="refresh" :size="11" /> Copies at</dt>
        <dd class="m-0 text-right tabular-nums">{{ Math.round(detail.reproductionFraction * 100) }}% energy</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="clock" :size="11" /> Cool-down</dt>
        <dd class="m-0 text-right tabular-nums">{{ formatDuration(detail.reproductionCooldownSeconds) }}</dd>
        <dt class="flex items-center gap-1.5 text-muted"><AppIcon name="shuffle" :size="11" /> Mutates</dt>
        <dd class="m-0 text-right tabular-nums">{{ Math.round(detail.mutationChance * 100) }}% of births</dd>
      </dl>
      <ul class="m-0 flex list-none flex-wrap gap-1.5 p-0" data-testid="inspector-body">
        <li
          v-for="entry in bodyEntries"
          :key="entry.name"
          class="inline-flex items-center gap-1 rounded-full border border-border bg-surface-muted px-2 py-0.5 text-[11px]"
          :title="DOT_KINDS[entry.name].does"
        >
          <AppIcon :name="DOT_KINDS[entry.name].icon" :size="11" /> {{ DOT_KINDS[entry.name].label }} × {{ entry.count }}
        </li>
      </ul>

      <BrainActivity v-if="detail.outputNeurons > 0 || detail.activations.length > 0" :detail="detail" :genome="evolution.inspectedGenome?.organismId === organismId ? evolution.inspectedGenome.genome : null" />

      <div class="flex flex-col gap-1.5 border-t border-border-subtle pt-2" data-testid="save-design">
        <button
          v-if="!naming"
          type="button"
          data-testid="save-design-open"
          class="inline-flex items-center justify-center gap-2 rounded-lg border border-control-border bg-surface px-3 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover"
          title="Keep this organism's body and brain as a design you can drop into the world or change in the designer"
          @click="openForm"
        >
          <AppIcon name="save" :size="13" />
          Save as design
        </button>
        <form v-else class="flex items-center gap-1.5" @submit.prevent="saveDesign">
          <label class="relative min-w-0 flex-1">
            <span class="sr-only">Name of the design</span>
            <AppIcon name="edit" :size="12" class="pointer-events-none absolute left-2 top-1/2 -translate-y-1/2 text-muted" />
            <input
              v-model="designName"
              type="text"
              maxlength="60"
              data-testid="save-design-name"
              class="h-[30px] w-full rounded-lg border border-control-border bg-surface pl-6 pr-2 text-[12px] outline-none focus-visible:ring-2 focus-visible:ring-accent"
            />
          </label>
          <button
            type="submit"
            data-testid="save-design-submit"
            :disabled="saving"
            class="inline-flex items-center gap-1.5 rounded-lg bg-accent px-2.5 py-1.5 text-[12px] font-semibold text-on-accent hover:bg-accent-hover disabled:opacity-60"
          >
            <AppIcon :name="saving ? 'loader' : 'save'" :size="12" :class="saving ? 'animate-spin' : ''" />
            Save
          </button>
          <button
            type="button"
            data-testid="save-design-cancel"
            class="grid h-[30px] w-[30px] place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
            title="Cancel"
            aria-label="Cancel"
            @click="naming = false"
          >
            <AppIcon name="x" :size="13" />
          </button>
        </form>
        <p
          v-if="result"
          class="m-0 flex flex-wrap items-center gap-x-2 gap-y-1 rounded-lg border px-2.5 py-1.5 text-[12px]"
          :class="result.ok ? 'border-success-border bg-success-bg text-success' : 'border-danger-border bg-danger-bg text-danger'"
          :role="result.ok ? 'status' : 'alert'"
          data-testid="save-design-result"
        >
          <AppIcon :name="result.ok ? 'check' : 'alert'" :size="12" />
          <span class="min-w-0 flex-1">{{ result.text }}</span>
          <RouterLink v-if="result.ok" to="/design" data-testid="open-in-designer" class="inline-flex items-center gap-1 font-semibold underline"><AppIcon name="pencilLine" :size="12" /> Open in the designer</RouterLink>
        </p>
      </div>
    </template>
  </section>
</template>
