import { computed, ref } from 'vue'
import { BarChart3, CalendarDays, Home, PiggyBank, ReceiptText, Repeat } from 'lucide-vue-next'

export const views = [
  { id: 'acasa', hash: '#/', label: 'Acasă', icon: Home },
  { id: 'cheltuieli', hash: '#/cheltuieli', label: 'Cheltuieli', icon: ReceiptText },
  { id: 'abonamente', hash: '#/abonamente', label: 'Abonamente', icon: Repeat },
  { id: 'calendar', hash: '#/calendar', label: 'Calendar', icon: CalendarDays },
  { id: 'planificare', hash: '#/planificare', label: 'Planificare', icon: PiggyBank },
  { id: 'rapoarte', hash: '#/rapoarte', label: 'Rapoarte', icon: BarChart3 }
]
const settingsHashes = ['#notifications', '#security', '#data']
const current = ref(typeof location === 'undefined' ? '' : location.hash)
if (typeof window !== 'undefined') window.addEventListener('hashchange', () => { current.value = location.hash })

export const view = computed(() => views.find(v => v.hash === current.value.split('?')[0]) ?? views[0])
export const settingsRequested = computed(() => settingsHashes.includes(current.value))
export function go(id) { location.hash = views.find(v => v.id === id).hash }
export function clearHash() { history.replaceState(null, '', location.pathname + location.search); current.value = '' }
