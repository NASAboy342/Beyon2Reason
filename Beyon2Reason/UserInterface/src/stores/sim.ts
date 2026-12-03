import { markRaw, ref } from 'vue'
import { defineStore } from 'pinia'
import { simApi, type SimInfo } from '@/services/simApi'
import { SimSocket, type SocketStatus } from '@/services/simSocket'
import { SimFeed } from '@/helpers/simFeed'
import { SnapshotError, SNAPSHOT_VERSION, isPaused } from '@/helpers/snapshot'
import { budgetPercent, megabytesPerSec } from '@/helpers/simStats'

export type SimStatus = 'connecting' | 'live' | 'paused' | 'reconnecting' | 'offline'

const READOUT_INTERVAL_MS = 250

/**
 * UI state of the simulation. The data that changes every frame (snapshots, interpolation) lives in `feed`, outside Vue's
 * reactivity (markRaw): the renderer reads it directly. What is reactive here is the readout, refreshed 4 times a second.
 */
export const useSimStore = defineStore('sim', () => {
  const feed = markRaw(new SimFeed())
  const info = ref<SimInfo | null>(null)
  const status = ref<SimStatus>('connecting')
  const error = ref<string | null>(null)

  // readout
  const count = ref(0)
  const paused = ref(false)
  const tick = ref(0)
  const tickRateHz = ref(30)
  const serverTickMs = ref(0)
  const budgetPct = ref(0)
  const snapshotsPerSec = ref(0)
  const mbPerSec = ref(0)
  const fps = ref(0)
  const worldWidth = ref(4096)
  const worldHeight = ref(4096)

  let socket: SimSocket | null = null
  let socketStatus: SocketStatus = 'connecting'
  let timer: ReturnType<typeof setInterval> | null = null

  function updateStatus() {
    if (socketStatus === 'live') status.value = paused.value ? 'paused' : 'live'
    else if (socketStatus === 'closed') status.value = 'offline'
    else status.value = socketStatus
  }

  function refreshReadout() {
    const now = performance.now()
    feed.stats.refresh(now)
    const h = feed.header
    if (h) {
      count.value = h.count
      paused.value = isPaused(h)
      tick.value = h.tick
      tickRateHz.value = h.tickRateHz
      worldWidth.value = h.worldWidth
      worldHeight.value = h.worldHeight
    }
    const s = feed.stats
    serverTickMs.value = s.serverTickMs
    budgetPct.value = budgetPercent(s.serverTickMs, tickRateHz.value)
    snapshotsPerSec.value = s.snapshotsPerSec
    mbPerSec.value = megabytesPerSec(s.bytesPerSec)
    fps.value = s.fps
    updateStatus()
  }

  async function start() {
    if (socket) return
    error.value = null
    try {
      info.value = await simApi.info()
    } catch (e) {
      status.value = 'offline'
      error.value = `Backend not reachable: ${e instanceof Error ? e.message : String(e)}`
      return
    }
    if (info.value.snapshotVersion !== SNAPSHOT_VERSION) {
      status.value = 'offline'
      error.value = `The backend sends snapshot version ${info.value.snapshotVersion}; this UI understands version ${SNAPSHOT_VERSION}.`
      return
    }

    socket = new SimSocket({
      onBinary: (buffer) => {
        try {
          feed.push(buffer, performance.now())
        } catch (e) {
          if (e instanceof SnapshotError) error.value = e.message
          else throw e
        }
      },
      onServerError: (message) => (error.value = message),
      onStatus: (s) => {
        socketStatus = s
        updateStatus()
      },
    })
    socket.start()
    timer = setInterval(refreshReadout, READOUT_INTERVAL_MS)
  }

  function stop() {
    if (timer) clearInterval(timer)
    timer = null
    socket?.stop()
    socket = null
    feed.clear()
  }

  function send(command: Parameters<SimSocket['send']>[0]): boolean {
    const ok = socket?.send(command) ?? false
    if (!ok) error.value = 'Not connected to the simulation.'
    return ok
  }

  const setCount = (n: number) => send({ type: 'setCount', count: n })
  const pause = () => send({ type: 'pause' })
  const resume = () => send({ type: 'resume' })
  // Read the newest header, not the 4 Hz readout, so a quick double press toggles correctly.
  const togglePause = () => (feed.header && isPaused(feed.header) ? resume() : pause())
  const reset = () => send({ type: 'reset' })
  const clearError = () => (error.value = null)
  const setError = (message: string) => (error.value = message)

  return {
    feed, info, status, error,
    count, paused, tick, tickRateHz, serverTickMs, budgetPct, snapshotsPerSec, mbPerSec, fps, worldWidth, worldHeight,
    start, stop, setCount, pause, resume, togglePause, reset, clearError, setError,
  }
})
