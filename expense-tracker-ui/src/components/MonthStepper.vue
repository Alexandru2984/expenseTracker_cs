<script setup>
import { computed } from 'vue'
import { ChevronLeft, ChevronRight } from 'lucide-vue-next'
import { addMonths, monthLabel, thisMonth } from '../lib/format.js'

const props = defineProps({ modelValue: { type: String, required: true }, future: Boolean })
const emit = defineEmits(['update:modelValue'])
const last = computed(() => !props.future && props.modelValue >= thisMonth())
</script>

<template>
  <div class="flex items-center gap-1" role="group" aria-label="Alege luna">
    <button type="button" class="btn-icon -ml-2" aria-label="Luna anterioară" :disabled="modelValue <= '2000-01'" @click="emit('update:modelValue', addMonths(modelValue, -1))"><ChevronLeft :size="20" aria-hidden="true" /></button>
    <span aria-live="polite" class="font-bold min-w-36 text-center first-letter:uppercase">{{ monthLabel(modelValue) }}</span>
    <button type="button" class="btn-icon" aria-label="Luna următoare" :disabled="last || modelValue >= '2100-12'" @click="emit('update:modelValue', addMonths(modelValue, 1))"><ChevronRight :size="20" aria-hidden="true" /></button>
    <button v-if="modelValue !== thisMonth()" type="button" class="link ml-1" @click="emit('update:modelValue', thisMonth())">Luna aceasta</button>
  </div>
</template>
