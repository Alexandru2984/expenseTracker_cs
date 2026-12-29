import { createSSRApp, h, ref } from 'vue'
import { renderToString } from 'vue/server-renderer'
import LandingView from './views/LandingView.vue'
import { questions } from './lib/questions.js'

/** The public page as HTML, so it can be read, indexed and shown before any JavaScript runs. */
export async function landing() {
  const app = createSSRApp({ render: () => h('div', { 'data-prerendered': '' }, [h(LandingView)]) })
  app.provide('theme', { isDark: ref(false), toggleTheme() {} })
  return await renderToString(app)
}

const address = 'https://expenses.micutu.com/'
export const structuredData = {
  '@context': 'https://schema.org',
  '@graph': [
    { '@type': 'WebApplication', '@id': `${address}#app`, name: 'Expense Tracker', url: address, inLanguage: 'ro', applicationCategory: 'FinanceApplication', operatingSystem: 'Web', browserRequirements: 'JavaScript',
      description: 'Evidența cheltuielilor, abonamentelor, bugetelor și economiilor, în română.', offers: { '@type': 'Offer', price: '0', priceCurrency: 'RON' } },
    { '@type': 'FAQPage', '@id': `${address}#intrebari`, inLanguage: 'ro', mainEntity: questions.map(q => ({ '@type': 'Question', name: q.question, acceptedAnswer: { '@type': 'Answer', text: q.answer } })) }
  ]
}
