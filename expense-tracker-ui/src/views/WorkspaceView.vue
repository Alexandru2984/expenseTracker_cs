<script setup>
import { computed, defineAsyncComponent, inject, nextTick, onMounted, onUnmounted, provide, ref, watch } from 'vue'
import { Command, Ellipsis, LogOut, Moon, Plus, Settings, Sun } from 'lucide-vue-next'
import { accountApi, authApi, subscriptionsApi } from '../api.js'
import { clearHash, go, settingsRequested, view, views } from '../lib/route.js'
import { useAlive } from '../lib/resource.js'
import { canceled, problem } from '../lib/problem.js'
import { toast } from '../lib/toast.js'
import BaseDialog from '../components/BaseDialog.vue'
import BrandMark from '../components/BrandMark.vue'
import CommandPalette from '../components/CommandPalette.vue'
import ConfirmModal from '../components/ConfirmModal.vue'
import EntryDialog from '../components/EntryDialog.vue'
import PayDialog from '../components/PayDialog.vue'
import SubscriptionForm from '../components/SubscriptionForm.vue'
import HomeView from './HomeView.vue'
import ExpensesView from './ExpensesView.vue'
import SubscriptionsView from './SubscriptionsView.vue'
import CalendarView from './CalendarView.vue'
import PlanView from './PlanView.vue'
import ReportsView from './ReportsView.vue'

const loadSettings = () => import('../components/AccountSettings.vue')
const AccountSettings = defineAsyncComponent(loadSettings)
const screens = { acasa: HomeView, cheltuieli: ExpensesView, abonamente: SubscriptionsView, calendar: CalendarView, planificare: PlanView, rapoarte: ReportsView }

const props = defineProps({ username: { type: String, required: true }, demo: Boolean }) // The demo has no account, so no settings and no session.
const emit = defineEmits(['signed-out'])
const { isDark, toggleTheme } = inject('theme')
const alive = useAlive()

// Shared by several views: what the subscriptions add up to and what comes next.
const account = ref(null), summary = ref(null), insights = ref(null), overviewError = ref('')
const revision = ref(0)
let newest = 0
async function loadOverview() {
  const current = ++newest
  overviewError.value = ''
  try {
    const [totals, analysis] = await Promise.all([subscriptionsApi.getSummary(), subscriptionsApi.getInsights()])
    if (alive() && current === newest) { summary.value = totals.data; insights.value = analysis.data }
  } catch (e) {
    if (alive() && current === newest && !canceled(e) && e.response?.status !== 401) overviewError.value = 'Datele nu au putut fi actualizate. Reîncearcă încărcarea.'
  }
}
async function loadAccount() {
  try { const { data } = await accountApi.get(); if (alive()) account.value = data }
  catch { /* The request interceptor handles an expired session. */ }
}
/** Call after anything that changes money: every open view reloads from the server. */
async function changed() { revision.value++; await loadOverview() }

const confirming = ref(null)
function confirm(message, confirmLabel = 'Confirmă') {
  confirming.value?.resolve(false)
  return new Promise(resolve => { confirming.value = { message, confirmLabel, resolve } })
}
function answer(value) { confirming.value?.resolve(value); confirming.value = null }

const entryForm = ref(null), payment = ref(null), subscriptionForm = ref(null), saving = ref(false), reviewing = ref(false)
function openEntry(entry = null, preset = {}) { entryForm.value = { entry, preset } }
function openPayment(value) { payment.value = value }
function openSubscription(item = null, initial = null) { if (!saving.value) subscriptionForm.value = { item, initial } }
async function reviewSubscription(id) {
  if (reviewing.value) return
  reviewing.value = true
  try { const { data } = await subscriptionsApi.getById(id); if (alive()) openSubscription(data) }
  catch (e) { if (alive() && !canceled(e)) toast(problem(e, 'Abonamentul nu a putut fi deschis. Reîncearcă.')) }
  finally { reviewing.value = false }
}
async function saveSubscription(payload) {
  if (saving.value) return
  saving.value = true
  const { item } = subscriptionForm.value
  try {
    if (item) await subscriptionsApi.update(item.id, { ...payload, expectedUpdatedAt: item.updatedAt })
    else await subscriptionsApi.create(payload)
    if (!alive()) return
    subscriptionForm.value = null
    await changed()
    if (alive()) toast(item ? 'Abonament actualizat.' : 'Abonament adăugat.', 'success')
  } catch (e) {
    if (!alive() || canceled(e)) return
    toast(problem(e, 'Eroare la salvare. Datele introduse au fost păstrate.'))
    if (e.response?.status === 409) changed()
  } finally { saving.value = false }
}

