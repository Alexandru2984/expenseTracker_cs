<script setup>
import { computed, nextTick, ref, watch } from 'vue'
import { plain } from '../lib/categories.js'
import BaseDialog from './BaseDialog.vue'

const props = defineProps({ actions: { type: Array, required: true } })
const emit = defineEmits(['close'])
const query = ref(''), selected = ref(0)
const found = computed(() => { const words = plain(query.value).split(/\s+/); return props.actions.filter(a => words.every(w => plain(a.label).includes(w))) })
watch(query, () => { selected.value = 0 })
function move(step) {
  if (!found.value.length) return
  selected.value = (selected.value + step + found.value.length) % found.value.length
  nextTick(() => document.getElementById(`actiune-${selected.value}`)?.scrollIntoView({ block: 'nearest' }))
}
async function run(action) { if (!action) return; emit('close'); await nextTick(); action.run() }
</script>

<template>
  <BaseDialog title="Caută o acțiune" @close="emit('close')">
    <input v-model="query" data-autofocus type="text" role="combobox" aria-expanded="true" aria-controls="actiuni" :aria-activedescendant="found.length ? `actiune-${selected}` : undefined" aria-label="Caută o acțiune" autocomplete="off" placeholder="Scrie, de exemplu, „raport”" class="field"
      @keydown.down.prevent="move(1)" @keydown.up.prevent="move(-1)" @keydown.enter.prevent="run(found[selected])" />
    <ul id="actiuni" role="listbox" aria-label="Acțiuni" class="mt-3 max-h-[50dvh] overflow-y-auto">
      <li v-for="(action, index) in found" :id="`actiune-${index}`" :key="action.label" role="option" :aria-selected="index === selected" class="flex items-center justify-between min-h-11 px-3 rounded-lg text-sm font-semibold cursor-pointer" :class="index === selected && 'bg-soft'" @mousemove="selected = index" @click="run(action)">{{ action.label }} <kbd v-if="action.hint" class="font-sans hint">{{ action.hint }}</kbd></li>
    </ul>
    <p v-if="!found.length" class="hint py-4">Nicio acțiune cu acest nume.</p>
  </BaseDialog>
</template>
