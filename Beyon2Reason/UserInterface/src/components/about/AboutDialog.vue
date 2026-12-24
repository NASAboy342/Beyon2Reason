<script setup lang="ts">
/**
 * About: the app's logo, name and version, and the update check. A native modal <dialog> (Esc, the close button or a click outside close it;
 * content mounted only while open). Checking is manual: nothing is sent to GitHub until the user presses the button.
 */
import { computed, nextTick, ref, watch } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import { formatPublished, repositoryPageFrom } from '@/helpers/appUpdate'
import { useAppInfoStore } from '@/stores/appInfo'

const props = defineProps<{ open: boolean }>()
const emit = defineEmits<{ close: [] }>()

/** The shared logo file of `public/` (bound, not written as a static src: Vite would inline a small static image and it would no longer be the one file). */
const LOGO_URL = '/app-icon.svg'

const info = useAppInfoStore()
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

const onBackdropClick = (event: MouseEvent) => {
  if (event.target === dialog.value) emit('close')
}

const RESULT: Record<string, { icon: IconName; classes: string }> = {
  upToDate: { icon: 'check', classes: 'border-success-border bg-success-bg text-success' },
  updateAvailable: { icon: 'download', classes: 'border-accent-border bg-accent-soft text-accent' },
  noRelease: { icon: 'info', classes: 'border-border bg-surface-muted text-text-secondary' },
  unreachable: { icon: 'alert', classes: 'border-warning-border bg-warning-bg text-warning' },
  failed: { icon: 'alert', classes: 'border-danger-border bg-danger-bg text-danger' },
}
const result = computed(() => (info.update ? RESULT[info.update.status] : null))
const published = computed(() => formatPublished(info.update?.publishedAtUtc))
const projectPage = computed(() => repositoryPageFrom(info.update?.releaseUrl))
</script>

<template>
  <dialog
    ref="dialog"
    class="m-auto w-[min(460px,92vw)] rounded-card border border-border bg-surface p-0 text-text shadow-card backdrop:bg-black/40"
    data-testid="about-dialog"
    aria-labelledby="about-dialog-title"
    @close="emit('close')"
    @cancel.prevent="emit('close')"
    @click="onBackdropClick"
  >
    <div v-if="open" class="flex flex-col gap-4 p-5">
      <header class="flex items-start gap-3">
        <img :src="LOGO_URL" alt="" width="56" height="56" class="h-14 w-14 shrink-0 rounded-[14px]" data-testid="about-logo" />
        <div class="min-w-0 flex-1">
          <h2 id="about-dialog-title" class="m-0 text-[18px] font-bold tracking-tight">{{ info.name }}</h2>
          <p class="m-0 text-[13px] text-muted" data-testid="about-version">Version {{ info.version ?? '…' }}</p>
        </div>
        <button
          type="button"
          data-testid="about-close"
          class="grid h-8 w-8 place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover"
          title="Close (Esc)"
          aria-label="Close About"
          @click="emit('close')"
        >
          <AppIcon name="x" :size="15" />
        </button>
      </header>

      <p class="m-0 text-[13px] leading-snug text-text-secondary">An evolution simulation where nobody is told what to become.</p>

      <div class="flex flex-wrap items-center gap-2">
        <button
          type="button"
          data-testid="about-check"
          :disabled="info.checking"
          class="inline-flex items-center gap-2 rounded-lg bg-accent px-3.5 py-2 text-[13px] font-semibold text-on-accent hover:bg-accent-hover disabled:opacity-60"
          @click="info.check()"
        >
          <AppIcon :name="info.checking ? 'loader' : 'refresh'" :size="14" :class="info.checking ? 'animate-spin' : ''" />
          {{ info.checking ? 'Checking…' : 'Check for updates' }}
        </button>
        <button
          v-if="projectPage"
          type="button"
          data-testid="about-project"
          class="inline-flex items-center gap-2 rounded-lg border border-control-border bg-surface px-3 py-2 text-[13px] font-semibold text-text-secondary hover:bg-surface-hover"
          title="Open the project page in your browser"
          @click="info.open(projectPage)"
        >
          <AppIcon name="code" :size="14" />
          Project page
        </button>
      </div>

      <div v-if="info.update && result" class="flex flex-col gap-2 rounded-lg border px-3 py-2.5 text-[13px]" :class="result.classes" role="status" data-testid="about-result" :data-status="info.update.status">
        <p class="m-0 flex items-start gap-2 font-semibold">
          <AppIcon :name="result.icon" :size="15" class="mt-0.5" />
          <span data-testid="about-message">{{ info.update.message }}</span>
        </p>
        <template v-if="info.update.status === 'updateAvailable'">
          <p class="m-0 text-[12px] opacity-90" data-testid="about-latest">
            Latest: {{ info.update.latestVersion }}<template v-if="published"> · published {{ published }}</template> · you have {{ info.update.currentVersion }}
          </p>
          <div class="flex flex-wrap gap-2">
            <button
              v-if="info.update.downloadUrl"
              type="button"
              data-testid="about-download"
              class="inline-flex items-center gap-2 rounded-lg bg-accent px-3 py-1.5 text-[12px] font-semibold text-on-accent hover:bg-accent-hover"
              title="Opens the download in your browser; install it over the old version"
              @click="info.open(info.update.downloadUrl)"
            >
              <AppIcon name="download" :size="13" />
              Download
            </button>
            <button
              v-if="info.update.releaseUrl"
              type="button"
              data-testid="about-notes"
              class="inline-flex items-center gap-2 rounded-lg border border-control-border bg-surface px-3 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover"
              @click="info.open(info.update.releaseUrl)"
            >
              <AppIcon name="book" :size="13" />
              {{ info.update.downloadUrl ? 'Release notes' : 'Open the release page' }}
            </button>
          </div>
        </template>
      </div>

      <p v-if="info.error" class="m-0 flex items-center gap-2 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-[12px] text-danger" role="alert" data-testid="about-error">
        <AppIcon name="alert" :size="13" /> {{ info.error }}
      </p>

      <p class="m-0 flex items-start gap-2 text-[11.5px] leading-snug text-muted">
        <AppIcon name="info" :size="12" class="mt-0.5" />
        Checks GitHub only when you press the button; nothing else is sent. New versions are installed by downloading them: there is no automatic update.
      </p>
    </div>
  </dialog>
</template>
