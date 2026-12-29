<script setup>
import { ref } from 'vue'
import { Check, ChevronDown, ExternalLink } from 'lucide-vue-next'
import { dayLabel, daysBetween, fullDay, money, today } from '../lib/format.js'
import { providerLink, trialInfo } from '../subscriptionDetails.js'

defineProps({ subscriptions: { type: Array, required: true }, pendingIds: { type: Set, default: () => new Set() }, filtered: Boolean })
const emit = defineEmits(['edit', 'delete', 'status', 'duplicate', 'history', 'pay', 'new'])
const opened = ref(new Set())
const toggle = id => { opened.value.has(id) ? opened.value.delete(id) : opened.value.add(id) }
function due(sub) {
  if (!sub.isActive) return { text: 'În pauză', tone: 'text-muted' }
  const days = daysBetween(today(), sub.nextBillingDate.slice(0, 10))
  if (days < 0) return { text: `Scadență trecută, ${dayLabel(sub.nextBillingDate.slice(0, 10))}`, tone: 'text-bad font-semibold' }
  if (days === 0) return { text: 'Se plătește azi', tone: 'text-warn font-semibold' }
  return { text: days <= 7 ? `În ${days === 1 ? 'o zi' : `${days} zile`}, ${dayLabel(sub.nextBillingDate.slice(0, 10))}` : dayLabel(sub.nextBillingDate.slice(0, 10)), tone: days <= 7 ? 'text-warn font-semibold' : 'text-muted' }
}
</script>

<template>
  <div v-if="!subscriptions.length" class="notice !p-6">
    <p class="font-bold text-base">{{ filtered ? 'Niciun abonament nu se potrivește.' : 'Nu ai niciun abonament aici.' }}</p>
    <p class="mt-1 text-muted">{{ filtered ? 'Schimbă textul căutat sau starea aleasă.' : 'Adaugă primul și îți arătăm cât costă pe an și când se plătește.' }}</p>
    <button v-if="!filtered" type="button" class="btn mt-4" @click="emit('new')">Adaugă primul abonament</button>
  </div>
  <ul v-else class="rows">
    <li v-for="sub in subscriptions" :key="sub.id">
      <article :aria-label="sub.name" class="py-3.5">
        <div class="grid grid-cols-[minmax(0,1fr)_auto] sm:grid-cols-[minmax(0,1fr)_auto_auto] items-center gap-x-4 gap-y-2">
          <div class="min-w-0">
            <h3 :class="!sub.isActive && 'text-muted'">{{ sub.name }}</h3>
            <p class="text-xs mt-0.5"><span v-if="sub.category" class="text-muted">{{ sub.category }} · </span><span :class="due(sub).tone">{{ due(sub).text }}</span><span v-if="sub.autoRecord && sub.isActive" class="text-muted"> · se înregistrează automat</span></p>
            <p v-if="sub.details?.trialEndsOn" class="text-xs mt-0.5 font-semibold text-warn">{{ trialInfo(sub.details.trialEndsOn)?.label }}, {{ fullDay(sub.details.trialEndsOn) }}</p>
          </div>
          <p class="text-right num"><span class="font-bold block whitespace-nowrap">{{ money(sub.cost, sub.currency) }}</span><span class="hint">pe {{ sub.billingPeriod === 'Yearly' ? 'an' : 'lună' }}</span></p>
          <div class="col-span-2 sm:col-span-1 flex gap-2 justify-end">
            <button v-if="sub.isActive" type="button" class="btn-line flex-1 sm:flex-none" :aria-label="`Plătit ${sub.name}`" :disabled="pendingIds.has(sub.id)" @click="emit('pay', { ...sub, date: sub.nextBillingDate.slice(0, 10) })"><Check :size="16" aria-hidden="true" /> Plătit</button>
            <button type="button" class="btn-line flex-1 sm:flex-none" :aria-label="`Detalii ${sub.name}`" :aria-expanded="opened.has(sub.id)" @click="toggle(sub.id)">Detalii <ChevronDown :size="16" :class="opened.has(sub.id) && 'rotate-180'" aria-hidden="true" /></button>
          </div>
        </div>
        <div v-if="opened.has(sub.id)" class="mt-3 rounded-lg bg-soft p-4 space-y-3 text-sm">
          <p>Următoarea plată: <strong>{{ fullDay(sub.nextBillingDate.slice(0, 10)) }}</strong></p>
          <a v-if="providerLink(sub.details?.providerUrl)" :href="providerLink(sub.details.providerUrl).href" target="_blank" rel="noopener noreferrer" referrerpolicy="no-referrer" :aria-label="`Pagina furnizorului ${sub.name}: ${providerLink(sub.details.providerUrl).host}`" class="link break-all">{{ providerLink(sub.details.providerUrl).host }} <ExternalLink :size="14" aria-hidden="true" /></a>
          <details v-if="sub.details?.notes"><summary class="cursor-pointer font-semibold min-h-8">Note despre {{ sub.name }}</summary><p class="mt-1 whitespace-pre-wrap [overflow-wrap:anywhere]">{{ sub.details.notes }}</p></details>
          <div class="flex flex-wrap gap-x-5">
            <button type="button" class="link" :aria-label="`Editează ${sub.name}`" :disabled="pendingIds.has(sub.id)" @click="emit('edit', sub)">Editează</button>
            <button type="button" class="link" :aria-label="`${sub.isActive ? 'Suspendă' : 'Reactivează'} ${sub.name}`" :disabled="pendingIds.has(sub.id)" @click="emit('status', sub)">{{ sub.isActive ? 'Suspendă' : 'Reactivează' }}</button>
            <button type="button" class="link" :aria-label="`Istoric preț ${sub.name}`" @click="emit('history', sub)">Istoric preț</button>
            <button type="button" class="link" :aria-label="`Duplică ${sub.name}`" :disabled="pendingIds.has(sub.id)" @click="emit('duplicate', sub)">Duplică</button>
            <button type="button" class="link-bad" :aria-label="`Șterge ${sub.name}`" :disabled="pendingIds.has(sub.id)" @click="emit('delete', sub)">Șterge</button>
          </div>
        </div>
      </article>
    </li>
  </ul>
</template>
