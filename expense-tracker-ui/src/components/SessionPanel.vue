<script setup>
import { onMounted, ref } from 'vue'
import { accountApi } from '../api.js'
import { stamp } from '../lib/format.js'
const emit = defineEmits(['toast', 'logout'])
const sessions = ref([])
const busy = ref(false)
const failed = ref(false)
async function load() {
  failed.value = false
  try { const response = await accountApi.sessions(); sessions.value = Array.isArray(response.data) ? response.data : [] }
  catch { failed.value = true }
}
async function revoke(session) {
  if (busy.value) return
  busy.value = true
  try {
    await accountApi.revokeSession(session.id)
    if (session.isCurrent) emit('logout')
    else { await load(); emit('toast', 'Sesiunea a fost revocată.', 'success') }
  } catch { emit('toast', 'Sesiunea nu a putut fi revocată.') }
  finally { busy.value = false }
}
onMounted(load)

</script>

<template>
  <section aria-labelledby="sessions-title" class="settings-section">
    <h3 id="sessions-title">Sesiuni active</h3>
    <p class="text-sm text-muted">Dispozitivele pe care ești conectat. Dacă nu recunoști unul, deconectează-l și schimbă parola.</p>
    <button v-if="failed" type="button" class="link" @click="load">Reîncearcă încărcarea sesiunilor</button>
    <ul v-if="sessions.length" class="rows">
      <li v-for="session in sessions" :key="session.id" class="py-3 flex flex-wrap justify-between gap-x-3 items-center">
        <div class="min-w-0 text-sm"><p class="font-bold">{{ session.device || 'Dispozitiv necunoscut' }}<span v-if="session.isCurrent" class="text-good"> (acesta)</span></p><p class="hint mt-0.5">Conectat {{ stamp(session.startedAt ?? session.createdAt) }}. Folosit ultima dată {{ stamp(session.createdAt) }}.</p></div>
        <button type="button" class="link-bad" :disabled="busy" :aria-label="session.isCurrent ? 'Deconectează sesiunea curentă' : `Deconectează sesiunea din ${stamp(session.createdAt)}`" @click="revoke(session)">Deconectează</button>
      </li>
    </ul>
  </section>
</template>
