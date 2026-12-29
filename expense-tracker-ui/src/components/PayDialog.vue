<script setup>
import { inject, ref } from 'vue'
import { subscriptionsApi } from '../api.js'
import { parseAmount } from '../lib/amount.js'
import { fullDay, number, today } from '../lib/format.js'
import { canceled, problem } from '../lib/problem.js'
import { useAlive } from '../lib/resource.js'
import { toast } from '../lib/toast.js'
import BaseDialog from './BaseDialog.vue'

const props = defineProps({ payment: { type: Object, required: true } })
const emit = defineEmits(['close'])
const { changed } = inject('workspace')
const alive = useAlive(), key = crypto.randomUUID()
const amount = ref(props.payment.cost ? number(props.payment.cost) : ''), paidOn = ref(props.payment.date < today() ? props.payment.date : today())
const busy = ref(false), error = ref('')
async function run(request, message) {
  if (busy.value) return
  busy.value = true; error.value = ''
  try { await request(); if (!alive()) return; changed(); toast(message, 'success'); emit('close') }
  catch (e) { if (alive() && !canceled(e)) { error.value = problem(e, 'Plata nu a putut fi înregistrată. Reîncearcă.'); if (e.response?.status === 409) changed() } }
  finally { busy.value = false }
}
function pay() {
  const value = parseAmount(amount.value)
  if (!(value > 0)) { error.value = 'Scrie suma plătită.'; return }
  run(() => subscriptionsApi.pay(props.payment.id, { id: key, expectedNextBillingDate: props.payment.date, paidOn: paidOn.value, amount: value }), `Plata pentru ${props.payment.name} a fost înregistrată.`)
}
const skip = () => run(() => subscriptionsApi.skip(props.payment.id, props.payment.date), 'Am trecut la următoarea scadență, fără cheltuială.')
</script>

<template>
  <BaseDialog :title="`Plata pentru ${payment.name}`" @close="emit('close')">
    <form @submit.prevent="pay">
      <fieldset :disabled="busy" class="space-y-5">
        <p class="text-sm text-muted">Scadență: {{ fullDay(payment.date) }}. Plata se adaugă la cheltuieli, iar abonamentul trece la data următoare.</p>
        <div class="grid grid-cols-2 gap-4">
          <label class="label">Sumă plătită ({{ payment.currency }})<input v-model="amount" data-autofocus inputmode="decimal" required maxlength="20" class="field num" /></label>
          <label class="label">Data plății<input v-model="paidOn" type="date" required min="2000-01-01" :max="today()" class="field" /></label>
        </div>
        <p v-if="error" role="alert" class="notice-bad">{{ error }}</p>
        <div class="flex flex-wrap gap-3 pb-2"><button type="submit" class="btn flex-1 whitespace-nowrap">{{ busy ? 'Se înregistrează…' : 'Înregistrează plata' }}</button><button type="button" class="btn-line flex-1 whitespace-nowrap" @click="skip">Sari peste</button></div>
      </fieldset>
    </form>
  </BaseDialog>
</template>
