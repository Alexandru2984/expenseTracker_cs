<script setup>
import { ref } from 'vue'
import { useDialog } from '../useDialog.js'

defineProps({ message: { type: String, default: 'Ești sigur?' }, confirmLabel: { type: String, default: 'Confirmă' } })
const emit = defineEmits(['confirm', 'cancel'])
const dialog = ref(null)
useDialog(dialog, () => emit('cancel'))
</script>

<template>
  <Teleport to="body">
    <div class="fixed inset-0 z-[55] flex items-center justify-center p-4 bg-black/55" @mousedown.self="emit('cancel')">
      <div ref="dialog" role="dialog" aria-modal="true" aria-labelledby="confirm-message" tabindex="-1" class="bg-bg text-ink rounded-xl p-6 w-full max-w-sm shadow-2xl outline-none">
        <p id="confirm-message" class="font-semibold mb-6">{{ message }}</p>
        <div class="flex flex-wrap justify-end gap-3">
          <button type="button" class="btn-line" @click="emit('cancel')">Anulează</button>
          <button type="button" class="btn-bad" @click="emit('confirm')">{{ confirmLabel }}</button>
        </div>
      </div>
    </div>
  </Teleport>
</template>
