import assert from 'node:assert/strict'
import test from 'node:test'
import { demoData } from '../src/demo/data.js'
import { createDemoServer, monthsAfter } from '../src/demo/server.js'
import { addDays } from '../src/lib/format.js'

function server(today, data = {}) {
  let count = 0
  const handle = createDemoServer({ today: () => today, newId: () => `id-${++count}`, now: () => `${today}T10:00:00.${String(++count).padStart(3, '0')}Z`,
    data: { transactions: [], subscriptions: [], budgets: [], goals: [], priceChanges: [], ...data } })
  const call = (method, path, body, params) => { const { status, data } = handle(method, path, params, body); return status < 300 ? data : { status, title: data.title } }
  return { get: (path, params) => call('GET', path, undefined, params), post: (path, body) => call('POST', path, body), put: (path, body) => call('PUT', path, body), remove: (path, version) => call('DELETE', path, undefined, { version }) }
}
let ids = 0
const entry = (title, amount, occurredOn, more) => ({ id: `e-${++ids}`, kind: 'Expense', title, amount, currency: 'RON', category: '', occurredOn, note: '', ...more })
const plan = (name, cost, nextBillingDate, more) => ({ name, cost, currency: 'RON', billingPeriod: 'Monthly', nextBillingDate, category: '', isActive: true, autoRecord: false, details: { notes: '', providerUrl: '', trialEndsOn: null }, ...more })

test('a due date on the 31st returns to the 31st after a shorter month', () => {
  const api = server('2027-01-31'), { id } = api.post('/subscriptions', plan('Chirie', 100, '2027-01-31'))
  const dates = ['2027-01-31', '2027-02-28', '2027-03-31']
  for (const [i, date] of dates.entries()) {
    assert.equal(api.get(`/subscriptions/${id}`).nextBillingDate, date)
    api.post(`/subscriptions/${id}/payments`, { id: `p-${i}`, amount: 100, paidOn: '2027-01-31', expectedNextBillingDate: date })
  }
  assert.equal(api.get(`/subscriptions/${id}`).nextBillingDate, '2027-04-30')
  assert.equal(monthsAfter('2028-02-29', 12), '2029-02-28')
})

test('a payment is recorded once and an old due date is refused', () => {
  const api = server('2027-03-10'), { id } = api.post('/subscriptions', plan('Netflix', 40, '2027-03-09', { category: 'Streaming' }))
  const payment = { id: 'p-1', amount: 41.5, paidOn: '2027-03-10', expectedNextBillingDate: '2027-03-09' }
  api.post(`/subscriptions/${id}/payments`, payment); api.post(`/subscriptions/${id}/payments`, payment)
  assert.equal(api.post(`/subscriptions/${id}/payments`, { ...payment, id: 'p-2' }).status, 409)
  const { items, total } = api.get('/transactions')
  assert.equal(total, 1); assert.deepEqual([items[0].title, items[0].amount, items[0].category, items[0].subscriptionId], ['Netflix', 41.5, 'Streaming', id])
  api.remove(`/subscriptions/${id}`)
  assert.equal(api.get('/transactions').items[0].subscriptionId, null)
})

test('an unfinished month is compared with the same days, and currencies stay apart', () => {
  const api = server('2027-03-10')
  for (const e of [entry('Lidl', 100, '2027-03-02', { category: 'Mâncare' }), entry('Piață', 50.1, '2027-03-10', { category: ' mâncare ' }), entry('Hotel', 90, '2027-03-05', { currency: 'EUR' }),
    entry('Lidl', 80, '2027-02-10', { category: 'MÂNCARE' }), entry('Lidl', 999, '2027-02-11', { category: 'Mâncare' }), entry('Taxi', 20, '2027-02-01', { category: 'Transport' }), entry('Salariu', 5000, '2027-03-01', { kind: 'Income' })]) api.post('/transactions', e)
  const { isPartial, currencies: [ron, eur] } = api.get('/reports/month', { month: '2027-03' })
  assert.deepEqual([isPartial, ron.expense, ron.income, ron.previousExpense, ron.expenseCount], [true, 150.1, 5000, 100, 2])
  assert.deepEqual(ron.byCategory.map(c => [c.amount, c.previousAmount, c.count]), [[150.1, 80, 2], [0, 20, 0]])
  assert.deepEqual([eur.currency, eur.expense, eur.byCategory[0].category], ['EUR', 90, 'Altele'])
  assert.deepEqual([ron.trend.length, ron.trend.at(-2).expense, ron.trend.at(-1).expense], [12, 1099, 150.1])
  assert.equal(api.get('/reports/month', { month: '2027-02' }).currencies[0].previousExpense, 0)
})

