import { ref, watch } from 'vue'

function stored() { try { return localStorage.getItem('theme') } catch { return null } }

/** The chosen theme, or the one of the system. Every page that mounts an application calls this once. */
export function useTheme() {
  const isDark = ref(stored() ? stored() === 'dark' : window.matchMedia('(prefers-color-scheme: dark)').matches)
  watch(isDark, value => {
    document.documentElement.classList.toggle('dark', value)
    document.querySelector('meta[name="theme-color"]')?.setAttribute('content', value ? '#14181d' : '#ffffff')
  }, { immediate: true })
  function toggleTheme() {
    isDark.value = !isDark.value
    try { localStorage.setItem('theme', isDark.value ? 'dark' : 'light') } catch { /* The choice lasts for this visit. */ }
  }
  return { isDark, toggleTheme }
}
