import { requestJson } from './httpClient'

export interface RuleInfo {
  key: string
  label: string
  group: string
  help: string
  unit: string
  minimum: number
  maximum: number
  step: number
  isInteger: boolean
  value: number
  shippedValue: number
  isChanged: boolean
}

export interface RuleGroup {
  id: string
  label: string
}

export interface RulePreset {
  id: string
  name: string
  description: string
  values: Record<string, number>
}

/** Models/EvolutionRuleSettings. */
export interface RuleSettings {
  rules: RuleInfo[]
  groups: RuleGroup[]
  presets: RulePreset[]
  hasOverrides: boolean
}

/** Mirrors Api/EvolutionRuleEndpoints.cs. */
export const rulesApi = {
  get: () => requestJson<RuleSettings>('/api/evo/rules'),
  /** `values` is the COMPLETE set of rules that differ from the shipped values; the others go back to shipped. */
  update: (values: Record<string, number>) => requestJson<RuleSettings>('/api/evo/rules', { method: 'PUT', body: JSON.stringify({ values }) }),
  reset: () => requestJson<RuleSettings>('/api/evo/rules/reset', { method: 'POST' }),
}
