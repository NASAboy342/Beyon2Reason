import type { IconName } from '@/components/icons/icons'
import type { EvolutionCommand } from '@/services/evoSocket'

/** What a click on the world does. 'select' only looks; the others change the world (the god powers). */
export type ToolId = 'select' | 'addSource' | 'removeSource' | 'plant' | 'grazer' | 'hunter' | 'creature' | 'food' | 'smite'

export interface EvolutionTool {
  id: ToolId
  label: string
  icon: IconName
  /** Single key that picks the tool (canvas focused). */
  key: string
  hint: string
}

export const TOOLS: EvolutionTool[] = [
  { id: 'select', label: 'Inspect', icon: 'pointer', key: 'v', hint: 'Click an organism to see its genome summary' },
  { id: 'addSource', label: 'Entropy source', icon: 'sun', key: 'e', hint: 'Place a source that gives off photons' },
  { id: 'removeSource', label: 'Remove source', icon: 'x', key: 'x', hint: 'Remove the nearest entropy source' },
  { id: 'plant', label: 'Plant', icon: 'leaf', key: 'p', hint: 'Drop a plant: leaves, wood, no brain' },
  { id: 'grazer', label: 'Grazer', icon: 'bug', key: 'g', hint: 'Drop a grazer: mouths, radar, brain, motion' },
  { id: 'hunter', label: 'Hunter', icon: 'skull', key: 'h', hint: 'Drop an armoured hunter' },
  { id: 'creature', label: 'Creature', icon: 'bot', key: 'c', hint: 'Drop a creature you designed (pick it in the list)' },
  { id: 'food', label: 'Food', icon: 'drumstick', key: 'f', hint: 'Drop loose fat that anything with a mouth can eat' },
  { id: 'smite', label: 'Disaster', icon: 'flame', key: 'd', hint: 'Destroy every dot in a disc' },
]

export const SMITE_RADIUS = 40
export const FOOD_COUNT = 12
/** How close (in screen pixels) a click must be to an organism or a source to pick it. */
export const PICK_RADIUS_PIXELS = 10

export const toolByKey = (key: string): EvolutionTool | undefined => TOOLS.find((tool) => tool.key === key.toLowerCase())

/** The command a click with this tool sends, or null for a tool that sends nothing at a point ('select' is handled by the view; 'creature' goes over HTTP, see the store). */
export function toolCommand(tool: ToolId, worldX: number, worldY: number): EvolutionCommand | null {
  const positionX = Math.round(worldX * 10) / 10
  const positionY = Math.round(worldY * 10) / 10
  switch (tool) {
    case 'addSource':
      return { type: 'placeSource', positionX, positionY }
    case 'removeSource':
      return { type: 'removeSource', positionX, positionY }
    case 'plant':
    case 'grazer':
    case 'hunter':
      return { type: 'spawn', organism: tool, positionX, positionY }
    case 'food':
      return { type: 'dropFood', positionX, positionY, count: FOOD_COUNT }
    case 'smite':
      return { type: 'smite', positionX, positionY, radius: SMITE_RADIUS }
    default:
      return null
  }
}

export const SPEEDS = [1, 2, 4, 8] as const
