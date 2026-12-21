<script setup lang="ts">
import { onBeforeUnmount, onMounted } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import { shortcut } from '@/components/context-menu/contextMenu'
import BodyEditor from '@/components/design/BodyEditor.vue'
import BrainEditor from '@/components/design/BrainEditor.vue'
import CreatureLibrary from '@/components/design/CreatureLibrary.vue'
import DesignSummary from '@/components/design/DesignSummary.vue'
import LifeEditor from '@/components/design/LifeEditor.vue'
import { useCreatureDesignerStore, type DesignTab } from '@/stores/creatureDesigner'

const store = useCreatureDesignerStore()
const TABS: { id: DesignTab; label: string; icon: IconName; hint: string }[] = [
  { id: 'body', label: 'Body', icon: 'dna', hint: 'Which dots it is made of and how they hang together' },
  { id: 'brain', label: 'Brain', icon: 'cpu', hint: 'Wire what it senses to what it does' },
  { id: 'life', label: 'Life', icon: 'heart', hint: 'How and when it makes copies of itself' },
]

const typingInside = (event: KeyboardEvent) => ['INPUT', 'TEXTAREA', 'SELECT'].includes((event.target as HTMLElement | null)?.tagName ?? '')

function onKeys(event: KeyboardEvent) {
  const command = event.ctrlKey || event.metaKey
  if (!command) return
  const key = event.key.toLowerCase()
  if (key === 's') {
    event.preventDefault()
    void store.save()
  } else if (key === 'z' && !typingInside(event)) {
    event.preventDefault()
    if (event.shiftKey) store.redo()
    else store.undo()
  } else if (key === 'y' && !typingInside(event)) {
    event.preventDefault()
    store.redo()
  }
}

onMounted(() => {
  void store.init()
  window.addEventListener('keydown', onKeys)
})
onBeforeUnmount(() => window.removeEventListener('keydown', onKeys))
</script>

