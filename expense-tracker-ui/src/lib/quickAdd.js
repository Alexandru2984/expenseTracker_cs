import { parseAmount } from './amount.js'
import { plain } from './categories.js'
import { addDays, today } from './format.js'

const currencies = { lei: 'RON', leu: 'RON', ron: 'RON', eur: 'EUR', euro: 'EUR', '€': 'EUR', usd: 'USD', dolari: 'USD', $: 'USD', gbp: 'GBP', lire: 'GBP', '£': 'GBP', chf: 'CHF' }
const weekdays = ['duminica', 'luni', 'marti', 'miercuri', 'joi', 'vineri', 'sambata']
const income = /^(salariu|venit|incasat|bonus|rambursare)\b/

function day(word, now) {
  const text = plain(word)
  const back = { azi: 0, ieri: 1, alaltaieri: 2 }[text]
  if (back !== undefined) return addDays(now, -back)
  const index = weekdays.indexOf(text)
  if (index >= 0) return addDays(now, -((new Date(`${now}T12:00:00Z`).getUTCDay() - index + 7) % 7 || 7))
  const match = /^(\d{1,2})[./](\d{1,2})(?:[./](\d{4}))?$/.exec(word)
  if (!match || Number(match[1]) > 31 || Number(match[2]) > 12 || !Number(match[1]) || !Number(match[2])) return null
  const make = year => `${year}-${match[2].padStart(2, '0')}-${match[1].padStart(2, '0')}`
  const year = Number(match[3] ?? now.slice(0, 4))
  const value = !match[3] && make(year) > now ? make(year - 1) : make(year)
  const real = new Date(`${value}T12:00:00Z`)
  return !Number.isNaN(real.getTime()) && real.toISOString().slice(0, 10) === value && value <= now ? value : null
}

/** "cafea 12,50 ieri" → title, amount, currency, date and kind; null until there is both a text and an amount. */
export function parseQuick(input, { currency = 'RON', now = today() } = {}) {
  const tokens = String(input ?? '').trim().split(/\s+/).filter(Boolean)
  const result = { kind: 'Expense', title: '', amount: 0, currency, occurredOn: now }
  let amountAt = -1
  // The last number is the price: "2 cafele 24" costs 24.
  for (let i = tokens.length - 1; i >= 0 && amountAt < 0; i--) {
    const match = /^(\+?)([€$£]?)(\d[\d.,]*)([a-z€$£]*)$/i.exec(tokens[i])
    if (!match || (match[4] && !currencies[match[4].toLowerCase()])) continue
    const following = currencies[tokens[i + 1]?.toLowerCase()]
    if (!following && !match[2] && !match[4] && /^\d{1,2}[./]\d{1,2}([./]\d{4})?$/.test(match[3]) && day(match[3], now)
      && tokens.some((t, j) => j !== i && Number.isFinite(parseAmount(t)))) continue
    const amount = parseAmount(match[3])
    if (!(amount > 0)) continue
    amountAt = i; result.amount = Math.round(amount * 100) / 100
    result.currency = currencies[(match[4] || match[2]).toLowerCase()] ?? following ?? currency
    if (match[1]) result.kind = 'Income'
    tokens.splice(i, following && !match[4] && !match[2] ? 2 : 1)
  }
  if (amountAt < 0) return null
  for (let i = tokens.length - 1; i >= 0; i--) {
    const found = day(tokens[i], now)
    if (found) { result.occurredOn = found; tokens.splice(i, 1); break }
  }
  result.title = tokens.join(' ').slice(0, 100)
  if (!result.title) return null
  if (income.test(plain(result.title))) result.kind = 'Income'
  result.title = result.title[0].toUpperCase() + result.title.slice(1)
  return result
}
