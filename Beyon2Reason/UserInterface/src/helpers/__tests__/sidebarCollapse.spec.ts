import { describe, expect, it } from 'vitest'
import { isToggleShortcut, readCollapsed, sidebarColumn, SIDEBAR_COLLAPSED_WIDTH, SIDEBAR_EXPANDED_WIDTH, writeCollapsed } from '../sidebarCollapse'

const key = (over: Partial<Parameters<typeof isToggleShortcut>[0]> = {}) => ({ key: 'b', ctrlKey: false, metaKey: false, altKey: false, shiftKey: false, ...over })

describe('collapsed state storage', () => {
  it('is expanded when nothing was saved or storage is missing or broken', () => {
    expect(readCollapsed(null, 'k')).toBe(false)
    expect(readCollapsed({ getItem: () => null }, 'k')).toBe(false)
    expect(readCollapsed({ getItem: () => { throw new Error('denied') } }, 'k')).toBe(false)
  })

  it('round-trips through a storage', () => {
    const data = new Map<string, string>()
    const storage = { getItem: (k: string) => data.get(k) ?? null, setItem: (k: string, v: string) => void data.set(k, v) }
    writeCollapsed(storage, 'k', true)
    expect(readCollapsed(storage, 'k')).toBe(true)
    writeCollapsed(storage, 'k', false)
    expect(readCollapsed(storage, 'k')).toBe(false)
  })

  it('never throws when saving fails', () => {
    expect(() => writeCollapsed({ setItem: () => { throw new Error('full') } }, 'k', true)).not.toThrow()
    expect(() => writeCollapsed(null, 'k', true)).not.toThrow()
  })
})

describe('isToggleShortcut', () => {
  it('is Ctrl+B or Cmd+B, in either case', () => {
    expect(isToggleShortcut(key({ ctrlKey: true }))).toBe(true)
    expect(isToggleShortcut(key({ metaKey: true, key: 'B' }))).toBe(true)
  })

  it('is nothing else', () => {
    expect(isToggleShortcut(key())).toBe(false)
    expect(isToggleShortcut(key({ ctrlKey: true, shiftKey: true }))).toBe(false)
    expect(isToggleShortcut(key({ ctrlKey: true, altKey: true }))).toBe(false)
    expect(isToggleShortcut(key({ ctrlKey: true, key: 'v' }))).toBe(false)
  })
})

describe('sidebarColumn', () => {
  it('is a wide column or a narrow rail', () => {
    expect(sidebarColumn(false)).toBe(`${SIDEBAR_EXPANDED_WIDTH}px`)
    expect(sidebarColumn(true)).toBe(`${SIDEBAR_COLLAPSED_WIDTH}px`)
    expect(SIDEBAR_COLLAPSED_WIDTH).toBeLessThan(SIDEBAR_EXPANDED_WIDTH)
  })
})
