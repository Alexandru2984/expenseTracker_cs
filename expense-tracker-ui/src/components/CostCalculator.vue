<script setup>
import { computed, ref } from 'vue'
import { Plus, X } from 'lucide-vue-next'
import { parseAmount } from '../lib/amount.js'
import { number, plural } from '../lib/format.js'
import { services } from '../lib/services.js'

defineProps({ page: Boolean }) // On its own page the title is the title of the page.
const emit = defineEmits(['start'])
const rows = ref([{ name: 'Netflix', amount: '40' }, { name: 'Spotify', amount: '30' }, { name: 'Digi', amount: '45' }])
const value = row => { const amount = parseAmount(row.amount); return amount > 0 && amount <= 1_000_000 ? Math.round(amount * 100) / 100 : 0 }
const monthly = computed(() => rows.value.reduce((sum, row) => sum + value(row), 0))
const rest = computed(() => services.filter(s => !rows.value.some(r => r.name === s.name)).slice(0, 7))
function add(name) { rows.value.push({ name, amount: '' }) }
function start() {
  const chosen = rows.value.filter(r => value(r) && r.name.trim()).map(r => ({ name: r.name.trim(), amount: value(r), category: services.find(s => s.name === r.name)?.category ?? '' }))
  try { localStorage.setItem('calculator', JSON.stringify(chosen.slice(0, 12))) } catch { /* They can still be typed later. */ }
  emit('start')
}
</script>

<template>
  <section id="calculator" aria-labelledby="calculator-title">
    <h1 v-if="page" id="calculator-title" class="!text-[clamp(2.1rem,5.6vw,3.5rem)] !leading-[1.05] max-w-[46rem]">Calculator de abonamente: cât plătești într-un an?</h1>
    <h2 v-else id="calculator-title" class="!text-2xl sm:!text-3xl">Cât te costă abonamentele într-un an?</h2>
    <p class="mt-2 text-muted" :class="page && 'mt-4 text-lg'">Sumele de mai jos sunt exemple. Scrie ce plătești tu pe lună.</p>
    <div class="grid md:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)] gap-x-14 gap-y-8 mt-6">
      <div>
        <ul class="rows">
          <li v-for="(row, index) in rows" :key="index" class="flex items-center gap-2 py-1.5">
            <input v-model="row.name" maxlength="100" :aria-label="`Numele abonamentului ${index + 1}`" class="field !border-transparent !px-1 font-semibold flex-1" />
            <input v-model="row.amount" inputmode="decimal" maxlength="12" placeholder="0" :aria-label="`Cost lunar în lei pentru ${row.name || 'abonament'}`" class="field num !w-24 text-right font-bold" />
            <span class="text-sm text-muted">lei</span>
            <button type="button" class="btn-icon" :aria-label="`Scoate ${row.name || 'abonamentul'}`" @click="rows.splice(index, 1)"><X :size="17" aria-hidden="true" /></button>
          </li>
        </ul>
        <div v-if="rows.length < 12" class="flex flex-wrap gap-2 mt-4" role="group" aria-label="Adaugă un abonament">
          <button v-for="s in rest" :key="s.name" type="button" class="inline-flex items-center gap-1 min-h-10 px-3 rounded-full border border-line text-sm font-semibold hover:bg-soft" @click="add(s.name)"><Plus :size="14" aria-hidden="true" /> {{ s.name }}</button>
          <button type="button" class="inline-flex items-center gap-1 min-h-10 px-3 rounded-full border border-line text-sm font-semibold hover:bg-soft" @click="add('')"><Plus :size="14" aria-hidden="true" /> Altul</button>
        </div>
      </div>
      <div aria-live="polite" aria-atomic="true">
        <p class="text-muted font-semibold">Pe an</p>
        <p class="num font-extrabold leading-none mt-2 text-[clamp(2.75rem,9vw,4.75rem)]"><span class="mark">{{ number(monthly * 12) }}</span> <span class="text-2xl font-bold tracking-normal">lei</span></p>
        <p class="mt-4">{{ plural(rows.filter(value).length, 'abonament', 'abonamente') }}, {{ number(monthly) }} lei pe lună. În cinci ani, la același preț: {{ number(monthly * 60) }} lei.</p>
        <button type="button" class="btn mt-6" :disabled="!monthly" @click="start">Ține evidența lor</button>
        <p class="hint mt-2">Creezi un cont, iar lista de aici te așteaptă înăuntru.</p>
      </div>
    </div>
  </section>
</template>
