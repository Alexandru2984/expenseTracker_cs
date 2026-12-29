<script setup>
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue'
import { ShieldCheck } from 'lucide-vue-next'
import { mfaApi } from '../api.js'
const emit = defineEmits(['toast', 'changed'])
const panel = ref(null), status = ref(null), busy = ref(false), error = ref(''), setup = ref(null), qr = ref('')
const password = ref(''), code = ref(''), recoveryCodes = ref([]), revealed = ref(false), manage = ref('')
let active = true, generation = 0
const field = 'field'
const hasCodes = computed(() => recoveryCodes.value.length > 0)
const message = e => e.response?.data?.detail ?? e.response?.data?.title ?? 'MFA nu a putut fi actualizată. Reîncearcă.'
function report(e) { if (active && e.code !== 'ERR_CANCELED') error.value = message(e) }
async function load() {
  const request = ++generation
  try { const { data } = await mfaApi.get(); if (active && request === generation) status.value = data }
  catch (e) { if (request === generation) report(e) }
}
async function start() {
  if (busy.value) return
  busy.value = true; error.value = ''; recoveryCodes.value = []; revealed.value = false
  try {
    const { data } = await mfaApi.setup({ currentPassword: password.value })
    if (!active) return
    password.value = ''; setup.value = data
    const QRCode = (await import('qrcode')).default
    const image = await QRCode.toDataURL(data.otpauthUri, { width: 216, margin: 2 })
    if (active) qr.value = image
    await load()
  } catch (e) { report(e) }
  finally { if (active) busy.value = false }
}
async function confirm() {
  if (busy.value || !setup.value) return
  busy.value = true; error.value = ''
  try {
    const { data } = await mfaApi.confirm({ setupId: setup.value.setupId, code: code.value.trim() })
    if (!active) return
    recoveryCodes.value = data.recoveryCodes; revealed.value = false
    setup.value = null; qr.value = ''; code.value = ''; password.value = ''
    await load()
    if (active) { emit('changed'); emit('toast', 'MFA activată. Celelalte sesiuni web au fost deconectate.', 'success') }
  } catch (e) { report(e) }
  finally { if (active) busy.value = false }
}
async function cancel() {
  if (busy.value || !setup.value) return
  busy.value = true
  try { await mfaApi.cancel(setup.value.setupId); if (active) { setup.value = null; qr.value = ''; code.value = ''; await load() } }
  catch (e) { report(e) }
  finally { if (active) busy.value = false }
}
async function submitManagement() {
  if (busy.value) return
  busy.value = true; error.value = ''
  try {
    const data = { currentPassword: password.value, code: code.value.trim() }
    if (manage.value === 'disable') {
      await mfaApi.disable(data)
      if (!active) return
      recoveryCodes.value = []; revealed.value = false
    } else {
      const response = await mfaApi.recovery(data)
      if (!active) return
      recoveryCodes.value = response.data.recoveryCodes; revealed.value = false
    }
    const disabled = manage.value === 'disable'
    password.value = ''; code.value = ''; manage.value = ''
    await load()
    if (active) { if (disabled) emit('changed'); emit('toast', disabled ? 'MFA dezactivată.' : 'Codurile de recuperare au fost înlocuite.', 'success') }
  } catch (e) { report(e) }
  finally { if (active) busy.value = false }
}
async function copyCodes() {
  try { await navigator.clipboard.writeText(recoveryCodes.value.join('\n')); if (active) emit('toast', 'Coduri copiate. Păstrează-le într-un loc sigur.', 'success') }
  catch { if (active) error.value = 'Selectează și copiază manual codurile de recuperare.' }
}
onMounted(async () => {
  await load()
  if (active && location.hash === '#security') { await nextTick(); panel.value?.scrollIntoView({ block: 'start' }); panel.value?.focus({ preventScroll: true }) }
})
onUnmounted(() => { active = false; generation++; setup.value = null; recoveryCodes.value = []; qr.value = ''; password.value = ''; code.value = '' })
</script>

