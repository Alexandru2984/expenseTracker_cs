<script setup>
import { inject } from 'vue'
import { Moon, Sun } from 'lucide-vue-next'
import BrandMark from './BrandMark.vue'
import QuestionList from './QuestionList.vue'
import { tools } from '../lib/tools.js'

/** The frame of a public tool: the tool itself, its explanations and its questions. */
const props = defineProps({ path: { type: String, required: true }, questions: { type: Array, required: true } })
const { isDark, toggleTheme } = inject('theme')
const others = tools.filter(tool => tool.path !== props.path)
</script>

<template>
  <div class="min-h-screen">
    <header class="max-w-page mx-auto flex items-center justify-between gap-4 px-4 sm:px-8 h-16">
      <a href="/" class="flex items-center gap-2.5 font-bold min-h-11"><BrandMark /> Expense Tracker</a>
      <button type="button" class="btn-icon" :aria-label="isDark ? 'Comută pe tema luminoasă' : 'Comută pe tema întunecată'" @click="toggleTheme"><component :is="isDark ? Sun : Moon" :size="20" aria-hidden="true" /></button>
    </header>
    <main>
      <slot />
      <section id="intrebari" aria-labelledby="questions-title" class="bg-soft"><div class="max-w-page mx-auto px-4 sm:px-8 py-14 lg:py-20 grid lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)] gap-x-16 gap-y-6">
        <h2 id="questions-title" class="!text-2xl sm:!text-3xl">Întrebări</h2>
        <QuestionList :questions="questions" />
      </div></section>
    </main>
    <footer class="max-w-page mx-auto px-4 sm:px-8 py-8 flex flex-wrap items-center justify-between gap-x-8 gap-y-2 text-sm text-muted"><p class="mr-auto">Expense Tracker</p><a href="/" class="link">Vezi aplicația</a><a v-for="tool in others" :key="tool.path" :href="tool.path" class="link">{{ tool.name }}</a></footer>
  </div>
</template>
