<script setup lang="ts">
import { RouterLink, RouterView } from 'vue-router'
import AppIcon from '@/components/icons/AppIcon.vue'
import { useThemeStore } from '@/stores/theme'

const themeStore = useThemeStore()
</script>

<template>
  <div class="grid min-h-full grid-cols-[220px_minmax(0,1fr)]" data-testid="app-shell">
    <aside class="sticky top-0 flex h-screen flex-col border-r border-border bg-surface px-4 py-7">
      <div class="flex items-center gap-2.5 px-2.5 pb-7 text-[15px] font-bold tracking-tight">
        <span class="grid h-[30px] w-[30px] place-items-center rounded-[9px] bg-text text-bg">
          <AppIcon name="layers" :size="16" />
        </span>
        Beyon2Reason
      </div>
      <nav class="flex flex-col gap-0.5" aria-label="Main">
        <RouterLink
          to="/"
          data-testid="nav-home"
          class="flex items-center gap-2.5 rounded-lg px-2.5 py-2 text-[13px] text-muted hover:bg-surface-hover hover:text-text"
          active-class="bg-surface-hover font-semibold !text-text"
        >
          <AppIcon name="dashboard" :size="16" />
          Home
        </RouterLink>
        <RouterLink
          to="/simulation"
          data-testid="nav-simulation"
          class="flex items-center gap-2.5 rounded-lg px-2.5 py-2 text-[13px] text-muted hover:bg-surface-hover hover:text-text"
          active-class="bg-surface-hover font-semibold !text-text"
        >
          <AppIcon name="network" :size="16" />
          Simulation
        </RouterLink>
        <RouterLink
          to="/game"
          data-testid="nav-game"
          class="flex items-center gap-2.5 rounded-lg px-2.5 py-2 text-[13px] text-muted hover:bg-surface-hover hover:text-text"
          active-class="bg-surface-hover font-semibold !text-text"
        >
          <AppIcon name="game" :size="16" />
          Game
        </RouterLink>
        <RouterLink
          to="/evolution"
          data-testid="nav-evolution"
          class="flex items-center gap-2.5 rounded-lg px-2.5 py-2 text-[13px] text-muted hover:bg-surface-hover hover:text-text"
          active-class="bg-surface-hover font-semibold !text-text"
        >
          <AppIcon name="dna" :size="16" />
          Evolution
        </RouterLink>
      </nav>
    </aside>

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
