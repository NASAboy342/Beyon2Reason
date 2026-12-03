<script setup lang="ts">
import { onMounted } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import { useAppStore } from '@/stores/app'

const app = useAppStore()
onMounted(() => app.loadVersion())
</script>

<template>
  <section data-testid="home-view" class="max-w-3xl">
    <p class="text-[11px] font-bold uppercase tracking-[0.14em] text-accent">Prototype</p>
    <h1 class="mb-2 mt-2 text-[34px] font-bold leading-tight tracking-tight">Beyon2Reason</h1>
    <p class="m-0 text-[15px] text-muted">A playground for pushing C# to simulate and stream thousands of units in real time.</p>

    <div class="mt-8 rounded-card border border-border bg-surface p-5 shadow-card" data-testid="backend-card">
      <div class="mb-4 flex items-center gap-2 text-[13px] font-bold">
        <AppIcon name="cpu" :size="16" class="text-accent" />
        Backend
        <span
          v-if="app.loading"
          class="ml-auto inline-flex items-center gap-1.5 rounded-full border border-border bg-surface-muted px-2.5 py-0.5 text-[11px] font-semibold text-muted"
          data-testid="backend-status"
        >
          <AppIcon name="loader" :size="12" class="animate-spin" /> Connecting
        </span>
        <span
          v-else-if="app.error"
          class="ml-auto inline-flex items-center gap-1.5 rounded-full border border-danger-border bg-danger-bg px-2.5 py-0.5 text-[11px] font-semibold text-danger"
          data-testid="backend-status"
        >
          <AppIcon name="alert" :size="12" /> Offline
        </span>
        <span
          v-else
          class="ml-auto inline-flex items-center gap-1.5 rounded-full border border-success-border bg-success-bg px-2.5 py-0.5 text-[11px] font-semibold text-success"
          data-testid="backend-status"
        >
          <AppIcon name="check-circle" :size="12" /> Online
        </span>
      </div>

      <p v-if="app.error" class="m-0 flex items-center gap-2 text-[13px] text-danger" data-testid="backend-error">
        <AppIcon name="alert" :size="14" /> {{ app.error }}
      </p>
      <dl v-else-if="app.info" class="m-0 grid grid-cols-[auto_1fr] gap-x-6 gap-y-1 text-[13px]">
        <dt class="text-muted">Name</dt>
        <dd class="m-0 font-semibold" data-testid="app-name">{{ app.info.name }}</dd>
        <dt class="text-muted">Version</dt>
        <dd class="m-0 font-semibold" data-testid="app-version">{{ app.info.version }}</dd>
      </dl>

      <button
        type="button"
        data-testid="refresh"
        class="mt-5 inline-flex items-center gap-2 rounded-lg bg-accent px-3.5 py-2 text-[13px] font-semibold text-on-accent hover:bg-accent-hover disabled:opacity-60"
        :disabled="app.loading"
        @click="app.loadVersion()"
      >
        <AppIcon :name="app.loading ? 'loader' : 'refresh'" :size="14" :class="app.loading ? 'animate-spin' : ''" />
        Check again
      </button>
    </div>
  </section>
</template>
