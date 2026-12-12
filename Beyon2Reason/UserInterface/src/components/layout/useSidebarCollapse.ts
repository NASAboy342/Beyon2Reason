import { onBeforeUnmount, onMounted, ref } from 'vue'
import { isToggleShortcut, readCollapsed, writeCollapsed } from '@/helpers/sidebarCollapse'

/**
 * The collapsed state of the app's sidebar: remembered between visits (localStorage under `storageKey`) and toggled by Ctrl/⌘+B
 * from anywhere in the window (except while a text field has the focus with that key meaning something else: it does not).
 * Call once in App.vue: `const sidebar = useSidebarCollapse('myapp-sidebar-collapsed')`.
 */
export function useSidebarCollapse(storageKey: string) {
  const storage = typeof localStorage === 'undefined' ? null : localStorage
  const collapsed = ref(readCollapsed(storage, storageKey))

  function set(value: boolean) {
    collapsed.value = value
    writeCollapsed(storage, storageKey, value)
  }
  const toggle = () => set(!collapsed.value)

  function onKeydown(event: KeyboardEvent) {
    if (!isToggleShortcut(event)) return
    event.preventDefault()
    toggle()
  }
  onMounted(() => window.addEventListener('keydown', onKeydown))
  onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown))

  return { collapsed, toggle, set }
}
