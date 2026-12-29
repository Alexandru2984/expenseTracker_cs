import { parseAmount } from './amount.js'
import { plain } from './categories.js'

export const maxRows = 10_000

/** Bank exports are often in the Windows code page for central Europe rather than UTF-8. */
export function decode(bytes) {
  let text
  try { text = new TextDecoder('utf-8', { fatal: true }).decode(bytes) }
  catch { text = new TextDecoder('windows-1250').decode(bytes) }
  // Older exports use the cedilla letters; Romanian is written with a comma below.
  return text.replace(/[ŞşŢţ]/g, letter => ({ Ş: 'Ș', ş: 'ș', Ţ: 'Ț', ţ: 'ț' })[letter])
}

function split(text, delimiter) {
  const rows = []
  let row = [], cell = '', quoted = false
  for (let i = 0; i < text.length; i++) {
    const c = text[i]
    if (quoted) {
      if (c !== '"') cell += c
      else if (text[i + 1] === '"') { cell += '"'; i++ }
      else quoted = false
    } else if (c === '"' && !cell.trim()) { quoted = true; cell = '' }
    else if (c === delimiter) { row.push(cell.trim()); cell = '' }
    else if (c === '\n' || c === '\r') {
      if (c === '\r' && text[i + 1] === '\n') i++
      row.push(cell.trim()); cell = ''
      if (row.some(Boolean)) rows.push(row)
      row = []
    } else cell += c
  }
  row.push(cell.trim())
  if (row.some(Boolean)) rows.push(row)
  return rows
}

export function parseCsv(text) {
  const clean = text.replace(/^\ufeff/, '')
  // The delimiter that gives the most rows of the same, largest width is the real one.
  const score = rows => {
    const widths = new Map()
    for (const row of rows) if (row.length > 1) widths.set(row.length, (widths.get(row.length) ?? 0) + 1)
    return Math.max(0, ...[...widths].map(([width, count]) => count * 100 + width))
  }
  return [';', ',', '\t', '|'].map(d => split(clean, d)).sort((a, b) => score(b) - score(a))[0]
}

const iso = (y, m, d) => {
  const value = `${y}-${String(m).padStart(2, '0')}-${String(d).padStart(2, '0')}`, date = new Date(`${value}T12:00:00Z`)
  return !Number.isNaN(date.getTime()) && date.toISOString().slice(0, 10) === value ? value : null
}
const months = ['ian', 'feb', 'mar', 'apr', 'mai', 'iun', 'iul', 'aug', 'sep', 'oct', 'nov', 'dec']
const english = { jan: 1, may: 5, jun: 6, jul: 7 }
export function parseDate(text, monthFirst = false) {
  let match = /^(\d{4})[-./](\d{1,2})[-./](\d{1,2})/.exec(text)
  if (match) return iso(match[1], match[2], match[3])
  match = /^(\d{1,2})[-./](\d{1,2})[-./](\d{4}|\d{2})(?!\d)/.exec(text)
  if (match) return iso(match[3].length === 2 ? `20${match[3]}` : match[3], match[monthFirst ? 1 : 2], match[monthFirst ? 2 : 1])
  match = /^(\d{1,2})[\s-]+([a-z]{3})[a-z]*\.?[\s-]+(\d{4})/.exec(plain(text))
  if (match) { const m = months.indexOf(match[2]) + 1 || english[match[2]]; return m ? iso(match[3], m, match[1]) : null }
  return null
}

