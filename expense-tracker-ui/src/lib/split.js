/** Shares of an income, to the last ban: savings take whatever rounding leaves. */
export function splitIncome(income, [needs, wants]) {
  const all = Math.round(income * 100), first = Math.round(all * needs / 100), second = Math.round(all * wants / 100)
  return [first, second, all - first - second].map(value => value / 100)
}
