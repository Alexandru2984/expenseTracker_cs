<script setup>
import { computed, inject, onUnmounted, ref, watch } from 'vue'
import { Download, FileUp, Plus, Search } from 'lucide-vue-next'
import { transactionsApi } from '../api.js'
import { download } from '../lib/download.js'
import { money, plural, thisMonth, monthLabel } from '../lib/format.js'
import { canceled, problem } from '../lib/problem.js'
import { useAlive, useResource } from '../lib/resource.js'
import { toast } from '../lib/toast.js'
import EntryRows from '../components/EntryRows.vue'
import ImportDialog from '../components/ImportDialog.vue'
import MonthStepper from '../components/MonthStepper.vue'

const { revision, openEntry } = inject('workspace')
const alive = useAlive(), pageSize = 50
const month = ref(thisMonth()), everything = ref(false)
const filters = ref({ kind: '', category: '', search: '' })
const params = computed(() => Object.fromEntries(Object.entries({ month: everything.value ? '' : month.value, ...filters.value, search: filters.value.search.trim() }).filter(([, value]) => value)))
const list = useResource((take, signal) => transactionsApi.list({ ...params.value, skip: 0, take }, signal), 'Tranzacțiile nu au putut fi încărcate.')
const categories = useResource(signal => transactionsApi.categories(signal))
const extra = ref([]), loadingMore = ref(false)
let timer, listing = 0
function load() { listing++; extra.value = []; list.refresh(pageSize) }
watch(revision, () => { load(); categories.refresh() }, { immediate: true })
watch([month, everything, () => filters.value.kind, () => filters.value.category], load)
watch(() => filters.value.search, () => { clearTimeout(timer); timer = setTimeout(load, 250) })
onUnmounted(() => clearTimeout(timer))

const entries = computed(() => [...(list.data.value?.items ?? []), ...extra.value])
const total = computed(() => list.data.value?.total ?? 0)
const names = computed(() => [...new Set((Array.isArray(categories.data.value) ? categories.data.value : []).map(c => c.category)), 'Altele'].filter((c, i, all) => all.indexOf(c) === i))
const filtered = computed(() => filters.value.kind || filters.value.category || filters.value.search.trim())
const sums = computed(() => {
  const result = new Map()
  for (const t of list.data.value?.totals ?? []) { if (!result.has(t.currency)) result.set(t.currency, { currency: t.currency, Expense: 0, Income: 0 }); result.get(t.currency)[t.kind] = t.amount }
  return [...result.values()].sort((a, b) => b.Expense - a.Expense)
})
async function more() {
  if (loadingMore.value) return
  loadingMore.value = true
  const current = listing
  try {
    const { data } = await transactionsApi.list({ ...params.value, skip: entries.value.length, take: pageSize })
    if (!alive() || current !== listing) return
    const known = new Set(entries.value.map(e => e.id))
    extra.value = [...extra.value, ...data.items.filter(e => !known.has(e.id))]
  } catch (e) { if (alive() && !canceled(e)) toast(problem(e, 'Nu am putut încărca mai multe tranzacții.')) }
  finally { loadingMore.value = false }
}
const importing = ref(false), exporting = ref(false)
async function exportCsv() {
  if (exporting.value) return
  exporting.value = true
  try {
    const { data } = await transactionsApi.exportCsv(params.value)
    if (alive()) download(data, `tranzactii_${everything.value ? 'toate' : month.value}.csv`)
  } catch (e) { if (alive() && !canceled(e)) toast(e.response?.status === 413 ? 'Exportul depășește 5 MB. Alege o singură lună.' : 'Exportul nu a putut fi descărcat.') }
  finally { exporting.value = false }
}
</script>

