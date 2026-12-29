<script setup>
import { computed, inject, ref, watch } from 'vue'
import { reportsApi } from '../api.js'
import { addMonths, daysInMonth, money, monthLabel, monthName, number, percent, plural, shortMonth, thisMonth, today, weekday } from '../lib/format.js'
import { useResource } from '../lib/resource.js'
import Columns from '../charts/Columns.vue'
import RankBars from '../charts/RankBars.vue'
import MonthStepper from '../components/MonthStepper.vue'

const { revision, openEntry } = inject('workspace')
const month = ref(thisMonth()), currency = ref('')
const report = useResource(signal => reportsApi.month(month.value, signal), 'Raportul nu a putut fi încărcat.')
watch([month, revision], () => report.refresh(), { immediate: true })
const currencies = computed(() => report.data.value?.currencies ?? [])
const data = computed(() => currencies.value.find(c => c.currency === currency.value) ?? currencies.value[0])
const partial = computed(() => report.data.value?.isPartial)
const before = computed(() => monthName(addMonths(month.value, -1)))
const compared = computed(() => partial.value ? `aceleași zile din ${before.value}` : before.value)
const delta = computed(() => {
  const { expense, previousExpense } = data.value ?? {}
  if (!previousExpense) return null
  const change = expense - previousExpense
  return { change, text: Math.abs(change) < 0.005 ? `La fel ca în ${compared.value}` : `${money(Math.abs(change), data.value.currency)} mai ${change > 0 ? 'mult' : 'puțin'} decât în ${compared.value}, adică ${percent(change / previousExpense * 100)}` }
})
const categories = computed(() => {
  const rows = (data.value?.byCategory ?? []).map(c => ({ name: c.category, amount: c.amount, previous: c.previousAmount, count: c.count }))
  if (rows.length <= 9) return rows
  const rest = rows.slice(8), sum = key => rest.reduce((total, r) => total + r[key], 0)
  return [...rows.slice(0, 8), { name: `Alte ${plural(rest.length, 'categorie', 'categorii')}`, amount: sum('amount'), previous: sum('previous'), count: sum('count') }]
})
const passed = computed(() => partial.value ? Number(today().slice(8)) : daysInMonth(month.value))
const spent = computed(() => new Map((data.value?.byDay ?? []).map(d => [d.date, d.expense])))
const days = computed(() => Array.from({ length: passed.value }, (_, i) => { const key = `${month.value}-${String(i + 1).padStart(2, '0')}`; return { key, title: weekday(key), short: String(i + 1), expense: spent.value.get(key) ?? 0 } }))
const biggest = computed(() => days.value.reduce((best, d) => d.expense > (best?.expense ?? 0) ? d : best, null))
const free = computed(() => days.value.filter(d => !d.expense).length)
const projected = computed(() => partial.value && passed.value >= 5 ? data.value.expense / passed.value * daysInMonth(month.value) : null)
const trend = computed(() => (data.value?.trend ?? []).map(t => ({ key: t.month, title: monthLabel(t.month), short: shortMonth(t.month), expense: t.expense, income: t.income })))
const series = [{ key: 'expense', name: 'Cheltuit', color: 'var(--series)' }, { key: 'income', name: 'Venituri', color: 'var(--series-2)' }]
const print = () => window.print()
</script>

