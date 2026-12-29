import { addDays, daysBetween } from '../lib/format.js'
import { monthsAfter } from './server.js'

// A year of invented money that always ends today. The same day always gives the same amounts.

const amount = (from, to, seed) => from + Math.round((Math.sin(seed * 12.9898) + 1) / 2 * (to - from) * 10) / 10
// Every how many days, on which of them, and what it costs.
const habits = [
  [4, 0, ['Lidl', 'Kaufland', 'Piață', 'Mega Image'], 'Mâncare', 70, 190], [3, 1, ['Cafea'], 'Restaurante', 12, 19], [9, 3, ['Prânz la birou'], 'Restaurante', 36, 52],
  [13, 5, ['Pizza cu prietenii', 'Cină în oraș'], 'Restaurante', 75, 160], [6, 2, ['Uber'], 'Transport', 16, 38], [23, 7, ['Farmacie'], 'Sănătate', 35, 95],
  [19, 4, ['Cinema', 'Bilete la teatru'], 'Timp liber', 58, 130], [29, 9, ['Decathlon', 'Haine'], 'Cumpărături', 110, 320], [41, 20, ['Cadou'], 'Cadouri', 80, 180]
]
// The day of the month. Heating makes the winter bill larger.
const bills = [
  [3, 'Chirie', 'Locuință', () => 1800], [12, 'Benzină', 'Transport', month => amount(210, 290, month)],
  [18, 'Curent și gaze', 'Utilități', month => amount(150, 190, month) + ([11, 12, 1, 2, 3].includes(month) ? 170 : 0)], [24, 'Întreținere', 'Utilități', month => amount(180, 240, month + 5)]
]

export function demoData(today) {
  const transactions = [], subscriptions = [], priceChanges = [], start = monthsAfter(today, -12), created = `${start}T08:00:00Z`
  let count = 0
  const id = () => `00000000-0000-4000-8000-${String(++count).padStart(12, '0')}`
  const add = (occurredOn, title, category, cost, { kind = 'Expense', currency = 'RON', subscriptionId = null, note = '' } = {}) =>
    transactions.push({ id: id(), kind, title, amount: Math.round(cost * 100) / 100, currency, category, occurredOn, note, subscriptionId, version: id(), createdAt: `${occurredOn}T12:00:00Z` })

  for (let day = start; day <= today; day = addDays(day, 1)) {
    const index = daysBetween('2000-01-01', day), month = Number(day.slice(5, 7)), date = Number(day.slice(8))
    if (date === 10) add(day, 'Salariu', 'Salariu', 7200, { kind: 'Income' })
    if (date === 26 && month % 3 === 0) add(day, 'Proiect freelance', 'Freelancing', 1400, { kind: 'Income' })
    for (const [on, title, category, cost] of bills) if (date === on) add(day, title, category, cost(month))
    for (const [every, on, titles, category, from, to] of habits) if (index % every === on) add(day, titles[Math.floor(index / every) % titles.length], category, amount(from, to, index))
  }
  add(addDays(today, -44), 'Cazare Viena', 'Călătorii', 186, { currency: 'EUR', note: 'Două nopți' })
  if (!transactions.some(e => e.occurredOn === today && e.kind === 'Expense')) add(today, 'Cafea', 'Restaurante', 14.5)

  function subscribe(name, category, cost, inDays, { currency = 'RON', billingPeriod = 'Monthly', isActive = true, paid = 12, before, details } = {}) {
    const nextBillingDate = addDays(today, inDays)
    const item = { id: id(), name, cost, currency, billingPeriod, nextBillingDate, category, isActive, autoRecord: false, billingDay: 0, details: { notes: '', providerUrl: '', trialEndsOn: null, ...details }, createdAt: created, updatedAt: created }
    subscriptions.push(item)
    for (let i = 1; i <= paid; i++) {
      const paidOn = monthsAfter(nextBillingDate, -i)
      if (paidOn >= start && paidOn <= today) add(paidOn, name, category, before && i > 4 ? before : cost, { currency, subscriptionId: item.id })
    }
    if (before) priceChanges.push({ id: id(), subscriptionId: item.id, changedAt: `${monthsAfter(today, -4)}T09:30:00Z`, previous: { cost: before, currency, billingPeriod }, current: { cost, currency, billingPeriod } })
    return item
  }
  subscribe('Digi', 'Telefon și internet', 45, -2)
  subscribe('Netflix', 'Streaming', 55.99, 1, { before: 45.99 })
  subscribe('Spotify', 'Muzică', 29.99, 6)
  subscribe('Spotify', 'Muzică', 17.99, 19, { details: { notes: 'Contul vechi. De verificat dacă îl mai folosește cineva.' } })
  subscribe('Sala de sport', 'Sport', 180, 9)
  subscribe('iCloud+', 'Stocare', 2.99, 13, { currency: 'EUR' })
  subscribe('YouTube Premium', 'Streaming', 36, 4, { paid: 0, details: { trialEndsOn: addDays(today, 4), notes: 'Perioadă de probă.' } })
  subscribe('Asigurarea locuinței', 'Locuință', 240, 72, { billingPeriod: 'Yearly', paid: 0 })
  subscribe('HBO Max', 'Streaming', 39.99, 24, { isActive: false, paid: 0 })
  transactions.sort((a, b) => a.occurredOn < b.occurredOn ? -1 : a.occurredOn > b.occurredOn ? 1 : 0)

  const budget = (category, monthlyLimit) => ({ id: id(), currency: 'RON', category, monthlyLimit, version: id(), updatedAt: created })
  const goal = (name, description, targetAmount, monthlyContribution, targetDate, months, saved) => ({ id: id(), name, description, currency: 'RON', targetAmount, monthlyContribution, targetDate, isArchived: false, version: id(), createdAt: created, updatedAt: created,
    contributions: Array.from({ length: months }, (_, i) => ({ id: id(), amount: saved, contributedOn: monthsAfter(today, i - months), note: '', createdAt: created })) })
  return {
    transactions, subscriptions, priceChanges,
    budgets: [budget('', 5800), budget('Restaurante', 450), budget('Transport', 500)],
    goals: [goal('Vacanță în Grecia', 'Cazare și benzină', 6000, 500, monthsAfter(today, 6), 7, 500), goal('Fond de urgență', 'Trei luni de cheltuieli', 15000, 400, null, 11, 600), goal('Telefon nou', '', 2400, 0, null, 6, 400)]
  }
}