<template>
  <section class="flex h-[calc(100vh-7rem)] min-h-[560px] flex-col gap-3" data-testid="design-view">
    <div class="flex flex-wrap items-center gap-x-4 gap-y-2">
      <h1 class="m-0 flex items-center gap-2 text-[20px] font-bold tracking-tight">
        <AppIcon name="pencilLine" :size="18" class="text-accent" />
        Design
      </h1>
      <p class="m-0 text-[12px] text-muted">Build your own creature, save it, then drop it into the world with the Creature tool.</p>
    </div>

    <p v-if="store.loadError" class="m-0 flex items-center gap-2 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-[13px] text-danger" role="alert" data-testid="design-load-error">
      <AppIcon name="alert" :size="14" />
      <span class="min-w-0 flex-1">Could not load the designer: {{ store.loadError }}</span>
      <button type="button" data-testid="design-retry" class="inline-flex items-center gap-1.5 rounded-lg border border-danger-border bg-surface px-2.5 py-1 text-[12px] font-semibold" @click="store.init()">
        <AppIcon name="refresh" :size="12" /> Retry
      </button>
    </p>

    <template v-if="store.ready && store.genome && store.catalog">
      <!-- name, note, actions -->
      <div class="flex flex-wrap items-center gap-2" data-testid="design-header">
        <label class="relative w-[240px]">
          <span class="sr-only">Name of the creature</span>
          <AppIcon name="edit" :size="13" class="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 text-muted" />
          <input
            v-model="store.name"
            type="text"
            :maxlength="store.catalog.limits.maximumNameLength"
            placeholder="Name your creature"
            data-testid="design-name"
            class="h-[34px] w-full rounded-lg border border-control-border bg-surface pl-8 pr-2 text-[13px] font-semibold outline-none focus-visible:ring-2 focus-visible:ring-accent"
          />
        </label>
        <label class="relative min-w-[220px] flex-1">
          <span class="sr-only">A note about the creature</span>
          <AppIcon name="list" :size="13" class="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 text-muted" />
          <input
            v-model="store.description"
            type="text"
            :maxlength="store.catalog.limits.maximumDescriptionLength"
            placeholder="A note: what is it for?"
            data-testid="design-note"
            class="h-[34px] w-full rounded-lg border border-control-border bg-surface pl-8 pr-2 text-[13px] outline-none focus-visible:ring-2 focus-visible:ring-accent"
          />
        </label>
        <span
          v-if="store.dirty"
          class="inline-flex items-center gap-1.5 rounded-full border border-warning-border bg-warning-bg px-2.5 py-0.5 text-[11px] font-semibold text-warning"
          data-testid="design-dirty"
          title="There are changes that are not saved"
        >
          <AppIcon name="circle" :size="10" /> Unsaved
        </span>
        <button
          type="button"
          data-testid="design-undo"
          :disabled="!store.canUndo"
          class="grid h-[34px] w-[34px] place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover disabled:opacity-50"
          :title="`Undo (${shortcut('Z')})`"
          aria-label="Undo"
          @click="store.undo()"
        >
          <AppIcon name="undo" :size="15" />
        </button>
        <button
          type="button"
          data-testid="design-redo"
          :disabled="!store.canRedo"
          class="grid h-[34px] w-[34px] place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover disabled:opacity-50"
          :title="`Redo (${shortcut('Shift+Z')})`"
          aria-label="Redo"
          @click="store.redo()"
        >
          <AppIcon name="redo" :size="15" />
        </button>
        <button
          type="button"
          data-testid="design-save"
          :disabled="store.busy"
          class="inline-flex items-center gap-2 rounded-lg bg-accent px-3.5 py-2 text-[13px] font-semibold text-on-accent hover:bg-accent-hover disabled:opacity-50"
          :title="`Save (${shortcut('S')}). A new name makes a new creature; the same name replaces it.`"
          @click="store.save()"
        >
          <AppIcon :name="store.busy ? 'loader' : 'save'" :size="14" :class="store.busy ? 'animate-spin' : ''" />
          Save
        </button>
      </div>

      <p v-if="store.discardPrompt" class="m-0 flex flex-wrap items-center gap-2 rounded-lg border border-warning-border bg-warning-bg px-3 py-2 text-[13px] text-warning" role="alertdialog" data-testid="discard-prompt">
        <AppIcon name="alert" :size="14" />
        <span class="min-w-0 flex-1">{{ store.discardPrompt.text }}</span>
        <button type="button" data-testid="discard-confirm" class="inline-flex items-center gap-1.5 rounded-lg border border-warning-border bg-surface px-2.5 py-1 text-[12px] font-semibold" @click="store.confirmDiscard()">
          <AppIcon name="trash" :size="12" /> Discard changes
        </button>
        <button type="button" data-testid="discard-cancel" class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1 text-[12px] font-semibold text-text-secondary" @click="store.cancelDiscard()">
          <AppIcon name="x" :size="12" /> Keep editing
        </button>
      </p>
      <p v-if="store.error" class="m-0 flex items-center gap-2 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-[13px] text-danger" role="alert" data-testid="design-error">
        <AppIcon name="alert" :size="14" />
        <span class="min-w-0 flex-1">{{ store.error }}</span>
        <button type="button" class="grid h-6 w-6 place-items-center rounded-md hover:bg-danger-border" title="Dismiss" aria-label="Dismiss" data-testid="design-error-dismiss" @click="store.error = null">
          <AppIcon name="x" :size="13" />
        </button>
      </p>
      <p v-else-if="store.notice" class="m-0 flex items-center gap-2 rounded-lg border border-success-border bg-success-bg px-3 py-2 text-[13px] text-success" role="status" data-testid="design-notice">
        <AppIcon name="check" :size="14" />
        <span class="min-w-0 flex-1">{{ store.notice }}</span>
        <button type="button" class="grid h-6 w-6 place-items-center rounded-md hover:bg-success-border" title="Dismiss" aria-label="Dismiss" data-testid="design-notice-dismiss" @click="store.notice = null">
          <AppIcon name="x" :size="13" />
        </button>
      </p>

      <div class="grid min-h-0 flex-1 grid-cols-[220px_minmax(0,1fr)_230px] gap-3">
        <CreatureLibrary />

        <div class="flex min-h-0 min-w-0 flex-col gap-2">
          <div class="flex items-center gap-1.5" role="tablist" aria-label="Part of the creature">
            <button
              v-for="tab in TABS"
              :key="tab.id"
              type="button"
              role="tab"
              :data-testid="`tab-${tab.id}`"
              :aria-selected="store.tab === tab.id"
              class="inline-flex items-center gap-1.5 rounded-lg border px-3 py-1.5 text-[13px] font-semibold"
              :class="store.tab === tab.id ? 'border-accent-border bg-accent-soft text-accent' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
              :title="tab.hint"
              @click="store.tab = tab.id"
            >
              <AppIcon :name="tab.icon" :size="14" />
              {{ tab.label }}
            </button>
          </div>
          <BodyEditor v-if="store.tab === 'body'" />
          <BrainEditor v-else-if="store.tab === 'brain'" />
          <LifeEditor v-else />
        </div>

        <DesignSummary />
      </div>
    </template>
    <p v-else-if="!store.loadError" class="m-0 flex items-center gap-2 text-[13px] text-muted" data-testid="design-loading"><AppIcon name="loader" :size="14" class="animate-spin" /> Loading the designer…</p>
  </section>
</template>
