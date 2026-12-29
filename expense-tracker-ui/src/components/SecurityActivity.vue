<script setup>
import { computed, onMounted, ref } from 'vue'
import { accountApi } from '../api.js'
import { stamp } from '../lib/format.js'
import { useResource } from '../lib/resource.js'

const labels = { SignIn: 'Conectare', NewBrowserSignIn: 'Conectare dintr-un browser nou', SignInBlocked: 'Conectări blocate după prea multe încercări greșite', PasswordChanged: 'Parolă schimbată', PasswordReset: 'Parolă resetată prin email',
  EmailChanged: 'Adresă de email schimbată', MfaEnabled: 'Verificare în doi pași activată', MfaDisabled: 'Verificare în doi pași oprită', RecoveryCodesReplaced: 'Coduri de recuperare înlocuite', FinanceTokenCreated: 'Token Finance creat', SignedOutEverywhere: 'Toate dispozitivele au fost deconectate',
  PasskeyAdded: 'Cheie de acces adăugată', PasskeyRemoved: 'Cheie de acces ștearsă', CalendarLinkCreated: 'Link de calendar creat' }
const watched = new Set(['NewBrowserSignIn', 'SignInBlocked', 'PasswordReset', 'EmailChanged', 'MfaDisabled', 'PasskeyAdded'])
const events = useResource(() => accountApi.securityEvents(), 'Activitatea nu a putut fi încărcată.')
const all = ref(false), list = computed(() => Array.isArray(events.data.value) ? events.data.value : [])
onMounted(() => events.refresh())
</script>

<template>
  <section aria-labelledby="activity-title" class="settings-section">
    <h3 id="activity-title">Activitate de securitate</h3>
    <p class="text-sm text-muted">Ce s-a întâmplat cu accesul la cont în ultimele 180 de zile. Nu păstrăm adresa IP.</p>
    <p v-if="events.error.value" role="alert" class="notice-bad">{{ events.error.value }} <button type="button" class="underline underline-offset-4" @click="events.refresh()">Reîncearcă</button></p>
    <p v-else-if="events.data.value && !list.length" class="text-sm text-muted">Încă nu există evenimente înregistrate.</p>
    <ul v-if="list.length" class="rows text-sm"><li v-for="event in list.slice(0, all ? 50 : 5)" :key="event.id" class="py-2.5"><span class="block" :class="watched.has(event.kind) ? 'font-bold' : 'font-semibold'">{{ labels[event.kind] ?? 'Eveniment de securitate' }}</span><span class="hint">{{ stamp(event.occurredAt) }}<template v-if="event.device">, {{ event.device }}</template></span></li></ul>
    <button v-if="list.length > 5" type="button" class="link" :aria-expanded="all" @click="all = !all">{{ all ? 'Arată mai puține' : `Arată toate (${list.length})` }}</button>
  </section>
</template>
