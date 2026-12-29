<script setup>
import BrandMark from '../components/BrandMark.vue'
</script>

<template>
  <div class="min-h-screen max-w-page mx-auto px-4 sm:px-8">
    <header class="flex items-center h-16"><a href="/" class="flex items-center gap-2.5 font-bold min-h-11"><BrandMark /> Expense Tracker</a></header>
    <main class="py-16 lg:py-28 max-w-[34rem]">
      <h1 class="!text-[clamp(2.1rem,5.6vw,3.5rem)] !leading-[1.05]">Se deschide demo-ul</h1>
      <p class="mt-4 text-lg">Un an de cheltuieli inventate, pe care îl poți schimba cum vrei. Nimic nu se salvează.</p>
      <noscript><p class="notice-warn mt-6">Demo-ul are nevoie de JavaScript. Activează-l în browser și reîncarcă pagina.</p></noscript>
    </main>
  </div>
</template>
