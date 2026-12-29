<script setup>
import { computed, inject, onMounted, ref, watch } from 'vue'
import { Check } from 'lucide-vue-next'
import { budgetsApi, reportsApi, subscriptionsApi, transactionsApi } from '../api.js'
import { addDays, dayLabel, daysBetween, daysInMonth, money, monthName, number, percent, plural, thisMonth, today, weekday } from '../lib/format.js'
import { go } from '../lib/route.js'
import { canceled, problem } from '../lib/problem.js'
import { useAlive, useResource } from '../lib/resource.js'
import { toast } from '../lib/toast.js'
import Columns from '../charts/Columns.vue'
import EntryRows from '../components/EntryRows.vue'
import QuickAdd from '../components/QuickAdd.vue'

const { demo, username, summary, insights, revision, openEntry, openSubscription, openPayment, changed } = inject('workspace')
const alive = useAlive(), month = thisMonth()
const report = useResource(signal => reportsApi.month(month, signal), 'Rezumatul lunii nu a putut fi încărcat.')
const recent = useResource(signal => transactionsApi.list({ take: 30 }, signal), 'Tranzacțiile nu au putut fi încărcate.')
const budgets = useResource(() => budgetsApi.list(), 'Bugetele nu au putut fi încărcate.')
function load() { report.refresh(); recent.refresh(); budgets.refresh() }
onMounted(load); watch(revision, load)

const entries = computed(() => recent.data.value?.items ?? [])
const totals = computed(() => report.data.value?.currencies ?? [])
const main = computed(() => totals.value[0] ?? { currency: 'RON', expense: 0, income: 0, previousExpense: 0, byDay: [] })
const others = computed(() => totals.value.slice(1).filter(c => c.expense))
const comparison = computed(() => {
  const { expense, previousExpense } = main.value, before = monthName(addDays(`${month}-01`, -1))
  if (!previousExpense) return ''
  const delta = (expense - previousExpense) / previousExpense * 100
  return Math.abs(delta) < 1 ? `La fel ca în aceleași zile din ${before}.` : `Cu ${percent(delta)} mai ${delta > 0 ? 'mult' : 'puțin'} decât în aceleași zile din ${before}.`
})
const allowance = computed(() => {
  const budget = (Array.isArray(budgets.data.value) ? budgets.data.value : []).find(b => !b.category && b.currency === main.value.currency && b.spentThisMonth !== undefined)
  if (!budget) return null
  const left = budget.monthlyLimit - budget.spentThisMonth - budget.dueThisMonth, days = daysInMonth(month) - Number(today().slice(8)) + 1
  return { budget, left, days, perDay: left / days }
})
const days = computed(() => {
  const spent = new Map(main.value.byDay.map(d => [d.date, d.expense]))
  return Array.from({ length: Number(today().slice(8)) }, (_, i) => { const key = `${month}-${String(i + 1).padStart(2, '0')}`; return { key, title: weekday(key), short: String(i + 1), expense: spent.get(key) ?? 0 } })
})
const freeDays = computed(() => days.value.filter(d => !d.expense).length)

const upcoming = computed(() => {
  const seen = new Set()
  return [...(insights.value?.overdue ?? []).map(p => ({ ...p, overdue: true })), ...(insights.value?.upcoming ?? [])]
    .map(p => { const next = !seen.has(p.id); seen.add(p.id); return { ...p, next } }).slice(0, 6)
})
function when(payment) {
  const away = daysBetween(today(), payment.date)
  return away < 0 ? `de ${plural(-away, 'zi', 'zile')}` : away === 0 ? 'azi' : away === 1 ? 'mâine' : dayLabel(payment.date)
}

// A new account gets three concrete steps instead of empty charts.
const steps = computed(() => [
  { done: entries.value.length > 0, label: 'Notează prima cheltuială', text: 'Merge și cu data de ieri.', action: 'Adaugă', run: () => openEntry() },
  { done: (summary.value?.totalSubscriptions ?? 0) > 0, label: 'Trece un abonament', text: 'Îți arătăm cât costă pe an și când se plătește.', action: 'Adaugă', run: () => openSubscription() },
  { done: Array.isArray(budgets.data.value) && budgets.data.value.length > 0, label: 'Stabilește un buget lunar', text: 'Apoi vezi cât poți cheltui pe zi.', action: 'Alege suma', run: () => go('planificare') }
])
const loaded = computed(() => summary.value && recent.data.value?.items && Array.isArray(budgets.data.value))
const showSteps = computed(() => loaded.value && steps.value.some(s => !s.done) && entries.value.length < 5)

