import { createApp, h, provide, ref } from 'vue'
import './style.css'
import api, { advanceApiSession } from './api.js'
import { demoAdapter } from './demo/adapter.js'
import { demoData } from './demo/data.js'
import { createDemoServer } from './demo/server.js'
import { today } from './lib/format.js'
import { useTheme } from './lib/theme.js'
import ToastStack from './components/ToastStack.vue'
import WorkspaceView from './views/WorkspaceView.vue'

// The real workspace over invented data. The adapter is replaced before anything is asked, so no request can
// reach the API, even when somebody is signed in to a real account in the same browser.
api.defaults.adapter = demoAdapter(createDemoServer({ today, data: demoData(today()) }))
const session = ref(0), start = () => { advanceApiSession('D'.repeat(64)); session.value++ }
start()
// Signing in or out in another tab ends the session here as well; the demo simply opens a new one.
window.addEventListener('auth:boundary', start)

createApp({
  setup() {
    provide('theme', useTheme())
    return () => [h(WorkspaceView, { key: session.value, username: 'Ana', demo: true }), h(ToastStack)]
  }
}).mount('#app')
