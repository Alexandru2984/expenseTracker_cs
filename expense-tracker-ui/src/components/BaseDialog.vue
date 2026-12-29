<script setup>
import { ref, useId } from 'vue'
import { X } from 'lucide-vue-next'
import { useDialog } from '../useDialog.js'

defineProps({ title: { type: String, required: true }, closeLabel: { type: String, default: 'Închide' }, wide: Boolean })
const emit = defineEmits(['close'])
const root = ref(null), titleId = useId()
useDialog(root, () => emit('close'))
defineExpose({ root })
defineOptions({ inheritAttrs: false })
</script>

<template>
  <Teleport to="body">
    <div class="fixed inset-0 z-50 flex items-end sm:items-center justify-center sm:p-4 bg-black/55" @mousedown.self="emit('close')">
      <section v-bind="$attrs" ref="root" role="dialog" aria-modal="true" :aria-labelledby="titleId" tabindex="-1" class="sheet relative bg-bg text-ink w-full rounded-t-2xl sm:rounded-xl px-5 sm:px-7 max-h-[92dvh] overflow-y-auto outline-none" :class="wide ? 'sm:max-w-3xl' : 'sm:max-w-lg'">
        <header class="sticky top-0 z-10 bg-bg flex items-center justify-between gap-3 pt-4 pb-3">
          <h2 :id="titleId" class="min-w-0">{{ title }}</h2>
          <button type="button" class="btn-icon -mr-2" :aria-label="closeLabel" @click="emit('close')"><X :size="20" aria-hidden="true" /></button>
        </header>
        <slot />
      </section>
    </div>
  </Teleport>
</template>
