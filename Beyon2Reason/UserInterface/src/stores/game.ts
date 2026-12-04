import { computed, ref, shallowRef } from 'vue'
import { defineStore } from 'pinia'
import { gameApi } from '@/services/gameApi'
import { useSimStore } from '@/stores/sim'
import { LOCAL_TEAM, type GameRulesDto, type UnitDefinitionDto } from '@/helpers/gameTypes'
import { EMPTY_SELECTION, makeSelection, pruneSelection, type Selection, type UnitBuffer } from '@/helpers/selection'
import { firstFactoryIndex, productionOptionsOf, structuresBuildableBy, summarizeSelection, type SelectionLine } from '@/helpers/buildMenu'
import { assistCommand, buildCommand, moveCommand, moveFormationCommand, produceCommand, spawnArmiesCommand } from '@/helpers/orders'
import type { Point } from '@/helpers/formation'
import { reportOfFactory } from '@/helpers/production'
import { teamEconomy } from '@/helpers/economy'

const TOAST_MILLISECONDS = 4000

/**
 * What the person playing is doing: the unit definitions, the selection, "placing a structure" and "move mode", and the orders.
 * The snapshots and the connection live in the sim store; the game store only turns selections into commands.
 */
export const useGameStore = defineStore('game', () => {
  const sim = useSimStore()

  const definitions = shallowRef<UnitDefinitionDto[]>([])
  const rules = shallowRef<GameRulesDto | null>(null)
  const loadError = ref<string | null>(null)

  const selection = shallowRef<Selection>(EMPTY_SELECTION)
  const summary = shallowRef<SelectionLine[]>([])
  /** The structure that follows the pointer until a left-click places it. */
  const placing = shallowRef<UnitDefinitionDto | null>(null)
  /** The M key: the next left-click is a move order. */
  const moveMode = ref(false)
  const toast = shallowRef<{ text: string; at: number } | null>(null)
  let toastTimer: ReturnType<typeof setTimeout> | null = null

  const radiusOfType = computed(() => definitions.value.map((definition) => definition.radius))
  const buildOptions = computed(() => structuresBuildableBy(selection.value.types, definitions.value))
  const factoryIndex = computed(() => firstFactoryIndex(selection.value.indices, selection.value.types, definitions.value))
  const productionOptions = computed(() => {
    const position = selection.value.indices.indexOf(factoryIndex.value)
    return position < 0 ? [] : productionOptionsOf(selection.value.types[position]!, definitions.value)
  })
  /** What the selected factory is making (null when it is idle or nothing is selected). */
  const factoryReport = computed(() => reportOfFactory(sim.production, factoryIndex.value))
  const myEconomy = computed(() => teamEconomy(sim.economy, LOCAL_TEAM))
  const rivalEconomy = computed(() => sim.economy?.teams.find((entry) => entry.team !== LOCAL_TEAM) ?? null)

  async function load() {
    loadError.value = null
    try {
      const loaded = await gameApi.definitions()
      definitions.value = loaded.unitDefinitions
      rules.value = loaded.gameRules
    } catch (caught) {
      loadError.value = `Game data not available: ${caught instanceof Error ? caught.message : String(caught)}`
    }
  }

  function showToast(text: string) {
    toast.value = { text, at: performance.now() }
    if (toastTimer) clearTimeout(toastTimer)
    toastTimer = setTimeout(() => (toast.value = null), TOAST_MILLISECONDS)
  }

  function cancelModes() {
    placing.value = null
    moveMode.value = false
  }

  function clearSelection() {
    selection.value = EMPTY_SELECTION
    summary.value = []
    cancelModes()
  }

  function select(indices: number[], buffer: UnitBuffer) {
    selection.value = makeSelection(indices, buffer)
    refresh(buffer, sim.feed.count)
  }

  /** Called a few times a second with the newest snapshot: forgets units that died or were replaced and updates the panel numbers. */
  function refresh(buffer: UnitBuffer, count: number) {
    const pruned = pruneSelection(selection.value, buffer, count, LOCAL_TEAM)
    if (pruned !== selection.value) {
      selection.value = pruned
      if (pruned.indices.length === 0) cancelModes()
    }
    summary.value = summarizeSelection(pruned.indices, buffer, definitions.value)
  }

  function startPlacing(definition: UnitDefinitionDto) {
    moveMode.value = false
    placing.value = definition
  }

  function startMoveMode() {
    if (selection.value.indices.length === 0) return showToast('Select units first.')
    placing.value = null
    moveMode.value = true
  }

  function moveSelectedTo(x: number, y: number): boolean {
    if (selection.value.indices.length === 0) {
      showToast('Select units first.')
      return false
    }
    moveMode.value = false
    return sim.send(moveCommand(selection.value.indices, x, y))
  }

  /** The units walk into a drawn formation: `places` holds one place for every selected unit that can move. */
  function moveSelectedInFormation(places: Point[]): boolean {
    if (selection.value.indices.length === 0 || places.length === 0) return false
    moveMode.value = false
    return sim.send(moveFormationCommand(selection.value.indices, places))
  }

  function buildAt(definition: UnitDefinitionDto, x: number, y: number): boolean {
    if (selection.value.indices.length === 0) return false
    placing.value = null
    return sim.send(buildCommand(selection.value.indices, definition.identifier, x, y))
  }

  function assist(siteIndex: number): boolean {
    if (selection.value.indices.length === 0) {
      showToast('Select builders first.')
      return false
    }
    return sim.send(assistCommand(selection.value.indices, siteIndex))
  }

  function produce(definition: UnitDefinitionDto, count: number): boolean {
    if (factoryIndex.value < 0) return false
    return sim.send(produceCommand(factoryIndex.value, definition.identifier, count))
  }

  /** Stress test: both sides get this many units and march at each other. */
  const spawnArmies = (unitsPerTeam: number): boolean => sim.send(spawnArmiesCommand(unitsPerTeam))

  return {
    definitions, rules, loadError, selection, summary, placing, moveMode, toast,
    radiusOfType, buildOptions, factoryIndex, productionOptions, myEconomy, rivalEconomy, factoryReport,
    load, showToast, cancelModes, clearSelection, select, refresh, startPlacing, startMoveMode, moveSelectedTo, moveSelectedInFormation, buildAt, assist, produce, spawnArmies,
  }
})
