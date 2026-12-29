import { ref } from 'vue'

export const toasts = ref([])
let lastId = 0
export function dismiss(id) { toasts.value = toasts.value.filter(t => t.id !== id) }
export function toast(message, type = 'error', action = null) {
  const id = ++lastId
  toasts.value = [...toasts.value, { id, message, type, action }].slice(-3)
  // An undo needs a little more time than a message.
  setTimeout(() => dismiss(id), action ? 9000 : 6000)
}
export function clearToasts() { toasts.value = [] }
