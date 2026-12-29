import { addDays, daysBetween, daysInMonth } from '../lib/format.js'

// Answers the requests of the interface from memory, with the calculations of the API. Nothing leaves the page and
// nothing is kept. When a calculation changes in LedgerReport, SubscriptionInsights, SubscriptionSchedule,
// GoalProgress or BudgetsController, it changes here too.

const cents = value => Math.round(value * 100), lei = value => value / 100
/** .NET rounds a half to the even neighbour. */
const halfEven = value => { const floor = Math.floor(value), rest = value - floor; return rest < 0.5 ? floor : rest > 0.5 || floor % 2 ? floor + 1 : floor }
const sum = (list, field = 'amount') => lei(list.reduce((total, item) => total + cents(item[field]), 0))
/** Yearly costs count as twelfths. Whole numbers until the end, so nothing is lost on the way. */
const twelfths = list => list.reduce((total, s) => total + cents(s.cost) * (s.billingPeriod === 'Yearly' ? 1 : 12), 0)
const monthlyTotal = list => lei(halfEven(twelfths(list) / 12))
const group = (list, key) => { const groups = new Map(); for (const item of list) { const k = key(item); if (!groups.has(k)) groups.set(k, []); groups.get(k).push(item) } return [...groups.values()] }
const order = (...fields) => (a, b) => { for (const field of fields) { const x = field(a), y = field(b); if (x !== y) return x < y ? -1 : 1 } return 0 }

const categoryKey = text => (text ?? '').trim().normalize('NFC').toUpperCase()
const ledgerKey = text => categoryKey(text?.trim() ? text : 'Altele')
const label = text => text?.trim() ? text : 'Altele'

/** The same day some months later; the 31st becomes the last day of a shorter month. */
export function monthsAfter(iso, months, day = Number(iso.slice(8))) {
  const index = Number(iso.slice(0, 4)) * 12 + Number(iso.slice(5, 7)) - 1 + months
  const month = `${Math.floor(index / 12)}-${String(index % 12 + 1).padStart(2, '0')}`
  return `${month}-${String(Math.min(day, daysInMonth(month))).padStart(2, '0')}`
}
const step = s => s.billingPeriod === 'Yearly' ? 12 : 1
const dueAfter = (s, periods) => periods ? monthsAfter(s.nextBillingDate, periods * step(s), s.billingDay || undefined) : s.nextBillingDate
function advance(s) { const next = dueAfter(s, 1); s.billingDay ||= Number(s.nextBillingDate.slice(8)); s.nextBillingDate = next }
function skipTo(s, day) { do advance(s); while (s.nextBillingDate < day) }
/** Due dates from one day until another, without the last. */
function occurrences(s, from, until) {
  const dates = []
  for (let i = 0; ; i++) { const date = dueAfter(s, i); if (date >= until) return dates; if (date >= from) dates.push(date) }
}

class Refusal extends Error { constructor(status, title) { super(title); this.status = status; this.title = title } }
const missing = () => { throw new Refusal(404, 'Înregistrarea nu mai există.') }
const changed = () => { throw new Refusal(409, 'Datele s-au schimbat între timp. Reîncarcă pagina.') }

