<script setup>
import CostCalculator from '../components/CostCalculator.vue'
import PublicPage from '../components/PublicPage.vue'
import { calculatorQuestions } from '../lib/questions.js'

const start = () => { location.href = '/#cont-nou' }
const checks = [
  ['Perioade de probă uitate', 'Se transformă singure în abonament plătit. Notează ziua în care se încheie, nu ziua în care ai început.'],
  ['Servicii care fac același lucru', 'Două platforme de filme sau două spații de stocare. Păstreaz-o pe cea pe care ai deschis-o luna aceasta.'],
  ['Scumpiri trecute neobservate', 'Un preț crescut cu 10 lei pe lună înseamnă 120 de lei pe an. Compară suma de pe extras cu cea pe care o știai.'],
  ['Plata anuală', 'Este adesea mai mică decât 12 plăți lunare, dar merită numai pentru ce folosești tot anul.']
]
</script>

<template>
  <PublicPage path="/calculator-abonamente" :questions="calculatorQuestions">
    <div class="max-w-page mx-auto px-4 sm:px-8 pt-8 lg:pt-14 pb-14 lg:pb-20"><CostCalculator page @start="start" /></div>
    <section aria-labelledby="method-title" class="border-y border-line"><div class="max-w-page mx-auto px-4 sm:px-8 py-14 lg:py-20 grid lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)] gap-x-16 gap-y-4">
      <h2 id="method-title" class="!text-2xl sm:!text-3xl">Cum se calculează</h2>
      <div class="max-w-[42rem] space-y-3 text-lg"><p>Înmulțim costul lunar cu 12. Un abonament de 40 de lei pe lună înseamnă 480 de lei pe an și 2.400 de lei în cinci ani.</p><p>Rezultatul presupune că prețul rămâne același și că abonamentul merge tot anul.</p></div>
    </div></section>
    <section aria-labelledby="checks-title" class="max-w-page mx-auto px-4 sm:px-8 py-14 lg:py-20">
      <h2 id="checks-title" class="!text-2xl sm:!text-3xl">Ce merită verificat</h2>
      <ul class="grid sm:grid-cols-2 gap-x-14 gap-y-9 mt-8"><li v-for="[title, text] in checks" :key="title" class="border-t-2 border-ink pt-3"><h3 class="text-lg">{{ title }}</h3><p class="mt-1.5 text-muted">{{ text }}</p></li></ul>
    </section>
  </PublicPage>
</template>