const showSettings = ref(false), showMore = ref(false), showPalette = ref(false), leaving = ref(false)
watch(settingsRequested, value => { if (value && !props.demo) showSettings.value = true }, { immediate: true })
function closeSettings() { showSettings.value = false; if (settingsRequested.value) clearHash(); loadAccount() }
async function logout() {
  if (leaving.value) return
  leaving.value = true
  try { await authApi.logout(); if (alive()) emit('signed-out') }
  catch (e) { if (alive() && !canceled(e)) toast('Deconectarea nu a putut fi confirmată. Reîncearcă.') }
  finally { leaving.value = false }
}
const main = ref(null)
watch(view, async () => { showMore.value = false; await nextTick(); window.scrollTo(0, 0); main.value?.focus({ preventScroll: true }) })

const actions = computed(() => [
  { label: 'Adaugă o cheltuială', hint: 'N', run: () => openEntry() },
  { label: 'Adaugă un venit', run: () => openEntry(null, { kind: 'Income' }) },
  { label: 'Adaugă un abonament', run: () => { go('abonamente'); openSubscription() } },
  ...views.map(v => ({ label: `Mergi la ${v.label}`, run: () => go(v.id) })),
  { label: isDark.value ? 'Treci pe tema luminoasă' : 'Treci pe tema întunecată', run: toggleTheme },
  ...props.demo ? [{ label: 'Creează un cont', run: () => { location.href = '/#cont-nou' } }]
    : [{ label: 'Setări cont', run: () => { showSettings.value = true } }, { label: 'Ieșire din cont', run: logout }]
])
function onKey(event) {
  if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 'k') { event.preventDefault(); showPalette.value = !showPalette.value; return }
  const typing = event.target.closest?.('input, textarea, select, [contenteditable], [role="dialog"]')
  if (event.key.toLowerCase() === 'n' && !typing && !event.ctrlKey && !event.metaKey && !event.altKey && !document.querySelector('[role="dialog"]')) { event.preventDefault(); openEntry() }
}
onMounted(() => {
  window.addEventListener('keydown', onKey); loadOverview(); loadAccount()
  // Fetched ahead of time, so an open tab still has it after a new version is released.
  if (!props.demo) setTimeout(() => loadSettings().catch(() => { /* Tried again when it is opened. */ }), 2000)
  // Home-screen shortcuts open the app with ?add=…; the address is cleaned so a reload does not repeat it.
  const add = new URLSearchParams(location.search).get('add')
  if (add) { history.replaceState(null, '', location.pathname + location.hash); if (add === 'cheltuiala') openEntry(); if (add === 'abonament') openSubscription() }
})
onUnmounted(() => { newest++; window.removeEventListener('keydown', onKey); confirming.value?.resolve(false) })

provide('workspace', { alive, demo: props.demo, username: props.username, account, summary, insights, overviewError, revision, reviewing, loadOverview, changed, confirm, openEntry, openPayment, openSubscription, reviewSubscription, openSettings: () => { showSettings.value = true } })
const tabs = views.filter(v => ['acasa', 'cheltuieli', 'abonamente'].includes(v.id)), rest = views.filter(v => !tabs.includes(v))
</script>

