import { createApp, h, provide } from 'vue'
import './style.css'
import { useTheme } from './lib/theme.js'
import BudgetRuleView from './views/BudgetRuleView.vue'

createApp({ setup() { provide('theme', useTheme()); return () => h(BudgetRuleView) } }).mount('#app')
