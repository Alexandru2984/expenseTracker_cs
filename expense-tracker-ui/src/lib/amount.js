/**
 * Reads "1.234,50", "1,234.50", "12.5", "-40" or "1 200 lei" as a number; NaN when it is not an amount.
 * One separator followed by exactly three digits groups thousands, as in "1.200".
 */
export function parseAmount(text) {
  let value = String(text ?? '').replace(/[\s\u00a0\u202f']/g, '').replace(/−/g, '-').replace(/^[A-Za-z€$£]+|[A-Za-z€$£]+$/g, '')
  const negative = /^\(.*\)$/.test(value) || /^-|-$/.test(value)
  value = value.replace(/^[(+-]+|[)-]+$/g, '')
  if (!/^\d[\d.,]*$/.test(value)) return NaN
  const last = Math.max(value.lastIndexOf(','), value.lastIndexOf('.'))
  if (last >= 0) {
    const separator = value[last], whole = value.slice(0, last), fraction = value.slice(last + 1)
    const repeated = whole.includes(separator), mixed = /[.,]/.test(whole.replaceAll(separator, ''))
    const grouping = /^\d{1,3}([.,]\d{3})*$/.test(value) && value[0] !== '0' && !mixed && fraction.length === 3
    if (grouping) value = value.replace(/[.,]/g, '')
    else if (repeated || !/^\d{1,3}([.,]\d{3})*$|^\d+$/.test(whole)) return NaN
    else value = `${whole.replace(/[.,]/g, '')}.${fraction || 0}`
  }
  const result = Number(value)
  return negative ? -result : result
}
