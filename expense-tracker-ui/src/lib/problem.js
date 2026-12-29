export const canceled = error => error?.code === 'ERR_CANCELED'
export function problem(error, fallback = 'A apărut o eroare. Încearcă din nou.') {
  const data = error?.response?.data
  if (error?.response?.status === 429) return data?.detail ?? data?.title ?? 'Prea multe cereri într-un timp scurt. Așteaptă un minut și încearcă din nou.'
  if (data?.errors) return Object.values(data.errors).flat().join(' ')
  return data?.detail ?? data?.title ?? fallback
}
