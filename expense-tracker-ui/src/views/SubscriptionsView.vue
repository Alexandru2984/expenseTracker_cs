<script setup>
import { computed, inject, onMounted, onUnmounted, ref, watch } from 'vue'
import { ArrowDownUp, ChevronLeft, ChevronRight, Download, Plus, Search, Upload } from 'lucide-vue-next'
import { subscriptionsApi } from '../api.js'
import { download } from '../lib/download.js'
import { money, number, plural, stamp, today } from '../lib/format.js'
import { canceled, problem } from '../lib/problem.js'
import { useAlive } from '../lib/resource.js'
import { toast } from '../lib/toast.js'
import RankBars from '../charts/RankBars.vue'
import DuplicatePanel from '../components/DuplicatePanel.vue'
import PriceHistoryDialog from '../components/PriceHistoryDialog.vue'
import SubscriptionList from '../components/SubscriptionList.vue'

const { demo, summary, insights, revision, reviewing, changed, confirm, openSubscription, openPayment, reviewSubscription } = inject('workspace')
const alive = useAlive()
const items = ref([]), total = ref(0), loading = ref(true), error = ref('')
const filters = ref({ search: '', sortBy: 'name', sortDesc: false, status: 'all', skip: 0, take: 10 })
const page = computed(() => Math.floor(filters.value.skip / filters.value.take) + 1), pages = computed(() => Math.max(1, Math.ceil(total.value / filters.value.take)))
let newest = 0, timer
async function load() {
  const current = ++newest
  loading.value = true; error.value = ''
  try {
    const { data } = await subscriptionsApi.getAll({ ...filters.value })
    if (!alive() || current !== newest) return
    if (data.total > 0 && filters.value.skip >= data.total) { filters.value.skip = Math.floor((data.total - 1) / filters.value.take) * filters.value.take; return }
    items.value = data.items ?? []; total.value = data.total ?? 0
  } catch (e) { if (alive() && current === newest && !canceled(e) && e.response?.status !== 401) error.value = 'Abonamentele nu au putut fi încărcate.' }
  finally { if (current === newest) loading.value = false }
}
function soon() { newest++; clearTimeout(timer); timer = setTimeout(load, 250) }
watch([() => filters.value.search, () => filters.value.sortBy, () => filters.value.sortDesc, () => filters.value.status], () => { filters.value.skip = 0; soon() })
watch(() => filters.value.skip, soon)
watch(revision, load)

// Totals in one currency, with rates marked as live or indicative.
const target = ref('RON'), rates = ref({ RON: 1, EUR: .201, USD: .215, GBP: .171, CHF: .196 }), rateSource = ref('fallback'), ratesAt = ref(null)
const rate = currency => { const value = rates.value[currency?.toUpperCase()]; return Number.isFinite(value) && value > 0 ? value : null }
const byCurrency = computed(() => summary.value?.byCurrency ?? [])
const excluded = computed(() => byCurrency.value.filter(c => !rate(c.currency)).map(c => c.currency))
const converted = field => byCurrency.value.reduce((sum, c) => sum + (rate(c.currency) ? c[field] / rate(c.currency) : 0), 0) * (rate(target.value) ?? 1)
const monthly = computed(() => converted('monthlyTotal')), yearly = computed(() => converted('yearlyTotal'))
const categories = computed(() => {
  const sums = new Map()
  for (const item of insights.value?.byCategory ?? []) if (rate(item.currency)) sums.set(item.category, (sums.get(item.category) ?? 0) + item.monthlyTotal / rate(item.currency) * (rate(target.value) ?? 1))
  const rows = [...sums].map(([name, amount]) => ({ name, amount })).sort((a, b) => b.amount - a.amount)
  return rows.length > 7 ? [...rows.slice(0, 6), { name: `Alte ${plural(rows.length - 6, 'categorie', 'categorii')}`, amount: rows.slice(6).reduce((sum, r) => sum + r.amount, 0) }] : rows
})
onMounted(async () => {
  load()
  try { const { data } = await subscriptionsApi.getRatesStatus(); if (alive() && data.rates) { rates.value = data.rates; rateSource.value = data.source; ratesAt.value = data.fetchedAt } }
  catch { /* The clearly marked indicative rates remain. */ }
})
onUnmounted(() => { newest++; clearTimeout(timer) })

