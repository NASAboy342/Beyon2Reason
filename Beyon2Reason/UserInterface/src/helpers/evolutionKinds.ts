import type { IconName } from '@/components/icons/icons'

/** The dot types in wire order (the number in a dot's meta word is the position in this list; GET /api/evo/info lists the same names). */
export const DOT_TYPES = [
  'core', 'mouth', 'energyStorage', 'brain', 'motor', 'radar', 'touchSensor', 'armor', 'motion', 'leaf', 'wood', 'fat',
] as const
export type DotTypeName = (typeof DOT_TYPES)[number]

export interface DotKind {
  label: string
  /** One line for the legend: what the dot does. */
  does: string
  icon: IconName
  /** Fill colour, 0..255 RGB. Chosen so twelve types stay apart in both themes (the species ring is a separate hue). */
  color: [number, number, number]
}

export const DOT_KINDS: Record<DotTypeName, DotKind> = {
  core: { label: 'Core', does: 'Stores the genome; regrows lost dots, then copies itself', icon: 'target', color: [236, 236, 240] },
  mouth: { label: 'Mouth', does: 'Bites other kinds, one health at a time', icon: 'triangle', color: [226, 61, 61] },
  energyStorage: { label: 'Energy store', does: 'Holds 3 energy; a full body grows fat around it', icon: 'database', color: [245, 183, 49] },
  brain: { label: 'Brain', does: 'Runs the neurons of the genome (costs energy)', icon: 'cpu', color: [182, 98, 214] },
  motor: { label: 'Motor', does: 'Twists the dots attached to it', icon: 'refresh', color: [70, 150, 235] },
  radar: { label: 'Radar', does: 'Sees dots up to 10 radii away, by sector and class', icon: 'crosshair', color: [44, 194, 190] },
  touchSensor: { label: 'Touch', does: 'Fires when it presses against another dot', icon: 'pointer', color: [138, 214, 120] },
  armor: { label: 'Armor', does: '3 health; heals slowly', icon: 'box', color: [120, 132, 150] },
  motion: { label: 'Motion', does: 'Pushes along its facing; moving costs energy', icon: 'move', color: [244, 128, 52] },
  leaf: { label: 'Leaf', does: 'Turns photons into energy; goes wood in the dark', icon: 'leaf', color: [74, 186, 82] },
  wood: { label: 'Wood', does: '2 health, rigid bonds', icon: 'hammer', color: [150, 104, 64] },
  fat: { label: 'Fat', does: 'Stored energy: food for anyone', icon: 'circle', color: [250, 226, 150] },
}

export const dotTypeName = (index: number): DotTypeName => DOT_TYPES[index] ?? 'core'

/** A colour for a kind (species) of organism: a hue that is spread by the golden angle so neighbours in id are far apart. */
export function speciesHue(speciesId: number): number {
  return (speciesId * 137.508) % 360
}

/** HSL (hue 0..360, s and l 0..1) → RGB 0..1. */
export function hslToRgb(hue: number, saturation: number, lightness: number): [number, number, number] {
  const chroma = (1 - Math.abs(2 * lightness - 1)) * saturation
  const x = chroma * (1 - Math.abs(((hue / 60) % 2) - 1))
  const m = lightness - chroma / 2
  const [r, g, b] =
    hue < 60 ? [chroma, x, 0] : hue < 120 ? [x, chroma, 0] : hue < 180 ? [0, chroma, x] : hue < 240 ? [0, x, chroma] : hue < 300 ? [x, 0, chroma] : [chroma, 0, x]
  return [r + m, g + m, b + m]
}
