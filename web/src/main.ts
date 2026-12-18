import { createApp } from 'vue'
import { Quasar, Notify } from 'quasar'
import '@quasar/extras/material-icons/material-icons.css'
import 'quasar/dist/quasar.css'
import 'vxe-table/lib/style.css'
import '@vue-flow/core/dist/style.css'
import '@vue-flow/core/dist/theme-default.css'
import '@vue-flow/controls/dist/style.css'
import '@vue-flow/minimap/dist/style.css'
import './styles.css'
import App from './App.vue'
import VxeUITable from 'vxe-table'

const app = createApp(App)
app.use(Quasar, { plugins: { Notify } })
app.use(VxeUITable)
app.mount('#app')
