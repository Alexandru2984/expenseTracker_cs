const decimals = { minimumFractionDigits: 2, maximumFractionDigits: 2 }
const formatter = new Intl.NumberFormat('ro-RO', decimals)
export const number = value => formatter.format(Number(value) || 0)
export const money = (value, currency) => `${number(value)} ${currency}`
export const percent = value => `${Math.abs(value).toLocaleString('ro-RO', { maximumFractionDigits: 0 })}%`

const pad = value => String(value).padStart(2, '0')
export const isoDay = date => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
export const today = () => isoDay(new Date())
export const thisMonth = () => today().slice(0, 7)
/** Calendar dates have no time zone; noon UTC keeps them on the same day everywhere. */
const at = iso => new Date(`${iso.length === 7 ? iso + '-01' : iso}T12:00:00Z`)
const shown = (iso, options) => at(iso).toLocaleDateString('ro-RO', { ...options, timeZone: 'UTC' })
export const dayLabel = iso => shown(iso, { day: 'numeric', month: 'short' })
export const fullDay = iso => shown(iso, { day: 'numeric', month: 'long', year: 'numeric' })
export const weekday = iso => shown(iso, { weekday: 'long', day: 'numeric', month: 'long' })
export const monthLabel = iso => shown(iso, { month: 'long', year: 'numeric' })
export const monthName = iso => shown(iso, { month: 'long' })
export const shortMonth = iso => shown(iso, { month: 'short' }).replace('.', '')
export const stamp = value => new Date(value).toLocaleString('ro-RO', { dateStyle: 'medium', timeStyle: 'short' })
export function addDays(iso, days) { const date = at(iso); date.setUTCDate(date.getUTCDate() + days); return date.toISOString().slice(0, 10) }
export function addMonths(month, count) { const date = at(month); date.setUTCMonth(date.getUTCMonth() + count); return date.toISOString().slice(0, 7) }
export const daysBetween = (from, to) => Math.round((at(to) - at(from)) / 86_400_000)
export const daysInMonth = month => { const [year, index] = month.split('-').map(Number); return new Date(Date.UTC(year, index, 0)).getUTCDate() }
/** Romanian puts "de" between a number and its noun from 20 on, except after 101–119 and the like. */
export const plural = (count, one, many) => `${count} ${count === 1 ? one : count && (count % 100 === 0 || count % 100 >= 20) ? `de ${many}` : many}`
