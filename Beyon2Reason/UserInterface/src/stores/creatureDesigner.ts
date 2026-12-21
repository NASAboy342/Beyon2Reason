import { computed, ref, shallowRef } from 'vue'
import { defineStore } from 'pinia'
import { creatureApi, type CreatureInfo, type CreatureTemplate, type DesignCatalog, type Genome } from '@/services/creatureApi'
import {
  addDot, addHiddenNeuron, changeDotType, cleanGenome, cloneGenome, connectPorts, designFingerprint, designStats, designWarnings, duplicateBranch, layoutBody,
  mirrorBranch, newGenome, removeConnection, removeLastHiddenNeuron, removeSubtree, setDotAngle, setWeight, degreesToRadians, type EditResult, type Port,
} from '@/helpers/creatureDesign'
import { applyPreset, type PresetId } from '@/helpers/brainPresets'
import { DesignHistory } from '@/helpers/designHistory'

export type DesignTab = 'body' | 'brain' | 'life'
export type LifeSetting = 'reproductionFraction' | 'reproductionCooldownSeconds' | 'offspringEnergy' | 'dispersalDistance' | 'mutationChance'

/** Changes to one slider within this time count as one step of the undo history. */
const COALESCE_MILLISECONDS = 800

/**
 * The creature being designed, the library of saved ones and everything the Design page remembers between visits to another screen:
 * an unsaved design survives navigation. All editing goes through `change`, which records the undo step; the rules are in helpers/creatureDesign.ts.
 */
