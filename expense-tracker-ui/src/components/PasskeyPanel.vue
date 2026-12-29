<script setup>
import { onMounted, onUnmounted, ref } from 'vue'
import { KeyRound } from 'lucide-vue-next'
import { passkeysApi } from '../api.js'
import { stamp } from '../lib/format.js'
import { createPasskey, passkeyProblem, passkeysSupported } from '../lib/passkeys.js'
import { problem } from '../lib/problem.js'
import { useAlive, useResource } from '../lib/resource.js'

const props = defineProps({ mfaEnabled: Boolean })
const emit = defineEmits(['toast', 'changed'])
const alive = useAlive(), supported = passkeysSupported()
const keys = useResource(() => passkeysApi.list(), 'Cheile de acces nu au putut fi încărcate.')
const adding = ref(false), name = ref(''), password = ref(''), code = ref(''), busy = ref(false), error = ref(''), removing = ref('')
let prompt
onMounted(() => keys.refresh())
onUnmounted(() => prompt?.abort())

function close() { adding.value = false; name.value = ''; password.value = ''; code.value = ''; error.value = '' }
async function add() {
  if (busy.value) return
  busy.value = true; error.value = ''; prompt = new AbortController()
  try {
    const { data } = await passkeysApi.options({ currentPassword: password.value, ...(props.mfaEnabled ? { code: code.value.trim() } : {}) })
    const credential = await createPasskey(data.publicKey, prompt.signal)
    await passkeysApi.register({ id: data.id, name: name.value.trim(), credential })
    if (!alive()) return
    close(); await keys.refresh(); emit('changed'); emit('toast', 'Cheie de acces adăugată. Parola rămâne valabilă.', 'success')
  } catch (e) { if (alive()) error.value = passkeyProblem(e) ?? problem(e, 'Cheia de acces nu a putut fi adăugată.') }
  finally { if (alive()) { busy.value = false; code.value = '' } } // An MFA code works once.
}
async function remove(key) {
  if (busy.value) return
  busy.value = true; error.value = ''
  try {
    await passkeysApi.remove(key.id)
    if (!alive()) return
    removing.value = ''; await keys.refresh(); emit('changed'); emit('toast', 'Cheie de acces ștearsă. O poți elimina și din dispozitiv.', 'success')
  } catch (e) { if (alive()) error.value = problem(e, 'Cheia de acces nu a putut fi ștearsă.') }
  finally { if (alive()) busy.value = false }
}
</script>

<template>
  <section aria-labelledby="passkeys-title" class="settings-section">
    <h3 id="passkeys-title" class="flex gap-2 items-center"><KeyRound :size="18" aria-hidden="true" /> Chei de acces (passkeys)</h3>
    <p class="text-sm text-muted">Opțional. Intri în cont cu amprenta, fața sau PIN-ul dispozitivului, fără parolă și fără cod MFA. Parola rămâne valabilă.</p>
    <p v-if="keys.error.value" role="alert" class="notice-bad">{{ keys.error.value }} <button type="button" class="underline underline-offset-4" @click="keys.refresh()">Reîncearcă</button></p>
    <p v-if="error" role="alert" class="notice-bad">{{ error }}</p>
    <template v-if="keys.data.value">
      <ul v-if="keys.data.value.items.length" class="rows text-sm" aria-label="Chei de acces">
        <li v-for="key in keys.data.value.items" :key="key.id" class="flex items-center justify-between gap-4 py-2.5">
          <span class="min-w-0"><span class="block font-semibold break-words">{{ key.name }}</span><span class="hint">{{ key.lastUsedAt ? `Folosită ${stamp(key.lastUsedAt)}` : `Adăugată ${stamp(key.createdAt)}, nefolosită încă` }}</span></span>
          <span v-if="removing === key.id" class="flex flex-wrap justify-end gap-x-4"><button type="button" class="link-bad" :disabled="busy" @click="remove(key)">Confirmă ștergerea</button><button type="button" class="link" :disabled="busy" @click="removing = ''">Renunță</button></span>
          <button v-else type="button" class="link-bad" :disabled="busy" :aria-label="`Șterge cheia ${key.name}`" @click="removing = key.id">Șterge</button>
        </li>
      </ul>
      <p v-if="!keys.data.value.available" class="text-sm text-muted">Cheile de acces nu sunt disponibile momentan.</p>
      <p v-else-if="!supported" class="text-sm text-muted">Browserul acesta nu poate crea chei de acces.</p>
      <button v-else-if="!adding" type="button" class="btn-line w-full" @click="adding = true">Adaugă o cheie de acces</button>
      <form v-else class="space-y-3" @submit.prevent="add">
        <label class="label">Nume (opțional)<input v-model="name" maxlength="60" autocomplete="off" placeholder="Telefonul meu" class="field" :disabled="busy" /></label>
        <label class="label">Parola pentru cheia de acces<input v-model="password" type="password" autocomplete="current-password" required maxlength="128" class="field" :disabled="busy" /></label>
        <label v-if="mfaEnabled" class="label">Cod MFA sau de recuperare<input v-model="code" autocomplete="one-time-code" aria-label="Cod MFA pentru cheia de acces" required maxlength="30" spellcheck="false" class="field" :disabled="busy" /></label>
        <button type="submit" class="btn w-full" :disabled="busy">{{ busy ? 'Urmează pașii din browser…' : 'Continuă' }}</button>
        <button type="button" class="link" :disabled="busy" @click="close">Renunță la cheia de acces</button>
      </form>
    </template>
  </section>
</template>
