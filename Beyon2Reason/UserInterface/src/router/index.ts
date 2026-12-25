import { createRouter, createWebHashHistory } from 'vue-router'

// Hash history: Photino serves a static index.html.
const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', name: 'evolution', component: () => import('../views/EvolutionView.vue') },
    { path: '/design', name: 'design', component: () => import('../views/DesignView.vue') },
    { path: '/rules', name: 'rules', component: () => import('../views/RulesView.vue') },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})

export default router
