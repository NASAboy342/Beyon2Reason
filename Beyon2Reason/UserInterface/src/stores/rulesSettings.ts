import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import { rulesApi, type RulePreset, type RuleSettings } from '@/services/rulesApi'
import { changedValues, clampToRule } from '@/helpers/rulesForm'

const SAVE_DELAY_MILLISECONDS = 350

export type RulesStatus = 'idle' | 'saving' | 'saved' | 'error'

/** The world's rules as the page edits them: what the sliders show (`drafts`), what the world has (`settings`), and the save that follows every change. */
export const useRulesSettingsStore = defineStore('rulesSettings', () => {
  const settings = ref<RuleSettings | null>(null)
  const drafts = ref<Record<string, number>>({})
  const status = ref<RulesStatus>('idle')
  const error = ref<string | null>(null)
  const loadError = ref<string | null>(null)
  const confirmingReset = ref(false)

  let timer: ReturnType<typeof setTimeout> | undefined
  let saving = false
  let saveAgain = false

  const changedCount = computed(() => settings.value?.rules.filter((rule) => Math.abs((drafts.value[rule.key] ?? rule.value) - rule.shippedValue) > 1e-9).length ?? 0)

  function adopt(next: RuleSettings) {
    settings.value = next
    drafts.value = Object.fromEntries(next.rules.map((rule) => [rule.key, rule.value]))
  }

  async function load() {
    loadError.value = null
    try {
      adopt(await rulesApi.get())
    } catch (caught) {
      loadError.value = caught instanceof Error ? caught.message : String(caught)
    }
  }

  /** The slider or the number field moved: show it at once and save it a moment later. */
  function setDraft(key: string, value: number) {
    const rule = settings.value?.rules.find((candidate) => candidate.key === key)
    if (!rule) return
    const valid = clampToRule(rule, value)
    if (valid === null) return
    drafts.value = { ...drafts.value, [key]: valid }
    status.value = 'saving'
    clearTimeout(timer)
    timer = setTimeout(() => void save(), SAVE_DELAY_MILLISECONDS)
  }

  /** Sends every changed value; one request at a time, and one more afterwards if something moved meanwhile. */
  async function save() {
    if (!settings.value) return
    if (saving) {
      saveAgain = true
      return
    }
    saving = true
    error.value = null
    try {
      const next = await rulesApi.update(changedValues(settings.value.rules, drafts.value))
      if (saveAgain) {
        settings.value = next // keep the drafts the user has moved since
      } else adopt(next)
      status.value = saveAgain ? 'saving' : 'saved'
    } catch (caught) {
      error.value = caught instanceof Error ? caught.message : String(caught)
      status.value = 'error'
      if (settings.value) drafts.value = Object.fromEntries(settings.value.rules.map((rule) => [rule.key, rule.value])) // back to what the world has
      saveAgain = false
    } finally {
      saving = false
    }
    if (saveAgain) {
      saveAgain = false
      await save()
    }
  }

  async function applyPreset(preset: RulePreset) {
    if (!settings.value) return
    clearTimeout(timer)
    const merged = { ...Object.fromEntries(settings.value.rules.map((rule) => [rule.key, rule.shippedValue])), ...preset.values }
    drafts.value = merged
    status.value = 'saving'
    await save()
  }

  function resetRule(key: string) {
    const rule = settings.value?.rules.find((candidate) => candidate.key === key)
    if (!rule) return
    clearTimeout(timer)
    drafts.value = { ...drafts.value, [key]: rule.shippedValue }
    status.value = 'saving'
    void save()
  }

  /** The second press does it. */
  async function resetAll(): Promise<boolean> {
    if (!confirmingReset.value) {
      confirmingReset.value = true
      return false
    }
    confirmingReset.value = false
    clearTimeout(timer)
    error.value = null
    try {
      adopt(await rulesApi.reset())
      status.value = 'saved'
    } catch (caught) {
      error.value = caught instanceof Error ? caught.message : String(caught)
      status.value = 'error'
    }
    return true
  }

  const cancelReset = () => (confirmingReset.value = false)
  /** The right-click menu's "reset all" only asks (the page's button then shows "Sure?"), like a delete. */
  const askReset = () => (confirmingReset.value = true)

  return { settings, drafts, status, error, loadError, confirmingReset, changedCount, load, setDraft, applyPreset, resetRule, resetAll, cancelReset, askReset }
})