<template>
  <div class="lg:grid lg:grid-cols-[15rem_minmax(0,1fr)] min-h-screen">
    <a href="#continut" class="sr-only focus:not-sr-only focus:fixed focus:z-50 focus:top-2 focus:left-2 btn" @click.prevent="main?.focus()">Sari la conținut</a>

    <nav aria-label="Navigare principală" class="hidden lg:flex flex-col gap-1 sticky top-0 h-screen border-r border-line px-4 py-6">
      <p class="flex items-center gap-2.5 px-2 mb-6 font-bold"><BrandMark /> Expense Tracker</p>
      <button type="button" class="btn mb-4" @click="openEntry()"><Plus :size="18" aria-hidden="true" /> Adaugă cheltuială</button>
      <a v-for="item in views" :key="item.id" :href="item.hash" :aria-current="view.id === item.id ? 'page' : undefined" class="flex items-center gap-3 min-h-11 px-3 rounded-lg text-sm font-semibold" :class="view.id === item.id ? 'bg-ink text-bg' : 'text-muted hover:bg-soft hover:text-ink'">
        <component :is="item.icon" :size="18" aria-hidden="true" /> {{ item.label }}
      </a>
      <div class="mt-auto space-y-1 border-t border-line pt-4">
        <p class="hint truncate px-3 pb-1">{{ demo ? 'Demo, fără cont' : `Conectat ca ${username}` }}</p>
        <button type="button" class="flex w-full items-center gap-3 min-h-11 px-3 rounded-lg text-sm font-semibold text-muted hover:bg-soft hover:text-ink" @click="showPalette = true"><Command :size="18" aria-hidden="true" /> <span class="whitespace-nowrap">Caută o acțiune</span> <kbd class="ml-auto text-xs font-sans whitespace-nowrap">Ctrl K</kbd></button>
        <button type="button" class="flex w-full items-center gap-3 min-h-11 px-3 rounded-lg text-sm font-semibold text-muted hover:bg-soft hover:text-ink" @click="toggleTheme"><component :is="isDark ? Sun : Moon" :size="18" aria-hidden="true" /> {{ isDark ? 'Tema luminoasă' : 'Tema întunecată' }}</button>
        <a v-if="demo" href="/" class="flex w-full items-center gap-3 min-h-11 px-3 rounded-lg text-sm font-semibold text-muted hover:bg-soft hover:text-ink"><LogOut :size="18" aria-hidden="true" /> Închide demo-ul</a>
        <button v-if="!demo" type="button" class="flex w-full items-center gap-3 min-h-11 px-3 rounded-lg text-sm font-semibold text-muted hover:bg-soft hover:text-ink" @click="showSettings = true"><Settings :size="18" class="shrink-0" aria-hidden="true" /> Setări cont</button>
        <button v-if="!demo" type="button" :disabled="leaving" class="flex w-full items-center gap-3 min-h-11 px-3 rounded-lg text-sm font-semibold text-muted hover:bg-soft hover:text-ink disabled:opacity-50" @click="logout"><LogOut :size="18" aria-hidden="true" /> {{ leaving ? 'Se închide…' : 'Ieșire' }}</button>
      </div>
    </nav>

    <div class="min-w-0">
      <header class="lg:hidden sticky top-0 z-30 bg-bg border-b border-line flex items-center justify-between gap-3 pl-4 pr-2 h-14">
        <p class="flex items-center gap-2 font-bold"><BrandMark /> Expense Tracker</p>
        <a v-if="demo" href="/" class="btn-icon" aria-label="Închide demo-ul"><LogOut :size="21" aria-hidden="true" /></a>
        <button v-else type="button" class="btn-icon" aria-label="Setări cont" @click="showSettings = true"><Settings :size="21" aria-hidden="true" /></button>
      </header>
      <main id="continut" ref="main" tabindex="-1" class="max-w-page mx-auto px-4 sm:px-8 lg:px-12 pt-7 lg:pt-12 pb-32 lg:pb-16 outline-none">
        <p v-if="demo" class="notice mb-8 !py-2.5 flex flex-wrap items-center justify-between gap-x-6"><span><strong>Datele sunt inventate.</strong> Totul dispare când închizi pagina.</span> <a href="/#cont-nou" class="link">Creează cont gratuit</a></p>
        <div v-if="overviewError" role="alert" class="notice-bad mb-6 flex flex-wrap items-center justify-between gap-3">{{ overviewError }} <button type="button" class="underline underline-offset-4 min-h-11" @click="changed">Reîncearcă</button></div>
        <div v-if="account?.email && !account.emailVerified" class="notice-warn mb-6 flex flex-wrap items-center justify-between gap-x-4">Adresa ta de email nu este verificată. <button type="button" class="underline underline-offset-4 min-h-11" @click="showSettings = true">Verifică acum</button></div>
        <component :is="screens[view.id]" />
      </main>
    </div>

    <nav aria-label="Navigare mobilă" class="lg:hidden fixed z-30 bottom-0 inset-x-0 bg-bg border-t border-line flex justify-between items-end px-2 min-[360px]:px-4 sm:justify-evenly pt-1.5 pb-[max(0.375rem,env(safe-area-inset-bottom))]">
      <template v-for="(item, index) in tabs" :key="item.id">
        <button v-if="index === 2" type="button" aria-label="Adaugă cheltuială" class="mb-1 w-12 h-12 rounded-full bg-pen text-on-pen flex items-center justify-center" @click="openEntry()"><Plus :size="24" aria-hidden="true" /></button>
        <a :href="item.hash" :aria-current="view.id === item.id ? 'page' : undefined" class="tab" :class="view.id === item.id ? 'font-bold text-ink' : 'font-semibold text-muted'"><component :is="item.icon" :size="21" aria-hidden="true" />{{ item.label }}</a>
      </template>
      <button type="button" class="tab" :class="rest.includes(view) ? 'font-bold text-ink' : 'font-semibold text-muted'" aria-haspopup="dialog" @click="showMore = true"><Ellipsis :size="21" aria-hidden="true" />Mai mult</button>
    </nav>

    <BaseDialog v-if="showMore" title="Mai mult" @close="showMore = false">
      <ul class="rows">
        <li v-for="item in rest" :key="item.id"><a :href="item.hash" class="flex items-center gap-3 min-h-14 font-semibold" @click="showMore = false"><component :is="item.icon" :size="20" aria-hidden="true" /> {{ item.label }}</a></li>
        <li><button type="button" class="flex w-full items-center gap-3 min-h-14 font-semibold" @click="toggleTheme"><component :is="isDark ? Sun : Moon" :size="20" aria-hidden="true" /> {{ isDark ? 'Tema luminoasă' : 'Tema întunecată' }}</button></li>
        <li><button type="button" class="flex w-full items-center gap-3 min-h-14 font-semibold" @click="showMore = false; showPalette = true"><Command :size="20" aria-hidden="true" /> Caută o acțiune</button></li>
        <li v-if="demo"><a href="/" class="flex items-center gap-3 min-h-14 font-semibold"><LogOut :size="20" aria-hidden="true" /> Închide demo-ul</a></li>
        <li v-else><button type="button" :disabled="leaving" class="flex w-full items-center gap-3 min-h-14 font-semibold disabled:opacity-50" @click="logout"><LogOut :size="20" aria-hidden="true" /> {{ leaving ? 'Se închide…' : 'Ieșire' }}</button></li>
      </ul>
    </BaseDialog>
    <CommandPalette v-if="showPalette" :actions="actions" @close="showPalette = false" />
    <EntryDialog v-if="entryForm" :entry="entryForm.entry" :preset="entryForm.preset" @close="entryForm = null" />
    <PayDialog v-if="payment" :payment="payment" @close="payment = null" />
    <SubscriptionForm v-if="subscriptionForm" :editing-item="subscriptionForm.item" :initial-item="subscriptionForm.initial" :busy="saving" @submit="saveSubscription" @cancel="subscriptionForm = null" />
    <AccountSettings v-if="showSettings" @close="closeSettings" @logout="emit('signed-out')" @toast="toast" />
    <ConfirmModal v-if="confirming" :message="confirming.message" :confirm-label="confirming.confirmLabel" @confirm="answer(true)" @cancel="answer(false)" />
  </div>
</template>
