/** Pure helpers of the World rules page. */
import type { RuleInfo } from '@/services/rulesApi'

/** A typed or dragged number, made valid for its rule: inside the range, on the step, whole for whole-number rules. Null when it is not a number. */
export function clampToRule(rule: Pick<RuleInfo, 'minimum' | 'maximum' | 'step' | 'isInteger'>, value: number): number | null {
  if (!Number.isFinite(value)) return null
  const stepped = Math.round(value / rule.step) * rule.step
  const inside = Math.min(rule.maximum, Math.max(rule.minimum, stepped))
  const rounded = Math.round(inside * 1e6) / 1e6
  return rule.isInteger ? Math.round(rounded) : rounded
}

/** The body of the PUT: every rule whose current value differs from its shipped value. */
export function changedValues(rules: Pick<RuleInfo, 'key' | 'shippedValue'>[], current: Record<string, number>): Record<string, number> {
  const changed: Record<string, number> = {}
  for (const rule of rules) {
    const value = current[rule.key]
    if (value !== undefined && Math.abs(value - rule.shippedValue) > 1e-9) changed[rule.key] = value
  }
  return changed
}

/** How a rule's number is written: as many decimals as its step needs. */
export function formatRuleValue(rule: Pick<RuleInfo, 'step'>, value: number): string {
  const decimals = Math.max(0, Math.min(6, Math.ceil(-Math.log10(rule.step) - 1e-9)))
  return value.toLocaleString('en-US', { minimumFractionDigits: 0, maximumFractionDigits: decimals })
}
