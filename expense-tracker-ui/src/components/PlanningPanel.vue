<script setup>
import { computed, ref } from 'vue'
import { dayLabel, money, plural, shortMonth } from '../lib/format.js'

const props = defineProps({ data: { type: Object, default: null }, reviewing: Boolean, active: Number })
defineEmits(['review', 'goal-plan'])
const selectedMonth = ref('')
const selectedSavings = ref([])
const months = computed(() => props.data?.forecast ?? [])
const current = computed(() => months.value.find(m => m.month === selectedMonth.value) ?? months.value[0])
const opportunities = computed(() => props.data?.savingsOpportunities ?? [])
const savings = computed(() => {
  const totals = new Map()
  for (const item of opportunities.value.filter(s => selectedSavings.value.includes(s.id)))
    totals.set(item.currency, (totals.get(item.currency) ?? 0) + item.monthlyTotal)
  return [...totals].map(([currency, amount]) => ({ currency, amount }))
})
// The busiest month sets the scale, per currency: amounts in different currencies share no axis.
const main = computed(() => { const totals = new Map(); for (const m of months.value) for (const c of m.byCurrency ?? []) totals.set(c.currency, (totals.get(c.currency) ?? 0) + 1); return [...totals].sort((a, b) => b[1] - a[1])[0]?.[0] })
const of = month => month.byCurrency?.find(c => c.currency === main.value)?.amount ?? 0
const highest = computed(() => Math.max(...months.value.map(of), 0) || 1)
</script>

