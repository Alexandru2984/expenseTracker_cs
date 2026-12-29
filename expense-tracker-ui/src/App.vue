<script setup>
import { onMounted, onUnmounted, provide, ref, watch } from 'vue'
import { advanceApiSession, authApi } from './api.js'
import { clearHash, settingsRequested } from './lib/route.js'
import { clearToasts, toast } from './lib/toast.js'
import LandingView from './views/LandingView.vue'
import ToastStack from './components/ToastStack.vue'
import WorkspaceView from './views/WorkspaceView.vue'

function stored(key) { try { return localStorage.getItem(key) } catch { return null } }
function store(key, value) { try { value === null ? localStorage.removeItem(key) : localStorage.setItem(key, value) } catch { /* The choice lasts for this visit. */ } }

const isDark = ref(stored('theme') ? stored('theme') === 'dark' : window.matchMedia('(prefers-color-scheme: dark)').matches)
watch(isDark, value => {
  document.documentElement.classList.toggle('dark', value)
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', value ? '#14181d' : '#ffffff')
}, { immediate: true })
function toggleTheme() { isDark.value = !isDark.value; store('theme', isDark.value ? 'dark' : 'light') }
provide('theme', { isDark, toggleTheme })

// The workspace holds everything private. A new key for every session throws all of it away at once.
const username = ref(''), session = ref(0), ready = ref(false), offline = ref(false)
const returning = ref(stored('returning') === '1')
watch(username, value => document.querySelector('meta[name="robots"]')?.setAttribute('content', value ? 'noindex,nofollow' : 'index,follow'), { immediate: true })

function signIn(data) {
  if (!/^[A-F0-9]{64}$/.test(data.accountContext ?? '')) throw new Error('Identitatea sesiunii nu a putut fi verificată. Reîncarcă pagina.')
  advanceApiSession(data.accountContext)
  session.value++; username.value = data.username; ready.value = true; returning.value = true
  store('returning', '1')
}
function signOut() {
  advanceApiSession()
  session.value++; username.value = ''; returning.value = false
  store('returning', null)
  clearToasts()
}
async function discover() {
  const expected = session.value
  offline.value = false
  try { const { data } = await authApi.me(); if (expected === session.value) signIn(data) }
  catch (e) {
    if (expected !== session.value) return
    // No answer at all says nothing about the session, so the sign-in page would be misleading.
    username.value = ''; offline.value = returning.value && !e.response; ready.value = true
  }
}
const onOnline = () => { if (offline.value) discover() }
function onBoundary() { signOut(); ready.value = false; discover() }
function onDeleted() {
  signOut()
  if (settingsRequested.value) clearHash()
  toast('Contul și datele din baza activă au fost șterse.', 'success')
}
onMounted(() => {
  window.addEventListener('online', onOnline)
  window.addEventListener('auth:logout', signOut); window.addEventListener('account:deleted', onDeleted); window.addEventListener('auth:boundary', onBoundary)
  discover()
})
onUnmounted(() => {
  window.removeEventListener('online', onOnline)
  window.removeEventListener('auth:logout', signOut); window.removeEventListener('account:deleted', onDeleted); window.removeEventListener('auth:boundary', onBoundary)
})
</script>

<template>
  <WorkspaceView v-if="username" :key="session" :username="username" @signed-out="signOut" />
  <div v-else-if="!ready && returning" class="min-h-screen flex items-center justify-center" role="status">Se încarcă…</div>
  <main v-else-if="offline" class="min-h-screen flex items-center justify-center p-6"><div class="max-w-sm">
    <h1>Nu ne putem conecta</h1>
    <p class="mt-3">Verifică internetul. Datele tale sunt în cont și apar imediat ce revine conexiunea.</p>
    <button type="button" class="btn mt-6" @click="discover">Reîncearcă</button>
  </div></main>
  <LandingView v-else @login="signIn" />
  <ToastStack />
</template>
