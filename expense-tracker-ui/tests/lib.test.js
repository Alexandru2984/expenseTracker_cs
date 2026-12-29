import assert from 'node:assert/strict'
import test from 'node:test'
import { parseAmount } from '../src/lib/amount.js'
import { suggestCategory } from '../src/lib/categories.js'
import { batches, decode, guessColumns, parseCsv, parseDate, toEntries } from '../src/lib/csv.js'
import { addDays, addMonths, daysInMonth, plural } from '../src/lib/format.js'
import { parseQuick } from '../src/lib/quickAdd.js'
import { splitIncome } from '../src/lib/split.js'

test('amounts in Romanian and English notation', () => {
  for (const [text, value] of [['12', 12], ['12,5', 12.5], ['12.50', 12.5], ['1.234,50', 1234.5], ['1,234.50', 1234.5], ['1.200', 1200], ['1.234.567', 1234567],
    ['-40', -40], ['−40,10', -40.1], ['(12,00)', -12], ['1 200 lei', 1200], ['€9.99', 9.99], ['12,00-', -12], ['0,5', 0.5], ['1200.5', 1200.5]]) assert.equal(parseAmount(text), value, text)
  for (const text of ['', 'abc', '1,2,3', '12..5', '1.23.4', null, '12a5', '-']) assert.ok(Number.isNaN(parseAmount(text)), String(text))
})

test('an income is split without losing a ban', () => {
  assert.deepEqual(splitIncome(5000, [50, 30, 20]), [2500, 1500, 1000]); assert.deepEqual(splitIncome(0, [50, 30, 20]), [0, 0, 0])
  for (const income of [0.01, 33.33, 4871.37, 9999999.99]) for (const shares of [[50, 30, 20], [60, 30, 10], [70, 20, 10]]) {
    const parts = splitIncome(income, shares)
    assert.equal(parts.reduce((sum, part) => sum + Math.round(part * 100), 0), Math.round(income * 100)); assert.ok(parts.every(part => part >= 0))
  }
})

test('quick entry reads amount, currency, day and kind', () => {
  const now = '2026-12-29' // a Tuesday
  const quick = text => parseQuick(text, { now })
  assert.deepEqual(quick('cafea 12,50'), { kind: 'Expense', title: 'Cafea', amount: 12.5, currency: 'RON', occurredOn: now })
  assert.deepEqual(quick('taxi 30 lei ieri'), { kind: 'Expense', title: 'Taxi', amount: 30, currency: 'RON', occurredOn: '2026-12-28' })
  assert.deepEqual(quick('hotel 120€ 14.11'), { kind: 'Expense', title: 'Hotel', amount: 120, currency: 'EUR', occurredOn: '2026-11-14' })
  assert.deepEqual(quick('12.50 cafea'), { kind: 'Expense', title: 'Cafea', amount: 12.5, currency: 'RON', occurredOn: now })
  assert.equal(quick('2 cafele 24').amount, 24); assert.equal(quick('2 cafele 24').title, '2 cafele')
  assert.equal(quick('salariu 5.200').kind, 'Income'); assert.equal(quick('salariu 5.200').amount, 5200); assert.equal(quick('restituire +50').kind, 'Income')
  assert.equal(quick('piață 80 sâmbătă').occurredOn, '2026-12-26'); assert.equal(quick('piață 80 marți').occurredOn, '2026-12-22')
  assert.equal(quick('chirie 1.500 euro').currency, 'EUR'); assert.equal(quick('cadou 31.12 100').occurredOn, '2025-12-31')
  for (const text of ['', 'cafea', '12', '   ', 'cafea 0', 'cafea -5x']) assert.equal(quick(text), null, text)
})

test('categories come from history first', () => {
  assert.equal(suggestCategory('LIDL Cluj 0123'), 'Mâncare'); assert.equal(suggestCategory('Bolt Food'), 'Restaurante'); assert.equal(suggestCategory('Bolt'), 'Transport')
  assert.equal(suggestCategory('lidl', [{ title: 'Lidl', category: 'Casă' }]), 'Casă'); assert.equal(suggestCategory('ceva'), '')
})

