import { createRouter, createWebHashHistory } from 'vue-router'

// Hash history: Photino serves a static index.html.
const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', name: 'evolution', component: () => import('../views/EvolutionView.vue') },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})

export default router
