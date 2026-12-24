import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { appApi, type AppUpdateCheck } from '@/services/appApi'

/** The running version and the result of the last update check (remembered while the app runs; the check itself only happens when the user asks). */
export const useAppInfoStore = defineStore('appInfo', () => {
  const name = ref('Beyon2Reason')
  const version = ref<string | null>(null)
  const update = ref<AppUpdateCheck | null>(null)
  const checking = ref(false)
  /** A problem of the app itself (the backend did not answer, a link was refused), as a sentence. */
  const error = ref<string | null>(null)

  const versionLabel = computed(() => (version.value ? `v${version.value.replace(/^v/i, '')}` : ''))

  async function loadVersion() {
    if (version.value) return
    try {
      const loaded = await appApi.version()
      name.value = loaded.name
      version.value = loaded.version
    } catch {
      /* the backend is not reachable yet: the version simply shows later (the evolution view reports the connection) */
    }
  }

  async function check() {
    if (checking.value) return
    checking.value = true
    error.value = null
    try {
      update.value = await appApi.checkForUpdate()
    } catch (caught) {
      update.value = null
      error.value = caught instanceof Error ? caught.message : String(caught)
    } finally {
      checking.value = false
    }
  }

  async function open(url: string | undefined) {
    if (!url) return
    error.value = null
    try {
      await appApi.openRelease(url)
    } catch (caught) {
      error.value = caught instanceof Error ? caught.message : String(caught)
    }
  }

  return { name, version, versionLabel, update, checking, error, loadVersion, check, open }
})
