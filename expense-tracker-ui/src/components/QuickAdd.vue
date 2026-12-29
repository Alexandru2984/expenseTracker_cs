<script setup>
import { computed, inject, ref } from 'vue'
import { transactionsApi } from '../api.js'
import { suggestCategory } from '../lib/categories.js'
import { currencies, removeWithUndo } from '../lib/entries.js'
import { dayLabel, money, today } from '../lib/format.js'
import { canceled, problem } from '../lib/problem.js'
import { parseQuick } from '../lib/quickAdd.js'
import { useAlive } from '../lib/resource.js'
import { toast } from '../lib/toast.js'

const props = defineProps({ history: { type: Array, default: () => [] } })
const { alive: signedIn, changed, openEntry } = inject('workspace')
const alive = useAlive()
const text = ref(''), busy = ref(false), error = ref('')
let key = crypto.randomUUID(), sent = ''
const currency = () => { try { const saved = localStorage.getItem('currency'); return currencies.includes(saved) ? saved : 'RON' } catch { return 'RON' } }
const parsed = computed(() => {
  const entry = parseQuick(text.value, { currency: currency() })
  return entry && { ...entry, category: entry.kind === 'Income' ? '' : suggestCategory(entry.title, props.history), note: '' }
})
async function add() {
  if (busy.value) return
  if (!parsed.value) { error.value = 'Scrie ce ai cumpărat și cât a costat, de exemplu „cafea 12,50”.'; return }
  busy.value = true; error.value = ''
  // Retrying the same text after a lost answer reuses the key; new text is a new expense.
  if (sent !== text.value) { key = crypto.randomUUID(); sent = text.value }
  try {
    const { data } = await transactionsApi.create({ id: key, ...parsed.value })
    if (!alive()) return
    text.value = ''; sent = ''
    changed()
    toast(`${data.title}: ${money(data.amount, data.currency)}.`, 'success', { label: 'Anulează', run: () => removeWithUndo(data, { alive: signedIn, changed }) })
  } catch (e) { if (alive() && !canceled(e)) error.value = problem(e, 'Nu am putut salva. Textul a rămas aici, încearcă din nou.') }
  finally { busy.value = false }
}
</script>

<template>
  <form @submit.prevent="add">
    <label for="quick-add" class="label">Notează rapid</label>
    <div class="flex gap-2 mt-1.5">
      <input id="quick-add" v-model="text" maxlength="140" autocomplete="off" enterkeyhint="done" placeholder="cafea 12,50" aria-describedby="quick-add-preview" class="field" @input="error = ''" />
      <button type="submit" :disabled="busy" class="btn">Adaugă</button>
    </div>
    <p v-if="error" role="alert" class="text-sm text-bad font-semibold mt-2">{{ error }}</p>
    <p v-else id="quick-add-preview" class="hint mt-2 min-h-5">
      <template v-if="parsed">{{ parsed.kind === 'Income' ? 'Venit' : 'Cheltuială' }}: {{ parsed.title }}, <strong class="text-ink">{{ money(parsed.amount, parsed.currency) }}</strong>, {{ parsed.occurredOn === today() ? 'azi' : dayLabel(parsed.occurredOn) }}{{ parsed.category ? `, ${parsed.category}` : '' }}. <button type="button" class="underline underline-offset-4 font-semibold" @click="openEntry(null, { ...parsed, amount: String(parsed.amount).replace('.', ',') }); text = ''">Completează detaliile</button></template>
      <template v-else>Înțelege și „taxi 30 lei ieri” sau „hotel 120 euro 14.11”.</template>
    </p>
  </form>
</template>
