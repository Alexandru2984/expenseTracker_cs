<script setup>
import { computed, ref, shallowRef } from 'vue'
import PublicPage from '../components/PublicPage.vue'
import { parseAmount } from '../lib/amount.js'
import { number } from '../lib/format.js'
import { budgetQuestions } from '../lib/questions.js'
import { splitIncome } from '../lib/split.js'

const rules = [
  { shares: [50, 30, 20], text: 'Varianta clasică.' },
  { shares: [60, 30, 10], text: 'Pentru chirii mari: nevoile primesc mai mult, economiile mai puțin.' },
  { shares: [70, 20, 10], text: 'Pentru lunile în care nevoile iau aproape tot.' }
]
const rule = shallowRef(rules[0]), income = ref('5.000'), needsNow = ref(''), wantsNow = ref('')
const value = text => { const amount = parseAmount(text); return amount > 0 && amount <= 10_000_000 ? Math.round(amount * 100) / 100 : 0 }
const total = computed(() => value(income.value))
const targets = computed(() => splitIncome(total.value, rule.value.shares))
const compared = computed(() => total.value > 0 && value(needsNow.value) > 0 && value(wantsNow.value) > 0)
const left = computed(() => Math.round((total.value - value(needsNow.value) - value(wantsNow.value)) * 100) / 100)
const rows = computed(() => ['Nevoi', 'Dorințe', 'Economii'].map((name, i) => {
  const target = targets.value[i], now = compared.value ? [value(needsNow.value), value(wantsNow.value), Math.max(left.value, 0)][i] : null
  const delta = now === null ? 0 : Math.round((now - target) * 100) / 100
  return { name, share: rule.value.shares[i], target, now, bad: i === 2 ? delta < 0 : delta > 0, note: now === null ? '' : delta === 0 ? 'exact cât e în plan' : `cu ${number(Math.abs(delta))} lei ${delta > 0 ? 'peste' : 'sub'} plan` }
}))
const width = amount => `${Math.min(100, total.value ? amount / total.value * 100 : 0)}%`

const parts = [
  ['Nevoi', 'Ce trebuie plătit și într-o lună proastă: chirie sau rată, utilități, mâncare gătită acasă, transport până la serviciu, asigurări, rata minimă la credite.'],
  ['Dorințe', 'Ce ai putea amâna: restaurante, abonamente de filme, haine peste strictul necesar, vacanțe, telefonul nou.'],
  ['Economii', 'Fondul de urgență, plăți în plus la credite, investiții, avansul pentru o casă.']
]
const steps = [
  ['Notează o lună întreagă', 'Restaurantele și cumpărăturile mici se adună pe nesimțite. O lună notată arată de unde pornești.'],
  ['Începe cu nevoile', 'Un contract de telefon renegociat sau o asigurare mai ieftină se simte în fiecare lună, fără efort zilnic.'],
  ['Pune economiile primele', 'Mută suma în ziua de salariu, nu la sfârșitul lunii. Ce rămâne este al tău de cheltuit.'],
  ['Schimbă împărțirea treptat', 'Dacă nevoile iau 65%, țintește 60% luna viitoare. Un plan pe care îl ții bate unul perfect.']
]
</script>

