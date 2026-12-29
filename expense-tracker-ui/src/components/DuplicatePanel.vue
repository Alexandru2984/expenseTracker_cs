<script setup>
import { ref, computed, watch, onUnmounted } from 'vue'
import { ChevronDown, RefreshCw } from 'lucide-vue-next'
import { subscriptionsApi } from '../api.js'

const props = defineProps({ refreshKey: { default: null }, reviewing: Boolean })
const emit = defineEmits(['review'])
const data = ref(null), loading = ref(false), failed = ref(false), includeInactive = ref(false), expanded = ref(false), visible = ref(10)
let controller, epoch = 0
const groups = computed(() => data.value?.groups ?? [])
async function load() {
  const request = ++epoch
  controller?.abort(); controller = new AbortController()
  loading.value = true; failed.value = false
  try {
    const response = await subscriptionsApi.duplicates({ includeInactive: includeInactive.value }, controller.signal)
    if (request === epoch) { data.value = response.data; visible.value = 10 }
  } catch (error) { if (request === epoch && error.code !== 'ERR_CANCELED') failed.value = true }
  finally { if (request === epoch) loading.value = false }
}
watch([() => props.refreshKey, includeInactive], load, { immediate: true })
onUnmounted(() => { epoch++; controller?.abort() })
const money = value => Number(value).toLocaleString('ro-RO', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
</script>

<template>
  <section v-if="failed || groups.length || includeInactive" aria-labelledby="duplicates-title" class="rounded-xl bg-soft p-4 sm:p-5">
    <div class="flex items-center justify-between gap-3">
      <h2 id="duplicates-title" class="!text-base">Verifică suprapunerile</h2>
      <button type="button" class="btn-icon" :disabled="loading" aria-label="Reîncarcă suprapunerile" @click="load"><RefreshCw :size="17" aria-hidden="true" /></button>
    </div>
    <p v-if="failed" role="alert" class="text-sm text-bad font-semibold">Suprapunerile nu au putut fi verificate. Reîncearcă folosind butonul de reîncărcare.</p>
    <p v-else-if="loading && !data" role="status" class="text-sm text-muted">Se verifică abonamentele…</p>
    <p v-else-if="!groups.length" class="text-sm text-muted">Nu am găsit suprapuneri după nume și valută.</p>
    <template v-else>
      <p class="text-sm text-muted">Unele abonamente par trecute de două ori: au același nume și aceeași valută.</p>
      <button type="button" class="link" :aria-expanded="expanded" aria-controls="duplicate-groups" @click="expanded = !expanded"><ChevronDown :size="16" :class="expanded && 'rotate-180'" aria-hidden="true" /> {{ expanded ? 'Ascunde' : 'Arată' }} {{ groups.length }} {{ groups.length === 1 ? 'grup posibil duplicat' : 'grupuri posibil duplicate' }}</button>
    </template>
    <div v-show="expanded && !failed && groups.length" id="duplicate-groups" class="grid lg:grid-cols-2 gap-x-10 gap-y-6 mt-2 mb-3">
      <article v-for="(group, index) in groups.slice(0, visible)" :key="`${group.name}-${group.currency}`" :aria-labelledby="`duplicate-group-${index}`" class="min-w-0">
        <h3 :id="`duplicate-group-${index}`">{{ group.name }}, {{ group.currency }}</h3>
        <p class="hint">{{ group.items.length }} abonamente, {{ money(group.activeMonthlyTotal) }} {{ group.currency }} pe lună în total</p>
        <ul class="rows mt-2"><li v-for="item in group.items" :key="item.id" class="flex flex-wrap items-center justify-between gap-2 py-2 text-sm"><span class="min-w-0"><span class="block font-semibold">{{ item.name }}</span><span class="hint">{{ money(item.cost) }} {{ item.currency }} pe {{ item.billingPeriod === 'Yearly' ? 'an' : 'lună' }}, {{ item.isActive ? 'activ' : 'în pauză' }}</span></span><button type="button" class="link" :disabled="reviewing" :aria-label="`Revizuiește ${item.name} ${money(item.cost)} ${item.currency}`" @click="emit('review', item.id)">Revizuiește</button></li></ul>
      </article>
    </div>
    <button v-if="expanded && !failed && groups.length > visible" type="button" class="link" @click="visible += 10">Arată mai multe grupuri</button>
    <label class="check"><input v-model="includeInactive" type="checkbox" /> Include și abonamentele suspendate</label>
  </section>
</template>