const pending = ref(new Set()), historyItem = ref(null)
async function act(item, question, label, request, message) {
  if (pending.value.has(item.id)) return
  pending.value.add(item.id)
  try {
    if (question && !await confirm(question, label)) return
    if (!alive()) return
    await request()
    if (!alive()) return
    await changed()
    if (alive()) toast(message, 'success')
  } catch (e) { if (alive() && !canceled(e)) toast(problem(e, 'Operația nu a reușit. Reîncearcă.')) }
  finally { pending.value.delete(item.id) }
}
const remove = item => act(item, `Ștergi abonamentul „${item.name}”? Plățile deja înregistrate rămân la cheltuieli.`, 'Șterge abonamentul', () => subscriptionsApi.remove(item.id), 'Abonament șters.')
const toggle = item => act(item, item.isActive ? `Suspendă „${item.name}” în tracker? Plata la furnizor se gestionează separat.` : '', 'Confirmă', () => subscriptionsApi.setStatus(item.id, !item.isActive), item.isActive ? 'Abonament suspendat în tracker.' : 'Abonament reactivat.')
const duplicate = item => openSubscription(null, { ...item, name: `${item.name.slice(0, 90)} (copie)`, autoRecord: false })

const scope = ref('all'), exporting = ref(false), importing = ref(false), report = ref(null), file = ref(null)
async function exportCsv() {
  if (exporting.value) return
  exporting.value = true
  try {
    const pageOnly = scope.value === 'page', { data } = await subscriptionsApi.exportCsv(pageOnly ? { ...filters.value, pageOnly: true } : {})
    if (!alive()) return
    download(data, `abonamente_${pageOnly ? 'pagina_' : ''}${today()}.csv`)
    toast('Export CSV descărcat.', 'success')
  } catch (e) { if (alive() && !canceled(e)) toast(e.response?.status === 413 ? 'Exportul complet depășește 1 MB. Alege CSV: pagina curentă și exportă pe rând paginile.' : 'Eroare la export CSV.') }
  finally { exporting.value = false }
}
async function importCsv(event) {
  const chosen = event.target.files?.[0]
  event.target.value = ''
  if (!chosen || importing.value) return
  if (chosen.size > 1_000_000) { toast('Fișierul CSV poate avea maximum 1 MB.'); return }
  importing.value = true
  try {
    const form = new FormData(); form.append('file', chosen)
    const { data } = await subscriptionsApi.importCsv(form)
    if (!alive()) return
    report.value = data; await changed()
  } catch (e) { if (alive() && !canceled(e)) toast(problem(e, 'Eroare la import CSV.')) }
  finally { importing.value = false }
}
</script>

