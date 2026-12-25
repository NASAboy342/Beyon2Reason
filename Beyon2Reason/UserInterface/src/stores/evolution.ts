import { markRaw, ref, shallowRef } from 'vue'
import { defineStore } from 'pinia'
import { creatureApi, type CreatureInfo, type Genome } from '@/services/creatureApi'
import { evoApi, type EvolutionInfo, type EvolutionSave } from '@/services/evoApi'
import { EvolutionSocket, type EvolutionCommand, type SocketStatus } from '@/services/evoSocket'
import { EvolutionFrameError, EVOLUTION_VERSION, parseEvolutionFrame, type EvolutionFrame } from '@/helpers/evolutionFrame'
import { StatsHistory, type EvolutionStats, type HistoryPoint, type OrganismDetail } from '@/helpers/evolutionStats'
import { toolCommand, type ToolId } from '@/helpers/evolutionTools'
import { soundEngine } from '@/services/soundEngine'
import { EFFECTS_STORAGE_KEY, nextEffectsLevel, parseEffectsLevel, type EffectsLevel } from '@/helpers/effectsSettings'

export type EvolutionStatus = 'connecting' | 'live' | 'paused' | 'reconnecting' | 'offline'

const READOUT_INTERVAL_MS = 250
const DOT_GRID_STORAGE_KEY = 'beyon2reason-show-dot-grid'
const CREATURE_STORAGE_KEY = 'beyon2reason-selected-creature'
const MINIMAP_STORAGE_KEY = 'beyon2reason-show-minimap'
const SOUND_STORAGE_KEY = 'beyon2reason-sound'

function readStored(key: string): string | null {
  try {
    return localStorage.getItem(key)
  } catch {
    return null
  }
}
function writeStored(key: string, value: string) {
  try {
    localStorage.setItem(key, value)
  } catch {
    /* storage unavailable: the choice just is not remembered */
  }
}

function readSelectedCreature(): string | null {
  try {
    return localStorage.getItem(CREATURE_STORAGE_KEY)
  } catch {
    return null
  }
}

function readShowDotGrid(): boolean {
  try {
    return localStorage.getItem(DOT_GRID_STORAGE_KEY) === '1'
  } catch {
    return false
  }
}

/**
 * UI state of the evolution view. The newest frame (and the one before it, for blending) is kept outside Vue's reactivity (markRaw):
 * the canvas reads it every animation frame. What is reactive is the readout (4 times a second), the statistics, the inspected organism and the tool.
 */
