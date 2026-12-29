<script setup>
import { computed, ref } from 'vue'
import { money } from '../lib/format.js'

/** Columns over time with one or two series on a single axis, a tooltip and a table with the same numbers. */
const props = defineProps({
  points: { type: Array, required: true }, series: { type: Array, required: true }, currency: { type: String, required: true },
  label: { type: String, required: true }, current: String, every: { type: Number, default: 1 }
})
const emit = defineEmits(['pick'])
const active = ref(null)
const highest = computed(() => Math.max(...props.points.flatMap(p => props.series.map(s => p[s.key] ?? 0)), 0))
/** Two to four round steps, so the columns use the height and the grid labels stay readable. */
const step = computed(() => {
  if (!highest.value) return 1
  const unit = 10 ** Math.floor(Math.log10(highest.value) - 1)
  return [2.5, 5, 10, 20, 25, 50].map(n => n * unit).find(n => n * 4 >= highest.value)
})
const steps = computed(() => Math.max(Math.ceil(highest.value / step.value - 1e-9), 1)), top = computed(() => step.value * steps.value)
const lines = computed(() => Array.from({ length: steps.value + 1 }, (_, i) => ({ value: step.value * i, top: `${(1 - i / steps.value) * 100}%` })))
const short = value => value >= 1000 ? `${(value / 1000).toLocaleString('ro-RO', { maximumFractionDigits: 1 })} mii` : value.toLocaleString('ro-RO', { maximumFractionDigits: 1 })
const shown = computed(() => props.points.find(p => p.key === active.value))
const place = computed(() => { const i = props.points.findIndex(p => p.key === active.value); return (i + 0.5) / props.points.length * 100 })
</script>

<template>
  <figure>
    <figcaption v-if="series.length > 1" class="flex flex-wrap gap-x-5 gap-y-1 mb-3 text-sm">
      <span v-for="s in series" :key="s.key" class="inline-flex items-center gap-2"><span class="w-3 h-3 rounded-sm" :style="{ background: s.color }" />{{ s.name }}</span>
    </figcaption>
    <div class="grid grid-cols-[auto_minmax(0,1fr)] gap-x-2" @mouseleave="active = null">
      <div class="relative h-44 w-12 hint num" aria-hidden="true">
        <span v-for="line in lines" :key="line.value" class="absolute right-0 -translate-y-1/2" :style="{ top: line.top }">{{ short(line.value) }}</span>
      </div>
      <div class="relative h-44" role="group" :aria-label="label">
        <span v-for="line in lines" :key="line.value" class="absolute inset-x-0 border-t border-line" :style="{ top: line.top }" />
        <div class="absolute inset-0 flex">
          <button v-for="p in points" :key="p.key" type="button" class="relative flex-1 min-w-0 flex items-end justify-center gap-0.5 px-px focus-visible:z-10" :class="active === p.key && 'bg-soft'"
            :aria-label="`${p.title}: ${series.map(s => `${s.name.toLowerCase()} ${money(p[s.key] ?? 0, currency)}`).join(', ')}`"
            @mouseenter="active = p.key" @focus="active = p.key" @blur="active = null" @click="active = p.key; emit('pick', p)">
            <span v-for="s in series" :key="s.key" class="block flex-1 max-w-6 rounded-t" :style="{ height: `${(p[s.key] ?? 0) / top * 100}%`, minHeight: p[s.key] ? '2px' : 0, background: s.color }" />
          </button>
        </div>
        <div v-if="shown" class="absolute z-20 bottom-full mb-1 pointer-events-none rounded-lg bg-ink text-bg px-3 py-2 text-xs whitespace-nowrap" :style="{ left: `${place}%`, transform: `translateX(-${place}%)` }" aria-hidden="true">
          <span class="block font-bold">{{ shown.title }}</span>
          <span v-for="s in series" :key="s.key" class="block num">{{ s.name }}: {{ money(shown[s.key] ?? 0, currency) }}</span>
        </div>
      </div>
      <span />
      <div class="flex mt-1.5 hint" aria-hidden="true">
        <span v-for="(p, i) in points" :key="p.key" class="flex-1 min-w-0 text-center whitespace-nowrap overflow-visible" :class="p.key === current && 'font-bold text-ink'"><template v-if="i % every === 0">{{ p.short }}</template></span>
      </div>
    </div>
    <details class="mt-2">
      <summary class="cursor-pointer hint inline-block py-2 underline underline-offset-4">Vezi cifrele în tabel</summary>
      <div class="overflow-x-auto"><table class="w-full text-sm mt-1">
        <caption class="sr-only">{{ label }}</caption>
        <thead><tr class="border-b border-line text-left"><th class="py-2 pr-3 font-semibold">Perioada</th><th v-for="s in series" :key="s.key" class="py-2 pl-3 text-right font-semibold">{{ s.name }}</th></tr></thead>
        <tbody><tr v-for="p in points" :key="p.key" class="border-b border-line"><td class="py-1.5 pr-3">{{ p.title }}</td><td v-for="s in series" :key="s.key" class="py-1.5 pl-3 text-right num">{{ money(p[s.key] ?? 0, currency) }}</td></tr></tbody>
      </table></div>
    </details>
  </figure>
</template>
