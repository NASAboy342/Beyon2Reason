<script setup lang="ts">
import { onMounted } from 'vue'
import AppIcon from '@/components/icons/AppIcon.vue'
import type { IconName } from '@/components/icons/icons'
import ContextMenu from '@/components/context-menu/ContextMenu.vue'
import { tidy } from '@/components/context-menu/contextMenu'
import { useContextMenu } from '@/components/context-menu/useContextMenu'
import { formatRuleValue } from '@/helpers/rulesForm'
import type { RuleInfo } from '@/services/rulesApi'
import { useRulesSettingsStore } from '@/stores/rulesSettings'

const store = useRulesSettingsStore()
const menu = useContextMenu()

onMounted(() => void store.load())

const PRESET_ICONS: Record<string, IconName> = { 'lush-garden': 'leaf', 'harsh-desert': 'sun', 'hunters-paradise': 'skull', 'slow-motion-life': 'clock' }
const GROUP_ICONS: Record<string, IconName> = { light: 'sun', life: 'dna', hunting: 'skull', movement: 'move' }

const rulesOf = (groupId: string) => store.settings?.rules.filter((rule) => rule.group === groupId) ?? []
const valueOf = (rule: RuleInfo) => store.drafts[rule.key] ?? rule.value
const isChanged = (rule: RuleInfo) => Math.abs(valueOf(rule) - rule.shippedValue) > 1e-9
const onInput = (rule: RuleInfo, event: Event) => store.setDraft(rule.key, Number((event.target as HTMLInputElement).value))

/** The backend keeps floats (0.42 comes back as 0.4199999): show the number a person would write. */
const shownValue = (value: number) => Math.round(value * 1e5) / 1e5

function rowMenu(event: MouseEvent, rule: RuleInfo) {
  menu.open(event, [{ id: 'reset-rule', label: `Reset “${rule.label}” to ${formatRuleValue(rule, rule.shippedValue)}`, icon: 'refresh', disabled: !isChanged(rule), run: () => store.resetRule(rule.key) }])
}

function pageMenu(event: MouseEvent) {
  menu.open(
    event,
    tidy([
      ...(store.settings?.presets ?? []).map((preset, position) => ({
        id: `preset-${preset.id}`,
        label: `Preset: ${preset.name}`,
        icon: PRESET_ICONS[preset.id] ?? 'sliders',
        separatorBefore: position === 0 ? false : undefined,
        run: () => void store.applyPreset(preset),
      })),
      { id: 'reset-all', label: 'Reset every rule to the shipped values', icon: 'refresh', danger: true, separatorBefore: true, disabled: !store.settings?.hasOverrides && store.changedCount === 0, run: () => store.askReset() },
    ]),
  )
}

const STATUS = {
  idle: { icon: 'info', text: 'Changes apply to the running world at once and are remembered.' },
  saving: { icon: 'loader', text: 'Saving…' },
  saved: { icon: 'check', text: 'Saved. The running world uses it now.' },
  error: { icon: 'alert', text: '' },
} as const
</script>