<template>
  <div class="flex flex-wrap items-center justify-between gap-4"><h1>Rapoarte</h1><button type="button" class="btn-line no-print" :disabled="!data" @click="print">Tipărește sau salvează PDF</button></div>
  <div class="flex flex-wrap items-center justify-between gap-4 mt-6">
    <MonthStepper v-model="month" />
    <div v-if="currencies.length > 1" class="seg" role="group" aria-label="Valuta raportului"><button v-for="c in currencies" :key="c.currency" type="button" :aria-pressed="data?.currency === c.currency" @click="currency = c.currency">{{ c.currency }}</button></div>
  </div>
  <div v-if="report.error.value" role="alert" class="notice-bad mt-6 flex flex-wrap items-center justify-between gap-3">{{ report.error.value }} <button type="button" class="underline underline-offset-4 min-h-11" @click="report.refresh()">Reîncearcă</button></div>
  <p v-else-if="!report.data.value" role="status" class="text-muted mt-8">Se încarcă raportul…</p>
  <div v-else-if="!data" class="notice !p-6 mt-8"><p class="font-bold text-base">Încă nu ai tranzacții de analizat.</p><p class="mt-1 text-muted">După primele cheltuieli vezi aici pe ce s-au dus banii și cum se compară lunile.</p><button type="button" class="btn mt-4" @click="openEntry()">Adaugă o cheltuială</button></div>

  <template v-else>
    <section class="mt-8" aria-labelledby="report-total">
      <h2 id="report-total" class="!text-base !font-semibold text-muted">Cheltuit în {{ monthLabel(month) }}</h2>
      <p class="num font-extrabold leading-none mt-3 text-[clamp(2.5rem,9vw,4.5rem)]"><span class="mark">{{ number(data.expense) }}</span> <span class="text-xl font-bold tracking-normal">{{ data.currency }}</span></p>
      <p v-if="delta" class="mt-4">{{ delta.text }}.</p>
      <dl class="grid grid-cols-2 lg:grid-cols-4 gap-x-6 gap-y-5 mt-6 border-y border-line py-5">
        <div><dt class="hint">Venituri</dt><dd class="num font-bold text-lg mt-0.5">{{ money(data.income, data.currency) }}</dd></div>
        <div><dt class="hint">{{ data.income - data.expense < 0 ? 'Peste venituri' : 'Rămas din venituri' }}</dt><dd class="num font-bold text-lg mt-0.5" :class="data.income - data.expense < 0 && 'text-bad'">{{ data.income ? money(Math.abs(data.income - data.expense), data.currency) : '–' }}</dd></div>
        <div><dt class="hint">Media pe zi</dt><dd class="num font-bold text-lg mt-0.5">{{ money(data.expense / passed, data.currency) }}</dd></div>
        <div v-if="projected"><dt class="hint">Ritm pentru toată luna</dt><dd class="num font-bold text-lg mt-0.5">≈ {{ money(Math.round(projected), data.currency) }}</dd></div>
        <div v-else><dt class="hint">Zile fără cheltuieli</dt><dd class="num font-bold text-lg mt-0.5">{{ free }}</dd></div>
      </dl>
    </section>
    <div class="grid lg:grid-cols-[minmax(0,7fr)_minmax(0,5fr)] gap-x-16 gap-y-12 mt-12">
      <section aria-labelledby="report-categories"><h2 id="report-categories">Pe ce s-au dus banii</h2><p v-if="categories.some(c => c.previous)" class="hint mt-1 mb-5">Linia verticală arată suma din {{ compared }}.</p><RankBars v-if="categories.length" class="mt-5" :rows="categories" :currency="data.currency" :compared="before" label="Cheltuieli pe categorii" /><p v-else class="text-muted mt-3">Nicio cheltuială în această lună.</p></section>
      <section v-if="data.top?.length" aria-labelledby="report-top"><h2 id="report-top">Cele mai mari sume</h2><ol class="rows mt-4"><li v-for="item in data.top" :key="item.title" class="flex items-baseline justify-between gap-4 py-3"><span class="min-w-0"><span class="font-semibold block">{{ item.title }}</span><span class="hint">{{ item.count === 1 ? 'o plată' : plural(item.count, 'plată', 'plăți') }}</span></span><span class="num font-bold whitespace-nowrap">{{ money(item.amount, data.currency) }}</span></li></ol>
        <p v-if="biggest" class="notice mt-5">Cea mai scumpă zi a fost {{ weekday(biggest.key) }}, cu {{ money(biggest.expense, data.currency) }}. {{ free ? `${plural(free, 'zi a trecut', 'zile au trecut')} fără nicio cheltuială.` : '' }}</p></section>
    </div>
    <section v-if="data.expense" class="mt-14" aria-labelledby="report-days"><h2 id="report-days" class="mb-6">Zi cu zi</h2><Columns :points="days" :series="series.slice(0, 1)" :currency="data.currency" :every="5" label="Cheltuieli pe zile" /></section>
    <section class="mt-14" aria-labelledby="report-trend"><h2 id="report-trend" class="mb-5">Ultimele 12 luni</h2><Columns :points="trend" :series="series" :currency="data.currency" :current="month" :every="2" label="Cheltuieli și venituri pe luni" @pick="p => { if (p.key <= thisMonth()) month = p.key }" /></section>
  </template>
</template>
