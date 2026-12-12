/** Pure logic of the collapsible sidebar (no DOM, so it is unit-tested). */
export const SIDEBAR_EXPANDED_WIDTH = 220
export const SIDEBAR_COLLAPSED_WIDTH = 60

/** What was saved last time: only the exact text "1" means collapsed; anything else (nothing, broken storage) means expanded. */
export function readCollapsed(storage: Pick<Storage, 'getItem'> | null, key: string): boolean {
  try {
    return storage?.getItem(key) === '1'
  } catch {
    return false // storage unavailable
  }
}

export function writeCollapsed(storage: Pick<Storage, 'setItem'> | null, key: string, collapsed: boolean): void {
  try {
    storage?.setItem(key, collapsed ? '1' : '0')
  } catch {
    /* storage unavailable: the sidebar still works, it just forgets */
  }
}

export interface ShortcutEvent {
  key: string
  ctrlKey: boolean
  metaKey: boolean
  altKey: boolean
  shiftKey: boolean
}

/** Ctrl+B (⌘B on macOS) toggles the sidebar. */
export const isToggleShortcut = (e: ShortcutEvent): boolean => (e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && e.key.toLowerCase() === 'b'

/** The grid column of the shell for a state, e.g. `grid-template-columns: ${sidebarColumn(c)} minmax(0, 1fr)`. */
export const sidebarColumn = (collapsed: boolean): string => `${collapsed ? SIDEBAR_COLLAPSED_WIDTH : SIDEBAR_EXPANDED_WIDTH}px`
