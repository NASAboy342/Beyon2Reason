<script setup lang="ts">
/**
 * The saved worlds in a pop-up (a native modal <dialog>: Esc closes it, focus stays inside, the page behind cannot be clicked).
 * Presentational: `open` and the list come in, every action leaves as an event; the panel inside does the work.
 */
import { nextTick, ref, watch } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import EvolutionSavesPanel from '@/components/evolution/EvolutionSavesPanel.vue'
import type { EvolutionSave } from '@/services/evoApi'

const props = defineProps<{ open: boolean; saves: EvolutionSave[]; busy: boolean; notice: string | null }>()
const emit = defineEmits<{ close: []; save: [name: string]; load: [save: EvolutionSave]; delete: [save: EvolutionSave] }>()

const dialog = ref<HTMLDialogElement | null>(null)

watch(
  () => props.open,
  async (open) => {
    await nextTick()
    const element = dialog.value
    if (!element) return
    if (open && !element.open) element.showModal()
    else if (!open && element.open) element.close()
  },
  { immediate: true, flush: 'post' },
)

/**
 * Esc closes a right-click menu inside the dialog first, and must not close the dialog as well. The menu is gone by the time the
 * dialog's own `cancel` arrives, so whether one was open is noted when the key goes down (capture phase, before the menu reacts).
 */
let menuWasOpen = false
function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') menuWasOpen = !!dialog.value?.querySelector('[data-testid="context-menu"]')
}
function onCancel() {
  if (menuWasOpen) menuWasOpen = false
  else emit('close')
}

/** A click on the dark area around the card (the dialog element itself) closes it. */
function onBackdropClick(event: MouseEvent) {
  if (event.target === dialog.value) emit('close')
}
</script>

<template>
  <dialog
    ref="dialog"
    class="m-auto w-[min(580px,92vw)] rounded-card border border-border bg-surface p-0 text-text shadow-card backdrop:bg-black/40"
    data-testid="saves-dialog"
    aria-labelledby="saves-dialog-title"
    @close="emit('close')"
    @cancel.prevent="onCancel"
    @keydown.capture="onKeydown"
    @click="onBackdropClick"
  >
    <div v-if="open" class="flex max-h-[80vh] flex-col gap-3 p-4">
      <header class="flex items-center gap-2">
        <h2 id="saves-dialog-title" class="m-0 flex items-center gap-2 text-[15px] font-semibold">
          <AppIcon name="save" :size="16" class="text-accent" />
          Saved worlds
        </h2>
        <button
          type="button"
          data-testid="saves-close"
          class="ml-auto grid h-8 w-8 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
          title="Close (Esc)"
          aria-label="Close saved worlds"
          @click="emit('close')"
        >
          <AppIcon name="x" :size="15" />
        </button>
      </header>
      <div class="min-h-0 overflow-y-auto">
        <EvolutionSavesPanel flat :saves="saves" :busy="busy" :notice="notice" @save="emit('save', $event)" @load="emit('load', $event)" @delete="emit('delete', $event)" />
      </div>
    </div>
  </dialog>
</template>
