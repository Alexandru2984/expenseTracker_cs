<script setup>
import { inject, onMounted, ref } from 'vue'
import { Moon, Sun } from 'lucide-vue-next'
import BrandMark from '../components/BrandMark.vue'
import CostCalculator from '../components/CostCalculator.vue'
import LoginView from '../components/LoginView.vue'
import QuestionList from '../components/QuestionList.vue'
import { questions } from '../lib/questions.js'
import { clearHash } from '../lib/route.js'
import { tools } from '../lib/tools.js'

const emit = defineEmits(['login'])
const { isDark, toggleTheme } = inject('theme')
const login = ref(null)
function start() { login.value.register(); document.getElementById('cont')?.scrollIntoView({ block: 'center' }) }
// The calculator page sends people here to open an account.
onMounted(() => {
  if (location.hash !== '#cont-nou') return
  clearHash() // Otherwise signing out later would open the form again.
  start()
})
const features = [
  ['Notezi în trei secunde', 'Scrii „cafea 12,50” sau „taxi 30 lei ieri”, iar suma, ziua și categoria se completează singure.'],
  ['Aduci extrasul băncii', 'Alegi fișierul CSV, confirmi coloanele și gata. Dacă importi de două ori, tranzacțiile nu se dublează.'],
  ['Nu mai uiți de abonamente', 'Vezi ce se plătește săptămâna asta, când expiră perioadele de probă și cât costă totul pe an.'],
  ['Știi cât poți cheltui azi', 'Din buget scădem ce ai cheltuit și ce mai ai de plătit. Rămâne o singură cifră: cât pe zi.'],
  ['Compari corect lunile', 'O lună în curs se compară cu aceleași zile din luna trecută, nu cu luna întreagă.'],
  ['Strângi pentru ceva anume', 'Pui o țintă și un termen și vezi cât trebuie să economisești lunar ca să ajungi acolo.']
]
</script>

<template>
  <div class="min-h-screen">
    <header class="max-w-page mx-auto flex items-center justify-between gap-4 px-4 sm:px-8 h-16">
      <p class="flex items-center gap-2.5 font-bold"><BrandMark /> Expense Tracker</p>
      <nav aria-label="Pagină" class="flex items-center gap-5"><a href="#calculator" class="link hidden sm:inline-flex">Calculator</a><a href="#intrebari" class="link hidden sm:inline-flex">Întrebări</a><button type="button" class="btn-icon" :aria-label="isDark ? 'Comută pe tema luminoasă' : 'Comută pe tema întunecată'" @click="toggleTheme"><component :is="isDark ? Sun : Moon" :size="20" aria-hidden="true" /></button></nav>
    </header>
    <main>
      <div class="max-w-page mx-auto px-4 sm:px-8 pt-8 lg:pt-16 pb-14 lg:pb-20 grid lg:grid-cols-[minmax(0,1fr)_26rem] gap-x-20 gap-y-10 items-start">
        <div>
          <h1 class="!text-[clamp(2.35rem,6.4vw,4.25rem)] !leading-[1.03]">Afli unde s-au dus banii și ce mai urmează de plătit</h1>
          <p class="mt-5 text-lg max-w-[34rem]">Cheltuieli, abonamente, bugete și economii, în lei sau în altă valută. Gratuit, în română, direct în browser.</p>
          <p class="mt-6"><a href="/demo" class="btn-line">Încearcă demo-ul, fără cont</a></p>
          <!-- A few lines of a statement, marked the way the app marks them. -->
          <div class="hidden sm:block mt-10 max-w-[34rem]" aria-hidden="true">
            <p class="hint mb-2">Exemplu de lună</p>
            <div class="border-y border-line divide-y divide-line num text-sm">
              <p class="flex justify-between py-2.5"><span>Piață</span><span class="font-bold">182,40 lei</span></p>
              <p class="flex justify-between py-2.5"><span class="relative">Netflix, mâine<svg viewBox="0 0 120 30" preserveAspectRatio="none" class="absolute -inset-x-3 -inset-y-1.5 text-pen w-[calc(100%+1.5rem)] h-[calc(100%+0.75rem)]"><path d="M112 8C90 1 28 0 9 9S16 27 58 28s60-7 56-17S70 1 40 4" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" /></svg></span><span class="font-bold">40,00 lei</span></p>
              <p class="flex justify-between py-2.5"><span>Benzină</span><span class="font-bold">250,00 lei</span></p>
              <p class="flex justify-between py-3.5 text-lg"><span class="font-bold">Poți cheltui pe zi</span><span class="font-extrabold mark">64,30 lei</span></p>
            </div>
          </div>
        </div>
        <div id="cont"><LoginView ref="login" @login="emit('login', $event)" /></div>
      </div>

      <div class="border-y border-line"><div class="max-w-page mx-auto px-4 sm:px-8 py-14 lg:py-20"><CostCalculator @start="start" /></div></div>

      <section aria-labelledby="features-title" class="max-w-page mx-auto px-4 sm:px-8 py-14 lg:py-20">
        <h2 id="features-title" class="!text-2xl sm:!text-3xl">Ce primești</h2>
        <ul class="grid sm:grid-cols-2 lg:grid-cols-3 gap-x-14 gap-y-9 mt-8"><li v-for="[title, text] in features" :key="title" class="border-t-2 border-ink pt-3"><h3 class="text-lg">{{ title }}</h3><p class="mt-1.5 text-muted">{{ text }}</p></li></ul>
      </section>

      <section id="intrebari" aria-labelledby="questions-title" class="bg-soft scroll-mt-4"><div class="max-w-page mx-auto px-4 sm:px-8 py-14 lg:py-20 grid lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)] gap-x-16 gap-y-6">
        <h2 id="questions-title" class="!text-2xl sm:!text-3xl">Întrebări</h2>
        <QuestionList :questions="questions" />
      </div></section>
    </main>
    <footer class="max-w-page mx-auto px-4 sm:px-8 py-8 flex flex-wrap items-center justify-between gap-x-8 gap-y-2 text-sm text-muted"><p class="mr-auto">Expense Tracker</p><a v-for="tool in tools" :key="tool.path" :href="tool.path" class="link">{{ tool.name }}</a><button type="button" class="link" @click="start">Creează un cont</button></footer>
  </div>
</template>