<template>
  <PublicPage path="/buget-50-30-20" :questions="budgetQuestions">
    <div class="max-w-page mx-auto px-4 sm:px-8 pt-8 lg:pt-14 pb-14 lg:pb-20">
      <h1 class="!text-[clamp(2.1rem,5.6vw,3.5rem)] !leading-[1.05] max-w-[46rem]">Buget 50/30/20: cum îți împarți salariul?</h1>
      <p class="mt-4 text-lg text-muted max-w-[42rem]">Jumătate pentru nevoi, 30% pentru dorințe, 20% pentru economii. Scrie cât primești în mână într-o lună.</p>
      <div class="grid md:grid-cols-[minmax(0,1fr)_minmax(0,1.2fr)] gap-x-14 gap-y-10 mt-8">
        <form class="space-y-6" @submit.prevent>
          <label class="label">Venit net pe lună, în lei<input v-model="income" inputmode="decimal" maxlength="14" autocomplete="off" class="field num !text-xl font-bold" /></label>
          <div>
            <p id="rule-title" class="label mb-1.5">Împărțire</p>
            <div class="seg" role="group" aria-labelledby="rule-title"><button v-for="option in rules" :key="option.shares.join()" type="button" class="num" :aria-pressed="rule === option" @click="rule = option">{{ option.shares.join('/') }}</button></div>
            <p class="hint mt-2">{{ rule.text }}</p>
          </div>
          <fieldset>
            <legend class="font-bold">Compară cu luna ta</legend>
            <p class="hint mt-1">Opțional. O estimare e destul ca să vezi unde se duc banii.</p>
            <div class="grid grid-cols-2 gap-4 mt-3">
              <label class="label">Nevoi acum<input v-model="needsNow" inputmode="decimal" maxlength="14" autocomplete="off" placeholder="0" class="field num" /></label>
              <label class="label">Dorințe acum<input v-model="wantsNow" inputmode="decimal" maxlength="14" autocomplete="off" placeholder="0" class="field num" /></label>
            </div>
          </fieldset>
        </form>
        <div aria-live="polite">
          <p class="text-muted font-semibold">De pus deoparte pe lună</p>
          <p class="num font-extrabold leading-none mt-2 text-[clamp(2.75rem,9vw,4.75rem)]"><span class="mark">{{ number(targets[2]) }}</span> <span class="text-2xl font-bold tracking-normal">lei</span></p>
          <p class="mt-4">Într-un an se strâng {{ number(targets[2] * 12) }} lei, fără dobândă.</p>
          <ul class="mt-8 space-y-5" :aria-label="`Împărțirea ${rule.shares.join('/')}`">
            <li v-for="row in rows" :key="row.name">
              <p class="flex items-baseline justify-between gap-3"><span class="font-semibold">{{ row.name }} <span class="hint num">{{ row.share }}%</span></span><span class="num font-bold whitespace-nowrap">{{ number(row.target) }} lei</span></p>
              <span class="block h-3 mt-1.5 relative bg-soft rounded-r" aria-hidden="true"><span class="absolute inset-y-0 left-0 rounded-r" :class="row.bad ? 'bg-bad' : 'bg-series'" :style="{ width: width(row.now ?? row.target) }" /><span v-if="row.now !== null" class="absolute -inset-y-0.5 w-0.5 bg-ink" :style="{ left: `min(${width(row.target)}, calc(100% - 2px))` }" /></span>
              <p v-if="row.now !== null" class="mt-1 text-sm num" :class="row.bad ? 'text-bad font-semibold' : 'text-muted'">Acum {{ number(row.now) }} lei, {{ row.note }}.</p>
            </li>
          </ul>
          <p v-if="compared" class="hint mt-4">Bara arată luna ta, iar linia verticală planul.</p>
          <p v-if="compared && left < 0" class="notice-bad mt-4">Cheltuiești cu {{ number(-left) }} lei mai mult decât câștigi. Începe de la nevoile care se pot renegocia.</p>
        </div>
      </div>
    </div>
    <section aria-labelledby="parts-title" class="border-y border-line"><div class="max-w-page mx-auto px-4 sm:px-8 py-14 lg:py-20">
      <h2 id="parts-title" class="!text-2xl sm:!text-3xl">Ce intră în fiecare parte</h2>
      <dl class="grid md:grid-cols-3 gap-x-14 gap-y-8 mt-8"><div v-for="[title, text] in parts" :key="title" class="border-t-2 border-ink pt-3"><dt class="text-lg font-bold">{{ title }}</dt><dd class="mt-1.5 text-muted">{{ text }}</dd></div></dl>
      <p class="mt-8 max-w-[42rem]">Regula a devenit cunoscută din cartea „All Your Worth”, scrisă în 2005 de Elizabeth Warren și Amelia Warren Tyagi. Este un punct de pornire, nu o obligație.</p>
    </div></section>
    <section aria-labelledby="steps-title" class="max-w-page mx-auto px-4 sm:px-8 py-14 lg:py-20">
      <h2 id="steps-title" class="!text-2xl sm:!text-3xl">Cum ajungi acolo</h2>
      <ol class="grid sm:grid-cols-2 gap-x-14 gap-y-9 mt-8"><li v-for="[title, text] in steps" :key="title" class="border-t-2 border-ink pt-3"><h3 class="text-lg">{{ title }}</h3><p class="mt-1.5 text-muted">{{ text }}</p></li></ol>
      <div class="mt-12 rounded-xl bg-pen-soft p-5 sm:p-6 flex flex-wrap items-center justify-between gap-x-8 gap-y-4"><p class="max-w-[34rem]">În aplicație pui o limită pe lună și vezi în fiecare zi cât mai poți cheltui.</p><p class="flex flex-wrap gap-3"><a href="/#cont-nou" class="btn">Creează cont gratuit</a><a href="/demo" class="btn-line">Vezi demo-ul</a></p></div>
    </section>
  </PublicPage>
</template>
