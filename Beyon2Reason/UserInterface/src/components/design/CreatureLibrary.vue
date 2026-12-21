<script setup lang="ts">
/** The left column: the saved creatures (open, duplicate, delete with a second press, right-click menu) and the ways to start a new one. */
import { ref } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { tidy } from '@/components/context-menu/contextMenu'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import type { IconName } from '@/components/icons/icons'
import type { CreatureInfo } from '@/services/creatureApi'
import { describeCounts } from '@/helpers/creatureDesign'
import { useCreatureDesignerStore } from '@/stores/creatureDesigner'

const store = useCreatureDesignerStore()
const menu = useContextMenu()
const confirming = ref<string | null>(null)
const TEMPLATE_ICONS: Record<string, IconName> = { plant: 'leaf', grazer: 'bug', hunter: 'skull' }

async function askDelete(creature: CreatureInfo) {
  if (confirming.value !== creature.id) {
    confirming.value = creature.id
    return
  }
  confirming.value = null
  await store.deleteCreature(creature.id)
}

function rowMenu(event: MouseEvent, creature: CreatureInfo) {
  menu.open(event, [
    { id: 'open', label: `Open “${creature.name}”`, icon: 'folder', run: () => store.openCreature(creature.id) },
    { id: 'duplicate', label: 'Duplicate', icon: 'copy', run: () => store.duplicateCreature(creature.id) },
    { id: 'delete', label: 'Delete', icon: 'trash', danger: true, separatorBefore: true, run: () => (confirming.value = creature.id) },
  ])
}

function libraryMenu(event: MouseEvent) {
  menu.open(
    event,
    tidy([
      { id: 'new', label: 'New creature', icon: 'plus', run: () => store.newDesign() },
      ...store.templates.map((template, position) => ({
        id: `template-${template.name}`,
        label: `Start from the ${template.name}`,
        icon: TEMPLATE_ICONS[template.name] ?? 'dna',
        separatorBefore: position === 0,
        run: () => store.fromTemplate(template.name),
      })),
    ]),
  )
}
</script>

<template>
  <aside class="flex min-h-0 flex-col gap-3 overflow-y-auto" data-testid="creature-library" @contextmenu="libraryMenu">
    <section class="flex flex-col gap-2 rounded-card border border-border bg-surface p-3 shadow-card">
      <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold"><AppIcon name="plus" :size="14" class="text-accent" /> Start</h2>
      <button
        type="button"
        data-testid="new-creature"
        class="inline-flex items-center justify-center gap-2 rounded-lg bg-accent px-3 py-2 text-[13px] font-semibold text-on-accent hover:bg-accent-hover"
        @click="store.newDesign()"
      >
        <AppIcon name="plus" :size="14" />
        New creature
      </button>
      <p class="m-0 text-[11px] text-muted">Or start from one of the world's own:</p>
      <div class="flex flex-wrap gap-1.5">
        <button
          v-for="template in store.templates"
          :key="template.name"
          type="button"
          :data-testid="`template-${template.name}`"
          class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-2.5 py-1.5 text-[12px] font-semibold capitalize text-text-secondary hover:bg-surface-hover"
          :title="`A copy of the ${template.name} to change`"
          @click="store.fromTemplate(template.name)"
        >
          <AppIcon :name="TEMPLATE_ICONS[template.name] ?? 'dna'" :size="13" />
          {{ template.name }}
        </button>
      </div>
    </section>

    <section class="flex flex-col gap-2 rounded-card border border-border bg-surface p-3 shadow-card">
      <h2 class="m-0 flex items-center gap-2 text-[13px] font-semibold">
        <AppIcon name="folder" :size="14" class="text-accent" />
        My creatures
        <span class="ml-auto text-[11px] font-normal text-muted" data-testid="library-count">{{ store.library.length }}</span>
      </h2>
      <p v-if="store.library.length === 0" class="m-0 flex items-start gap-2 text-[12px] leading-snug text-muted" data-testid="library-empty">
        <AppIcon name="info" :size="13" class="mt-0.5" /> Nothing saved yet. Design something and press Save: it then shows up in the simulation's Creature tool.
      </p>
      <ul v-else class="m-0 flex list-none flex-col gap-1.5 p-0" data-testid="library-list">
        <li
          v-for="creature in store.library"
          :key="creature.id"
          class="flex items-center gap-1.5 rounded-lg border px-2 py-1.5"
          :class="store.currentId === creature.id ? 'border-accent-border bg-accent-soft' : 'border-border-subtle bg-surface-muted'"
          :data-testid="`creature-${creature.id}`"
          @contextmenu.stop="rowMenu($event, creature)"
        >
          <button
            type="button"
            :data-testid="`open-${creature.id}`"
            class="flex min-w-0 flex-1 items-center gap-2 rounded-md text-left"
            :title="creature.description || creature.name"
            @click="store.openCreature(creature.id)"
          >
            <AppIcon name="dna" :size="14" class="text-muted" />
            <span class="min-w-0">
              <span class="block truncate text-[13px] font-semibold">{{ creature.name }}</span>
              <span class="block truncate text-[11px] text-muted">{{ describeCounts(creature.dotCount, creature.hiddenNeuronCount, creature.connectionCount) }}</span>
            </span>
          </button>
          <button
            type="button"
            :data-testid="`duplicate-${creature.id}`"
            class="grid h-7 w-7 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
            title="Duplicate"
            :aria-label="`Duplicate ${creature.name}`"
            @click="store.duplicateCreature(creature.id)"
          >
            <AppIcon name="copy" :size="13" />
          </button>
          <button
            type="button"
            :data-testid="`delete-${creature.id}`"
            :disabled="store.busy"
            class="inline-flex h-7 items-center gap-1 rounded-lg border px-1.5 text-[11px] font-semibold disabled:opacity-50"
            :class="confirming === creature.id ? 'border-danger-border bg-danger-bg text-danger' : 'border-control-border bg-surface text-muted hover:bg-surface-hover'"
            :title="confirming === creature.id ? 'Press again to delete' : 'Delete'"
            :aria-label="confirming === creature.id ? `Confirm deleting ${creature.name}` : `Delete ${creature.name}`"
            @click="askDelete(creature)"
            @blur="confirming = null"
          >
            <AppIcon name="trash" :size="13" />
            <template v-if="confirming === creature.id">Sure?</template>
          </button>
        </li>
      </ul>
    </section>
    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" label="Creatures" @close="menu.close" />
  </aside>
</template>
