<script setup>
import { computed, inject } from 'vue'
import { Repeat } from 'lucide-vue-next'
import { money, today, weekday, addDays } from '../lib/format.js'

const props = defineProps({ entries: { type: Array, required: true } })
const { openEntry } = inject('workspace')
const days = computed(() => {
  const groups = new Map()
  for (const entry of props.entries) { if (!groups.has(entry.occurredOn)) groups.set(entry.occurredOn, []); groups.get(entry.occurredOn).push(entry) }
  return [...groups]
})
const heading = day => day === today() ? 'Azi' : day === addDays(today(), -1) ? 'Ieri' : weekday(day)
</script>

<template>
  <div class="space-y-6">
    <section v-for="[day, items] in days" :key="day" :aria-label="heading(day)">
      <h3 class="text-sm text-muted font-semibold first-letter:uppercase pb-1.5">{{ heading(day) }}</h3>
      <ul class="rows">
        <li v-for="entry in items" :key="entry.id">
          <button type="button" class="flex w-full items-center justify-between gap-4 py-3 min-h-14 text-left hover:bg-soft" @click="openEntry(entry)">
            <span class="min-w-0"><span class="block font-semibold">{{ entry.title }}</span><span class="hint flex items-center gap-1.5"><Repeat v-if="entry.subscriptionId" :size="13" aria-label="Plată de abonament" />{{ entry.category || (entry.kind === 'Income' ? 'Venit' : 'Altele') }}<template v-if="entry.note"> · {{ entry.note.slice(0, 60) }}</template></span></span>
            <span class="num font-bold whitespace-nowrap" :class="entry.kind === 'Income' && 'text-good'">{{ entry.kind === 'Income' ? '+' : '' }}{{ money(entry.amount, entry.currency) }}</span>
          </button>
        </li>
      </ul>
    </section>
  </div>
</template>
