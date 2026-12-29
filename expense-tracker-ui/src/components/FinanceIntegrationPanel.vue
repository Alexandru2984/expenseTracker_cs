<script setup>
import { ref, onMounted, onBeforeUnmount } from 'vue'
import { financeIntegrationApi } from '../api.js'

const props = defineProps({ mfaEnabled: Boolean })
const emit = defineEmits(['toast', 'changed'])
const available = ref(false)
const tokens = ref([])
const password = ref('')
const code = ref('')
const days = ref(30)
const busy = ref(false)
const rawToken = ref('')
const rawId = ref('')
const showToken = ref(false)
const error = ref('')
const field = 'field'
async function load() {
  const { data } = await financeIntegrationApi.list()
  available.value = data.available
  tokens.value = data.tokens
}
onMounted(() => load().catch(() => { error.value = 'Integrarea nu este disponibilă momentan.' }))
onBeforeUnmount(() => { rawToken.value = ''; password.value = '' })
async function create() {
  if (busy.value) return
  busy.value = true; error.value = ''; rawToken.value = ''
  try {
    const { data } = await financeIntegrationApi.create({ currentPassword: password.value, validDays: days.value,
      ...(props.mfaEnabled ? { code: code.value.trim() } : {}) })
    code.value = ''
    rawToken.value = data.token; rawId.value = data.id; password.value = ''
    await load(); emit('changed')
  } catch (e) { error.value = e.response?.data?.title ?? 'Tokenul nu a putut fi creat.' }
  finally { busy.value = false }
}
async function revoke(id) {
  if (busy.value || !confirm('Revoci accesul Finance pentru acest token?')) return
  busy.value = true; error.value = ''
  try {
    await financeIntegrationApi.revoke(id)
    if (id === rawId.value) rawToken.value = ''
    await load(); emit('toast', 'Accesul Finance a fost revocat.', 'success')
  } catch { error.value = 'Tokenul nu a putut fi revocat.' }
  finally { busy.value = false }
}
async function copy() {
  try { await navigator.clipboard.writeText(rawToken.value); emit('toast', 'Token copiat. Introdu-l în contul tău Finance.', 'success') }
  catch { error.value = 'Selectează și copiază manual tokenul.' }
}
</script>

<template>
  <section class="settings-section" aria-labelledby="finance-integration-title">
    <h3 id="finance-integration-title" >Conectează Finance (F#)</h3>
    <p class="text-sm text-muted">Trimite abonamentele în prognozele și alertele Finance. Acces doar pentru citire, fără parole comune sau modificări ale abonamentelor.</p>
    <p v-if="error" class="text-sm text-bad" role="alert">{{ error }}</p>
    <template v-if="available">
      <form class="space-y-3" @submit.prevent="create">
        <label class="block text-sm text-muted">Confirmă parola curentă<input v-model="password" type="password" autocomplete="current-password" required maxlength="128" :class="field"></label>
        <label v-if="mfaEnabled" class="block text-sm text-muted">Cod MFA sau cod de recuperare<input v-model="code" autocomplete="one-time-code" required maxlength="30" :class="field"></label>
        <label class="block text-sm text-muted">Valabilitate (zile)<input v-model.number="days" type="number" min="1" max="90" required :class="field"></label>
        <button type="submit" :disabled="busy || tokens.length >= 5" class="btn w-full">{{ busy ? 'Se procesează…' : 'Creează token de conectare' }}</button>
      </form>
      <div v-if="rawToken" class="space-y-2 rounded-lg bg-soft p-4">
        <label class="block text-sm text-good font-semibold">Token afișat o singură dată<input readonly :type="showToken ? 'text' : 'password'" :value="rawToken" aria-label="Token Finance" :class="[field,'font-mono']"></label>
        <div class="flex gap-4 flex-wrap"><button class="link" @click="copy">Copiază tokenul</button><button class="link" @click="showToken = !showToken">{{ showToken ? 'Ascunde tokenul' : 'Arată tokenul' }}</button></div>
        <p class="text-sm text-muted">Deschide <a  href="https://f.micutu.com/#integrations" target="_blank" rel="noopener noreferrer">Finance → Integrations</a> și introdu tokenul. Nu îl trimite altor persoane.</p>
      </div>
      <ul v-if="tokens.length" class="space-y-2" aria-label="Tokenuri Finance active">
        <li v-for="token in tokens" :key="token.id" class="flex items-center justify-between gap-2 text-sm text-muted rounded-lg bg-soft p-4">
          <span>Creat {{ new Date(token.createdAt).toLocaleDateString() }}<br>Expiră {{ new Date(token.expiresAt).toLocaleDateString() }}</span>
          <button :disabled="busy" class="link-bad" @click="revoke(token.id)">Revocă</button>
        </li>
      </ul>
      <p class="text-sm text-muted">Schimbarea parolei și „Deconectează toate dispozitivele” revocă și aceste tokenuri.</p>
    </template>
    <p v-else class="text-sm text-muted">Conectorul poate fi activat de administrator după instalare.</p>
  </section>
</template>
