import { transactionsApi } from '../api.js'
import { problem, canceled } from './problem.js'
import { toast } from './toast.js'

export const currencies = ['RON', 'EUR', 'USD', 'GBP', 'CHF']
export const fields = ({ kind, title, amount, currency, category, occurredOn, note }) => ({ kind, title, amount: Number(amount), currency, category: category ?? '', occurredOn, note: note ?? '' })

/**
 * Deletes at once and offers to put the same entry back, instead of asking first every time.
 * `alive` belongs to the signed-in session, not to the form: the offer outlives the form that made it.
 */
export async function removeWithUndo(entry, { alive, changed }) {
  try {
    await transactionsApi.remove(entry.id, entry.version)
    if (!alive()) return false
    changed()
    toast(`Am șters „${entry.title}”.`, 'success', { label: 'Anulează ștergerea', run: async () => {
      if (!alive()) return
      try { await transactionsApi.create({ id: entry.id, ...fields(entry) }); if (alive()) { changed(); toast('Tranzacția a fost pusă la loc.', 'success') } }
      catch (e) { if (alive() && !canceled(e)) toast(problem(e, 'Tranzacția nu a putut fi pusă la loc.')) }
    } })
    return true
  } catch (e) { if (alive() && !canceled(e)) toast(problem(e, 'Tranzacția nu a putut fi ștearsă.')); return false }
}
