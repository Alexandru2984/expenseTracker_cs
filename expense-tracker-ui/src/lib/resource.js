import { onScopeDispose, ref } from 'vue'
import { canceled, problem } from './problem.js'

/** Loads one thing at a time: only the newest answer counts, and none after the view is gone. */
export function useResource(request, fallback) {
  const data = ref(null), loading = ref(false), error = ref('')
  let newest = 0, controller
  async function refresh(...args) {
    const current = ++newest
    controller?.abort(); controller = new AbortController()
    loading.value = true; error.value = ''
    try {
      const response = await request(...args, controller.signal)
      if (current === newest) data.value = response.data
    } catch (e) {
      if (current === newest && !canceled(e) && e.response?.status !== 401) error.value = problem(e, fallback)
    } finally { if (current === newest) loading.value = false }
  }
  onScopeDispose(() => { newest++; controller?.abort() })
  return { data, loading, error, refresh }
}

/** False once the component is gone, so a late answer cannot act for another account. */
export function useAlive() {
  let alive = true
  onScopeDispose(() => { alive = false })
  return () => alive
}