<template>
  <section v-if="data?.forecast" aria-labelledby="planning-title">
    <h2 id="planning-title">Planifică din timp</h2>
    <p class="text-muted mt-1">Ce urmează să plătești pentru {{ plural(active, 'abonament activ', 'abonamente active') }}.</p>
    <div class="grid lg:grid-cols-2 gap-x-16 gap-y-10 mt-6">
      <div class="min-w-0">
        <h3>Prognoză pe 6 luni</h3>
        <div v-if="months.length" class="grid grid-cols-6 gap-1.5 mt-4 h-52" role="group" aria-label="Alege luna prognozei">
          <button v-for="month in months" :key="month.month" type="button" :aria-pressed="current?.month === month.month" class="flex flex-col justify-end items-center gap-1.5 rounded-lg p-1 min-w-0" :class="current?.month === month.month ? 'bg-soft' : 'hover:bg-soft'" @click="selectedMonth = month.month">
            <span class="w-full max-w-6 rounded-t bg-series" :style="{ height: `${of(month) / highest * 65}%`, minHeight: of(month) ? '2px' : 0 }" aria-hidden="true" />
            <span class="text-sm" :class="current?.month === month.month ? 'font-bold' : 'font-semibold text-muted'">{{ shortMonth(month.month) }}</span>
            <span class="hint whitespace-nowrap">{{ month.paymentCount }}<span class="sr-only"> plăți</span></span>
          </button>
        </div>
        <div class="mt-4 min-h-14" aria-live="polite" aria-atomic="true">
          <p v-if="current?.byCurrency?.length" class="num text-2xl font-extrabold">{{ current.byCurrency.map(t => money(t.amount, t.currency)).join(' + ') }}</p>
          <p v-else class="text-muted">Nicio plată estimată în această lună.</p>
        </div>
        <p class="hint mt-1">Estimare de azi înainte. Abonamentele anuale apar întregi în luna în care se plătesc.</p>
      </div>
      <div class="min-w-0">
        <h3>Următoarele 30 de zile</h3>
        <ul v-if="data.upcoming?.length" tabindex="0" aria-label="Plăți estimate în următoarele 30 de zile" class="rows mt-3 max-h-72 overflow-y-auto [&>li:last-child]:border-b-0">
          <li v-for="payment in data.upcoming" :key="`${payment.id}-${payment.date}`" class="flex gap-3 items-center justify-between py-2.5 text-sm"><span class="min-w-0"><span class="block font-semibold">{{ payment.name }}</span><span class="hint">{{ dayLabel(payment.date) }}, {{ payment.category || 'Altele' }}</span></span><span class="num font-bold whitespace-nowrap">{{ money(payment.cost, payment.currency) }}</span></li>
        </ul>
        <p v-else class="text-muted mt-3">Nu ai plăți estimate în următoarele 30 de zile.</p>
        <details v-if="data.overdueCount" class="notice-warn mt-4"><summary class="cursor-pointer">{{ plural(data.overdueCount, 'scadență trecută', 'scadențe trecute') }}</summary><ul class="mt-2 space-y-1 font-normal"><li v-for="payment in data.overdue" :key="payment.id">{{ payment.name }}, {{ dayLabel(payment.date) }}</li></ul><p class="mt-2 font-normal">Marchează-le ca plătite sau treci la data următoare, din pagina Abonamente.</p></details>
      </div>
    </div>

    <div v-if="data.trials?.length" class="mt-12" aria-labelledby="trials-title" role="group">
      <h3 id="trials-title">Perioade de probă de verificat</h3>
      <p class="hint mt-1">Anulează la furnizor înainte de scadență ce nu vrei să păstrezi. {{ data.trialCount > 12 ? `Primele 12 din ${data.trialCount}.` : '' }}</p>
      <ul class="rows mt-3">
        <li v-for="trial in data.trials" :key="trial.id" class="flex flex-wrap items-center justify-between gap-x-4 gap-y-1 py-3 text-sm">
          <span class="min-w-0"><span class="block font-semibold">{{ trial.name }}</span><span class="text-warn font-semibold">{{ trial.daysRemaining < 0 ? 'Probă încheiată' : trial.daysRemaining === 0 ? 'Se încheie azi' : trial.daysRemaining === 1 ? 'Se încheie mâine' : `Se încheie în ${plural(trial.daysRemaining, 'zi', 'zile')}` }}, {{ dayLabel(trial.endsOn) }}</span><span class="block hint">Apoi {{ money(trial.cost, trial.currency) }} pe {{ trial.billingPeriod === 'Yearly' ? 'an' : 'lună' }}</span></span>
          <button type="button" class="btn-line" :disabled="reviewing" :aria-label="`Revizuiește proba ${trial.name}`" @click="$emit('review', trial.id)">Revizuiește</button>
        </li>
      </ul>
    </div>

    <div v-if="opportunities.length" class="mt-12" aria-labelledby="savings-title" role="group">
      <h3 id="savings-title">Cât economisești dacă renunți</h3>
      <p class="hint mt-1">Bifează abonamentele la care ai putea renunța. Nu se modifică nimic în cont.</p>
      <div class="grid sm:grid-cols-2 lg:grid-cols-3 gap-x-8 mt-3">
        <label v-for="item in opportunities" :key="item.id" class="check border-b border-line !py-3 cursor-pointer min-w-0"><input v-model="selectedSavings" :value="item.id" type="checkbox" /><span class="min-w-0"><span class="block font-semibold">{{ item.name }}</span><span class="hint num">{{ money(item.monthlyTotal, item.currency) }} / lună</span></span></label>
      </div>
      <div class="mt-4" aria-live="polite" aria-atomic="true">
        <div v-for="total in savings" :key="total.currency" class="flex flex-wrap items-center gap-x-5"><p class="font-bold num">{{ money(total.amount, total.currency) }} / lună · aproximativ {{ money(total.amount * 12, total.currency) }} / an</p><button type="button" class="link" :aria-label="`Transformă în obiectiv economiile în ${total.currency}`" @click="$emit('goal-plan', { currency: total.currency, monthlyContribution: Number(total.amount.toFixed(2)) })">Transformă în obiectiv</button></div>
      </div>
    </div>
  </section>
</template>