<template>
  <div class="flex flex-wrap items-center justify-between gap-4">
    <h1>Abonamente</h1>
    <button type="button" class="btn" @click="openSubscription()"><Plus :size="17" aria-hidden="true" /> Abonament nou</button>
  </div>

  <div v-if="summary" class="grid lg:grid-cols-2 gap-x-16 gap-y-10 mt-8">
    <section aria-labelledby="total-title">
      <h2 id="total-title" class="!text-base !font-semibold text-muted">Total lunar estimat</h2>
      <p class="num font-extrabold leading-none mt-3 text-[clamp(2.5rem,9vw,4.25rem)]"><span class="mark">{{ number(monthly) }}</span> <span class="text-xl font-bold tracking-normal">{{ target }}</span></p>
      <p class="mt-4">Adică <strong class="num">{{ money(yearly, target) }}</strong> pe an, pentru {{ plural(summary.activeSubscriptions ?? 0, 'abonament activ', 'abonamente active') }}<template v-if="summary.totalSubscriptions > summary.activeSubscriptions"> și {{ (summary.totalSubscriptions - summary.activeSubscriptions) }} în pauză</template>.</p>
      <p v-if="summary.dueThisWeek" class="mt-1">{{ plural(summary.dueThisWeek, 'plată', 'plăți') }} în următoarele 7 zile.</p>
      <ul v-if="byCurrency.length > 1" class="mt-4 flex flex-wrap gap-x-6 gap-y-1 text-sm"><li v-for="c in byCurrency" :key="c.currency" class="num"><strong>{{ money(c.monthlyTotal, c.currency) }}</strong> <span class="text-muted">/ lună</span></li></ul>
      <label class="label mt-5 max-w-40">Arată totalul în<select v-model="target" class="field"><option v-for="c in ['RON', 'EUR', 'USD', 'GBP', 'CHF']" :key="c">{{ c }}</option></select></label>
      <p class="hint mt-3">{{ rateSource === 'live' && ratesAt ? `Curs preluat ${stamp(ratesAt)}.` : 'Cursuri orientative de rezervă; furnizorul live nu este confirmat.' }} Conversia este estimativă.</p>
      <p v-if="excluded.length" role="status" class="text-sm text-warn font-semibold mt-2">Fără curs disponibil: {{ excluded.join(', ') }}. Aceste valute sunt excluse din estimare și din graficul pe categorii.</p>
    </section>
    <section v-if="categories.length" aria-labelledby="categories-title">
      <h2 id="categories-title" class="mb-5">Pe categorii, lunar</h2>
      <RankBars :rows="categories" :currency="target" label="Costul lunar pe categorii, pentru întregul cont" />
    </section>
  </div>

  <DuplicatePanel class="mt-12" :refresh-key="summary" :reviewing="reviewing" @review="reviewSubscription" />

  <section id="subscriptions" aria-label="Abonamentele tale" class="mt-12">
    <h2 class="mb-4">Lista ta</h2>
    <div class="grid md:grid-cols-[minmax(0,1fr)_auto_auto] gap-3">
      <div class="relative"><Search :size="17" class="absolute left-3 top-1/2 -translate-y-1/2 text-muted" aria-hidden="true" /><input v-model="filters.search" maxlength="200" aria-label="Caută abonamente, categorii sau note" placeholder="Caută nume, categorie, notă" class="field !pl-10" /></div>
      <div class="seg justify-self-start" role="group" aria-label="Filtrează după stare"><button v-for="s in [['all', 'Toate'], ['active', 'Active'], ['inactive', 'În pauză']]" :key="s[0]" type="button" :aria-pressed="filters.status === s[0]" @click="filters.status = s[0]">{{ s[1] }}</button></div>
      <div class="flex gap-2"><select v-model="filters.sortBy" aria-label="Sortează abonamentele" class="field"><option value="name">După nume</option><option value="cost">După preț</option><option value="nextbillingdate">După dată</option><option value="category">După categorie</option></select><button type="button" class="btn-icon border border-line" :aria-label="filters.sortDesc ? 'Sortează crescător' : 'Sortează descrescător'" @click="filters.sortDesc = !filters.sortDesc"><ArrowDownUp :size="18" :class="filters.sortDesc && 'rotate-180'" aria-hidden="true" /></button></div>
    </div>
    <div v-if="error" role="alert" class="notice-bad mt-4 flex flex-wrap items-center justify-between gap-3">{{ error }} <button type="button" class="underline underline-offset-4 min-h-11" @click="load">Reîncearcă</button></div>
    <p v-if="loading && !items.length" role="status" class="text-muted mt-6">Se încarcă abonamentele…</p>
    <SubscriptionList v-else class="mt-5" :subscriptions="items" :pending-ids="pending" :filtered="!!filters.search || filters.status !== 'all'" :aria-busy="loading" @edit="openSubscription" @delete="remove" @status="toggle" @duplicate="duplicate" @history="historyItem = $event" @pay="openPayment" @new="openSubscription()" />
    <div v-if="total" class="flex flex-wrap items-center justify-between gap-3 mt-4">
      <p class="hint">Afișare {{ items.length }} din {{ plural(total, 'abonament', 'abonamente') }}</p>
      <div v-if="pages > 1" class="flex items-center gap-1"><button type="button" class="btn-icon" aria-label="Pagina anterioară" :disabled="page <= 1" @click="filters.skip = Math.max(0, filters.skip - filters.take)"><ChevronLeft :size="19" aria-hidden="true" /></button><span class="text-sm font-bold num">{{ page }} / {{ pages }}</span><button type="button" class="btn-icon" aria-label="Pagina următoare" :disabled="page >= pages" @click="filters.skip += filters.take"><ChevronRight :size="19" aria-hidden="true" /></button></div>
    </div>
  </section>

  <section v-if="!demo" class="mt-12 border-t border-line pt-6" aria-labelledby="csv-title">
    <h2 id="csv-title">Import și export</h2>
    <div class="flex flex-wrap items-center gap-3 mt-4">
      <button type="button" class="btn-line" :disabled="importing" @click="file?.click()"><Upload :size="17" aria-hidden="true" /> {{ importing ? 'Se importă…' : 'Importă CSV' }}</button><input ref="file" type="file" accept=".csv,text/csv" class="hidden" @change="importCsv" />
      <button type="button" class="btn-line" :disabled="exporting" @click="exportCsv"><Download :size="17" aria-hidden="true" /> {{ exporting ? 'Se exportă…' : 'Exportă CSV' }}</button>
      <select v-model="scope" aria-label="Conținut export CSV" class="field !w-auto"><option value="all">Tot contul</option><option value="page">Pagina curentă</option></select>
    </div>
    <div v-if="report" role="status" class="notice mt-4"><div class="flex flex-wrap justify-between gap-3"><p class="font-bold">{{ report.imported }} adăugate, {{ report.skipped }} duplicate, {{ report.rejected ?? 0 }} respinse</p><button type="button" class="link !min-h-0" @click="report = null">Închide raportul</button></div><ul v-if="report.errors?.length" class="list-disc pl-5 mt-2 text-bad"><li v-for="message in report.errors" :key="message">{{ message }}</li></ul></div>
  </section>
  <PriceHistoryDialog v-if="historyItem" :key="historyItem.id" :subscription="historyItem" @close="historyItem = null" />
</template>
