<script setup>
import { computed, inject, ref } from 'vue'
import { transactionsApi } from '../api.js'
import { suggestCategory } from '../lib/categories.js'
import { batches, decode, guessColumns, maxRows, parseCsv, toEntries } from '../lib/csv.js'
import { currencies } from '../lib/entries.js'
import { dayLabel, money, plural, today } from '../lib/format.js'
import { canceled, problem } from '../lib/problem.js'
import { useAlive } from '../lib/resource.js'
import BaseDialog from './BaseDialog.vue'

const props = defineProps({ history: { type: Array, default: () => [] } })
const emit = defineEmits(['close'])
const { changed } = inject('workspace')
const alive = useAlive()
const rows = ref(null), fileName = ref(''), guess = ref(null), currency = ref('RON'), expensesPositive = ref(false)
const error = ref(''), busy = ref(false), progress = ref(0), result = ref(null)
const width = computed(() => Math.max(0, ...(rows.value ?? []).slice(0, 200).map(r => r.length)))
const columnName = index => rows.value[guess.value.header]?.[index] || `Coloana ${index + 1}${rows.value[guess.value.header + 1]?.[index] ? ` (${rows.value[guess.value.header + 1][index].slice(0, 18)})` : ''}`
const fields = [['date', 'Data', true], ['title', 'Descriere', true], ['amount', 'Sumă', false], ['debit', 'Plăți (debit)', false], ['credit', 'Încasări (credit)', false], ['currency', 'Valută', false], ['category', 'Categorie', false]]
const ready = computed(() => guess.value && guess.value.columns.date !== undefined && guess.value.columns.title !== undefined && ['amount', 'debit', 'credit'].some(c => guess.value.columns[c] !== undefined))
const parsed = computed(() => ready.value ? toEntries(rows.value, guess.value, { currency: currency.value, expensesPositive: expensesPositive.value, suggest: title => suggestCategory(title, props.history), now: today() }) : { entries: [], rejected: [] })
const signed = computed(() => guess.value?.columns.amount !== undefined && guess.value.columns.debit === undefined && guess.value.columns.credit === undefined && guess.value.columns.kind === undefined)

