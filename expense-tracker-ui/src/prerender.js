import { createSSRApp, h, ref } from 'vue'
import { renderToString } from 'vue/server-renderer'
import CalculatorView from './views/CalculatorView.vue'
import DemoIntro from './views/DemoIntro.vue'
import LandingView from './views/LandingView.vue'
import NotFoundView from './views/NotFoundView.vue'
import { calculatorQuestions, questions } from './lib/questions.js'

const address = 'https://expenses.micutu.com/', calculator = `${address}calculator-abonamente`
const application = { '@type': 'WebApplication', '@id': `${address}#app`, name: 'Expense Tracker', url: address, inLanguage: 'ro', applicationCategory: 'FinanceApplication', operatingSystem: 'Web', browserRequirements: 'JavaScript',
  description: 'Evidența cheltuielilor, abonamentelor, bugetelor și economiilor, în română.', offers: { '@type': 'Offer', price: '0', priceCurrency: 'RON' } }
const faq = (page, list) => ({ '@type': 'FAQPage', '@id': `${page}#intrebari`, inLanguage: 'ro', mainEntity: list.map(q => ({ '@type': 'Question', name: q.question, acceptedAnswer: { '@type': 'Answer', text: q.answer } })) })

function render(view, wrapper = {}) {
  const app = createSSRApp({ render: () => h('div', wrapper, [h(view)]) })
  app.provide('theme', { isDark: ref(false), toggleTheme() {} })
  return renderToString(app)
}

/** Every public page as HTML, so it can be read, indexed and shown before any JavaScript runs. */
export const pages = async () => ({
  // Hidden for somebody who is signed in, until the application takes over.
  '/index.html': { html: await render(LandingView, { 'data-prerendered': '' }), graph: [application, faq(address, questions)] },
  '/calculator-abonamente/index.html': { html: await render(CalculatorView), graph: [
    { '@type': 'WebPage', '@id': calculator, url: calculator, name: 'Calculator de abonamente', inLanguage: 'ro', isPartOf: { '@id': `${address}#app` } },
    { '@type': 'BreadcrumbList', itemListElement: [{ '@type': 'ListItem', position: 1, name: 'Expense Tracker', item: address }, { '@type': 'ListItem', position: 2, name: 'Calculator de abonamente', item: calculator }] },
    application, faq(calculator, calculatorQuestions)] },
  '/demo/index.html': { html: await render(DemoIntro) },
  '/404.html': { html: await render(NotFoundView) }
})