<template>
  <section class="flex flex-col gap-4 pb-10" data-testid="rules-view" @contextmenu="pageMenu">
    <div class="flex flex-wrap items-center gap-x-4 gap-y-2">
      <h1 class="m-0 flex items-center gap-2 text-[20px] font-bold tracking-tight"><AppIcon name="sliders" :size="18" class="text-accent" /> World rules</h1>
      <p
        class="m-0 inline-flex items-center gap-1.5 text-[12px]"
        :class="store.status === 'error' ? 'text-danger' : store.status === 'saved' ? 'text-success' : 'text-muted'"
        role="status"
        data-testid="rules-status"
        :data-status="store.status"
      >
        <AppIcon :name="STATUS[store.status].icon" :size="13" :class="store.status === 'saving' ? 'animate-spin' : ''" />
        {{ store.status === 'error' ? store.error : STATUS[store.status].text }}
      </p>
    </div>

    <p v-if="store.loadError" class="m-0 flex items-center gap-2 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-[13px] text-danger" role="alert" data-testid="rules-load-error">
      <AppIcon name="alert" :size="14" /> {{ store.loadError }}
      <button type="button" class="ml-auto inline-flex items-center gap-1.5 rounded-lg border border-danger-border bg-surface px-2.5 py-1 text-[12px] font-semibold" data-testid="rules-retry" @click="store.load()">
        <AppIcon name="refresh" :size="12" /> Retry
      </button>
    </p>

    <template v-if="store.settings">
      <div class="flex flex-wrap items-center gap-2" data-testid="rules-presets">
        <span class="inline-flex items-center gap-1.5 text-[12px] font-semibold text-text-secondary"><AppIcon name="wand" :size="13" class="text-accent" /> Presets</span>
        <button
          v-for="preset in store.settings.presets"
          :key="preset.id"
          type="button"
          :data-testid="`preset-${preset.id}`"
          class="inline-flex items-center gap-1.5 rounded-lg border border-control-border bg-surface px-3 py-1.5 text-[12px] font-semibold text-text-secondary hover:bg-surface-hover"
          :title="preset.description"
          @click="store.applyPreset(preset)"
        >
          <AppIcon :name="PRESET_ICONS[preset.id] ?? 'sliders'" :size="13" />
          {{ preset.name }}
        </button>
        <button
          type="button"
          data-testid="rules-reset-all"
          :disabled="!store.settings.hasOverrides && store.changedCount === 0"
          class="ml-auto inline-flex items-center gap-1.5 rounded-lg border px-3 py-1.5 text-[12px] font-semibold disabled:opacity-50"
          :class="store.confirmingReset ? 'border-danger-border bg-danger-bg text-danger' : 'border-control-border bg-surface text-text-secondary hover:bg-surface-hover'"
          title="Go back to the numbers the app shipped with"
          @click="store.resetAll()"
          @blur="store.cancelReset()"
        >
          <AppIcon name="refresh" :size="13" />
          {{ store.confirmingReset ? 'Sure? Press again' : 'Reset all' }}
        </button>
      </div>

      <section v-for="group in store.settings.groups" :key="group.id" class="flex flex-col gap-2 rounded-card border border-border bg-surface p-3 shadow-card" :data-testid="`rules-group-${group.id}`">
        <h2 class="m-0 flex items-center gap-2 text-[14px] font-semibold"><AppIcon :name="GROUP_ICONS[group.id] ?? 'sliders'" :size="14" class="text-accent" /> {{ group.label }}</h2>
        <ul class="m-0 flex list-none flex-col gap-1 p-0">
          <li
            v-for="rule in rulesOf(group.id)"
            :key="rule.key"
            class="grid grid-cols-[minmax(0,1.3fr)_minmax(0,1.6fr)_auto] items-center gap-x-4 gap-y-1 rounded-lg border px-3 py-2"
            :class="isChanged(rule) ? 'border-accent-border bg-accent-soft' : 'border-border-subtle bg-surface-muted'"
            :data-testid="`rule-${rule.key}`"
            :data-changed="isChanged(rule)"
            @contextmenu.stop="rowMenu($event, rule)"
          >
            <div class="min-w-0">
              <p class="m-0 flex items-center gap-2 text-[13px] font-semibold">
                {{ rule.label }}
                <span v-if="isChanged(rule)" class="rounded-full bg-accent px-1.5 text-[10px] font-semibold text-on-accent" :data-testid="`rule-${rule.key}-changed`">changed</span>
              </p>
              <p class="m-0 text-[11.5px] leading-snug text-muted">{{ rule.help }}</p>
            </div>
            <input
              type="range"
              :data-testid="`rule-${rule.key}-slider`"
              :aria-label="rule.label"
              :min="rule.minimum"
              :max="rule.maximum"
              :step="rule.step"
              :value="valueOf(rule)"
              class="w-full accent-[var(--accent)]"
              @input="onInput(rule, $event)"
            />
            <div class="flex items-center gap-1.5">
              <label class="relative">
                <span class="sr-only">{{ rule.label }}, number</span>
                <AppIcon name="sliders" :size="12" class="pointer-events-none absolute left-2 top-1/2 -translate-y-1/2 text-muted" />
                <input
                  type="number"
                  :data-testid="`rule-${rule.key}-input`"
                  :min="rule.minimum"
                  :max="rule.maximum"
                  :step="rule.step"
                  :value="shownValue(valueOf(rule))"
                  class="h-[30px] w-[104px] rounded-lg border border-control-border bg-surface pl-6 pr-1 text-[12px] outline-none focus-visible:ring-2 focus-visible:ring-accent"
                  @change="onInput(rule, $event)"
                />
              </label>
              <span class="w-[56px] truncate text-[11px] text-muted" :title="`Shipped: ${formatRuleValue(rule, rule.shippedValue)} ${rule.unit}`">{{ rule.unit }}</span>
              <button
                type="button"
                :data-testid="`rule-${rule.key}-reset`"
                :disabled="!isChanged(rule)"
                class="grid h-[30px] w-[30px] place-items-center rounded-lg border border-control-border bg-surface text-text-secondary hover:bg-surface-hover disabled:opacity-40"
                :title="`Back to the shipped value (${formatRuleValue(rule, rule.shippedValue)})`"
                :aria-label="`Reset ${rule.label} to ${formatRuleValue(rule, rule.shippedValue)}`"
                @click="store.resetRule(rule.key)"
              >
                <AppIcon name="refresh" :size="13" />
              </button>
            </div>
          </li>
        </ul>
      </section>
    </template>
    <p v-else-if="!store.loadError" class="m-0 flex items-center gap-2 text-[13px] text-muted"><AppIcon name="loader" :size="14" class="animate-spin" /> Loading the rules…</p>

    <ContextMenu v-if="menu.state.value" v-bind="menu.state.value" label="Rules" @close="menu.close" />
  </section>
</template>
