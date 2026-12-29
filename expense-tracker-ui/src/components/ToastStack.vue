<script setup>
import { CircleCheck, CircleAlert } from 'lucide-vue-next'
import { dismiss, toasts } from '../lib/toast.js'
function run(toast) { dismiss(toast.id); toast.action.run() }
</script>

<template>
  <div aria-live="polite" class="fixed z-[60] inset-x-4 bottom-24 lg:bottom-6 lg:left-auto lg:right-6 flex flex-col items-center lg:items-end gap-2 pointer-events-none">
    <TransitionGroup name="toast">
      <div v-for="toast in toasts" :key="toast.id" class="pointer-events-auto flex items-center gap-3 max-w-md rounded-lg bg-ink text-bg text-sm font-semibold pl-4 pr-2 py-1.5 min-h-12 shadow-xl">
        <component :is="toast.type === 'success' ? CircleCheck : CircleAlert" :size="18" class="shrink-0" aria-hidden="true" />
        <span class="min-w-0 py-1.5 pr-2">{{ toast.message }}</span>
        <button v-if="toast.action" type="button" class="min-h-11 px-3 font-bold underline underline-offset-4 whitespace-nowrap" @click="run(toast)">{{ toast.action.label }}</button>
      </div>
    </TransitionGroup>
  </div>
</template>