test('a bank statement with a preamble, debit and credit columns', () => {
  const rows = parseCsv('\ufeffExtras de cont;;;\r\nTitular;"Ana ""A"" Pop";;\r\nData;Descriere;Debit;Credit\r\n05.12.2026;"Kaufland; Cluj";1.234,50;\r\n06.12.2026;Salariu;;5.000,00\r\nfoo;x;1;\r\n')
  const guess = guessColumns(rows); assert.equal(guess.header, 2); assert.deepEqual(guess.columns, { date: 0, title: 1, debit: 2, credit: 3 })
  const { entries, rejected } = toEntries(rows, guess, { suggest: suggestCategory })
  assert.deepEqual(entries.map(e => [e.kind, e.title, e.amount, e.occurredOn, e.category]), [['Expense', 'Kaufland; Cluj', 1234.5, '2026-12-05', 'Mâncare'], ['Income', 'Salariu', 5000, '2026-12-06', '']])
  assert.deepEqual(rejected.map(r => r.line), [6])
})

test('signed amounts, month-first dates and files without a header', () => {
  const file = 'Completed Date,Description,Amount,Currency\n2026-12-01 10:20:30,Uber,-23.40,EUR\n2026-12-02 08:00:00,Top-up,100.00,EUR\n'
  const rows = parseCsv(file), result = toEntries(rows, guessColumns(rows)).entries
  assert.deepEqual(result.map(e => [e.kind, e.amount, e.currency, e.occurredOn]), [['Expense', 23.4, 'EUR', '2026-12-01'], ['Income', 100, 'EUR', '2026-12-02']])
  const us = parseCsv('Date,Description,Amount\n03/04/2026,A,5\n03/14/2026,B,6\n'); assert.deepEqual(toEntries(us, guessColumns(us), { expensesPositive: true }).entries.map(e => [e.kind, e.occurredOn]), [['Expense', '2026-03-04'], ['Expense', '2026-03-14']])
  const bare = parseCsv('01.12.2026;Metrou;-5\n02.12.2026;Paine;-7,5\n'); assert.deepEqual(guessColumns(bare), { header: -1, columns: { date: 0, amount: 2, title: 1 } })
  assert.equal(parseDate('5 dec. 2026'), '2026-12-05'); assert.equal(parseDate('31.02.2026'), null); assert.equal(parseDate('12-May-2026'), '2026-05-12')
  assert.equal(toEntries(bare, guessColumns(bare), { now: '2026-12-01' }).rejected.length, 1)
})

test('our own export can be imported again', () => {
  const rows = parseCsv('\ufeffDate,Kind,Title,Amount,Currency,Category,Note\r\n2026-12-01,Expense,Cafea,12.50,RON,Restaurante,\r\n2026-12-01,Income,Salariu,5000.00,RON,Salariu,"a,b"\r\n')
  assert.deepEqual(toEntries(rows, guessColumns(rows)).entries.map(e => [e.kind, e.title, e.amount, e.category, e.note]), [['Expense', 'Cafea', 12.5, 'Restaurante', ''], ['Income', 'Salariu', 5000, 'Salariu', 'a,b']])
})

test('equal rows never split across two requests', () => {
  const row = (title, amount) => ({ kind: 'Expense', title, amount, currency: 'RON', occurredOn: '2026-12-01' })
  const result = batches([row('a', 1), row('b', 2), row('A', 1), row('c', 3), row('b', 2)], 2)
  assert.deepEqual(result.map(b => b.map(e => e.title.toLowerCase()).join('')), ['aa', 'bb', 'c'])
})

test('old bank code pages stay readable', () => {
  assert.equal(decode(new Uint8Array([0x50, 0xe2, 0x69, 0x6e, 0x65])), 'Pâine'); assert.equal(decode(new TextEncoder().encode('Pâine')), 'Pâine')
})

test('calendar arithmetic and Romanian plurals', () => {
  assert.equal(addMonths('2026-12', 1), '2027-01'); assert.equal(addMonths('2026-01', -1), '2025-12'); assert.equal(addDays('2026-12-31', 1), '2027-01-01'); assert.equal(daysInMonth('2028-02'), 29)
  assert.deepEqual([1, 2, 19, 20, 100, 101, 120, 0].map(n => plural(n, 'plată', 'plăți')), ['1 plată', '2 plăți', '19 plăți', '20 de plăți', '100 de plăți', '101 plăți', '120 de plăți', '0 plăți'])
})

test('bank files keep Romanian letters in both encodings', () => {
  assert.equal(decode(Buffer.from('Pia\xfe\xe3 \xbaosea', 'latin1')), 'Piață șosea')
  assert.equal(decode(Buffer.from('Piaţă Şosea', 'utf8')), 'Piață Șosea')
})