export const useEvolutionStore = defineStore('evolution', () => {
  const info = ref<EvolutionInfo | null>(null)
  const status = ref<EvolutionStatus>('connecting')
  const error = ref<string | null>(null)
  const stats = shallowRef<EvolutionStats | null>(null)
  const history = ref<HistoryPoint[]>([])
  const historyBuffer = markRaw(new StatsHistory(300))
  const selectedOrganismId = ref<number | null>(null)
  const organism = shallowRef<OrganismDetail | null>(null)
  const tool = ref<ToolId>('select')
  const speed = ref(1)
  /** Draw the dot grid (the physics' spatial index, with the dots per cell) over the world. Remembered between visits. */
  const showDotGrid = ref(readShowDotGrid())
  /** The creatures the user designed (the Creature tool's list) and the one the tool drops. */
  const creatures = ref<CreatureInfo[]>([])
  const selectedCreatureId = ref<string | null>(readSelectedCreature())
  /** How much the renderer shows (Off, Low, Full) and whether the minimap is on: both remembered between visits. */
  const effects = ref<EffectsLevel>(parseEffectsLevel(readStored(EFFECTS_STORAGE_KEY)))
  const showMinimap = ref(readStored(MINIMAP_STORAGE_KEY) !== '0')
  /** Sound is off until the user turns it on (and that choice is remembered); the audio itself starts from that click. */
  const sound = ref(readStored(SOUND_STORAGE_KEY) === '1')
  /** The camera keeps the inspected organism in the middle. */
  const follow = ref(false)
  /** The genome of the inspected organism (for the brain diagram), once per selection; null until it arrives or when it cannot be had. */
  const inspectedGenome = shallowRef<{ organismId: number; genome: Genome } | null>(null)
  const saves = ref<EvolutionSave[]>([])
  /** True while a save, load or delete is in progress (the buttons wait). */
  const savesBusy = ref(false)
  /** The last thing the saves panel did, in words; `at` changes with every one. */
  const notice = shallowRef<{ text: string; at: number } | null>(null)

  // the readout of the newest frame
  const paused = ref(false)
  const tick = ref(0)
  const dotCount = ref(0)
  const photonCount = ref(0)
  const serverTickMs = ref(0)
  const framesPerSecond = ref(0)
  const worldWidth = ref(900)
  const worldHeight = ref(900)

  /** The frames the canvas draws: `latest`, and `previous` with the time each arrived, for blending. Not reactive. */
  const frames = markRaw({ latest: null as EvolutionFrame | null, previous: null as EvolutionFrame | null, latestAt: 0, previousAt: 0 })

  let socket: EvolutionSocket | null = null
  let socketStatus: SocketStatus = 'connecting'
  let timer: ReturnType<typeof setInterval> | null = null
  let framesSinceReadout = 0
  let lastReadoutAt = 0

  function updateStatus() {
    if (socketStatus === 'live') status.value = paused.value ? 'paused' : 'live'
    else if (socketStatus === 'closed') status.value = 'offline'
    else status.value = socketStatus
  }

  function refreshReadout() {
    const now = performance.now()
    const frame = frames.latest
    if (frame) {
      paused.value = frame.header.paused
      tick.value = frame.header.tick
      dotCount.value = frame.header.dotCount
      photonCount.value = frame.header.photonCount
      serverTickMs.value = frame.header.lastTickMicros / 1000
      worldWidth.value = frame.header.worldWidth
      worldHeight.value = frame.header.worldHeight
      speed.value = frame.header.speed || 1
    }
    framesPerSecond.value = lastReadoutAt === 0 ? 0 : (framesSinceReadout * 1000) / Math.max(1, now - lastReadoutAt)
    framesSinceReadout = 0
    lastReadoutAt = now
    updateStatus()
  }

  async function start() {
    if (socket) return
    error.value = null
    try {
      info.value = await evoApi.info()
    } catch (e) {
      status.value = 'offline'
      error.value = `Backend not reachable: ${e instanceof Error ? e.message : String(e)}`
      return
    }
    if (info.value.snapshotVersion !== EVOLUTION_VERSION) {
      status.value = 'offline'
      error.value = `The backend sends evolution frame version ${info.value.snapshotVersion}; this UI understands version ${EVOLUTION_VERSION}.`
      return
    }
    worldWidth.value = info.value.worldWidth
    worldHeight.value = info.value.worldHeight

    socket = new EvolutionSocket({
      onBinary: (buffer) => {
        try {
          const frame = parseEvolutionFrame(buffer)
          const isFirstFrame = frames.latest === null
          frames.previous = frames.latest
          frames.previousAt = frames.latestAt
          frames.latest = frame
          frames.latestAt = performance.now()
          framesSinceReadout++
          if (isFirstFrame) refreshReadout() // so a world that is paused shows as paused at once, not after the next readout
        } catch (e) {
          if (e instanceof EvolutionFrameError) error.value = e.message
          else throw e
        }
      },
      onServerError: (message) => (error.value = message),
      onStatus: (s) => {
        socketStatus = s
        updateStatus()
        if (s === 'live' && selectedOrganismId.value !== null) socket?.send({ type: 'inspect', organismId: selectedOrganismId.value })
      },
      onStats: (next) => {
        stats.value = next
        if (historyBuffer.push(next)) history.value = historyBuffer.points.slice()
      },
      onOrganism: (detail) => {
        if (detail.id === selectedOrganismId.value) organism.value = detail
      },
    })
    socket.start()
    timer = setInterval(refreshReadout, READOUT_INTERVAL_MS)
    void refreshSaves()
    // Sound that was left on starts again with the first click or key press (browsers keep audio locked until then).
    if (sound.value) {
      const unlock = () => void soundEngine.enable()
      window.addEventListener('pointerdown', unlock, { once: true })
      window.addEventListener('keydown', unlock, { once: true })
    }
  }

  function stop() {
    if (timer) clearInterval(timer)
    timer = null
    socket?.stop()
    socket = null
    frames.latest = frames.previous = null
    stats.value = null
    historyBuffer.clear()
    history.value = []
    selectedOrganismId.value = null
    follow.value = false
    organism.value = null
    inspectedGenome.value = null
  }

  function send(command: EvolutionCommand): boolean {
    const ok = socket?.send(command) ?? false
    if (!ok) error.value = 'Not connected to the evolution world.'
    return ok
  }

  const pause = () => send({ type: 'pause' })
  const resume = () => send({ type: 'resume' })
  // Read the newest frame, not the 4 Hz readout, so a quick double press toggles correctly.
  const togglePause = () => (frames.latest?.header.paused ? resume() : pause())
  const reset = () => {
    historyBuffer.clear()
    history.value = []
    return send({ type: 'reset' })
  }
  const setSpeed = (next: number) => send({ type: 'setSpeed', speed: next })

  function inspect(organismId: number | null) {
    selectedOrganismId.value = organismId
    if (organismId === null) follow.value = false
    organism.value = null
    inspectedGenome.value = null
    if (organismId !== null) void loadInspectedGenome(organismId)
    send(organismId === null ? { type: 'inspect' } : { type: 'inspect', organismId })
  }

  async function loadInspectedGenome(organismId: number) {
    try {
      const copy = await evoApi.organismGenome(organismId)
      if (selectedOrganismId.value === organismId) inspectedGenome.value = { organismId, genome: copy.genome }
    } catch {
      /* the organism is gone or the world is busy: the brain diagram just stays empty */
    }
  }

  /** Keeps a living organism's genome as a design of the Creature tool and the designer. Throws the backend's message when it cannot (a gone organism, a refused name or genome). */
  async function saveOrganismAsDesign(organismId: number, name: string): Promise<string> {
    const copy = await evoApi.organismGenome(organismId)
    const design = await creatureApi.save(name, `Saved from a living organism (kind #${copy.speciesId}).`, copy.genome)
    await refreshCreatures()
    return design.name
  }

  /** The current tool applied at a world point (the picking tool 'select' is done by the canvas, which knows the frame). */
  function useToolAt(toolId: ToolId, worldX: number, worldY: number): boolean {
    if (toolId === 'creature') return dropCreature(worldX, worldY)
    const command = toolCommand(toolId, worldX, worldY)
    return command ? send(command) : false
  }

  async function refreshCreatures() {
    try {
      creatures.value = await creatureApi.list()
      if (selectedCreatureId.value && !creatures.value.some((creature) => creature.id === selectedCreatureId.value)) selectedCreatureId.value = null
      if (!selectedCreatureId.value && creatures.value.length > 0) selectCreature(creatures.value[0]!.id)
    } catch (e) {
      error.value = e instanceof Error ? e.message : String(e)
    }
  }

  /** Deletes a saved creature for good (the dialog asked twice). */
  async function deleteCreature(id: string) {
    try {
      await creatureApi.remove(id)
      await refreshCreatures()
    } catch (e) {
      error.value = e instanceof Error ? e.message : String(e)
    }
  }

  function selectCreature(id: string | null) {
    selectedCreatureId.value = id
    try {
      if (id) localStorage.setItem(CREATURE_STORAGE_KEY, id)
      else localStorage.removeItem(CREATURE_STORAGE_KEY)
    } catch {
      /* storage unavailable: the choice just is not remembered */
    }
  }

  /** Drops the chosen designed creature at a world point; the answer comes later, a refusal shows as the error banner. */
  function dropCreature(worldX: number, worldY: number): boolean {
    if (!selectedCreatureId.value) {
      error.value = 'Design and save a creature first (Design page), then pick it in the Creature list.'
      return false
    }
    void creatureApi
      .spawn(selectedCreatureId.value, Math.round(worldX * 10) / 10, Math.round(worldY * 10) / 10)
      .catch((e) => (error.value = e instanceof Error ? e.message : String(e)))
    return true
  }

  async function refreshSaves() {
    try {
      saves.value = await evoApi.saves()
    } catch (e) {
      error.value = e instanceof Error ? e.message : String(e)
    }
  }

  /** Runs one saves action; the buttons wait meanwhile and a failure shows as the error banner. */
  async function withSaves(action: () => Promise<string>): Promise<boolean> {
    if (savesBusy.value) return false
    savesBusy.value = true
    try {
      notice.value = { text: await action(), at: performance.now() }
      await refreshSaves()
      return true
    } catch (e) {
      error.value = e instanceof Error ? e.message : String(e)
      return false
    } finally {
      savesBusy.value = false
    }
  }

  const saveWorld = (name: string) => withSaves(async () => `Saved “${(await evoApi.save(name)).name}”.`)

  /** The saved world replaces the running one; the curves start again from it and the inspector is closed. */
  const loadSave = (save: EvolutionSave) =>
    withSaves(async () => {
      await evoApi.load(save.id)
      historyBuffer.clear()
      history.value = []
      inspect(null)
      return `Continuing “${save.name}”.`
    })

  const deleteSave = (save: EvolutionSave) =>
    withSaves(async () => {
      await evoApi.remove(save.id)
      return `Deleted “${save.name}”.`
    })

  const setTool = (next: ToolId) => {
    tool.value = next
    if (next === 'creature') void refreshCreatures() // the list may have changed on the Design page
  }
  const toggleDotGrid = () => {
    showDotGrid.value = !showDotGrid.value
    try {
      localStorage.setItem(DOT_GRID_STORAGE_KEY, showDotGrid.value ? '1' : '0')
    } catch {
      /* storage unavailable: the choice just is not remembered */
    }
  }
  const toggleSound = async () => {
    if (!sound.value && !(await soundEngine.enable())) {
      error.value = 'Sound is not available in this window.'
      return
    }
    sound.value = !sound.value
    writeStored(SOUND_STORAGE_KEY, sound.value ? '1' : '0')
  }
  const cycleEffects = () => {
    effects.value = nextEffectsLevel(effects.value)
    writeStored(EFFECTS_STORAGE_KEY, effects.value)
  }
  const toggleMinimap = () => {
    showMinimap.value = !showMinimap.value
    writeStored(MINIMAP_STORAGE_KEY, showMinimap.value ? '1' : '0')
  }
  /** Following needs an inspected organism: without one there is nothing to follow. */
  const toggleFollow = () => {
    if (!follow.value && selectedOrganismId.value === null) {
      error.value = 'Inspect an organism first (Inspect tool, click it), then follow it.'
      return
    }
    follow.value = !follow.value
  }
  const clearError = () => (error.value = null)
  const setError = (message: string) => (error.value = message)

  return {
    info, status, error, stats, history, effects, showMinimap, follow, sound, inspectedGenome, saves, creatures, selectedCreatureId, savesBusy, notice, selectedOrganismId, organism, tool, speed, frames, showDotGrid,
    paused, tick, dotCount, photonCount, serverTickMs, framesPerSecond, worldWidth, worldHeight,
    start, stop, refreshSaves, refreshCreatures, deleteCreature, selectCreature, saveWorld, loadSave, deleteSave, send, pause, resume, togglePause, reset, setSpeed, inspect, useToolAt, setTool, toggleDotGrid, cycleEffects, toggleMinimap, toggleFollow, toggleSound, saveOrganismAsDesign, clearError, setError,
  }
})
