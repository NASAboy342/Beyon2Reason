<script setup lang="ts">
import { RouterView } from 'vue-router'
import AppIcon from '@/components/icons/AppIcon.vue'
import AppSidebar, { type SidebarItem } from '@/components/layout/AppSidebar.vue'
import { useSidebarCollapse } from '@/components/layout/useSidebarCollapse'
import { sidebarColumn } from '@/helpers/sidebarCollapse'
import { useThemeStore } from '@/stores/theme'

const themeStore = useThemeStore()
const sidebar = useSidebarCollapse('beyon2reason-sidebar-collapsed')

const items: SidebarItem[] = [
  { to: '/', label: 'Home', icon: 'dashboard', testId: 'nav-home' },
  { to: '/simulation', label: 'Simulation', icon: 'network', testId: 'nav-simulation' },
  { to: '/game', label: 'Game', icon: 'game', testId: 'nav-game' },
  { to: '/evolution', label: 'Evolution', icon: 'dna', testId: 'nav-evolution' },
]
</script>

<template>
  <div
    class="grid min-h-full transition-[grid-template-columns] duration-150"
    :style="{ gridTemplateColumns: `${sidebarColumn(sidebar.collapsed.value)} minmax(0, 1fr)` }"
    data-testid="app-shell"
  >
    <AppSidebar brand="Beyon2Reason" brand-icon="layers" :items="items" :collapsed="sidebar.collapsed.value" @toggle="sidebar.toggle" />

    <div class="min-w-0">
      <header class="flex items-center justify-end gap-2 px-8 pt-6">
        <button
          type="button"
          data-testid="theme-toggle"
          class="grid h-8 w-8 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
          :title="themeStore.theme === 'dark' ? 'Switch to light theme' : 'Switch to dark theme'"
          :aria-label="themeStore.theme === 'dark' ? 'Switch to light theme' : 'Switch to dark theme'"
          @click="themeStore.toggle()"
        >
          <AppIcon :name="themeStore.theme === 'dark' ? 'sun' : 'moon'" :size="15" />
        </button>
      </header>
      <main class="px-8 pb-12 pt-4">
        <RouterView />
      </main>
    </div>
  </div>
</template>
