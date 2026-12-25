<script setup lang="ts">
/**
 * The creatures you designed (or saved from a living organism) in a pop-up, to load one for the Creature tool.
 * A native modal <dialog> like the saved worlds. Presentational: the list comes in, every action leaves as an event.
 */
import { nextTick, ref, watch } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import { describeCounts } from '@/helpers/creatureDesign'
import type { CreatureInfo } from '@/services/creatureApi'

const props = defineProps<{ open: boolean; creatures: CreatureInfo[]; selectedId: string | null; busy: boolean }>()
const emit = defineEmits<{ close: []; use: [creature: CreatureInfo]; edit: [creature: CreatureInfo]; delete: [creature: CreatureInfo] }>()

const dialog = ref<HTMLDialogElement | null>(null)
const menu = useContextMenu()
const confirming = ref<string | null>(null)

watch(
  () => props.open,
  async (open) => {
    await nextTick()
    const element = dialog.value
    if (!element) return
    if (open && !element.open) element.showModal()
    else if (!open && element.open) element.close()
    if (!open) confirming.value = null
  },
  { immediate: true, flush: 'post' },
)

/** Esc closes an open right-click menu first and must not close the dialog as well (same trick as the saved worlds). */
let menuWasOpen = false
function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') menuWasOpen = !!dialog.value?.querySelector('[data-testid="context-menu"]')
}
function onCancel() {
  if (menuWasOpen) menuWasOpen = false
  else emit('close')
}
/** The browser's own `close` event arrives a moment after a programmatic close: it must not close a dialog that was opened again meanwhile. */
function onNativeClose() {
  if (props.open && !dialog.value?.open) emit('close')
}
function onBackdropClick(event: MouseEvent) {
  if (event.target === dialog.value) emit('close')
}

function askDelete(creature: CreatureInfo) {
  if (confirming.value === creature.id) {
    confirming.value = null
    emit('delete', creature)
  } else confirming.value = creature.id
}

function rowMenu(event: MouseEvent, creature: CreatureInfo) {
  menu.open(event, [
    { id: 'use', label: `Use “${creature.name}”`, icon: 'bot', run: () => emit('use', creature) },
    { id: 'edit', label: 'Open in the designer', icon: 'edit', run: () => emit('edit', creature) },
    { id: 'delete', label: 'Delete', icon: 'trash', danger: true, separatorBefore: true, run: () => (confirming.value = creature.id) },
  ])
}
</script>

<template>
  <dialog
    ref="dialog"
    class="m-auto w-[min(620px,92vw)] rounded-card border border-border bg-surface p-0 text-text shadow-card backdrop:bg-black/40"
    data-testid="creatures-dialog"
    aria-labelledby="creatures-dialog-title"
    @close="onNativeClose"
    @cancel.prevent="onCancel"
    @keydown.capture="onKeydown"
    @click="onBackdropClick"
  >
    <div v-if="open" class="flex max-h-[80vh] flex-col gap-3 p-4">
      <header class="flex items-center gap-2">
        <h2 id="creatures-dialog-title" class="m-0 flex items-center gap-2 text-[15px] font-semibold">
          <AppIcon name="bot" :size="16" class="text-accent" />
          My creatures
          <span class="rounded-full bg-surface-muted px-1.5 text-[11px] font-normal text-muted" data-testid="creatures-count">{{ creatures.length }}</span>
        </h2>
        <button
          type="button"
          data-testid="creatures-close"
          class="ml-auto grid h-8 w-8 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
          title="Close (Esc)"
          aria-label="Close my creatures"
          @click="emit('close')"
        >
          <AppIcon name="x" :size="15" />
        </button>
      </header>

      <div class="min-h-0 overflow-y-auto">
        <p v-if="creatures.length === 0" class="m-0 flex items-start gap-2 text-[12px] leading-snug text-muted" data-testid="creatures-empty">
          <AppIcon name="info" :size="13" class="mt-0.5" />
          <span>
            Nothing saved yet. Design one on the Design page, or inspect a living organism and press <strong>Save as design</strong>.
          </span>
        </p>
        <ul v-else class="m-0 flex list-none flex-col gap-1.5 p-0" data-testid="creatures-list">
          <li
            v-for="creature in creatures"
            :key="creature.id"
            class="flex items-center gap-2 rounded-lg border px-2.5 py-1.5"
            :class="creature.id === selectedId ? 'border-accent-border bg-accent-soft' : 'border-border-subtle bg-surface-muted'"
            :data-testid="`creature-${creature.id}`"
            :data-selected="creature.id === selectedId"
            @contextmenu="rowMenu($event, creature)"
          >
            <div class="min-w-0 flex-1">
              <p class="m-0 flex items-center gap-1.5 truncate text-[13px] font-semibold" :title="creature.name">
                {{ creature.name }}
                <span v-if="creature.id === selectedId" class="inline-flex items-center gap-1 text-[11px] font-normal text-accent"><AppIcon name="check" :size="11" /> in the Creature tool</span>
              </p>
              <p class="m-0 truncate text-[11px] text-muted" :title="creature.description">
                {{ describeCounts(creature.dotCount, creature.hiddenNeuronCount, creature.connectionCount) }}<template v-if="creature.description"> · {{ creature.description }}</template>
              </p>
            </div>
            <button
              type="button"
              :data-testid="`use-creature-${creature.id}`"
              :disabled="busy"
              class="inline-flex items-center gap-1.5 rounded-lg bg-accent px-2.5 py-1.5 text-[12px] font-semibold text-on-accent hover:bg-accent-hover disabled:opacity-50"
              title="Pick it in the Creature tool, ready to drop into the world"
              @click="emit('use', creature)"
            >
              <AppIcon name="bot" :size="12" />
              Use
            </button>
            <button
              type="button"
              :data-testid="`edit-creature-${creature.id}`"
              class="grid h-8 w-8 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
              title="Open in the designer"
              :aria-label="`Open ${creature.name} in the designer`"
              @click="emit('edit', creature)"
            >
              <AppIcon name="edit" :size="13" />
            </button>
            <button
              type="button"
              :data-testid="`delete-creature-${creature.id}`"
              :disabled="busy"
              class="inline-flex items-center gap-1 rounded-lg border px-2 py-1.5 text-[12px] font-semibold disabled:opacity-50"
              :class="confirming === creature.id ? 'border-danger-border bg-danger-bg text-danger' : 'border-control-border bg-surface text-muted hover:bg-surface-hover'"
              :title="confirming === creature.id ? 'Press again to delete' : 'Delete this creature'"
              :aria-label="confirming === creature.id ? `Confirm deleting ${creature.name}` : `Delete ${creature.name}`"
              @click="askDelete(creature)"
              @blur="confirming = null"
            >
              <AppIcon name="trash" :size="13" />
              <template v-if="confirming === creature.id">Sure?</template>
            </button>
          </li>
        </ul>
      </div>
      <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" :to="dialog ?? 'body'" label="Creature" @close="menu.close" />
    </div>
  </dialog>
</template>
