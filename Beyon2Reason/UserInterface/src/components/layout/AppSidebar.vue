<script setup lang="ts">
/**
 * The app's left navigation, collapsible to an icon rail (factory standard: every app with a sidebar uses this).
 * Presentational: items and the collapsed flag come in, `toggle` goes out (state lives in `useSidebarCollapse`).
 * - Expanded: icon + label. Collapsed: icon only; every item then carries `title` and `aria-label` (hard rule 7) and keeps its test id.
 * - The toggle button, the Ctrl/⌘+B shortcut and the right-click menu of the sidebar (rule 8) all call the same `toggle`.
 * - The active route is marked with `aria-current` (RouterLink) and the same highlight as before.
 * Put it in the shell grid: `:style="{ gridTemplateColumns: `${sidebarColumn(collapsed)} minmax(0, 1fr)` }"`.
 */
import { computed } from 'vue'
import { RouterLink } from 'vue-router'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { shortcut, type MenuItem } from '@/components/context-menu/contextMenu'
import { useContextMenu } from '@/components/context-menu/useContextMenu'

export interface SidebarItem {
  to: string
  label: string
  icon: IconName
  testId: string
}

/** `brandImage`: the app's real logo (the same file as the OS icon, e.g. `/app-icon.svg` from `public/`). Without it the brand shows the `brandIcon` glyph on a tile. */
/** `menuItems`: extra items for the sidebar's right-click menu (rule 8: whatever the `footer` slot offers as a button is also an item here). */
const props = defineProps<{ brand: string; brandIcon: IconName; brandImage?: string; items: SidebarItem[]; collapsed: boolean; menuItems?: MenuItem[] }>()
const emit = defineEmits<{ toggle: [] }>()

const menu = useContextMenu()
const toggleLabel = computed(() => (props.collapsed ? 'Expand sidebar' : 'Collapse sidebar'))

function openMenu(event: MouseEvent) {
  const extra = (props.menuItems ?? []).map((item, position) => (position === 0 ? { ...item, separatorBefore: true } : item))
  menu.open(event, [{ id: 'toggle-sidebar', label: toggleLabel.value, icon: 'panelLeft', shortcut: shortcut('B'), run: () => emit('toggle') }, ...extra])
}
</script>

<template>
  <aside
    class="sticky top-0 flex h-screen flex-col border-r border-border bg-surface py-7 transition-[padding] duration-150"
    :class="collapsed ? 'px-2' : 'px-4'"
    data-testid="sidebar"
    :data-collapsed="collapsed"
    @contextmenu="openMenu"
  >
    <div class="flex items-center gap-2.5 pb-7 text-[15px] font-bold tracking-tight" :class="collapsed ? 'justify-center' : 'px-2.5'">
      <img v-if="brandImage" :src="brandImage" alt="" width="30" height="30" class="h-[30px] w-[30px] shrink-0 rounded-[9px]" data-testid="sidebar-logo" :title="collapsed ? brand : undefined" />
      <span v-else class="grid h-[30px] w-[30px] shrink-0 place-items-center rounded-[9px] bg-text text-bg" :title="collapsed ? brand : undefined">
        <AppIcon :name="brandIcon" :size="16" />
      </span>
      <span v-if="!collapsed" class="min-w-0 truncate" data-testid="sidebar-brand">{{ brand }}</span>
    </div>

    <nav class="flex flex-col gap-0.5" aria-label="Main">
      <RouterLink
        v-for="item in items"
        :key="item.to"
        :to="item.to"
        :data-testid="item.testId"
        :title="collapsed ? item.label : undefined"
        :aria-label="collapsed ? item.label : undefined"
        class="flex items-center rounded-lg py-2 text-[13px] text-muted hover:bg-surface-hover hover:text-text"
        :class="collapsed ? 'justify-center px-0' : 'gap-2.5 px-2.5'"
        active-class="bg-surface-hover font-semibold !text-text"
      >
        <AppIcon :name="item.icon" :size="16" />
        <span v-if="!collapsed">{{ item.label }}</span>
      </RouterLink>
    </nav>

    <!-- Below the nav, above the collapse button: the app's own footer controls (a version button, say). It receives `collapsed`. -->
    <div class="mt-auto flex flex-col gap-0.5">
      <slot name="footer" :collapsed="collapsed" />
    <button
      type="button"
      data-testid="sidebar-toggle"
      class="flex items-center rounded-lg py-2 text-[13px] text-muted hover:bg-surface-hover hover:text-text"
      :class="collapsed ? 'justify-center px-0' : 'gap-2.5 px-2.5'"
      :title="`${toggleLabel} (${shortcut('B')})`"
      :aria-label="toggleLabel"
      :aria-expanded="!collapsed"
      @click="emit('toggle')"
    >
      <AppIcon name="panelLeft" :size="16" />
      <span v-if="!collapsed">Collapse</span>
    </button>
    </div>

    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" label="Sidebar" @close="menu.close" />
  </aside>
</template>