const readPicked = () => { try { const list = JSON.parse(localStorage.getItem('calculator') ?? '[]'); return Array.isArray(list) ? list.filter(s => typeof s?.name === 'string' && s.amount > 0).slice(0, 12) : [] } catch { return [] } }
// The list made in the calculator waits for a real account.
const picked = ref(demo ? [] : readPicked()), adding = ref(false)
function forgetPicked() { picked.value = []; try { localStorage.removeItem('calculator') } catch { /* Nothing to forget. */ } }
async function addPicked() {
  if (adding.value) return
  adding.value = true
  try {
    while (picked.value.length) {
      const [first, ...left] = picked.value
      await subscriptionsApi.create({ name: first.name.slice(0, 100), cost: Number(first.amount), currency: 'RON', billingPeriod: 'Monthly', nextBillingDate: addDays(today(), 7), category: String(first.category ?? '').slice(0, 100), isActive: true })
      // Saved at once, so leaving the page halfway never adds the same one twice.
      picked.value = left; try { localStorage.setItem('calculator', JSON.stringify(left)) } catch { /* Continues from memory. */ }
      if (!alive()) return
    }
    forgetPicked(); changed(); toast('Abonamentele au fost adăugate. Verifică data fiecăreia.', 'success'); go('abonamente')
  } catch (e) { if (alive() && !canceled(e)) { changed(); toast(problem(e, 'Nu am putut adăuga toate abonamentele. Reîncearcă.')) } }
  finally { adding.value = false }
}
</script>

