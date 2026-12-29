export const defaultCategories = ['Mâncare', 'Restaurante', 'Transport', 'Locuință', 'Utilități', 'Sănătate', 'Cumpărături', 'Timp liber', 'Educație', 'Călătorii', 'Cadouri', 'Altele']
export const incomeCategories = ['Salariu', 'Freelancing', 'Cadouri', 'Rambursări', 'Altele']

/** Upper case without diacritics, so "mancare" and "Mâncare" match while typing. */
export const plain = text => (text ?? '').normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim()

const words = {
  Mâncare: 'kaufland lidl carrefour auchan penny profi mega image selgros metro supermarket piata paine lapte alimente bacanie freshful sezamo',
  Restaurante: 'restaurant pizza cafea cafe coffee starbucks mcdonald kfc glovo tazz wolt pranz cina shaorma sushi bar bere',
  Transport: 'uber bolt taxi metrou stb autobuz tren cfr benzina motorina omv petrom mol rompetrol lukoil parcare rovinieta itp service auto',
  Locuință: 'chirie rata ipoteca intretinere dedeman ikea leroy jysk mobila',
  Utilități: 'enel eon engie electrica hidroelectrica gaze curent apa nova digi orange vodafone internet telefon',
  Sănătate: 'farmacie catena sensiblu dona tei medic dentist analize regina maria medlife synevo sanador',
  Cumpărături: 'emag altex zara decathlon pepco action fashion days haine pantofi amazon temu',
  'Timp liber': 'cinema film teatru concert bilet joc steam carte carturesti sala fitness',
  Educație: 'curs scoala facultate udemy meditatii manual',
  Călătorii: 'hotel booking airbnb wizz ryanair tarom zbor vacanta',
  Cadouri: 'cadou flori'
}
const phrases = Object.entries(words).flatMap(([category, list]) => list.split(' ').map(word => [word, category]))

/** What this account used last time for the same text wins over the general word list. */
export function suggestCategory(title, history = []) {
  const text = plain(title)
  if (!text) return ''
  const known = history.find(entry => entry.category && plain(entry.title) === text)
  if (known) return known.category
  const tokens = new Set(text.split(/[^a-z0-9]+/))
  const all = ` ${text} `
  if (all.includes('bolt food') || all.includes('uber eats')) return 'Restaurante'
  return phrases.find(([word]) => tokens.has(word))?.[1] ?? ''
}
