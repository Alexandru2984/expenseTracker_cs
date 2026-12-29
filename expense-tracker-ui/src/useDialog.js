import { onMounted, onUnmounted, nextTick } from 'vue'

const open = []

/** Traps focus and restores it afterwards. With nested dialogs only the top one reacts to the keyboard. */
export function useDialog(root, close) {
  const self = {}
  let previousFocus, previousOverflow
  function onKey(event) {
    if (open.at(-1) !== self) return
    if (event.key === 'Escape') { event.preventDefault(); event.stopImmediatePropagation(); close(); return }
    if (event.key !== 'Tab') return
    const elements = [...(root.value?.querySelectorAll('button, a[href], input, select, textarea, summary, [tabindex="0"]') ?? [])]
      .filter(element => !element.disabled && element.getClientRects().length > 0)
    if (!elements.length) { event.preventDefault(); root.value?.focus(); return }
    const first = elements[0], last = elements.at(-1)
    if (event.shiftKey && (document.activeElement === first || !root.value.contains(document.activeElement))) {
      event.preventDefault(); last.focus()
    } else if (!event.shiftKey && (document.activeElement === last || !root.value.contains(document.activeElement))) {
      event.preventDefault(); first.focus()
    }
  }
  onMounted(async () => {
    open.push(self)
    previousFocus = document.activeElement; previousOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    document.addEventListener('keydown', onKey)
    await nextTick()
    const target = root.value?.querySelector('[data-autofocus]') ?? root.value?.querySelector('button')
    target?.focus({ preventScroll: true })
  })
  onUnmounted(() => {
    open.splice(open.indexOf(self), 1)
    document.removeEventListener('keydown', onKey)
    document.body.style.overflow = previousOverflow
    if (previousFocus?.isConnected) previousFocus.focus({ preventScroll: true })
  })
}