<template>
  <h1>Bună, {{ username }}.</h1>
  <div v-if="report.error.value" role="alert" class="notice-bad mt-6 flex flex-wrap items-center justify-between gap-3">{{ report.error.value }} <button type="button" class="underline underline-offset-4 min-h-11" @click="load">Reîncearcă</button></div>

  <div class="grid lg:grid-cols-[minmax(0,7fr)_minmax(0,5fr)] gap-x-16 gap-y-12 mt-8 lg:mt-10">
    <section aria-labelledby="month-title">
      <h2 id="month-title" class="!text-base !font-semibold text-muted">Cheltuit în {{ monthName(month) }}</h2>
      <p class="num font-extrabold leading-none mt-3 text-[clamp(2.75rem,11vw,5.25rem)]"><span class="mark">{{ number(main.expense) }}</span> <span class="text-xl sm:text-2xl font-bold tracking-normal">{{ main.currency }}</span></p>
      <p v-if="comparison" class="mt-4">{{ comparison }}</p>
      <p v-if="others.length" class="mt-2 text-muted">Separat, în alte valute: {{ others.map(c => money(c.expense, c.currency)).join(', ') }}.</p>
      <dl class="grid grid-cols-2 gap-x-6 mt-6 border-y border-line py-4">
        <div><dt class="hint">Venituri luna aceasta</dt><dd class="num font-bold text-lg mt-0.5">{{ money(main.income, main.currency) }}</dd></div>
        <div v-if="allowance"><dt class="hint">{{ allowance.left > 0 ? 'Poți cheltui pe zi' : 'Peste buget cu' }}</dt><dd class="num font-bold text-lg mt-0.5" :class="allowance.left <= 0 && 'text-bad'">{{ money(allowance.left > 0 ? allowance.perDay : -allowance.left, main.currency) }}</dd></div>
        <div v-else><dt class="hint">Buget lunar</dt><dd><a href="#/planificare" class="link !min-h-8">Stabilește o limită</a></dd></div>
      </dl>
      <p v-if="allowance" class="hint mt-2">Bugetul de {{ money(allowance.budget.monthlyLimit, main.currency) }}, fără {{ money(allowance.budget.dueThisMonth, main.currency) }} care mai sunt de plătit pe abonamente. Au mai rămas {{ plural(allowance.days, 'zi', 'zile') }}.</p>
      <QuickAdd class="mt-8" :history="entries" />
    </section>

    <section aria-labelledby="upcoming-title">
      <div class="flex items-center justify-between gap-3"><h2 id="upcoming-title">Urmează</h2><a href="#/calendar" class="link">Vezi calendarul</a></div>
      <ul v-if="upcoming.length" class="rows mt-2">
        <li v-for="payment in upcoming" :key="`${payment.id}-${payment.date}`" class="flex items-center justify-between gap-3 py-3">
          <span class="min-w-0"><span class="block font-semibold">{{ payment.name }}</span><span class="hint" :class="payment.overdue && '!text-bad font-semibold'">{{ payment.overdue ? 'Scadență trecută ' : '' }}{{ when(payment) }} · <span class="num">{{ money(payment.cost, payment.currency) }}</span></span></span>
          <button v-if="payment.next" type="button" class="btn-line shrink-0" :aria-label="`Plătit ${payment.name}`" @click="openPayment(payment)"><Check :size="16" aria-hidden="true" /> Plătit</button>
        </li>
      </ul>
      <p v-else class="notice mt-3">Nicio plată în următoarele 30 de zile. <button type="button" class="link !min-h-0" @click="openSubscription()">Adaugă un abonament</button></p>
    </section>
  </div>

  <section v-if="picked.length" class="mt-12 rounded-xl bg-pen-soft p-5 sm:p-6" aria-labelledby="picked-title">
    <h2 id="picked-title">Ai ales {{ plural(picked.length, 'abonament', 'abonamente') }} în calculator</h2>
    <p class="mt-2 text-sm">{{ picked.map(s => `${s.name} (${money(s.amount, 'RON')})`).join(', ') }}</p>
    <div class="flex flex-wrap gap-3 mt-4"><button type="button" class="btn" :disabled="adding" @click="addPicked">{{ adding ? 'Se adaugă…' : 'Adaugă-le în cont' }}</button><button type="button" class="btn-line" :disabled="adding" @click="forgetPicked">Nu acum</button></div>
  </section>

  <section v-if="showSteps" class="mt-12" aria-labelledby="steps-title">
    <h2 id="steps-title">Primii pași</h2>
    <ol class="rows mt-3">
      <li v-for="step in steps" :key="step.label" class="flex items-center gap-4 py-3">
        <span class="w-7 h-7 rounded-full border-2 flex items-center justify-center shrink-0" :class="step.done ? 'bg-good border-good text-bg' : 'border-line'"><Check v-if="step.done" :size="16" aria-label="Gata" /></span>
        <span class="min-w-0 flex-1"><span class="block font-semibold" :class="step.done && 'text-muted line-through'">{{ step.label }}</span><span v-if="!step.done" class="hint">{{ step.text }}</span></span>
        <button v-if="!step.done" type="button" class="btn-line" @click="step.run">{{ step.action }}</button>
      </li>
    </ol>
  </section>

  <section v-if="main.expense" class="mt-14" aria-labelledby="days-title">
    <h2 id="days-title">Zi cu zi</h2>
    <p class="mt-1 mb-6 text-muted">{{ freeDays ? `${plural(freeDays, 'zi', 'zile')} fără nicio cheltuială în ${monthName(month)}.` : `Ai cheltuit în fiecare zi din ${monthName(month)}.` }}</p>
    <Columns :points="days" :series="[{ key: 'expense', name: 'Cheltuit', color: 'var(--series)' }]" :currency="main.currency" :current="today()" :every="days.length > 12 ? 5 : 1" label="Cheltuieli pe zile, luna aceasta" />
  </section>

  <section v-if="entries.length" class="mt-14" aria-labelledby="recent-title">
    <div class="flex items-center justify-between gap-3 mb-3"><h2 id="recent-title">Ultimele tranzacții</h2><a href="#/cheltuieli" class="link">Vezi toate</a></div>
    <EntryRows :entries="entries.slice(0, 6)" />
  </section>
</template>
