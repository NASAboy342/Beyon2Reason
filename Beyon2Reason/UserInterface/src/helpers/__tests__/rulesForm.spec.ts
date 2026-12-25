import { describe, expect, it } from 'vitest'
import { changedValues, clampToRule, formatRuleValue } from '../rulesForm'

const decimal = { minimum: 0.05, maximum: 1, step: 0.01, isInteger: false }
const whole = { minimum: 50, maximum: 100000, step: 50, isInteger: true }

describe('clampToRule', () => {
  it('keeps a value inside the range and on the step', () => {
    expect(clampToRule(decimal, 0.5)).toBe(0.5)
    expect(clampToRule(decimal, 0.5049)).toBe(0.5)
    expect(clampToRule(decimal, 7)).toBe(1)
    expect(clampToRule(decimal, -3)).toBe(0.05)
    expect(clampToRule(whole, 120)).toBe(100)
    expect(clampToRule(whole, 130)).toBe(150)
    expect(clampToRule(whole, 3)).toBe(50)
  })

  it('refuses something that is not a number', () => {
    expect(clampToRule(decimal, Number.NaN)).toBeNull()
    expect(clampToRule(decimal, Number.POSITIVE_INFINITY)).toBeNull()
  })

  it('has no floating point crumbs', () => {
    expect(clampToRule({ minimum: 0, maximum: 1, step: 0.05, isInteger: false }, 0.35)).toBe(0.35)
    expect(clampToRule({ minimum: 0, maximum: 0.02, step: 0.0005, isInteger: false }, 0.0013)).toBe(0.0015)
  })
})

describe('changedValues', () => {
  const rules = [{ key: 'a', shippedValue: 1 }, { key: 'b', shippedValue: 0.35 }, { key: 'c', shippedValue: 10 }]

  it('lists only what differs from the shipped value', () => {
    expect(changedValues(rules, { a: 1, b: 0.5, c: 10 })).toEqual({ b: 0.5 })
    expect(changedValues(rules, { a: 1, b: 0.35, c: 10 })).toEqual({})
  })

  it('ignores rules it has no value for and tiny differences', () => {
    expect(changedValues(rules, { a: 1 + 1e-12 })).toEqual({})
    expect(changedValues(rules, { c: 11 })).toEqual({ c: 11 })
  })
})

describe('formatRuleValue', () => {
  it('uses the decimals its step needs', () => {
    expect(formatRuleValue({ step: 1 }, 5)).toBe('5')
    expect(formatRuleValue({ step: 0.5 }, 2.5)).toBe('2.5')
    expect(formatRuleValue({ step: 0.0005 }, 0.002)).toBe('0.002')
    expect(formatRuleValue({ step: 50 }, 50000)).toBe('50,000')
  })
})
