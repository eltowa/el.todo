import { ref } from 'vue'
import { applyTokens, type ThemeName } from '@/shared/tokens'

const STORAGE_KEY = 'el.todo.theme'

function initialTheme(): ThemeName {
  if (typeof window === 'undefined') return 'light'
  const stored = window.localStorage.getItem(STORAGE_KEY)
  if (stored === 'light' || stored === 'dark') return stored
  return window.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'
}

const theme = ref<ThemeName>(initialTheme())

export function useTheme() {
  function setTheme(next: ThemeName): void {
    theme.value = next
    applyTokens(next)
    if (typeof window !== 'undefined') {
      window.localStorage.setItem(STORAGE_KEY, next)
    }
  }

  function toggle(): void {
    setTheme(theme.value === 'dark' ? 'light' : 'dark')
  }

  function initialize(): void {
    applyTokens(theme.value)
  }

  return { theme, setTheme, toggle, initialize }
}
