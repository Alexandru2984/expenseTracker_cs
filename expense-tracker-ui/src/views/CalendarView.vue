<script setup>
import { computed, inject, ref, watch } from 'vue'
import { Download, Smartphone } from 'lucide-vue-next'
import { reportsApi, subscriptionsApi } from '../api.js'
import { download } from '../lib/download.js'
import { addDays, daysInMonth, money, plural, thisMonth, today, weekday } from '../lib/format.js'
import { canceled } from '../lib/problem.js'
import { useAlive, useResource } from '../lib/resource.js'
import { toast } from '../lib/toast.js'
import CalendarFeedDialog from '../components/CalendarFeedDialog.vue'
import MonthStepper from '../components/MonthStepper.vue'

const { demo, revision, openEntry } = inject('workspace')
const alive = useAlive()
const month = ref(thisMonth()), selected = ref(today())
const calendar = useResource(signal => reportsApi.calendar(month.value, signal), 'Calendarul nu a putut fi încărcat.')
watch([month, revision], () => calendar.refresh(), { immediate: true })
watch(month, value => { selected.value = value === thisMonth() ? today() : `${value}-01` })

const kinds = { due: { label: 'De plătit', tone: 'text-pen', dot: 'bg-pen' }, overdue: { label: 'Scadență trecută', tone: 'text-bad', dot: 'bg-bad' }, trial: { label: 'Se încheie proba', tone: 'text-warn', dot: 'bg-warn' },
  goal: { label: 'Termen obiectiv', tone: 'text-warn', dot: 'bg-warn' }, expense: { label: 'Cheltuit', tone: 'text-muted', dot: 'bg-ink' }, income: { label: 'Încasat', tone: 'text-good', dot: 'bg-good' } }
const events = computed(() => calendar.data.value?.month === month.value ? calendar.data.value.events ?? [] : [])
const byDay = computed(() => { const map = new Map(); for (const e of events.value) { if (!map.has(e.date)) map.set(e.date, []); map.get(e.date).push(e) } return map })
const cells = computed(() => {
  const first = `${month.value}-01`, blank = (new Date(`${first}T12:00:00Z`).getUTCDay() + 6) % 7
  return [...Array(blank).fill(null), ...Array.from({ length: daysInMonth(month.value) }, (_, i) => addDays(first, i))]
})
const chosen = computed(() => byDay.value.get(selected.value) ?? [])
const due = computed(() => { const sums = new Map(); for (const e of events.value) if (e.type === 'due' || e.type === 'overdue') sums.set(e.currency, (sums.get(e.currency) ?? 0) + e.amount); return [...sums].map(([currency, amount]) => money(amount, currency)) })
const count = computed(() => events.value.filter(e => e.type === 'due' || e.type === 'overdue').length)
const describe = day => { const list = byDay.value.get(day) ?? []; return `${weekday(day)}${list.length ? `: ${plural(list.length, 'eveniment', 'evenimente')}` : ''}` }
const dots = day => [...new Set((byDay.value.get(day) ?? []).map(e => kinds[e.type]?.dot))].filter(Boolean).slice(0, 4)
const grid = ref(null)
function move(event, step) {
  const next = addDays(selected.value, step)
  if (!next.startsWith(month.value)) return
  event.preventDefault(); selected.value = next
  grid.value?.querySelector(`[data-day="${next}"]`)?.focus()
}
const exporting = ref(false), feed = ref(false)
async function exportCalendar() {
  if (exporting.value) return
  exporting.value = true
  try { const { data } = await subscriptionsApi.exportCalendar(); if (alive()) { download(data, 'abonamente.ics'); toast('Calendar descărcat.', 'success') } }
  catch (e) { if (alive() && !canceled(e)) toast('Calendarul nu a putut fi exportat.') }
  finally { exporting.value = false }
}
</script>