const headers = {
  date: /^(data|date|data tranzactiei|data tranzactie|data operatiunii|started date|completed date|booking date|transaction date)$/,
  title: /(descriere|detalii|description|title|beneficiar|comerciant|merchant|payee|explicat)/,
  amount: /^(suma|amount|valoare|value|suma tranzactiei)\b/,
  debit: /^(debit|plati|iesiri|paid out|withdrawal)/,
  credit: /^(credit|incasari|intrari|paid in|deposit)/,
  currency: /^(valuta|moneda|currency)$/,
  category: /^(categorie|category)$/,
  kind: /^(kind|tip)$/,
  note: /^(nota|note|notes)$/
}
/** Finds the header row and guesses the columns; the person confirms them before anything is saved. */
export function guessColumns(rows) {
  let header = -1, columns = {}
  for (let i = 0; i < Math.min(rows.length, 30); i++) {
    const found = {}
    rows[i].forEach((cell, index) => {
      for (const [name, pattern] of Object.entries(headers)) if (found[name] === undefined && pattern.test(plain(cell))) { found[name] = index; break }
    })
    if (found.date !== undefined && Object.keys(found).length > Object.keys(columns).length) { header = i; columns = found }
  }
  if (header >= 0) return { header, columns }
  const sample = rows.slice(0, 20), width = Math.max(0, ...sample.map(r => r.length))
  const share = (index, test) => sample.filter(r => test(r[index] ?? '')).length / (sample.length || 1)
  const all = Array.from({ length: width }, (_, i) => i)
  const date = all.find(i => share(i, c => parseDate(c)) > 0.6)
  const amount = all.find(i => i !== date && share(i, c => Number.isFinite(parseAmount(c))) > 0.6)
  const title = all.filter(i => i !== date && i !== amount).sort((a, b) => share(b, c => /[a-z]{3}/i.test(c)) - share(a, c => /[a-z]{3}/i.test(c)))[0]
  return { header: -1, columns: { date, amount, title } }
}

/** Turns rows into entries. `expensesPositive` is for files that list spending without a minus sign. */
export function toEntries(rows, { header, columns }, { currency = 'RON', expensesPositive = false, suggest = () => '', now } = {}) {
  const body = rows.slice(header + 1)
  const dates = body.map(row => row[columns.date] ?? '')
  // 03/14/2026 can only be month first; one such date decides for the whole file.
  const monthFirst = dates.some(d => /^\d{1,2}[-./](1[3-9]|2\d|3[01])[-./]\d{2,4}/.test(d)) && !dates.some(d => /^(1[3-9]|2\d|3[01])[-./]/.test(d))
  const entries = [], rejected = []
  body.forEach((row, index) => {
    const cell = name => columns[name] === undefined ? '' : row[columns[name]] ?? ''
    const occurredOn = parseDate(cell('date'), monthFirst)
    let amount = parseAmount(cell('amount')), kind
    if (columns.debit !== undefined || columns.credit !== undefined) {
      const debit = Math.abs(parseAmount(cell('debit'))) || 0, credit = Math.abs(parseAmount(cell('credit'))) || 0
      if (debit || credit) { amount = debit || credit; kind = debit ? 'Expense' : 'Income' }
    }
    if (!kind) kind = /^(income|venit)/.test(plain(cell('kind'))) ? 'Income' : /^(expense|cheltuiala)/.test(plain(cell('kind'))) ? 'Expense' : (amount < 0) !== expensesPositive ? 'Expense' : 'Income'
    const title = cell('title').replace(/[\u0000-\u001f\u007f]+/g, ' ').replace(/\s+/g, ' ').trim().slice(0, 100)
    amount = Math.round(Math.abs(amount) * 100) / 100
    const line = header + index + 2
    if (!occurredOn || (now && occurredOn > now) || occurredOn < '2000-01-01') rejected.push({ line, reason: 'dată lipsă sau necunoscută' })
    else if (!(amount > 0) || amount > 1_000_000) rejected.push({ line, reason: 'sumă lipsă sau zero' })
    else if (!title) rejected.push({ line, reason: 'descriere lipsă' })
    else {
      const own = cell('currency').toUpperCase()
      entries.push({ kind, title, amount, currency: /^[A-Z]{3}$/.test(own) ? own : own === 'LEI' ? 'RON' : currency, occurredOn,
        category: cell('category').replace(/[\u0000-\u001f\u007f]+/g, ' ').slice(0, 100) || (kind === 'Expense' ? suggest(title) : ''), note: cell('note').slice(0, 500) })
    }
  })
  return { entries, rejected }
}

/** Equal rows stay in one request: the server counts them against each other to recognise duplicates. */
export function batches(entries, size = 500) {
  const key = e => [e.occurredOn, e.kind, e.title.toUpperCase(), e.amount, e.currency].join('|')
  const sorted = entries.map(e => [key(e), e]).sort(([a], [b]) => a < b ? -1 : a > b ? 1 : 0)
  const result = []
  for (let start = 0; start < sorted.length;) {
    let end = Math.min(start + size, sorted.length)
    while (end < sorted.length && end - start < 1000 && sorted[end][0] === sorted[end - 1][0]) end++
    result.push(sorted.slice(start, end).map(([, e]) => e)); start = end
  }
  return result
}
