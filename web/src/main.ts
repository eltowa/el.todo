import { createApp } from 'vue'
import { createPinia } from 'pinia'
import { VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import ConfirmationService from 'primevue/confirmationservice'
import { TodoPreset } from '@/shared/tokens/prime-preset'
import { useTheme } from '@/shared/ui/theme'
import { queryClient } from '@/shared/api/queryClient'
import { router } from '@/app/router'
import App from './App.vue'
import '@/styles/global.css'

const app = createApp(App)

app.use(createPinia())
app.use(router)
app.use(VueQueryPlugin, { queryClient })
app.use(PrimeVue, {
  ripple: true,
  theme: {
    preset: TodoPreset,
    options: { darkModeSelector: '[data-theme="dark"]' },
  },
})
app.use(ToastService)
app.use(ConfirmationService)

useTheme().initialize()

app.mount('#app')
