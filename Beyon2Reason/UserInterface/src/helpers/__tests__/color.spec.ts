import { describe, expect, it } from 'vitest'
import { parseCssColor } from '../color'

describe('parseCssColor', () => {
  it('reads #rrggbb, #rgb and rgb()', () => {
    expect(parseCssColor('#ff0000')).toEqual([1, 0, 0])
    expect(parseCssColor(' #0f0 ')).toEqual([0, 1, 0])
    expect(parseCssColor('rgb(0, 0, 255)')).toEqual([0, 0, 1])
    expect(parseCssColor('rgba(255 255 255 / 0.5)')[0]).toBe(1)
  })
  it('falls back for anything else', () => {
    expect(parseCssColor('')).toEqual([0.5, 0.5, 0.5])
    expect(parseCssColor('tomato', [1, 2, 3])).toEqual([1, 2, 3])
    expect(parseCssColor('#12', [1, 2, 3])).toEqual([1, 2, 3])
  })
})