async function choose(event) {
  const file = event.target.files?.[0]
  event.target.value = ''
  if (!file) return
  error.value = ''; result.value = null; rows.value = null
  if (file.size > 5_000_000) { error.value = 'Fișierul poate avea cel mult 5 MB.'; return }
  const table = parseCsv(decode(await file.arrayBuffer()))
  if (!alive()) return
  if (table.length < 1 || Math.max(...table.map(r => r.length)) < 2) { error.value = 'Nu am găsit coloane în fișier. Alege exportul CSV al băncii, nu PDF sau Excel.'; return }
  if (table.length > maxRows + 50) { error.value = `Fișierul are peste ${maxRows.toLocaleString('ro-RO')} de rânduri. Exportă o perioadă mai scurtă.`; return }
  fileName.value = file.name; guess.value = guessColumns(table); rows.value = table
  // A file with no minus sign at all lists spending as positive amounts.
  const column = guess.value.columns.amount
  expensesPositive.value = column !== undefined && !table.slice(guess.value.header + 1).some(r => /^[-−(]|-$/.test(r[column] ?? ''))
}
function assign(name, value) { const columns = { ...guess.value.columns }; if (value === '') delete columns[name]; else columns[name] = Number(value); guess.value = { ...guess.value, columns } }

async function run() {
  if (busy.value || !parsed.value.entries.length) return
  busy.value = true; error.value = ''; progress.value = 0
  const parts = batches(parsed.value.entries), totals = { imported: 0, skipped: 0 }
  try {
    for (const part of parts) {
      const { data } = await transactionsApi.importRows(part)
      if (!alive()) return
      totals.imported += data.imported; totals.skipped += data.skipped; progress.value += part.length
    }
    result.value = { ...totals, rejected: parsed.value.rejected.length }
  } catch (e) {
    if (!alive() || canceled(e)) return
    error.value = `${problem(e, 'Importul s-a întrerupt.')}${progress.value ? ` ${plural(progress.value, 'rând a fost procesat', 'rânduri au fost procesate')}.` : ''} Poți relua același fișier: ce este deja salvat nu se dublează.`
  } finally { busy.value = false; if (alive() && progress.value) changed() }
}
</script>

<template>
  <BaseDialog wide title="Importă extrasul de cont" @close="emit('close')">
    <div class="space-y-5 pb-2">
      <template v-if="result">
        <p class="text-lg font-bold">{{ plural(result.imported, 'tranzacție adăugată', 'tranzacții adăugate') }}.</p>
        <p v-if="result.skipped || result.rejected" class="text-muted">{{ [result.skipped && `${plural(result.skipped, 'rând era deja salvat', 'rânduri erau deja salvate')}`, result.rejected && `${plural(result.rejected, 'rând nu a putut fi citit', 'rânduri nu au putut fi citite')}`].filter(Boolean).join('; ') }}.</p>
        <button type="button" class="btn" @click="emit('close')">Vezi tranzacțiile</button>
      </template>
      <template v-else>
        <p class="text-sm text-muted">Descarcă extrasul din aplicația băncii în format CSV și alege-l aici. Fișierul este citit în browser; către server pleacă doar rândurile pe care le confirmi.</p>
        <label class="btn-line cursor-pointer focus-within:outline focus-within:outline-2 focus-within:outline-pen">{{ rows ? 'Alege alt fișier' : 'Alege fișierul CSV' }}<input type="file" accept=".csv,.txt,text/csv" class="sr-only" :disabled="busy" @change="choose" /></label>
        <p v-if="error" role="alert" class="notice-bad">{{ error }}</p>
        <template v-if="rows">
          <fieldset :disabled="busy" class="space-y-4">
            <legend class="font-bold mb-3">Coloanele din {{ fileName }}</legend>
            <div class="grid grid-cols-2 sm:grid-cols-3 gap-4">
              <label v-for="[name, label, required] in fields" :key="name" class="label">{{ label }}<select class="field" :value="guess.columns[name] ?? ''" @change="assign(name, $event.target.value)"><option value="">{{ required ? 'Alege coloana' : 'Nu există' }}</option><option v-for="i in width" :key="i" :value="i - 1">{{ columnName(i - 1) }}</option></select></label>
              <label v-if="guess.columns.currency === undefined" class="label">Valuta contului<select v-model="currency" class="field"><option v-for="c in currencies" :key="c">{{ c }}</option></select></label>
            </div>
            <label v-if="signed" class="check"><input v-model="expensesPositive" type="checkbox" /> Sumele fără minus sunt cheltuieli</label>
          </fieldset>
          <p v-if="!ready" class="notice-warn">Alege coloana cu data, cea cu descrierea și cel puțin una cu suma.</p>
          <template v-else>
            <div class="overflow-x-auto"><table class="w-full text-sm">
              <caption class="text-left font-bold pb-2">{{ plural(parsed.entries.length, 'tranzacție găsită', 'tranzacții găsite') }}{{ parsed.entries.length > 5 ? ', primele 5:' : ':' }}</caption>
              <tbody><tr v-for="(entry, index) in parsed.entries.slice(0, 5)" :key="index" class="border-t border-line"><td class="py-2 pr-3 whitespace-nowrap text-muted">{{ dayLabel(entry.occurredOn) }}</td><td class="py-2 pr-3">{{ entry.title }}<span class="block hint">{{ entry.category || (entry.kind === 'Income' ? 'Venit' : 'Altele') }}</span></td><td class="py-2 text-right num font-bold whitespace-nowrap" :class="entry.kind === 'Income' && 'text-good'">{{ entry.kind === 'Income' ? '+' : '' }}{{ money(entry.amount, entry.currency) }}</td></tr></tbody>
            </table></div>
            <details v-if="parsed.rejected.length" class="text-sm"><summary class="cursor-pointer min-h-11 flex items-center font-semibold text-warn">{{ plural(parsed.rejected.length, 'rând nu poate fi citit', 'rânduri nu pot fi citite') }}</summary><ul class="hint space-y-1"><li v-for="r in parsed.rejected.slice(0, 20)" :key="r.line">Rândul {{ r.line }}: {{ r.reason }}</li></ul></details>
            <button type="button" class="btn" :disabled="busy || !parsed.entries.length" @click="run">{{ busy ? `Se importă… ${progress} din ${parsed.entries.length}` : `Importă ${plural(parsed.entries.length, 'tranzacție', 'tranzacții')}` }}</button>
          </template>
        </template>
      </template>
    </div>
  </BaseDialog>
</template>
