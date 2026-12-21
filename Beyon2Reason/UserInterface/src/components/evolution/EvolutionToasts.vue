<script setup lang="ts">
/** Short messages about what happened in the world (a new kind, a kind that died out, a die-off). They fade by themselves. */
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'

export interface WorldToast {
  id: number
  icon: IconName
  text: string
  /** CSS colour of the swatch (the kind's colour), if the message is about a kind. */
  swatch?: string
  tone: 'good' | 'bad' | 'info'
}

defineProps<{ toasts: WorldToast[] }>()

const TONE: Record<WorldToast['tone'], string> = {
  good: 'border-success-border bg-success-bg text-success',
  bad: 'border-danger-border bg-danger-bg text-danger',
  info: 'border-border bg-surface text-text',
}
</script>

<template>
  <ul class="pointer-events-none absolute right-3 top-3 m-0 flex list-none flex-col items-end gap-1.5 p-0" aria-live="polite" data-testid="world-toasts">
    <li
      v-for="toast in toasts"
      :key="toast.id"
      class="toast-in inline-flex items-center gap-2 rounded-full border px-3 py-1 text-[12px] font-semibold shadow-card backdrop-blur"
      :class="TONE[toast.tone]"
      :data-testid="`toast-${toast.id}`"
    >
      <AppIcon :name="toast.icon" :size="13" />
      <span v-if="toast.swatch" class="h-2.5 w-2.5 rounded-full border border-border" :style="{ background: toast.swatch }" />
      {{ toast.text }}
    </li>
  </ul>
</template>

<style scoped>
.toast-in {
  animation: toast-in 0.35s cubic-bezier(0.2, 0.9, 0.3, 1.2);
}
@keyframes toast-in {
  from {
    opacity: 0;
    transform: translateX(16px) scale(0.92);
  }
  to {
    opacity: 1;
    transform: none;
  }
}
</style>
