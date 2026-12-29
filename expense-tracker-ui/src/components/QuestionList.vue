<script setup>
defineProps({ questions: { type: Array, required: true } })
</script>

<template>
  <div class="divide-y divide-line border-y border-line">
    <details v-for="item in questions" :key="item.question" class="group"><summary class="cursor-pointer flex items-center justify-between gap-4 min-h-14 py-3 font-bold list-none [&::-webkit-details-marker]:hidden">{{ item.question }}<span class="text-pen text-2xl leading-none group-open:rotate-45 transition-transform" aria-hidden="true">+</span></summary><p class="pb-5 max-w-[42rem]">{{ item.answer }}</p></details>
  </div>
</template>