<template>
  <section ref="panel" tabindex="-1" aria-labelledby="mfa-title" class="settings-section">
    <div class="flex flex-wrap justify-between items-center gap-3"><h3 id="mfa-title" class="flex gap-2 items-center"><ShieldCheck :size="18" aria-hidden="true" class="text-good" /> Autentificare în doi pași</h3><button type="button" @click="error = ''; load()" :disabled="busy" class="link">Reîncarcă MFA</button></div>
    <p class="text-sm text-muted">Protejează loginul cu un cod din aplicația de autentificare. Tokenurile de citire Finance F# rămân valabile până le revoci.</p>
    <p v-if="error" role="alert" class="notice-bad">{{ error }}</p>
    <template v-if="status">
      <p class="text-sm font-semibold" :class="status.enabled ? 'text-good' : 'text-muted'">{{ status.enabled ? 'MFA este activată' : 'MFA este oprită' }}</p>
      <p v-if="!status.available" class="text-sm text-warn font-semibold">Configurarea autentificatorului este indisponibilă momentan. Dacă MFA este deja activată, codurile de recuperare rămân disponibile.</p>
      <div v-if="hasCodes" class="space-y-3 rounded-lg border border-line p-4">
        <h4 class="text-sm font-semibold">Salvează codurile de recuperare</h4>
        <p class="text-sm text-muted">Fiecare cod funcționează o singură dată. Nu le putem afișa din nou după închiderea acestui panou. Păstrează-le separat de telefon.</p>
        <button type="button" @click="revealed = !revealed" :aria-pressed="revealed" class="link">{{ revealed ? 'Ascunde codurile de recuperare' : 'Arată codurile de recuperare' }}</button>
        <textarea v-if="revealed" readonly aria-label="Coduri de recuperare MFA" :value="recoveryCodes.join('\n')" rows="10" spellcheck="false" :class="[field,'font-mono text-sm']" />
        <div class="flex flex-wrap gap-3"><button v-if="revealed" type="button" @click="copyCodes" class="link">Copiază codurile de recuperare</button><button type="button" @click="recoveryCodes = []; revealed = false" class="link">Am salvat codurile</button></div>
      </div>
      <form v-if="!status.enabled && !setup" @submit.prevent="start" class="space-y-3">
        <p v-if="status.pendingSetupId" class="text-sm text-warn font-semibold">Există o configurare nefinalizată. Poți reîncepe cu parola curentă; codul QR vechi va fi înlocuit.</p>
        <label class="label">Parola pentru configurarea MFA<input v-model="password" type="password" autocomplete="current-password" maxlength="128" required :disabled="busy || !status.available" :class="[field]" /></label>
        <button type="submit" :disabled="busy || !status.available" class="btn w-full">{{ busy ? 'Se pregătește…' : 'Configurează autentificatorul' }}</button>
      </form>
      <form v-if="setup" @submit.prevent="confirm" class="space-y-3">
        <p class="text-sm text-muted">Scanează codul QR într-o aplicație TOTP sau introdu cheia manual. Nu partaja codul QR ori cheia. Configurarea expiră în 10 minute.</p>
        <img v-if="qr" :src="qr" alt="Cod QR secret pentru configurarea autentificatorului" width="216" height="216" class="block mx-auto max-w-full" />
        <label class="label">Cheie manuală MFA<input :value="setup.secret" readonly aria-label="Cheie manuală MFA" spellcheck="false" class="field font-mono" /></label>
        <label class="label">Codul de confirmare MFA<input v-model="code" inputmode="numeric" autocomplete="one-time-code" pattern="[0-9]{6}" minlength="6" maxlength="6" required :disabled="busy" :class="[field,'text-center']" /></label>
        <button type="submit" :disabled="busy" class="btn w-full">Activează MFA</button>
        <button type="button" @click="cancel" :disabled="busy" class="link">Anulează configurarea MFA</button>
      </form>
      <template v-if="status.enabled">
        <p class="text-sm text-muted">{{ status.recoveryCodesRemaining }} coduri de recuperare nefolosite. Resetarea parolei prin email păstrează MFA.</p>
        <div v-if="!manage" class="flex flex-wrap gap-3"><button type="button" @click="manage = 'recovery'; error = ''; password = ''; code = ''" class="link">Înlocuiește codurile de recuperare</button><button type="button" @click="manage = 'disable'; error = ''; password = ''; code = ''" class="link-bad">Dezactivează MFA</button></div>
        <form v-else @submit.prevent="submitManagement" class="space-y-3">
          <h4 class="text-sm font-semibold">{{ manage === 'disable' ? 'Confirmă dezactivarea MFA' : 'Coduri de recuperare noi' }}</h4>
          <p class="text-sm text-muted">{{ manage === 'disable' ? 'Celelalte sesiuni web vor fi deconectate. Tokenurile Finance se păstrează.' : 'Codurile anterioare vor deveni invalide.' }}</p>
          <label class="label">Parola pentru modificarea MFA<input v-model="password" type="password" autocomplete="current-password" maxlength="128" required :disabled="busy" :class="[field]" /></label>
          <label class="label">Cod MFA sau cod de recuperare<input v-model="code" autocomplete="one-time-code" maxlength="30" required :disabled="busy" spellcheck="false" :class="[field]" /></label>
          <button type="submit" :disabled="busy" class="btn w-full">{{ manage === 'disable' ? 'Confirmă dezactivarea MFA' : 'Generează coduri noi' }}</button>
          <button type="button" @click="manage = ''; password = ''; code = ''" :disabled="busy" class="link">Anulează modificarea MFA</button>
        </form>
      </template>
    </template>
  </section>
</template>
