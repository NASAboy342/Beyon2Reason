import { markRaw, ref, shallowRef } from 'vue'
import { defineStore } from 'pinia'
import { simApi, type SimInfo } from '@/services/simApi'
import { SimSocket, type SocketStatus } from '@/services/simSocket'
import { SimFeed } from '@/helpers/simFeed'
import { EffectsEngine } from '@/helpers/effectsEngine'
import { binaryFrameKind, parseEffectsFrame } from '@/helpers/effects'
import type { ProductionFrame } from '@/helpers/production'
import { SnapshotError, SNAPSHOT_VERSION, isPaused } from '@/helpers/snapshot'
import type { EconomyFrame } from '@/helpers/economy'
import type { FogFrame } from '@/helpers/fog'
import { rejectionText } from '@/helpers/rejections'
import { budgetPercent, megabytesPerSec } from '@/helpers/simStats'

export type SimStatus = 'connecting' | 'live' | 'paused' | 'reconnecting' | 'offline'

/** 'demo' is the wandering stress test; 'game' is the playable game (the server swaps its world when the first connection says so). */
export type SimMode = 'demo' | 'game'

const READOUT_INTERVAL_MS = 250

/**
 * UI state of the simulation. The data that changes every frame (snapshots, interpolation) lives in `feed`, outside Vue's
 * reactivity (markRaw): the renderer reads it directly. What is reactive here is the readout, refreshed 4 times a second.
 */
export const useSimStore = defineStore('sim', () => {
  const feed = markRaw(new SimFeed())
  /** Shots, impacts, explosions and build beams: decoration drawn by the canvas, not reactive. */
  const effects = markRaw(new EffectsEngine())
  const info = ref<SimInfo | null>(null)
  const status = ref<SimStatus>('connecting')
  const error = ref<string | null>(null)
  const mode = ref<SimMode>('demo')
  /** Whether an AI plays the other team in the game (the server keeps the setting for "New game"). */
  const opponentAi = ref(true)
  /** Whether the fog of war hides what you cannot see (kept by the server for "New game"). */
  const fogOfWar = ref(true)
  const fog = shallowRef<FogFrame | null>(null)
  const economy = shallowRef<EconomyFrame | null>(null)
  /** What the factories of your team are making. */
  const production = shallowRef<ProductionFrame | null>(null)
  /** The last order the world dropped, in words; `at` changes with every one so a repeated message still shows again. */
  const rejection = shallowRef<{ text: string; at: number } | null>(null)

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
  let modeCommandSent = false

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

  /** The first time the socket is live the server is told which world to run: the game (new game) or the demo (ends a running game). */
  function sendModeCommand() {
    if (modeCommandSent) return
    modeCommandSent = socket?.send(mode.value === 'game' ? { type: 'startGame', opponentAi: opponentAi.value, fogOfWar: fogOfWar.value } : { type: 'stopGame' }) ?? false
  }

  async function start(requestedMode: SimMode = 'demo', options: { opponentAi?: boolean; fogOfWar?: boolean } = {}) {
    if (socket) return
    mode.value = requestedMode
    if (options.opponentAi !== undefined) opponentAi.value = options.opponentAi
    if (options.fogOfWar !== undefined) fogOfWar.value = options.fogOfWar
    fog.value = null
    modeCommandSent = false
    economy.value = null
    production.value = null
    effects.clear()
    rejection.value = null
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
        if (binaryFrameKind(buffer) === 'effects') {
          const frame = parseEffectsFrame(buffer)
          if (frame) effects.push(frame, performance.now())
          return
        }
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
        if (s === 'live') sendModeCommand()
      },
      onEconomy: (frame) => (economy.value = frame),
      onFog: (frame) => (fog.value = frame),
      onProduction: (frame) => (production.value = frame),
      onOrderRejected: (rejected) => (rejection.value = { text: rejectionText(rejected), at: performance.now() }),
    })
    socket.start()
    timer = setInterval(refreshReadout, READOUT_INTERVAL_MS)
  }

  function stop() {
    if (timer) clearInterval(timer)
    timer = null
    socket?.stop()
    socket = null
    economy.value = null
    production.value = null
    fog.value = null
    feed.clear()
    effects.clear()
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
  /** A new game with or without the AI opponent (also the way to switch the opponent). */
  function startNewGame(withOpponentAi: boolean, withFogOfWar: boolean = fogOfWar.value): boolean {
    opponentAi.value = withOpponentAi
    fogOfWar.value = withFogOfWar
    return send({ type: 'startGame', opponentAi: withOpponentAi, fogOfWar: withFogOfWar })
  }
  const clearError = () => (error.value = null)
  const setError = (message: string) => (error.value = message)

  return {
    feed, effects, info, status, error, mode, opponentAi, fogOfWar, fog, economy, production, rejection,
    count, paused, tick, tickRateHz, serverTickMs, budgetPct, snapshotsPerSec, mbPerSec, fps, worldWidth, worldHeight,
    start, stop, send, startNewGame, setCount, pause, resume, togglePause, reset, clearError, setError,
  }
})