export const useCreatureDesignerStore = defineStore('creatureDesigner', () => {
  const catalog = shallowRef<DesignCatalog | null>(null)
  const templates = ref<CreatureTemplate[]>([])
  const library = ref<CreatureInfo[]>([])
  const ready = ref(false)
  const loadError = ref<string | null>(null)

  const currentId = ref<string | null>(null)
  const name = ref('')
  const description = ref('')
  const genome = ref<Genome | null>(null)
  const baseline = ref('')
  const history = new DesignHistory<Genome>()
  const historyVersion = ref(0) // history is not reactive: this makes canUndo/canRedo update

  const tab = ref<DesignTab>('body')
  const selectedNode = ref(0)
  const selectedWire = ref<number | null>(null)
  const armedType = ref<number | null>(null)
  const mirror = ref(false)
  const pendingPort = ref<Port | null>(null)

  const busy = ref(false)
  const error = ref<string | null>(null)
  const notice = ref<string | null>(null)
  /** Set when an action would throw away unsaved work: the view asks, then runs `action` or drops it. */
  const discardPrompt = shallowRef<{ text: string; action: () => void } | null>(null)

  let lastCoalesceKey = ''
  let lastCoalesceAt = 0

  const dirty = computed(() => genome.value !== null && designFingerprint(name.value, description.value, genome.value) !== baseline.value)
  const layout = computed(() => (genome.value && catalog.value ? layoutBody(genome.value.body, catalog.value) : []))
  const stats = computed(() => (genome.value && catalog.value ? designStats(genome.value, catalog.value) : null))
  const warnings = computed(() => (genome.value && catalog.value ? designWarnings(genome.value, catalog.value) : []))
  const canUndo = computed(() => (historyVersion.value, history.canUndo))
  const canRedo = computed(() => (historyVersion.value, history.canRedo))

  // ------------------------------------------------------------------------ loading

  async function init() {
    if (ready.value) return
    loadError.value = null
    try {
      const [loadedCatalog, loadedTemplates, loadedLibrary] = await Promise.all([creatureApi.catalog(), creatureApi.templates(), creatureApi.list()])
      catalog.value = loadedCatalog
      templates.value = loadedTemplates
      library.value = loadedLibrary
      if (!genome.value) startFresh(newGenome(loadedCatalog), '', '', null, true)
      ready.value = true
    } catch (caught) {
      loadError.value = caught instanceof Error ? caught.message : String(caught)
    }
  }

  async function refreshLibrary() {
    try {
      library.value = await creatureApi.list()
    } catch (caught) {
      error.value = caught instanceof Error ? caught.message : String(caught)
    }
  }

  /** `clean` = nothing to save yet: a design opened from disk, or a brand-new untouched one. A copy or a template starts unsaved (it exists only on screen). */
  function startFresh(next: Genome, nextName: string, nextDescription: string, id: string | null, clean = id !== null) {
    genome.value = next
    name.value = nextName
    description.value = nextDescription
    currentId.value = id
    baseline.value = clean ? designFingerprint(nextName, nextDescription, next) : ''
    history.clear()
    historyVersion.value++
    selectedNode.value = 0
    selectedWire.value = null
    pendingPort.value = null
    armedType.value = null
    error.value = null
  }

  // ------------------------------------------------------------------------ editing

  /** Applies a new genome as one undo step. `coalesceKey` merges quick repeated changes (a slider being dragged) into one step. */
  function change(next: Genome, coalesceKey = '') {
    if (!genome.value) return
    const now = performance.now()
    const merge = coalesceKey !== '' && coalesceKey === lastCoalesceKey && now - lastCoalesceAt < COALESCE_MILLISECONDS
    if (!merge) history.record(cloneGenome(genome.value))
    lastCoalesceKey = coalesceKey
    lastCoalesceAt = now
    historyVersion.value++
    genome.value = next
    if (selectedNode.value >= next.body.length) selectedNode.value = next.body.length - 1
    if (selectedWire.value !== null && selectedWire.value >= next.connections.length) selectedWire.value = null
    pendingPort.value = null
    error.value = null
  }

  /** Runs an edit; on a refusal says why and changes nothing. Returns whether it worked. */
  function apply(result: EditResult, coalesceKey = ''): boolean {
    if (result.error) {
      notice.value = null
      error.value = result.error
      return false
    }
    change(result.genome, coalesceKey)
    const parts: string[] = []
    if (result.removedDots) parts.push(`${result.removedDots} dot${result.removedDots === 1 ? '' : 's'}`)
    if (result.removedConnections) parts.push(`${result.removedConnections} wire${result.removedConnections === 1 ? '' : 's'}`)
    notice.value = parts.length ? `Removed ${parts.join(' and ')}.` : null
    return true
  }

  function addDotAt(parentIndex: number, angle: number, typeId: number): boolean {
    if (!genome.value || !catalog.value) return false
    const result = addDot(genome.value, catalog.value, parentIndex, angle, typeId, mirror.value)
    if (!apply(result)) return false
    selectedNode.value = result.added![0]!
    selectedWire.value = null
    return true
  }

  function removeNode(index: number): boolean {
    if (!genome.value || !catalog.value) return false
    const result = removeSubtree(genome.value, catalog.value, index)
    if (!apply(result)) return false
    selectedNode.value = Math.min(index, result.genome.body.length - 1)
    return true
  }

  function duplicateNode(index: number): boolean {
    if (!genome.value || !catalog.value) return false
    const result = duplicateBranch(genome.value, catalog.value, index)
    if (!apply(result)) return false
    selectedNode.value = result.added![0]!
    return true
  }

  function mirrorNode(index: number): boolean {
    if (!genome.value || !catalog.value) return false
    const result = mirrorBranch(genome.value, catalog.value, index)
    if (!apply(result)) return false
    selectedNode.value = result.added![0]!
    return true
  }

  const setNodeAngleDegrees = (index: number, degrees: number) => genome.value && apply(setDotAngle(genome.value, index, degreesToRadians(degrees)), `angle-${index}`)
  const setNodeType = (index: number, typeId: number) => genome.value && catalog.value && apply(changeDotType(genome.value, catalog.value, index, typeId))

  function connect(from: Port, to: Port): boolean {
    if (!genome.value || !catalog.value) return false
    const result = connectPorts(genome.value, catalog.value, from, to)
    if (result.error) {
      error.value = result.error
      return false
    }
    if (!result.existed) change(result.genome)
    selectedWire.value = result.index ?? null
    notice.value = result.existed ? 'That wire already exists: it is selected.' : null
    return true
  }

  const setWireWeight = (index: number, weight: number) => {
    if (genome.value && catalog.value) change(setWeight(genome.value, catalog.value, index, weight), `weight-${index}`)
  }

  function deleteWire(index: number) {
    if (!genome.value) return
    change(removeConnection(genome.value, index))
    selectedWire.value = null
  }

  const addHidden = () => genome.value && catalog.value && apply(addHiddenNeuron(genome.value, catalog.value))
  const removeHidden = () => genome.value && catalog.value && apply(removeLastHiddenNeuron(genome.value, catalog.value))

  function clearBrain() {
    if (!genome.value || genome.value.connections.length === 0) return
    change({ ...cloneGenome(genome.value), connections: [], hiddenNeuronCount: 0 })
    selectedWire.value = null
  }

  function usePreset(id: PresetId): boolean {
    if (!genome.value || !catalog.value) return false
    const result = applyPreset(id, genome.value, catalog.value)
    if (result.error) {
      error.value = result.error
      return false
    }
    change(result.genome)
    notice.value = result.added > 0 ? `Added ${result.added} wire${result.added === 1 ? '' : 's'}.` : 'Those wires were already there: weights refreshed.'
    return true
  }

  function setLife(setting: LifeSetting, value: number) {
    if (!genome.value || !Number.isFinite(value)) return
    change({ ...cloneGenome(genome.value), [setting]: value }, `life-${setting}`)
  }

  function undo() {
    if (!genome.value) return
    const previous = history.undo(cloneGenome(genome.value))
    if (previous) restore(previous)
  }

  function redo() {
    if (!genome.value) return
    const next = history.redo(cloneGenome(genome.value))
    if (next) restore(next)
  }

  function restore(snapshot: Genome) {
    historyVersion.value++
    lastCoalesceKey = ''
    genome.value = snapshot
    if (selectedNode.value >= snapshot.body.length) selectedNode.value = snapshot.body.length - 1
    if (selectedWire.value !== null && selectedWire.value >= snapshot.connections.length) selectedWire.value = null
    pendingPort.value = null
    error.value = null
  }

  /** Brings the genome back to what the body allows (used after loading something odd). */
  function tidyGenome() {
    if (genome.value && catalog.value) genome.value = cleanGenome(genome.value, catalog.value).genome
  }

  // ------------------------------------------------------------------------ the library

  /** Runs `action` now, or after the user agrees to drop unsaved changes. */
  function guarded(text: string, action: () => void) {
    if (dirty.value) discardPrompt.value = { text, action }
    else action()
  }

  const confirmDiscard = () => {
    const prompt = discardPrompt.value
    discardPrompt.value = null
    prompt?.action()
  }
  const cancelDiscard = () => (discardPrompt.value = null)

  const newDesign = () => guarded('Start a new creature? Your unsaved changes will be lost.', () => catalog.value && startFresh(newGenome(catalog.value), '', '', null, true))

  function fromTemplate(templateName: string) {
    const template = templates.value.find((candidate) => candidate.name === templateName)
    if (!template) return
    guarded(`Start from the ${templateName}? Your unsaved changes will be lost.`, () => {
      startFresh(cloneGenome(template.genome), `My ${templateName}`, '', null, false)
      notice.value = `Started from the ${templateName}: change it and save under a name of your own.`
    })
  }

  function openCreature(id: string) {
    guarded('Open another creature? Your unsaved changes will be lost.', async () => {
      try {
        const design = await creatureApi.get(id)
        startFresh(design.genome, design.name, design.description, design.id)
        notice.value = null
      } catch (caught) {
        error.value = caught instanceof Error ? caught.message : String(caught)
      }
    })
  }

  async function duplicateCreature(id: string) {
    guarded('Duplicate it? Your unsaved changes will be lost.', async () => {
      try {
        const design = await creatureApi.get(id)
        const maximum = catalog.value?.limits.maximumNameLength ?? 60
        startFresh(design.genome, `${design.name} copy`.slice(0, maximum), design.description, null, false)
        notice.value = 'This is a copy: it is saved when you press Save.'
      } catch (caught) {
        error.value = caught instanceof Error ? caught.message : String(caught)
      }
    })
  }

  async function deleteCreature(id: string): Promise<boolean> {
    busy.value = true
    try {
      await creatureApi.remove(id)
      notice.value = 'Deleted.'
      if (currentId.value === id) {
        currentId.value = null
        baseline.value = '' // what is on the screen is no longer saved anywhere
      }
      await refreshLibrary()
      return true
    } catch (caught) {
      error.value = caught instanceof Error ? caught.message : String(caught)
      return false
    } finally {
      busy.value = false
    }
  }

  async function save(): Promise<boolean> {
    if (!genome.value || busy.value) return false
    busy.value = true
    error.value = null
    try {
      const design = await creatureApi.save(name.value, description.value, genome.value)
      currentId.value = design.id
      baseline.value = designFingerprint(name.value, description.value, genome.value)
      notice.value = `Saved “${design.name}”. It is in the simulation's Creature tool now.`
      await refreshLibrary()
      return true
    } catch (caught) {
      error.value = caught instanceof Error ? caught.message : String(caught)
      return false
    } finally {
      busy.value = false
    }
  }

  const clearMessages = () => {
    error.value = null
    notice.value = null
  }

  return {
    catalog, templates, library, ready, loadError, currentId, name, description, genome, tab, selectedNode, selectedWire, armedType, mirror, pendingPort,
    busy, error, notice, discardPrompt, dirty, layout, stats, warnings, canUndo, canRedo,
    init, refreshLibrary, change, addDotAt, removeNode, duplicateNode, mirrorNode, setNodeAngleDegrees, setNodeType, connect, setWireWeight, deleteWire,
    addHidden, removeHidden, clearBrain, usePreset, setLife, undo, redo, tidyGenome, newDesign, fromTemplate, openCreature, duplicateCreature, deleteCreature,
    save, confirmDiscard, cancelDiscard, clearMessages,
  }
})
