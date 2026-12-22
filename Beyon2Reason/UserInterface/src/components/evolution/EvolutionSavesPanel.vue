<script setup lang="ts">
/**
 * Saved worlds: name it and save, continue one, delete one (asks first). Presentational: the list comes in as a prop,
 * every action leaves as an event. Each row also has a right-click menu with the same two actions.
 */
import { ref } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import type { EvolutionSave } from '@/services/evoApi'
import { defaultSaveName, formatBytes, formatDuration, formatSavedAt } from '@/helpers/evolutionStats'

defineProps<{ saves: EvolutionSave[]; busy: boolean; notice: string | null; /** Inside a dialog: no card of its own and no heading (the dialog has them). */ flat?: boolean }>()
const emit = defineEmits<{ save: [name: string]; load: [save: EvolutionSave]; delete: [save: EvolutionSave] }>()

const menu = useContextMenu()
const section = ref<HTMLElement | null>(null)
/** Inside the saves dialog the menu must live in the dialog: everything outside a modal dialog is inert. */
const menuHost = () => (section.value?.closest('dialog') as HTMLElement | null) ?? 'body'
const name = ref('')
/** The save whose delete button was pressed once: the next press confirms. */
const confirming = ref<string | null>(null)

function saveNow() {
  emit('save', name.value.trim() || defaultSaveName())
  name.value = ''
}

function askDelete(save: EvolutionSave) {
  if (confirming.value === save.id) {
    confirming.value = null
    emit('delete', save)
  } else confirming.value = save.id
}

function rowMenu(event: MouseEvent, save: EvolutionSave) {
  menu.open(event, [
    { id: 'load', label: `Continue “${save.name}”`, icon: 'play', disabled: false, run: () => emit('load', save) },
    { id: 'overwrite', label: 'Save over it', icon: 'save', run: () => emit('save', save.name) },
    { id: 'delete', label: 'Delete', icon: 'trash', danger: true, separatorBefore: true, run: () => (confirming.value = save.id) },
  ])
}
</script>

<template>
  <section ref="section" class="flex flex-col gap-2" :class="flat ? '' : 'rounded-card border border-border bg-surface p-3 shadow-card'" data-testid="evolution-saves">
    <h2 v-if="!flat" class="m-0 flex items-center gap-2 text-[13px] font-semibold">
      <AppIcon name="save" :size="14" class="text-accent" />
      Saved worlds
    </h2>

    <form class="flex items-center gap-2" @submit.prevent="saveNow">
      <label class="relative min-w-0 flex-1">
        <AppIcon name="edit" :size="13" class="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 text-muted" />
        <input
          v-model="name"
          type="text"
          maxlength="60"
          placeholder="Name this world"
          aria-label="Name of the save"
          data-testid="save-name"
          class="h-[34px] w-full rounded-lg border border-control-border bg-surface pl-8 pr-2 text-[13px] outline-none focus-visible:ring-2 focus-visible:ring-accent"
        />
      </label>
      <button
        type="submit"
        data-testid="save-world"
        :disabled="busy"
        class="inline-flex items-center gap-2 rounded-lg bg-accent px-3 py-2 text-[13px] font-semibold text-on-accent hover:bg-accent-hover disabled:opacity-50"
      >
        <AppIcon :name="busy ? 'loader' : 'save'" :size="14" :class="busy ? 'animate-spin' : ''" />
        Save
      </button>
    </form>

    <p v-if="notice" class="m-0 flex items-center gap-1.5 text-[12px] text-success" data-testid="saves-notice" role="status">
      <AppIcon name="check" :size="12" /> {{ notice }}
    </p>

    <p v-if="saves.length === 0" class="m-0 flex items-center gap-2 text-[12px] text-muted" data-testid="saves-empty">
      <AppIcon name="folder" :size="12" /> Nothing saved yet. A save keeps every organism, genome and photon so you can continue later.
    </p>
    <ul v-else class="m-0 flex list-none flex-col gap-1.5 p-0" data-testid="saves-list">
      <li
        v-for="save in saves"
        :key="save.id"
        class="flex items-center gap-2 rounded-lg border border-border-subtle bg-surface-muted px-2.5 py-1.5"
        :data-testid="`save-${save.id}`"
        @contextmenu="rowMenu($event, save)"
      >
        <div class="min-w-0 flex-1">
          <p class="m-0 truncate text-[13px] font-semibold" :title="save.name">{{ save.name }}</p>
          <p class="m-0 truncate text-[11px] text-muted">
            {{ formatSavedAt(save.savedAtUtc) }} · {{ formatDuration(save.seconds) }} · {{ save.organisms }} alive · {{ save.species }} kinds · gen {{ save.maximumGeneration }} · {{ formatBytes(save.sizeInBytes) }}
          </p>
        </div>
        <button
          type="button"
          :data-testid="`load-${save.id}`"
          :disabled="busy"
          class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover disabled:opacity-50"
          @click="emit('load', save)"
        >
          <AppIcon name="play" :size="12" />
          Continue
        </button>
        <button
          type="button"
          :data-testid="`delete-${save.id}`"
          :disabled="busy"
          class="inline-flex items-center gap-1 rounded-lg border px-2 py-1.5 text-[12px] font-semibold disabled:opacity-50"
          :class="confirming === save.id ? 'border-danger-border bg-danger-bg text-danger' : 'border-control-border bg-surface text-muted hover:bg-surface-hover'"
          :title="confirming === save.id ? 'Press again to delete' : 'Delete this save'"
          :aria-label="confirming === save.id ? `Confirm deleting ${save.name}` : `Delete ${save.name}`"
          @click="askDelete(save)"
          @blur="confirming = null"
        >
          <AppIcon name="trash" :size="13" />
          <template v-if="confirming === save.id">Sure?</template>
        </button>
      </li>
    </ul>

    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" :to="menuHost()" label="Save" @close="menu.close" />
  </section>
</template>
