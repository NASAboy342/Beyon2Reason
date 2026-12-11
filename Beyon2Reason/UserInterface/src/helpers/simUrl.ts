/** ws(s)://host/sim for the page's own origin: Vite proxies it in dev, the same server answers it in the packaged app. */
export function buildSimUrl(location: { protocol: string; host: string }): string {
  return `${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/sim`
}

/** ws(s)://host/evo: the evolution world's stream (same proxy and server as /sim). */
export function buildEvolutionUrl(location: { protocol: string; host: string }): string {
  return `${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/evo`
}

/** Delay before reconnect attempt number `attempt` (0-based): 250 ms, doubling, at most 5 s. */
export function backoffMs(attempt: number): number {
  return Math.min(5000, 250 * 2 ** Math.max(0, attempt))
}
