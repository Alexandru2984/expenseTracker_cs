<script setup>
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { budgetsApi } from '../api.js'
import { defaultCategories } from '../lib/categories.js'
import ConfirmModal from './ConfirmModal.vue'
import { daysInMonth, money as formatted, thisMonth, today } from '../lib/format.js'

const props = defineProps({ refreshKey: { default: null }, categories: { type: Array, default: () => [] } })
const emit = defineEmits(['toast'])
const budgets = ref([]), loading = ref(true), busy = ref(false), error = ref(''), editing = ref(null), deleting = ref(null)
const empty = () => ({ currency: 'RON', category: '', monthlyLimit: '' })
const form = ref(empty())
let generation = 0, active = true
const currencies = computed(() => [...new Set(['RON', 'EUR', 'USD', 'GBP', 'CHF', ...budgets.value.map(b => b.currency), ...props.categories.map(c => c.currency)])])
const categoryNames = computed(() => [...new Set([...props.categories.filter(c => c.currency === form.value.currency).map(c => c.category), ...defaultCategories])])
const money = value => new Intl.NumberFormat('ro-RO', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(value)
const message = e => e.response?.data?.detail ?? e.response?.data?.title ?? 'Bugetele nu au putut fi actualizate. Reîncearcă.'
async function load() {
  const request = ++generation
  loading.value = true
  try { const response = await budgetsApi.list(); if (active && generation === request) budgets.value = Array.isArray(response.data) ? response.data : [] }
  catch (e) { if (active && generation === request) error.value = message(e) }
  finally { if (active && generation === request) loading.value = false }
}
function reset() { editing.value = null; form.value = empty(); error.value = '' }
function edit(budget) {
  editing.value = budget
  form.value = { currency: budget.currency, category: budget.category, monthlyLimit: budget.monthlyLimit }
  error.value = ''
  document.getElementById('budget-limit')?.focus()
}
async function save() {
  if (busy.value) return
  busy.value = true; error.value = ''
  try {
    const payload = { ...form.value, monthlyLimit: Number(form.value.monthlyLimit) }
    if (editing.value) await budgetsApi.update(editing.value.id, { ...payload, version: editing.value.version })
    else await budgetsApi.create(payload)
    if (!active) return
    reset(); await load(); emit('toast', 'Buget salvat.', 'success')
  } catch (e) { if (active) error.value = message(e) }
  finally { if (active) busy.value = false }
}
async function remove() {
  if (busy.value || !deleting.value) return
  busy.value = true; error.value = ''
  const budget = deleting.value
  try {
    await budgetsApi.remove(budget.id, budget.version)
    if (!active) return
    if (editing.value?.id === budget.id) reset()
    await load(); emit('toast', 'Buget șters.', 'success')
  } catch (e) { if (active) error.value = message(e) }
  finally { if (active) { busy.value = false; deleting.value = null } }
}
watch(() => props.refreshKey, load)
onMounted(load)
onUnmounted(() => { active = false; generation++ })
// "Used" is what was spent plus what subscriptions still charge this month.
const used = b => (b.spentThisMonth ?? 0) + (b.dueThisMonth ?? 0)
const share = (value, b) => `${Math.min(100, Math.max(0, value / b.monthlyLimit * 100))}%`
const daysLeft = daysInMonth(thisMonth()) - Number(today().slice(8)) + 1
</script>

<template>
  <section aria-labelledby="budgets-title" :aria-busy="busy">
    <div class="flex flex-wrap items-center justify-between gap-3">
      <h2 id="budgets-title">Bugete lunare</h2>
      <button type="button" class="link" :disabled="loading || busy" @click="error = ''; load()">Reîncarcă bugetele</button>
    </div>
    <p class="text-muted mt-1">O limită pentru toată luna sau pentru o singură categorie. Se numără ce ai cheltuit și ce mai ai de plătit pe abonamente.</p>
    <p v-if="error" role="alert" class="notice-bad mt-4">{{ error }}</p>
    <p v-if="loading && !budgets.length" class="text-muted mt-6">Se încarcă bugetele…</p>
    <ul v-else-if="budgets.length" class="grid md:grid-cols-2 gap-x-16 gap-y-8 mt-6">
      <li v-for="budget in budgets" :key="budget.id">
        <article :aria-label="`Buget ${budget.currency} ${budget.category || 'general'}`" class="border-t-2 border-ink pt-3">
          <div class="flex items-baseline justify-between gap-3"><h3>{{ budget.category || 'Toate categoriile' }}</h3><p class="num text-sm"><strong class="text-base">{{ money(used(budget)) }}</strong> <span class="text-muted">din {{ formatted(budget.monthlyLimit, budget.currency) }}</span></p></div>
          <div role="progressbar" :aria-label="`Utilizarea bugetului ${budget.currency} ${budget.category || 'general'}`" :aria-valuenow="Math.round(Math.min(100, used(budget) / budget.monthlyLimit * 100))" aria-valuemin="0" aria-valuemax="100" :aria-valuetext="`${formatted(used(budget), budget.currency)} din ${formatted(budget.monthlyLimit, budget.currency)}`" class="track !h-3 flex gap-0.5 mt-3">
            <div class="h-full" :class="used(budget) > budget.monthlyLimit ? 'bg-bad' : 'bg-series'" :style="{ width: share(budget.spentThisMonth ?? 0, budget) }" />
            <div class="h-full opacity-50" :class="used(budget) > budget.monthlyLimit ? 'bg-bad' : 'bg-series'" :style="{ width: share(budget.dueThisMonth ?? 0, budget) }" />
          </div>
          <p class="hint mt-2">Cheltuit {{ formatted(budget.spentThisMonth ?? 0, budget.currency) }}<template v-if="budget.dueThisMonth">, încă de plătit {{ formatted(budget.dueThisMonth, budget.currency) }}</template></p>
          <p class="text-sm font-bold mt-1" :class="used(budget) > budget.monthlyLimit && 'text-bad'">{{ used(budget) > budget.monthlyLimit ? `Depășit cu ${formatted(used(budget) - budget.monthlyLimit, budget.currency)}` : `Mai ai ${formatted(budget.monthlyLimit - used(budget), budget.currency)}` }}<span v-if="used(budget) < budget.monthlyLimit" class="font-normal text-muted">, cam {{ formatted((budget.monthlyLimit - used(budget)) / daysLeft, budget.currency) }} pe zi</span></p>
          <div class="flex gap-5"><button type="button" class="link" :disabled="busy" :aria-label="`Editează buget ${budget.currency} ${budget.category || 'general'}`" @click="edit(budget)">Editează</button><button type="button" class="link-bad" :disabled="busy" :aria-label="`Șterge buget ${budget.currency} ${budget.category || 'general'}`" @click="deleting = budget">Șterge</button></div>
        </article>
      </li>
    </ul>
    <form class="mt-8 rounded-xl bg-soft p-4 sm:p-5" @submit.prevent="save">
      <h3 class="mb-3">{{ editing ? 'Modifică bugetul' : budgets.length ? 'Încă un buget' : 'Primul tău buget' }}</h3>
      <fieldset :disabled="busy" class="grid grid-cols-2 lg:grid-cols-[1fr_2fr_1.5fr_auto] gap-3 items-end">
        <label class="label">Valută<select v-model="form.currency" class="field"><option v-for="currency in currencies" :key="currency">{{ currency }}</option></select></label>
        <label class="label col-span-2 lg:col-span-1 row-start-2 lg:row-start-auto">Categorie<input v-model="form.category" maxlength="100" list="budget-categories" placeholder="Toate categoriile" class="field" /></label>
        <datalist id="budget-categories"><option v-for="category in categoryNames" :key="category" :value="category" /></datalist>
        <label for="budget-limit" class="label">Limită pe lună<input id="budget-limit" v-model="form.monthlyLimit" type="number" inputmode="decimal" min="0.01" max="1000000" step="0.01" required class="field num" /></label>
        <button type="submit" class="btn col-span-2 lg:col-span-1">{{ busy ? 'Se salvează…' : editing ? 'Salvează bugetul' : 'Creează buget' }}</button>
      </fieldset>
      <button v-if="editing" type="button" class="link" :disabled="busy" @click="reset">Anulează editarea bugetului</button>
    </form>
    <ConfirmModal v-if="deleting" :message="`Ștergi bugetul ${deleting.currency} pentru ${deleting.category || 'toate categoriile'}? Cheltuielile și abonamentele se păstrează.`" confirm-label="Șterge bugetul" @confirm="remove" @cancel="deleting = null" />
  </section>
</template>