<template>
  <div class="flex flex-wrap items-center justify-between gap-4">
    <h1>Cheltuieli</h1>
    <div class="flex flex-wrap gap-2">
      <button type="button" class="btn hidden sm:inline-flex" @click="openEntry()"><Plus :size="17" aria-hidden="true" /> Adaugă</button>
      <button type="button" class="btn-line" @click="importing = true"><FileUp :size="17" aria-hidden="true" /> Importă</button>
      <button type="button" class="btn-line" :disabled="exporting || !total" @click="exportCsv"><Download :size="17" aria-hidden="true" /> {{ exporting ? 'Se exportă…' : 'Exportă' }}</button>
    </div>
  </div>

  <div class="flex flex-wrap items-center justify-between gap-x-6 gap-y-1 mt-6">
    <MonthStepper v-if="!everything" v-model="month" />
    <p v-else class="font-bold min-h-11 flex items-center">Toate lunile</p>
    <label class="check !py-2"><input v-model="everything" type="checkbox" /> Arată toate lunile</label>
  </div>

  <div v-if="sums.length" class="mt-4 border-y border-line divide-y divide-line" aria-label="Totaluri" role="group">
    <dl v-for="sum in sums" :key="sum.currency" class="grid grid-cols-[repeat(auto-fit,minmax(9rem,1fr))] gap-x-6 gap-y-3 py-4">
      <div><dt class="hint">Cheltuit</dt><dd class="num font-extrabold text-2xl mt-0.5"><span :class="sum === sums[0] && 'mark'">{{ money(sum.Expense, sum.currency) }}</span></dd></div>
      <div><dt class="hint">Venituri</dt><dd class="num font-bold text-lg mt-1.5">{{ money(sum.Income, sum.currency) }}</dd></div>
      <div v-if="!filtered"><dt class="hint">Diferență</dt><dd class="num font-bold text-lg mt-1.5" :class="sum.Income - sum.Expense < 0 ? 'text-bad' : 'text-good'">{{ money(sum.Income - sum.Expense, sum.currency) }}</dd></div>
    </dl>
  </div>

  <div class="grid sm:grid-cols-[minmax(0,1fr)_auto_auto] gap-3 mt-6" role="search">
    <div class="relative"><Search :size="17" class="absolute left-3 top-1/2 -translate-y-1/2 text-muted" aria-hidden="true" /><input v-model="filters.search" type="search" maxlength="100" aria-label="Caută tranzacții" placeholder="Caută după descriere sau notă" class="field !pl-10" /></div>
    <select v-model="filters.category" aria-label="Filtrează după categorie" class="field sm:!w-52"><option value="">Toate categoriile</option><option v-for="c in names" :key="c">{{ c }}</option></select>
    <div class="seg justify-self-start" role="group" aria-label="Filtrează după tip"><button v-for="k in [['', 'Toate'], ['Expense', 'Cheltuieli'], ['Income', 'Venituri']]" :key="k[0]" type="button" :aria-pressed="filters.kind === k[0]" @click="filters.kind = k[0]">{{ k[1] }}</button></div>
  </div>

  <div v-if="list.error.value" role="alert" class="notice-bad mt-6 flex flex-wrap items-center justify-between gap-3">{{ list.error.value }} <button type="button" class="underline underline-offset-4 min-h-11" @click="load">Reîncearcă</button></div>
  <div class="mt-8" :aria-busy="list.loading.value">
    <EntryRows v-if="entries.length" :entries="entries" />
    <p v-else-if="list.loading.value" role="status" class="text-muted">Se încarcă tranzacțiile…</p>
    <div v-else-if="list.data.value" class="notice !p-6">
      <p class="font-bold text-base">{{ filtered ? 'Nimic nu se potrivește cu filtrele alese.' : everything ? 'Nu ai nicio tranzacție încă.' : `Nicio tranzacție în ${monthLabel(month)}.` }}</p>
      <p class="mt-1 text-muted">{{ filtered ? 'Schimbă textul căutat sau alege toate categoriile.' : 'Adaugă una sau importă extrasul de cont în format CSV.' }}</p>
      <div class="flex flex-wrap gap-3 mt-4"><button v-if="filtered" type="button" class="btn-line" @click="filters = { kind: '', category: '', search: '' }">Șterge filtrele</button><template v-else><button type="button" class="btn" @click="openEntry()">Adaugă o cheltuială</button><button type="button" class="btn-line" @click="importing = true">Importă extrasul</button></template></div>
    </div>
    <div v-if="entries.length" class="mt-6 flex flex-wrap items-center gap-4"><button v-if="entries.length < total" type="button" class="btn-line" :disabled="loadingMore" @click="more">{{ loadingMore ? 'Se încarcă…' : 'Arată mai multe' }}</button><p class="hint">{{ entries.length }} din {{ plural(total, 'tranzacție', 'tranzacții') }}</p></div>
  </div>
  <ImportDialog v-if="importing" :history="entries" @close="importing = false" />
</template>