export function createDemoServer({ today, data, newId = () => crypto.randomUUID(), now = () => new Date().toISOString() }) {
  const { transactions, subscriptions, budgets, goals, priceChanges } = data
  const find = (list, id) => list.find(item => item.id === id) ?? missing()
  const current = (list, id, version) => { const item = find(list, id); return item.version === version ? item : changed() }
  const touch = item => { item.version = newId(); item.updatedAt = now() }
  const drop = (list, item) => { list.splice(list.indexOf(item), 1) }
  const active = () => subscriptions.filter(s => s.isActive)
  const newestFirst = list => list.map((entry, index) => ({ entry, index })).sort(order(x => -Date.parse(x.entry.occurredOn), x => -x.index)).map(x => x.entry)
  const oldestFirst = list => newestFirst(list).reverse()
  const subscription = ({ billingDay, ...shown }) => ({ ...shown, details: { ...shown.details } })
  const accent = (list, field) => list.sort((a, b) => a[field].localeCompare(b[field], 'ro'))

  // ── Expenses and income ─────────────────────────────────────────────────────
  function filtered({ month, kind, category, currency, search }) {
    const term = search?.trim().toLowerCase()
    return transactions.filter(e => (!month || e.occurredOn.startsWith(month)) && (!kind || e.kind === kind) && (!category?.trim() || ledgerKey(e.category) === ledgerKey(category))
      && (!currency || e.currency === currency.toUpperCase()) && (!term || [e.title, e.category, e.note].some(text => text.toLowerCase().includes(term))))
  }
  function listEntries({ skip = 0, take = 50, ...filter }) {
    const found = filtered(filter)
    const totals = group(found, e => `${e.currency} ${e.kind}`).map(g => ({ currency: g[0].currency, kind: g[0].kind, amount: sum(g), count: g.length }))
    return { items: newestFirst(found).slice(skip, skip + take).map(e => ({ ...e })), total: found.length, totals: totals.sort(order(t => t.currency, t => t.kind)) }
  }
  const entryFields = body => ({ kind: body.kind, title: body.title.trim(), amount: body.amount, currency: body.currency.toUpperCase(), category: body.category?.trim() ?? '', occurredOn: body.occurredOn, note: body.note?.trim() ?? '' })
  function addEntry(body, subscriptionId = null) {
    const entry = { id: body.id ?? newId(), ...entryFields(body), subscriptionId, version: newId(), createdAt: now() }
    transactions.push(entry)
    return { ...entry }
  }
  function importEntries({ items }) {
    const key = e => JSON.stringify([e.kind, e.title.trim().toUpperCase(), cents(e.amount), e.currency.toUpperCase(), e.occurredOn])
    const known = new Map(); for (const e of transactions) known.set(key(e), (known.get(key(e)) ?? 0) + 1)
    let imported = 0, skipped = 0
    for (const item of items) {
      const left = known.get(key(item)) ?? 0
      if (left) { known.set(key(item), left - 1); skipped++ } else { addEntry(item); imported++ }
    }
    return { imported, skipped }
  }
  function exportEntries(filter) {
    const cell = text => `"${/^[=+\-@\t\r]/.test(text) ? "'" : ''}${text.replaceAll('"', '""')}"`
    const rows = oldestFirst(filtered(filter)).map(e => [e.occurredOn, e.kind, cell(e.title), e.amount.toFixed(2), e.currency, cell(e.category), cell(e.note)].join(','))
    return `\ufeff${['Date,Kind,Title,Amount,Currency,Category,Note', ...rows].join('\r\n')}\r\n`
  }
  const usedCategories = () => group(transactions.filter(e => e.category), e => `${categoryKey(e.category)} ${e.kind}`)
    .map(g => ({ category: g.at(-1).category, kind: g[0].kind, count: g.length })).sort(order(g => -g.count))

  // ── Reports ─────────────────────────────────────────────────────────────────
  function monthReport(month) {
    const first = `${month}-01`, last = `${month}-${daysInMonth(month)}`, previous = monthsAfter(first, -1), before = previous.slice(0, 7), day = today()
    const isPartial = day >= first && day < last
    const comparedUntil = isPartial ? `${before}-${String(Math.min(Number(day.slice(8)), daysInMonth(before))).padStart(2, '0')}` : addDays(first, -1)
    const start = monthsAfter(first, -11), all = oldestFirst(transactions.filter(e => e.occurredOn >= start && e.occurredOn <= last))
    const of = (list, kind) => list.filter(e => e.kind === kind)
    const currencies = group(all, e => e.currency).map(own => {
      const present = own.filter(e => e.occurredOn >= first), past = own.filter(e => e.occurredOn >= previous && e.occurredOn <= comparedUntil)
      const expenses = of(present, 'Expense'), earlier = group(of(past, 'Expense'), e => ledgerKey(e.category)), keys = new Set(expenses.map(e => ledgerKey(e.category)))
      const byCategory = group(expenses, e => ledgerKey(e.category)).map(g => ({ category: label(g.at(-1).category), amount: sum(g), previousAmount: sum(earlier.find(p => ledgerKey(p[0].category) === ledgerKey(g[0].category)) ?? []), count: g.length }))
        .concat(earlier.filter(g => !keys.has(ledgerKey(g[0].category))).map(g => ({ category: label(g.at(-1).category), amount: 0, previousAmount: sum(g), count: 0 })))
      return {
        currency: own[0].currency, expense: sum(expenses), income: sum(of(present, 'Income')), expenseCount: expenses.length,
        previousExpense: sum(of(past, 'Expense')), previousIncome: sum(of(past, 'Income')),
        byCategory: byCategory.sort(order(c => -c.amount, c => -c.previousAmount, c => c.category)),
        byDay: group(present, e => e.occurredOn).map(g => ({ date: g[0].occurredOn, expense: sum(of(g, 'Expense')), income: sum(of(g, 'Income')) })),
        top: group(expenses, e => e.title.toUpperCase()).map(g => ({ title: g.at(-1).title, amount: sum(g), count: g.length })).sort(order(m => -m.amount, m => m.title)).slice(0, 5),
        trend: Array.from({ length: 12 }, (_, i) => { const at = monthsAfter(start, i).slice(0, 7), rows = own.filter(e => e.occurredOn.startsWith(at)); return { month: at, expense: sum(of(rows, 'Expense')), income: sum(of(rows, 'Income')) } })
      }
    })
    return { month, asOfDate: day, isPartial, currencies: currencies.sort(order(c => -c.expenseCount, c => c.currency)) }
  }
  function calendar(month) {
    const first = `${month}-01`, next = monthsAfter(first, 1), day = today(), inside = date => date && date >= first && date < next
    const events = [
      ...active().flatMap(s => occurrences(s, first, next).filter(date => date >= day || date === s.nextBillingDate).map(date => ({ date, type: date < day ? 'overdue' : 'due', title: s.name, amount: s.cost, currency: s.currency, id: s.id }))),
      ...active().filter(s => inside(s.details.trialEndsOn)).map(s => ({ date: s.details.trialEndsOn, type: 'trial', title: s.name, amount: null, currency: null, id: s.id })),
      ...goals.filter(g => !g.isArchived && inside(g.targetDate)).map(g => ({ date: g.targetDate, type: 'goal', title: g.name, amount: g.targetAmount, currency: g.currency, id: g.id })),
      ...oldestFirst(transactions.filter(e => inside(e.occurredOn))).map(e => ({ date: e.occurredOn, type: e.kind === 'Income' ? 'income' : 'expense', title: e.title, amount: e.amount, currency: e.currency, id: e.id }))
    ]
    return { month, asOfDate: day, truncated: false, events: events.sort(order(e => e.date)) }
  }

  // ── Subscriptions ───────────────────────────────────────────────────────────
  function listSubscriptions({ skip = 0, take = 50, search, sortBy = 'name', sortDesc = false, status }) {
    const term = search?.trim() ? search.toLowerCase() : ''
    const found = subscriptions.filter(s => (status === 'active' ? s.isActive : status === 'inactive' ? !s.isActive : true) && (!term || [s.name, s.category, s.details.notes].some(text => text.toLowerCase().includes(term))))
    const field = ['cost', 'nextBillingDate', 'category', 'currency'].find(name => name.toLowerCase() === String(sortBy).toLowerCase()) ?? 'name'
    if (field === 'cost') found.sort(order(s => s.cost)); else accent(found, field)
    if (sortDesc) found.reverse()
    return { items: found.slice(skip, skip + take).map(subscription), total: found.length }
  }
  function summary() {
    const day = today(), byCurrency = group(active(), s => s.currency).map(g => ({ currency: g[0].currency, monthlyTotal: monthlyTotal(g), yearlyTotal: lei(twelfths(g)), activeCount: g.length }))
    return { byCurrency: byCurrency.sort(order(c => c.currency)), totalSubscriptions: subscriptions.length, activeSubscriptions: active().length, dueThisWeek: active().filter(s => s.nextBillingDate >= day && s.nextBillingDate <= addDays(day, 7)).length }
  }
  function insights() {
    const day = today(), start = `${day.slice(0, 7)}-01`, planned = (s, date) => ({ id: s.id, name: s.name, cost: s.cost, currency: s.currency, date, category: s.category })
    const payments = active().flatMap(s => occurrences(s, day, monthsAfter(start, 6)).map(date => planned(s, date)))
    const overdue = active().filter(s => s.nextBillingDate < day).sort(order(s => s.nextBillingDate, s => s.id))
    const trials = active().filter(s => s.details.trialEndsOn).map(s => ({ id: s.id, name: s.name, endsOn: s.details.trialEndsOn, daysRemaining: daysBetween(day, s.details.trialEndsOn), cost: s.cost, currency: s.currency, billingPeriod: s.billingPeriod }))
    const perCurrency = (list, amount) => group(list, x => x.currency).map(g => ({ currency: g[0].currency, amount: amount(g) })).sort(order(c => c.currency))
    return {
      asOfDate: day, activeCount: active().length, inactiveCount: subscriptions.length - active().length, overdueCount: overdue.length,
      overdue: overdue.slice(0, 12).map(s => planned(s, s.nextBillingDate)),
      upcoming: payments.filter(p => p.date <= addDays(day, 30)).sort(order(p => p.date, p => p.id)).slice(0, 12),
      byCategory: accent(group(active(), s => `${label(s.category)}\n${s.currency}`).map(g => ({ category: label(g[0].category), currency: g[0].currency, monthlyTotal: monthlyTotal(g) })), 'category'),
      forecast: Array.from({ length: 6 }, (_, i) => { const month = monthsAfter(start, i).slice(0, 7), due = payments.filter(p => p.date.startsWith(month)); return { month, paymentCount: due.length, byCurrency: perCurrency(due, g => sum(g, 'cost')) } }),
      pausedMonthly: perCurrency(subscriptions.filter(s => !s.isActive), monthlyTotal),
      savingsOpportunities: group(active(), s => s.currency).sort(order(g => g[0].currency)).flatMap(g => g.sort(order(s => -twelfths([s]), s => s.id)).slice(0, 3).map(s => ({ id: s.id, name: s.name, currency: s.currency, monthlyTotal: monthlyTotal([s]) }))),
      trialCount: trials.length, trials: trials.sort(order(t => Math.abs(t.daysRemaining), t => t.endsOn, t => t.id)).slice(0, 12)
    }
  }
  const tooLate = s => s.autoRecord && s.isActive && s.nextBillingDate < today()
  function saveSubscription(body, existing) {
    if (existing && body.expectedUpdatedAt && body.expectedUpdatedAt !== existing.updatedAt) changed()
    const item = { ...(existing ?? { id: newId(), createdAt: now(), billingDay: 0, autoRecord: false }), name: body.name.trim(), cost: body.cost, currency: body.currency.trim().toUpperCase(), billingPeriod: body.billingPeriod, nextBillingDate: body.nextBillingDate, category: body.category?.trim() ?? '', isActive: body.isActive }
    item.autoRecord = body.autoRecord ?? item.autoRecord
    item.details = { notes: '', providerUrl: '', trialEndsOn: null, ...existing?.details, ...body.details }
    if (tooLate(item)) throw new Refusal(400, 'Pentru înregistrarea automată a plăților, următoarea scadență trebuie să fie azi sau mai târziu.')
    if (existing && existing.nextBillingDate !== item.nextBillingDate) item.billingDay = 0
    if (existing && ['cost', 'currency', 'billingPeriod'].some(field => existing[field] !== item[field]))
      priceChanges.push({ id: newId(), subscriptionId: item.id, changedAt: now(), previous: price(existing), current: price(item) })
    item.updatedAt = now()
    if (existing) Object.assign(existing, item); else subscriptions.push(item)
    return subscription(item)
  }
  const price = ({ cost, currency, billingPeriod }) => ({ cost, currency, billingPeriod })
  function priceHistory(id, { skip = 0, take = 20 }) {
    const list = priceChanges.filter(c => c.subscriptionId === id).sort(order(c => -Date.parse(c.changedAt))), monthly = p => p.billingPeriod === 'Yearly' ? p.cost / 12 : p.cost
    return { subscriptionId: id, current: price(find(subscriptions, id)), total: list.length, skip, take, entries: list.slice(skip, skip + take).map(({ subscriptionId, ...c }) => {
      const before = monthly(c.previous), delta = monthly(c.current) - before, comparable = c.previous.currency === c.current.currency
      return { ...c, monthlyDelta: comparable ? lei(halfEven(delta * 100)) : null, changePercent: comparable && before > 0 ? lei(halfEven(delta / before * 10_000)) : null }
    }) }
  }
  function pay(s, body) {
    const saved = transactions.find(e => e.id === body.id)
    if (saved) return subscription(s)
    if (s.nextBillingDate !== body.expectedNextBillingDate) changed()
    addEntry({ id: body.id, kind: 'Expense', title: s.name, amount: body.amount, currency: s.currency, category: s.category, occurredOn: body.paidOn }, s.id)
    advance(s); s.updatedAt = now()
    return subscription(s)
  }
  function duplicates(includeInactive) {
    const checked = subscriptions.filter(s => includeInactive || s.isActive), name = s => s.name.normalize('NFKC').trim().replace(/\s+/g, ' ').toUpperCase()
    return { checkedCount: checked.length, includeInactive, groups: group(checked, s => `${name(s)}\n${s.currency}`).filter(g => g.length > 1).map(g => ({ name: g[0].name, currency: g[0].currency, activeMonthlyTotal: monthlyTotal(g.filter(s => s.isActive)), items: g.sort(order(s => !s.isActive, s => s.id)).map(subscription) })) }
  }

  // ── Budgets and goals ───────────────────────────────────────────────────────
  function listBudgets() {
    const first = `${today().slice(0, 7)}-01`, next = monthsAfter(first, 1)
    return [...budgets].sort((a, b) => a.currency.localeCompare(b.currency) || a.category.localeCompare(b.category, 'ro')).map(b => {
      const key = categoryKey(b.category), mine = item => item.currency === b.currency && (!key || ledgerKey(item.category) === key)
      const covered = active().filter(mine), monthlyPlanned = monthlyTotal(covered)
      return { ...b, monthlyPlanned, remaining: lei(cents(b.monthlyLimit) - cents(monthlyPlanned)), usagePercent: halfEven(cents(monthlyPlanned) * 1000 / cents(b.monthlyLimit)) / 10, isOverBudget: monthlyPlanned > b.monthlyLimit,
        spentThisMonth: sum(transactions.filter(e => e.kind === 'Expense' && e.occurredOn >= first && e.occurredOn < next && mine(e))),
        dueThisMonth: lei(covered.reduce((total, s) => total + occurrences(s, first, next).length * cents(s.cost), 0)) }
    })
  }
  function saveBudget(body, existing) {
    const fields = { currency: body.currency.toUpperCase(), category: body.category?.trim() ?? '', monthlyLimit: body.monthlyLimit }
    if (budgets.some(b => b !== existing && b.currency === fields.currency && categoryKey(b.category) === categoryKey(fields.category))) throw new Refusal(409, 'Există deja un buget pentru această valută și categorie.')
    const budget = existing ?? { id: newId() }
    Object.assign(budget, fields); touch(budget)
    if (!existing) budgets.push(budget)
    return { id: budget.id, version: budget.version }
  }
  function goalProgress({ contributions, ...goal }) {
    const day = today(), savedAmount = sum(contributions), left = Math.max(0, cents(goal.targetAmount) - cents(savedAmount)), monthly = cents(goal.monthlyContribution)
    const monthsToGoal = left === 0 ? 0 : monthly > 0 ? Math.ceil(left / monthly) : null
    const estimatedCompletionDate = monthsToGoal !== null && monthsToGoal <= 1200 ? monthsAfter(day, monthsToGoal) : null
    let periods = null, requiredMonthlyContribution = null
    if (goal.targetDate && goal.targetDate >= day) {
      periods = (Number(goal.targetDate.slice(0, 4)) - Number(day.slice(0, 4))) * 12 + Number(goal.targetDate.slice(5, 7)) - Number(day.slice(5, 7))
      if (monthsAfter(day, periods) > goal.targetDate) periods--
      requiredMonthlyContribution = left === 0 ? 0 : periods > 0 ? lei(Math.ceil(left / periods)) : null
    }
    const status = goal.isArchived ? 'archived' : left === 0 ? 'completed' : goal.targetDate && goal.targetDate < day ? 'overdue' : periods === 0 ? 'due-soon'
      : goal.targetDate && (!estimatedCompletionDate || estimatedCompletionDate > goal.targetDate) ? 'behind' : monthly > 0 ? 'on-track' : 'no-plan'
    return { ...goal, savedAmount, remaining: lei(left), progressPercent: Math.min(100, halfEven(cents(savedAmount) * 1000 / cents(goal.targetAmount)) / 10), contributionCount: contributions.length, status, monthsToGoal, estimatedCompletionDate, requiredMonthlyContribution, asOfDate: day }
  }
  function saveGoal(body, goal = { id: newId(), createdAt: now(), contributions: [] }) {
    const { name, currency, targetAmount, monthlyContribution, targetDate, isArchived } = body
    if (goal.contributions.length && goal.currency !== currency.toUpperCase()) throw new Refusal(409, 'Valuta nu poate fi schimbată cât timp obiectivul are contribuții.')
    Object.assign(goal, { name: name.trim(), description: body.description?.trim() ?? '', currency: currency.toUpperCase(), targetAmount, monthlyContribution, targetDate: targetDate || null, isArchived: !!isArchived }); touch(goal)
    if (!goals.includes(goal)) goals.unshift(goal)
    return { id: goal.id, version: goal.version }
  }
  function contribute(goal, { id, amount, contributedOn, note, version }) {
    if (goal.contributions.some(c => c.id === id)) return { id, version: goal.version }
    if (version !== goal.version) changed()
    if (goal.isArchived) throw new Refusal(409, 'Reactivează obiectivul înainte de a adăuga o contribuție.')
    goal.contributions.push({ id, amount, contributedOn, note: note?.trim() ?? '', createdAt: now() }); touch(goal)
    return { id, version: goal.version }
  }

  // ── Routes ──────────────────────────────────────────────────────────────────
  const month = params => params.month ?? today().slice(0, 7)
  const routes = {
    'GET /account': () => ({ username: 'Ana', email: null, emailVerified: true, mfaEnabled: false }),
    'GET /transactions': p => listEntries(p), 'GET /transactions/categories': usedCategories, 'GET /transactions/export': exportEntries,
    'POST /transactions': (p, body) => transactions.some(e => e.id === body.id) ? { ...find(transactions, body.id) } : addEntry(body),
    'POST /transactions/import': (p, body) => importEntries(body),
    'PUT /transactions/:id': (p, body, id) => { const entry = current(transactions, id, body.version); Object.assign(entry, entryFields(body), { version: newId() }); return { ...entry } },
    'DELETE /transactions/:id': (p, body, id) => drop(transactions, current(transactions, id, p.version)),
    'GET /reports/month': p => monthReport(month(p)), 'GET /reports/calendar': p => calendar(month(p)),
    'GET /subscriptions': listSubscriptions, 'GET /subscriptions/summary': summary, 'GET /subscriptions/insights': insights,
    'GET /subscriptions/duplicates': p => duplicates(!!p.includeInactive),
    'GET /subscriptions/rates/status': () => ({ rates: { RON: 1, EUR: 0.201, USD: 0.215, GBP: 0.171, CHF: 0.196 }, source: 'fallback', fetchedAt: null }),
    'POST /subscriptions': (p, body) => saveSubscription(body),
    'GET /subscriptions/:id': (p, body, id) => subscription(find(subscriptions, id)),
    'PUT /subscriptions/:id': (p, body, id) => saveSubscription(body, find(subscriptions, id)),
    'DELETE /subscriptions/:id': (p, body, id) => { drop(subscriptions, find(subscriptions, id)); for (const e of transactions) if (e.subscriptionId === id) e.subscriptionId = null },
    'GET /subscriptions/:id/price-history': (p, body, id) => priceHistory(id, p),
    'POST /subscriptions/:id/payments': (p, body, id) => pay(find(subscriptions, id), body),
    'POST /subscriptions/:id/skip': (p, body, id) => { const s = find(subscriptions, id); if (s.nextBillingDate !== body.expectedNextBillingDate) changed(); skipTo(s, today()); s.updatedAt = now(); return subscription(s) },
    'POST /subscriptions/:id/status': (p, body, id) => { const s = find(subscriptions, id); s.isActive = body.isActive; if (tooLate(s)) skipTo(s, today()); s.updatedAt = now(); return subscription(s) },
    'GET /budgets': listBudgets, 'POST /budgets': (p, body) => saveBudget(body),
    'PUT /budgets/:id': (p, body, id) => saveBudget(body, current(budgets, id, body.version)), 'DELETE /budgets/:id': (p, body, id) => drop(budgets, current(budgets, id, p.version)),
    'GET /goals': () => [...goals].sort(order(g => g.isArchived)).map(goalProgress), 'POST /goals': (p, body) => saveGoal(body),
    'PUT /goals/:id': (p, body, id) => saveGoal(body, current(goals, id, body.version)), 'DELETE /goals/:id': (p, body, id) => drop(goals, current(goals, id, p.version)),
    'GET /goals/:id/contributions': ({ skip = 0, take = 20 }, body, id) => { const list = [...find(goals, id).contributions].sort(order(c => -Date.parse(c.contributedOn), c => -Date.parse(c.createdAt))); return { total: list.length, skip, take, items: list.slice(skip, skip + take) } },
    'POST /goals/:id/contributions': (p, body, id) => contribute(find(goals, id), body),
    'DELETE /goals/:id/contributions/:entry': (p, body, id, entry) => { const goal = current(goals, id, p.version); drop(goal.contributions, find(goal.contributions, entry)); touch(goal) }
  }
  function check(body) {
    for (const item of [body, ...body.items ?? []]) {
      if (['title', 'name'].some(field => item[field] !== undefined && !item[field].trim())) throw new Refusal(400, 'Completează numele.')
      if (['amount', 'cost', 'monthlyLimit', 'targetAmount', 'monthlyContribution'].some(field => Math.abs(item[field] * 100 - cents(item[field])) > 1e-6)) throw new Refusal(400, 'Suma poate avea maximum două zecimale.')
    }
  }
  const patterns = Object.entries(routes).map(([route, answer]) => { const [method, path] = route.split(' '); return { method, path: new RegExp(`^${path.replace(/:\w+/g, '([^/]+)')}$`), exact: !path.includes(':'), answer } }).sort(order(r => !r.exact))

  return function handle(method, path, params = {}, body = undefined) {
    for (const route of patterns) {
      const match = route.method === method && route.path.exec(path)
      if (!match) continue
      try { if (body) check(body); const answer = route.answer(params, body, ...match.slice(1).map(decodeURIComponent)); return method === 'DELETE' ? { status: 204, data: '' } : { status: 200, data: answer } }
      catch (error) { if (error instanceof Refusal) return { status: error.status, data: { title: error.title } }; throw error }
    }
    return { status: 404, data: { title: 'Funcția aceasta există numai într-un cont. Îl creezi gratuit.' } }
  }
}
