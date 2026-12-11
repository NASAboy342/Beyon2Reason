import { createRouter, createWebHashHistory } from 'vue-router'

// Hash history: Photino serves a static index.html.
const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', name: 'home', component: () => import('../views/HomeView.vue') },
    { path: '/simulation', name: 'simulation', component: () => import('../views/SimulationView.vue') },
    { path: '/evolution', name: 'evolution', component: () => import('../views/EvolutionView.vue') },
    { path: '/game', name: 'game', component: () => import('../views/GameView.vue') },
  ],
})

export default router
