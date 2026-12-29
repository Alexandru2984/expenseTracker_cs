import { createApp, h, provide } from 'vue'
import './style.css'
import { useTheme } from './lib/theme.js'
import CalculatorView from './views/CalculatorView.vue'

createApp({ setup() { provide('theme', useTheme()); return () => h(CalculatorView) } }).mount('#app')
