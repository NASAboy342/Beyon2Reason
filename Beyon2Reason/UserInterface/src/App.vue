<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { RouterView } from 'vue-router'
import AppIcon from '@/components/icons/AppIcon.vue'
import AppSidebar, { type SidebarItem } from '@/components/layout/AppSidebar.vue'
import { useSidebarCollapse } from '@/components/layout/useSidebarCollapse'
import { sidebarColumn } from '@/helpers/sidebarCollapse'
import AboutDialog from '@/components/about/AboutDialog.vue'
import type { MenuItem } from '@/components/context-menu/contextMenu'
import { useAppInfoStore } from '@/stores/appInfo'
import { useThemeStore } from '@/stores/theme'

const themeStore = useThemeStore()
const appInfo = useAppInfoStore()
const aboutOpen = ref(false)
onMounted(() => void appInfo.loadVersion())

// the About button of the sidebar footer is also an item of the sidebar's right-click menu (rule 8)
const sidebarMenuItems: MenuItem[] = [{ id: 'about', label: 'About Beyon2Reason…', icon: 'info', run: () => (aboutOpen.value = true) }]
const sidebar = useSidebarCollapse('beyon2reason-sidebar-collapsed')

const items: SidebarItem[] = [
  { to: '/', label: 'Evolution', icon: 'dna', testId: 'nav-evolution' },
  { to: '/design', label: 'Design', icon: 'pencilLine', testId: 'nav-design' },
  { to: '/rules', label: 'World rules', icon: 'sliders', testId: 'nav-rules' },
]
</script>

<template>
  <div
    class="grid min-h-full transition-[grid-template-columns] duration-150"
    :style="{ gridTemplateColumns: `${sidebarColumn(sidebar.collapsed.value)} minmax(0, 1fr)` }"
    data-testid="app-shell"
  >
    <AppSidebar brand="Beyon2Reason" brand-icon="layers" brand-image="/app-icon.svg" :items="items" :collapsed="sidebar.collapsed.value" :menu-items="sidebarMenuItems" @toggle="sidebar.toggle">
      <template #footer="{ collapsed }">
        <button
          type="button"
          data-testid="about-open"
          class="flex items-center rounded-lg py-2 text-[13px] text-muted hover:bg-surface-hover hover:text-text"
          :class="collapsed ? 'justify-center px-0' : 'gap-2.5 px-2.5'"
          :title="`About Beyon2Reason${appInfo.versionLabel ? ' ' + appInfo.versionLabel : ''}: version and updates`"
          :aria-label="`About Beyon2Reason ${appInfo.versionLabel}`.trim()"
          @click="aboutOpen = true"
        >
          <AppIcon name="info" :size="16" />
          <span v-if="!collapsed" data-testid="about-open-version">{{ appInfo.versionLabel || 'About' }}</span>
        </button>
      </template>
    </AppSidebar>
    <AboutDialog :open="aboutOpen" @close="aboutOpen = false" />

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
