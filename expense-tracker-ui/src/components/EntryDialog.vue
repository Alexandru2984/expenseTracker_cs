<script setup>
import { computed, inject, nextTick, onMounted, ref, useId } from 'vue'
import { transactionsApi } from '../api.js'
import { parseAmount } from '../lib/amount.js'
import { defaultCategories, incomeCategories, plain, suggestCategory } from '../lib/categories.js'
import { currencies, fields, removeWithUndo } from '../lib/entries.js'
import { addDays, number, today } from '../lib/format.js'
import { canceled, problem } from '../lib/problem.js'
import { useAlive, useResource } from '../lib/resource.js'
import { toast } from '../lib/toast.js'
import BaseDialog from './BaseDialog.vue'

const props = defineProps({ entry: { type: Object, default: null }, preset: { type: Object, default: () => ({}) } })
const emit = defineEmits(['close'])
const { alive: signedIn, changed } = inject('workspace')
const alive = useAlive(), id = useId()
const remembered = () => { try { return localStorage.getItem('currency') } catch { return null } }
const blank = () => ({ kind: 'Expense', title: '', amount: '', currency: currencies.includes(remembered()) ? remembered() : 'RON', category: '', occurredOn: today(), note: '', ...props.preset })
const form = ref(props.entry ? { ...props.entry, amount: number(props.entry.amount) } : blank())
// The same key is sent again after a lost answer, so a retry cannot save the expense twice.
let key = crypto.randomUUID()
const busy = ref(false), error = ref(''), amountInput = ref(null), pickedCategory = ref(!!form.value.category)
const used = useResource(transactionsApi.categories)
onMounted(() => { used.refresh() })
const options = computed(() => {
  const own = (Array.isArray(used.data.value) ? used.data.value : []).filter(c => c.kind === form.value.kind).map(c => c.category)
  const seen = new Set()
  return [...own, ...(form.value.kind === 'Income' ? incomeCategories : defaultCategories)].filter(c => !seen.has(plain(c)) && seen.add(plain(c)))
})
const currencyOptions = computed(() => [...new Set([...currencies, form.value.currency])])
function onTitle() { if (!pickedCategory.value && form.value.kind === 'Expense') form.value.category = suggestCategory(form.value.title) }
function pick(category) { form.value.category = form.value.category === category ? '' : category; pickedCategory.value = !!form.value.category }

async function save(another) {
  if (busy.value) return
  const amount = parseAmount(form.value.amount)
  if (!(amount > 0)) { error.value = 'Scrie o sumă mai mare decât zero, de exemplu 12,50.'; amountInput.value?.focus(); return }
  busy.value = true; error.value = ''
  const data = { ...fields(form.value), amount }
  try {
    if (props.entry) await transactionsApi.update(props.entry.id, { ...data, version: props.entry.version })
    else await transactionsApi.create({ id: key, ...data })
    if (!alive()) return
    try { localStorage.setItem('currency', data.currency) } catch { /* Only a convenience. */ }
    changed()
    toast(props.entry ? 'Tranzacție actualizată.' : data.kind === 'Income' ? 'Venit adăugat.' : 'Cheltuială adăugată.', 'success')
    if (!another) return emit('close')
    key = crypto.randomUUID(); pickedCategory.value = false
    form.value = { ...form.value, title: '', amount: '', category: '', note: '' }
    await nextTick(); amountInput.value?.focus()
  } catch (e) { if (alive() && !canceled(e)) error.value = problem(e, 'Tranzacția nu a putut fi salvată. Datele au rămas în formular.') }
  finally { busy.value = false }
}
async function remove() { if (busy.value) return; busy.value = true; if (await removeWithUndo(props.entry, { alive: signedIn, changed })) emit('close'); busy.value = false }
</script>

<template>
  <BaseDialog :title="entry ? 'Editează tranzacția' : form.kind === 'Income' ? 'Venit nou' : 'Cheltuială nouă'" @close="emit('close')">
    <form aria-label="Tranzacție" @submit.prevent="save(false)">
      <fieldset :disabled="busy" class="space-y-5">
        <div class="seg" role="group" aria-label="Tipul tranzacției">
          <button v-for="kind in [['Expense', 'Cheltuială'], ['Income', 'Venit']]" :key="kind[0]" type="button" :aria-pressed="form.kind === kind[0]" @click="form.kind = kind[0]; if (!pickedCategory) form.category = ''">{{ kind[1] }}</button>
        </div>
        <div class="flex gap-3 items-end">
          <label class="label flex-1 min-w-0">Sumă<input ref="amountInput" v-model="form.amount" data-autofocus inputmode="decimal" autocomplete="off" required maxlength="20" placeholder="0,00" class="field num !text-3xl !font-bold !min-h-16" /></label>
          <label class="label w-28">Valută<select v-model="form.currency" class="field !min-h-16"><option v-for="c in currencyOptions" :key="c">{{ c }}</option></select></label>
        </div>
        <label class="label">Descriere<input v-model="form.title" required maxlength="100" autocomplete="off" :placeholder="form.kind === 'Income' ? 'Salariu, rambursare…' : 'Piață, benzină, cadou…'" class="field" @input="onTitle" /></label>
        <div>
          <label :for="`${id}-cat`" class="label">Categorie</label>
          <div class="flex flex-wrap gap-2 mt-2">
            <button v-for="c in options.slice(0, 8)" :key="c" type="button" :aria-pressed="plain(form.category) === plain(c)" class="min-h-10 px-3 rounded-full border text-sm font-semibold" :class="plain(form.category) === plain(c) ? 'bg-ink text-bg border-ink' : 'border-line hover:bg-soft'" @click="pick(c)">{{ c }}</button>
          </div>
          <input :id="`${id}-cat`" v-model="form.category" maxlength="100" autocomplete="off" :list="`${id}-list`" placeholder="sau scrie alta" class="field mt-2" @input="pickedCategory = !!form.category" />
          <datalist :id="`${id}-list`"><option v-for="c in options" :key="c" :value="c" /></datalist>
        </div>
        <div>
          <label :for="`${id}-date`" class="label">Data</label>
          <div class="flex flex-wrap gap-2 mt-1.5">
            <input :id="`${id}-date`" v-model="form.occurredOn" type="date" required min="2000-01-01" :max="today()" class="field !w-auto flex-1" />
            <button type="button" class="btn-line" @click="form.occurredOn = today()">Azi</button>
            <button type="button" class="btn-line" @click="form.occurredOn = addDays(today(), -1)">Ieri</button>
          </div>
        </div>
        <label class="label">Notă (opțional)<textarea v-model="form.note" maxlength="500" rows="2" class="field" /></label>
        <p v-if="error" role="alert" class="notice-bad">{{ error }}</p>
        <div class="flex flex-wrap gap-3 pb-2">
          <button type="submit" class="btn flex-1">{{ busy ? 'Se salvează…' : entry ? 'Salvează' : 'Adaugă' }}</button>
          <button v-if="!entry" type="button" class="btn-line flex-1 whitespace-nowrap" @click="$event.target.form.reportValidity() && save(true)">Adaugă și încă una</button>
          <button v-else type="button" class="link-bad px-3" @click="remove">Șterge</button>
        </div>
      </fieldset>
    </form>
  </BaseDialog>
</template>
