<script setup>
import { computed, onMounted, ref } from 'vue'
import { accountApi, calendarFeedApi } from '../api.js'
import { stamp } from '../lib/format.js'
import { problem } from '../lib/problem.js'
import { useAlive } from '../lib/resource.js'
import { toast } from '../lib/toast.js'
import BaseDialog from './BaseDialog.vue'

const emit = defineEmits(['close'])
const alive = useAlive()
const state = ref(null), mfa = ref(false), path = ref(''), amounts = ref(false), password = ref(''), code = ref(''), busy = ref(false), error = ref('')
const link = computed(() => path.value && location.origin + path.value), open = computed(() => link.value.replace(/^https?:/, 'webcal:'))

async function load() {
  error.value = ''
  try {
    const [feed, account] = await Promise.all([calendarFeedApi.get(), accountApi.get()])
    if (alive()) { state.value = feed.data; mfa.value = !!account.data.mfaEnabled; amounts.value = feed.data.includeAmounts }
  } catch (e) { if (alive()) error.value = problem(e, 'Starea calendarului nu a putut fi încărcată.') }
}
onMounted(load)
async function create() {
  if (busy.value) return
  busy.value = true; error.value = ''
  try {
    const { data } = await calendarFeedApi.create({ currentPassword: password.value, includeAmounts: amounts.value, ...(mfa.value ? { code: code.value.trim() } : {}) })
    if (!alive()) return
    path.value = data.path; password.value = ''; code.value = ''
    await load()
  } catch (e) { if (alive()) { code.value = ''; error.value = problem(e, 'Linkul nu a putut fi creat.') } }
  finally { if (alive()) busy.value = false }
}
async function stop() {
  if (busy.value) return
  busy.value = true; error.value = ''
  try { await calendarFeedApi.remove(); if (alive()) { path.value = ''; await load(); toast('Linkul nu mai funcționează. Calendarul rămâne gol la următoarea actualizare.', 'success') } }
  catch (e) { if (alive()) error.value = problem(e, 'Linkul nu a putut fi oprit.') }
  finally { if (alive()) busy.value = false }
}
async function copy() {
  try { await navigator.clipboard.writeText(link.value); if (alive()) toast('Link copiat.', 'success') }
  catch { if (alive()) error.value = 'Selectează linkul și copiază-l manual.' }
}
</script>

<template>
  <BaseDialog title="Calendarul pe telefon" @close="emit('close')">
    <div class="space-y-5 pb-6">
      <p>Plățile, perioadele de probă și termenele obiectivelor apar în calendarul tău și se actualizează singure.</p>
      <p v-if="error" role="alert" class="notice-bad">{{ error }} <button v-if="!state" type="button" class="underline underline-offset-4" @click="load">Reîncearcă</button></p>
      <p v-if="!state && !error" role="status" class="text-muted">Se încarcă…</p>

      <div v-if="link" class="space-y-3 rounded-lg bg-soft p-4">
        <label class="label">Linkul tău privat<input :value="link" readonly spellcheck="false" class="field font-mono text-sm" @focus="$event.target.select()" /></label>
        <div class="flex flex-wrap gap-3"><a :href="open" class="btn">Deschide în calendar</a><button type="button" class="btn-line" @click="copy">Copiază linkul</button></div>
        <ul class="list-disc pl-5 text-sm space-y-1.5">
          <li><strong>iPhone, iPad, Mac:</strong> apasă „Deschide în calendar” pe dispozitiv.</li>
          <li><strong>Google Calendar:</strong> pe computer, la „Alte calendare” alege „De la adresa URL” și lipește linkul. Apare apoi și pe telefon.</li>
          <li><strong>Outlook:</strong> „Adaugă calendar”, apoi „Abonare de pe web”.</li>
        </ul>
        <p class="text-sm text-muted">Oricine are linkul poate citi calendarul. Nu îl putem afișa din nou după ce închizi fereastra.</p>
      </div>
      <p v-else-if="state?.active">Linkul este activ din {{ stamp(state.createdAt) }}. {{ state.lastReadAt ? `Ultima citire: ${stamp(state.lastReadAt)}.` : 'Niciun calendar nu l-a citit încă.' }}</p>

      <form v-if="state && !link" class="space-y-3" @submit.prevent="create">
        <h3 v-if="state.active">Înlocuiește linkul</h3>
        <p v-if="state.active" class="text-sm text-muted">Linkul vechi se oprește, iar calendarul trebuie adăugat din nou.</p>
        <label for="feed-amounts" class="check"><input id="feed-amounts" v-model="amounts" type="checkbox" :disabled="busy" /> <span><span class="font-semibold">Arată și sumele</span><span class="block hint">Fără bifă, calendarul conține numai numele și datele.</span></span></label>
        <label class="label">Parola pentru calendar<input v-model="password" type="password" autocomplete="current-password" required maxlength="128" class="field" :disabled="busy" /></label>
        <label v-if="mfa" class="label">Cod MFA sau de recuperare<input v-model="code" autocomplete="one-time-code" aria-label="Cod MFA pentru calendar" required maxlength="30" spellcheck="false" class="field" :disabled="busy" /></label>
        <button type="submit" class="btn w-full" :disabled="busy">{{ busy ? 'Se creează…' : state.active ? 'Creează un link nou' : 'Creează linkul' }}</button>
      </form>
      <button v-if="state?.active" type="button" class="link-bad" :disabled="busy" @click="stop">Oprește linkul</button>
    </div>
  </BaseDialog>
</template>
