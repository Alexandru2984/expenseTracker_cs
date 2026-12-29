<script setup>
import { ref, onMounted, onUnmounted, nextTick } from 'vue'
import { ArrowRight, RefreshCw } from 'lucide-vue-next'
import { subscriptionsApi } from '../api.js'
import BaseDialog from './BaseDialog.vue'

const props = defineProps({ subscription: { type: Object, required: true } })
const emit = defineEmits(['close'])
const dialog = ref(null)
const data = ref(null), loading = ref(false), failed = ref(false), skip = ref(0)
const take = 20
let controller, epoch = 0
async function load(nextSkip = skip.value) {
  const request = ++epoch
  controller?.abort(); controller = new AbortController()
  loading.value = true; failed.value = false
  try {
    const response = await subscriptionsApi.priceHistory(props.subscription.id, { skip: nextSkip, take }, controller.signal)
    if (request !== epoch) return
    data.value = response.data; skip.value = nextSkip
    await nextTick()
    if (request === epoch && dialog.value?.root) dialog.value.root.scrollTop = 0
  } catch (error) {
    if (request === epoch && error.code !== 'ERR_CANCELED') failed.value = true
  } finally { if (request === epoch) loading.value = false }
}
onMounted(() => load())
onUnmounted(() => { epoch++; controller?.abort() })
const number = value => Number(value).toLocaleString('ro-RO', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
const price = value => `${number(value.cost)} ${value.currency} / ${value.billingPeriod === 'Yearly' ? 'an' : 'lună'}`
const signed = value => `${value > 0 ? '+' : ''}${number(value)}`
const date = value => new Date(value).toLocaleString('ro-RO', { dateStyle: 'medium', timeStyle: 'short' })
</script>

<template>
  <BaseDialog ref="dialog" title="Istoric preț" close-label="Închide istoricul" @close="emit('close')">
        <p class="font-bold">{{ subscription.name }}</p>
        <p class="mt-4 text-sm text-muted">Sunt înregistrate modificările salvate în tracker după activarea istoricului. Acestea nu reprezintă plăți efectuate la furnizor.</p>
        <div class="mt-4 rounded-lg bg-soft p-4" v-if="data">
          <p class="text-sm text-pen font-semibold">Preț curent</p>
          <p class="mt-1 break-words font-semibold">{{ price(data.current) }}</p>
        </div>
        <div class="mt-4 flex items-center justify-between gap-3">
          <p class="text-sm text-muted" aria-live="polite">{{ loading ? 'Se încarcă istoricul…' : data ? `${data.total} modificări înregistrate` : '' }}</p>
          <button type="button" @click="load(0)" :disabled="loading" class="link" aria-label="Reîncarcă istoricul"><RefreshCw :size="14" aria-hidden="true" /> Reîncarcă</button>
        </div>
        <p v-if="failed" role="alert" class="notice-bad">Istoricul nu a putut fi încărcat. Reîncearcă folosind butonul de reîncărcare.</p>
        <p v-else-if="data && !data.entries.length && !loading" class="mt-4 py-6 text-center text-sm text-muted">Nu există încă modificări de preț înregistrate.</p>
        <ol v-if="data?.entries.length" class="rows mt-3" :aria-busy="loading">
          <li v-for="entry in data.entries" :key="entry.id" class="space-y-1 py-3">
            <time :datetime="entry.changedAt" class="hint">{{ date(entry.changedAt) }}</time>
            <div class="flex flex-wrap items-center gap-2 text-sm">
              <span class="break-words text-sm text-muted">{{ price(entry.previous) }}</span>
              <ArrowRight :size="14" aria-label="devine" />
              <span class="break-words font-semibold">{{ price(entry.current) }}</span>
            </div>
            <p v-if="entry.monthlyDelta !== null" class="text-sm font-semibold" :class="entry.monthlyDelta > 0 ? 'text-bad' : entry.monthlyDelta < 0 ? 'text-good' : 'text-muted'">
              {{ signed(entry.monthlyDelta) }} {{ entry.current.currency }} / lună echivalent<span v-if="entry.changePercent !== null"> · {{ signed(entry.changePercent) }}%</span>
            </p>
            <p v-else class="text-sm text-muted">Valută schimbată; variația nu se compară automat.</p>
          </li>
        </ol>
        <nav v-if="data && data.total > take" aria-label="Paginare istoric preț" class="mt-4 flex flex-wrap justify-between gap-2 text-sm font-semibold">
          <button type="button" @click="load(Math.max(0, skip - take))" :disabled="loading || skip === 0" class="btn-line">Mai noi</button>
          <span class="py-2.5">{{ skip + 1 }}–{{ Math.min(skip + data.entries.length, data.total) }} din {{ data.total }}</span>
          <button type="button" @click="load(skip + take)" :disabled="loading || skip + data.entries.length >= data.total" class="btn-line">Mai vechi</button>
        </nav>
  </BaseDialog>
</template>
