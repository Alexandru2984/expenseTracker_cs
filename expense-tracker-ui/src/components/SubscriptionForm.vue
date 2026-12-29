<script setup>
import { computed, ref, watch } from 'vue'
import { plain } from '../lib/categories.js'
import { currencies } from '../lib/entries.js'
import { today } from '../lib/format.js'
import { services } from '../lib/services.js'
import BaseDialog from './BaseDialog.vue'

const props = defineProps({
  editingItem: {
    type: Object,
    default: null
  },
  initialItem: { type: Object, default: null },
  busy: Boolean
})

const emit = defineEmits(['submit', 'cancel'])

const empty = () => ({
  name: '',
  cost: '',
  currency: 'RON',
  billingPeriod: 'Monthly',
  nextBillingDate: today(),
  category: '',
  isActive: true,
  autoRecord: false,
  details: { notes: '', providerUrl: '', trialEndsOn: null }
})

const form = ref(empty())
const currencyOptions = computed(() => [...new Set([...currencies, form.value.currency])])

watch(
  () => props.editingItem ?? props.initialItem,
  (item) => {
    if (item) {
      form.value = {
        ...item,
        details: { ...empty().details, ...item.details },
        nextBillingDate: item.nextBillingDate.slice(0, 10)
      }
    } else {
      form.value = empty()
    }
  },
  { immediate: true }
)

// A known service fills in what is the same for everyone. The price stays with the person.
const matches = computed(() => {
  const text = plain(form.value.name)
  if (props.editingItem || props.initialItem) return []
  return text ? services.filter(s => plain(s.name).includes(text) && plain(s.name) !== text).slice(0, 6) : services.slice(0, 6)
})
function choose(service) {
  form.value.name = service.name; form.value.category = service.category; form.value.details.providerUrl = service.url
  document.getElementById('subscription-cost')?.focus()
}

function handleSubmit() {
  if (props.busy) return
  const payload = {
    ...form.value,
    cost: parseFloat(form.value.cost),
    details: { ...form.value.details, trialEndsOn: form.value.details.trialEndsOn || null },
    nextBillingDate: form.value.nextBillingDate  // DateOnly: YYYY-MM-DD
  }
  emit('submit', payload)
}
</script>

<template>
  <BaseDialog id="subscription-form" :title="editingItem ? 'Editează abonament' : 'Abonament nou'" @close="emit('cancel')">
    <form @submit.prevent="handleSubmit">
      <fieldset :disabled="busy" class="grid grid-cols-2 gap-x-4 gap-y-5">
        <div class="col-span-2">
          <label for="subscription-name" class="label">Nume</label>
          <input id="subscription-name" v-model="form.name" data-autofocus maxlength="100" required autocomplete="off" placeholder="Netflix, Spotify, VPS…" class="field mt-1.5" />
          <div v-if="matches.length" class="flex flex-wrap gap-2 mt-2" role="group" aria-label="Servicii cunoscute">
            <button v-for="s in matches" :key="s.name" type="button" class="min-h-10 px-3 rounded-full border border-line text-sm font-semibold hover:bg-soft" @click="choose(s)">{{ s.name }}</button>
          </div>
        </div>
        <div>
          <label for="subscription-cost" class="label">{{ form.details.trialEndsOn ? 'Cost după probă' : 'Cost' }}</label>
          <input id="subscription-cost" v-model="form.cost" type="number" step="0.01" min="0" max="1000000" inputmode="decimal" required placeholder="0.00" class="field num mt-1.5" />
        </div>
        <div>
          <label for="subscription-currency" class="label">Valută</label>
          <select id="subscription-currency" v-model="form.currency" class="field mt-1.5"><option v-for="c in currencyOptions" :key="c">{{ c }}</option></select>
        </div>
        <div>
          <label for="subscription-period" class="label">Frecvență</label>
          <select id="subscription-period" v-model="form.billingPeriod" class="field mt-1.5"><option value="Monthly">Lunar</option><option value="Yearly">Anual</option></select>
        </div>
        <div>
          <label for="subscription-date" class="label">Următoarea plată</label>
          <input id="subscription-date" v-model="form.nextBillingDate" type="date" required :min="form.details.trialEndsOn || '1900-01-01'" max="9998-12-31" class="field mt-1.5" />
        </div>
        <div class="col-span-2">
          <label for="subscription-category" class="label">Categorie</label>
          <input id="subscription-category" v-model="form.category" maxlength="100" placeholder="Streaming, SaaS…" class="field mt-1.5" />
        </div>
        <div class="col-span-2">
          <label for="isActive" class="check"><input id="isActive" v-model="form.isActive" type="checkbox" /> <span class="font-semibold">Activ</span></label>
          <label for="subscription-auto" class="check"><input id="subscription-auto" v-model="form.autoRecord" type="checkbox" aria-describedby="subscription-auto-help" /> <span><span class="font-semibold">Înregistrează plata automat</span><span id="subscription-auto-help" class="block hint">În ziua scadenței adăugăm costul la cheltuieli și trecem la data următoare. Nu se plătește nimic la furnizor.</span></span></label>
        </div>
        <div class="col-span-2 sm:col-span-1">
          <label for="subscription-trial" class="label">Final perioadă de probă (opțional)</label>
          <input id="subscription-trial" v-model="form.details.trialEndsOn" type="date" min="1900-01-01" max="9998-12-31" class="field mt-1.5" />
          <p class="hint mt-1.5">Alege prima scadență la finalul probei sau mai târziu.</p>
        </div>
        <div class="col-span-2 sm:col-span-1">
          <label for="subscription-provider" class="label">Pagina furnizorului (opțional)</label>
          <input id="subscription-provider" v-model="form.details.providerUrl" type="url" maxlength="2048" placeholder="https://furnizor.example/cont" class="field mt-1.5" />
        </div>
        <div class="col-span-2">
          <label for="subscription-notes" class="label">Note personale (opțional)</label>
          <textarea id="subscription-notes" v-model="form.details.notes" maxlength="2000" rows="3" placeholder="Plan, condiții de reînnoire, lucruri de verificat…" class="field mt-1.5" />
          <p class="hint mt-1">{{ form.details.notes?.length ?? 0 }} / 2000 caractere</p>
        </div>
        <div class="col-span-2 flex flex-wrap gap-3 pb-2">
          <button type="submit" class="btn flex-1 whitespace-nowrap">{{ busy ? 'Se salvează…' : editingItem ? 'Salvează modificările' : 'Adaugă abonament' }}</button>
          <button type="button" class="btn-line flex-1" @click="emit('cancel')">Anulează</button>
        </div>
      </fieldset>
    </form>
  </BaseDialog>
</template>
