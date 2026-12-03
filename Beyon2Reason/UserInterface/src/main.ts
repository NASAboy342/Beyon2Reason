import './assets/main.css'

import { createApp } from 'vue'
import { createPinia } from 'pinia'

import App from './App.vue'
import router from './router'
import { installContextMenuPolicy } from './components/context-menu/contextPolicy'
import { installEnterActivation } from './components/context-menu/enterActivate'

installEnterActivation() // desktop standard: Enter activates the focused control
installContextMenuPolicy() // desktop standard: no browser menu ("Reload", "Back")

const app = createApp(App)
app.use(createPinia())
app.use(router)
app.mount('#app')