<template>
  <div class="flex flex-wrap items-center justify-between gap-4">
    <h1>Calendar</h1>
    <div v-if="!demo" class="flex flex-wrap gap-2">
      <button type="button" class="btn-line" @click="feed = true"><Smartphone :size="17" aria-hidden="true" /> Pune-l pe telefon</button>
      <button type="button" class="btn-line" :disabled="exporting" @click="exportCalendar"><Download :size="17" aria-hidden="true" /> {{ exporting ? 'Se exportă…' : 'Exportă .ics' }}</button>
    </div>
  </div>
  <CalendarFeedDialog v-if="feed" @close="feed = false" />
  <div class="flex flex-wrap items-center justify-between gap-x-8 gap-y-2 mt-6">
    <MonthStepper v-model="month" future />
    <p v-if="count">{{ plural(count, 'plată', 'plăți') }} de făcut: <strong class="num"><span class="mark">{{ due.join(' + ') }}</span></strong></p>
  </div>
  <div v-if="calendar.error.value" role="alert" class="notice-bad mt-6 flex flex-wrap items-center justify-between gap-3">{{ calendar.error.value }} <button type="button" class="underline underline-offset-4 min-h-11" @click="calendar.refresh()">Reîncearcă</button></div>

  <div class="grid xl:grid-cols-[minmax(0,2fr)_minmax(0,1fr)] gap-x-12 gap-y-10 mt-6">
    <div ref="grid" role="group" aria-label="Zilele lunii" :aria-busy="calendar.loading.value" @keydown.left="move($event, -1)" @keydown.right="move($event, 1)" @keydown.up="move($event, -7)" @keydown.down="move($event, 7)">
      <div class="grid grid-cols-7 text-center hint pb-2" aria-hidden="true"><span v-for="day in ['lu', 'ma', 'mi', 'jo', 'vi', 'sâ', 'du']" :key="day">{{ day }}</span></div>
      <div class="grid grid-cols-7 border-t border-l border-line">
        <template v-for="(day, index) in cells" :key="day ?? `gol-${index}`">
          <span v-if="!day" class="border-b border-r border-line bg-soft/50" />
          <button v-else type="button" :data-day="day" :aria-pressed="selected === day" :aria-current="day === today() ? 'date' : undefined" :aria-label="describe(day)" class="relative border-b border-r border-line min-h-14 sm:min-h-24 p-1 sm:p-2 text-left align-top flex flex-col hover:bg-soft focus-visible:z-10" :class="selected === day && 'bg-pen-soft'" @click="selected = day">
            <span class="relative inline-flex w-7 h-7 items-center justify-center text-sm num font-semibold">{{ Number(day.slice(8)) }}
              <svg v-if="day === today()" viewBox="0 0 40 40" class="absolute -inset-1 text-pen" aria-hidden="true"><path d="M31 9C24 2 9 4 6 16s6 20 17 19 15-15 9-22S13 4 9 9" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" /></svg>
            </span>
            <span class="flex sm:hidden gap-1 mt-auto pl-1.5 pb-0.5"><span v-for="dot in dots(day)" :key="dot" class="w-1.5 h-1.5 rounded-full" :class="dot" /></span>
            <span class="hidden sm:block mt-1 space-y-0.5 text-xs"><span v-for="(event, i) in (byDay.get(day) ?? []).slice(0, 2)" :key="i" class="block truncate font-semibold" :class="kinds[event.type]?.tone">{{ event.title }}</span><span v-if="(byDay.get(day) ?? []).length > 2" class="block text-muted">încă {{ byDay.get(day).length - 2 }}</span></span>
          </button>
        </template>
      </div>
    </div>
    <section aria-labelledby="day-title" aria-live="polite">
      <h2 id="day-title" class="first-letter:uppercase">{{ weekday(selected) }}</h2>
      <ul v-if="chosen.length" class="rows mt-4"><li v-for="(event, i) in chosen" :key="i" class="flex items-center justify-between gap-4 py-3"><span class="min-w-0"><span class="block font-semibold">{{ event.title }}</span><span class="text-xs" :class="kinds[event.type]?.tone">{{ kinds[event.type]?.label }}</span></span><span v-if="event.amount" class="num font-bold whitespace-nowrap">{{ money(event.amount, event.currency) }}</span></li></ul>
      <p v-else class="text-muted mt-3">Nimic în ziua aceasta.</p>
      <button v-if="selected <= today()" type="button" class="btn-line mt-4" @click="openEntry(null, { occurredOn: selected })">Adaugă o cheltuială aici</button>
      <p v-if="calendar.data.value?.truncated" class="hint mt-4">Luna are peste 2000 de evenimente; sunt afișate primele.</p>
    </section>
  </div>
</template>