test('budgets count what was spent, what is still due and a twelfth of yearly costs', () => {
  const api = server('2027-03-10')
  api.post('/subscriptions', plan('Anual', 120, '2027-03-20', { billingPeriod: 'Yearly', category: 'Hosting' })); api.post('/subscriptions', plan('Lunar', 10.05, '2027-03-31')); api.post('/subscriptions', plan('Pauză', 500, '2027-03-12', { isActive: false }))
  api.post('/transactions', entry('Domeniu', 30, '2027-03-01', { category: 'hosting' })); api.post('/transactions', entry('Vechi', 30, '2027-02-28', { category: 'hosting' }))
  for (const [category, monthlyLimit] of [['', 100], ['Hosting', 9], ['Altele', 20]]) assert.ok(api.post('/budgets', { currency: 'RON', category, monthlyLimit }).id)
  assert.equal(api.post('/budgets', { currency: 'RON', category: ' HOSTING ', monthlyLimit: 5 }).status, 409)
  const shown = api.get('/budgets').map(b => [b.category, b.monthlyPlanned, b.spentThisMonth, b.dueThisMonth, b.usagePercent, b.isOverBudget])
  assert.deepEqual(shown, [['', 20.05, 30, 130.05, 20, false], ['Altele', 10.05, 0, 10.05, 50.2, false], ['Hosting', 10, 30, 120, 111.1, true]])
})

test('an import skips what is there and keeps equal payments of the same file', () => {
  const api = server('2027-03-10'), coffee = entry('Cafea', 12.5, '2027-03-09')
  api.post('/transactions', coffee)
  assert.deepEqual(api.post('/transactions/import', { items: [coffee, coffee, entry('Ceai', 8, '2027-03-09')] }), { imported: 2, skipped: 1 })
  assert.deepEqual(api.post('/transactions/import', { items: [coffee, coffee] }), { imported: 0, skipped: 2 })
})

test('goals explain whether the monthly plan is enough', () => {
  const api = server('2027-01-31'), goal = (targetAmount, monthlyContribution, targetDate) => api.post('/goals', { name: 'Țintă', currency: 'RON', targetAmount, monthlyContribution, targetDate })
  goal(1000, 300, '2027-05-31'); goal(1000, 200, '2027-05-31'); goal(1000, 0, null); goal(1000, 100, '2027-02-10'); goal(1000, 100, '2027-01-30'); const done = goal(100, 0, null)
  const version = api.post(`/goals/${done.id}/contributions`, { id: 'c-1', amount: 150, contributedOn: '2027-01-31', version: done.version }).version
  assert.equal(api.post(`/goals/${done.id}/contributions`, { id: 'c-2', amount: 1, contributedOn: '2027-01-31', version: done.version }).status, 409)
  const goals = api.get('/goals').reverse()
  assert.deepEqual(goals.map(g => g.status), ['on-track', 'behind', 'no-plan', 'due-soon', 'overdue', 'completed'])
  assert.deepEqual([goals[0].requiredMonthlyContribution, goals[0].estimatedCompletionDate, goals[1].monthsToGoal, goals[5].progressPercent], [250, '2027-05-31', 5, 100])
  api.remove(`/goals/${done.id}/contributions/c-1`, version)
  assert.equal(api.get('/goals').find(g => g.id === done.id).savedAmount, 0)
})

test('stale changes, bad amounts and account features are refused', () => {
  const api = server('2027-03-10'), saved = api.post('/transactions', entry('Cafea', 12.5, '2027-03-09'))
  assert.equal(api.put(`/transactions/${saved.id}`, { ...saved, version: 'old' }).status, 409)
  assert.equal(api.remove(`/transactions/${saved.id}`, 'old').status, 409)
  assert.equal(api.post('/transactions', entry('Cafea', 12.505, '2027-03-09')).status, 400)
  assert.equal(api.post('/transactions', entry('  ', 1, '2027-03-09')).status, 400)
  assert.equal(api.get('/account/data').status, 404)
  assert.equal(api.get('/transactions').total, 1)
})

test('the exported file keeps formulas harmless', () => {
  const api = server('2027-03-10'); api.post('/transactions', entry('=1+1, "x"', 3, '2027-03-09'))
  assert.equal(api.get('/transactions/export', {}), '\ufeffDate,Kind,Title,Amount,Currency,Category,Note\r\n2027-03-09,Expense,"\'=1+1, ""x""",3.00,RON,"",""\r\n')
})

test('the invented year is complete on every kind of day', () => {
  for (const today of ['2027-01-01', '2027-02-28', '2027-03-01', '2027-05-31', '2027-08-15', '2027-12-31', '2028-02-29', '2028-03-01']) {
    const data = demoData(today), all = Object.values(data).flat(), api = server(today, data)
    assert.equal(new Set(all.map(x => x.id)).size, all.length, today)
    assert.deepEqual(demoData(today), demoData(today), today)
    assert.ok(data.transactions.every(e => e.occurredOn <= today && e.occurredOn >= addDays(today, -367) && e.amount > 0), today)
    const [ron] = api.get('/reports/month', { month: today.slice(0, 7) }).currencies, [budget] = api.get('/budgets')
    assert.equal(ron.currency, 'RON'); assert.ok(ron.expense > 0 && ron.trend.slice(1, -1).every(m => m.expense > 3500 && m.expense < 6500 && m.income > m.expense), today)
    assert.ok(budget.monthlyLimit > budget.spentThisMonth + budget.dueThisMonth, today)
    assert.deepEqual(api.get('/goals').map(g => g.status), ['on-track', 'on-track', 'completed'], today)
    const { overdueCount, trialCount, upcoming } = api.get('/subscriptions/insights')
    assert.deepEqual([overdueCount, trialCount, upcoming.length > 5, api.get('/subscriptions/duplicates').groups.length], [1, 1, true, 1], today)
  }
})
