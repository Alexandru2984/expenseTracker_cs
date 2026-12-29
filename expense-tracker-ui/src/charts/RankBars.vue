<script setup>
import { computed } from 'vue'
import { money, percent } from '../lib/format.js'

/** Ranked amounts: every row prints its value, so the chart is its own table. */
const props = defineProps({ rows: { type: Array, required: true }, currency: { type: String, required: true }, label: { type: String, required: true }, compared: String })
const emit = defineEmits(['pick'])
const top = computed(() => Math.max(...props.rows.map(r => r.amount), 0) || 1)
const total = computed(() => props.rows.reduce((sum, r) => sum + r.amount, 0) || 1)
function change(row) {
  if (!props.compared || row.previous === undefined) return ''
  if (!row.previous) return row.amount ? 'nou' : ''
  const delta = (row.amount - row.previous) / row.previous * 100
  return Math.abs(delta) < 1 ? 'la fel' : `${delta > 0 ? '+' : '−'}${percent(delta)}`
}
</script>

<template>
  <ol :aria-label="label" class="space-y-3.5">
    <li v-for="row in rows" :key="row.name">
      <component :is="row.pick ? 'button' : 'div'" :type="row.pick ? 'button' : undefined" class="group block w-full text-left" @click="row.pick && emit('pick', row)">
        <span class="flex items-baseline justify-between gap-3 text-sm">
          <span class="font-semibold min-w-0" :class="row.pick && 'group-hover:underline underline-offset-4'">{{ row.name }}</span>
          <span class="num font-bold whitespace-nowrap">{{ money(row.amount, currency) }}</span>
        </span>
        <span class="block h-3 mt-1.5 relative">
          <span class="absolute inset-y-0 left-0 rounded-r bg-series" :style="{ width: `${Math.max(row.amount / top * 100, row.amount ? 0.8 : 0)}%` }" />
          <span v-if="compared && row.previous" class="absolute -inset-y-0.5 w-0.5 bg-ink" :style="{ left: `min(${row.previous / top * 100}%, calc(100% - 2px))` }" />
        </span>
        <span class="flex justify-between gap-3 mt-1 hint">
          <span>{{ percent(row.amount / total * 100) }} din total<template v-if="row.count"> · {{ row.count === 1 ? 'o plată' : `${row.count} plăți` }}</template></span>
          <span v-if="change(row)" class="whitespace-nowrap">{{ change(row) }} față de {{ compared }}</span>
        </span>
      </component>
    </li>
  </ol>
</template>
