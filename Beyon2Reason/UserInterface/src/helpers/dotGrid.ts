/**
 * The dot grid: the backend sorts every dot into square cells (side = a radar's range) so that "who is near me" only looks at
 * a few cells. The UI draws the same grid; the cell side comes from GET /api/evo/info (`gridCellSize`) so the formula lives only in the backend.
 * The grid starts at 0,0 and covers the world; a dot outside the world counts in the nearest edge cell (same clamp as the backend).
 * Pure functions, unit-tested.
 */
export interface DotGridLayout {
  cellSize: number
  columns: number
  rows: number
}

/** Null when the cell side is not usable (not known yet, zero, negative). */
export function dotGridLayout(worldWidth: number, worldHeight: number, cellSize: number): DotGridLayout | null {
  if (!(cellSize > 0) || !(worldWidth > 0) || !(worldHeight > 0)) return null
  return { cellSize, columns: Math.ceil(worldWidth / cellSize), rows: Math.ceil(worldHeight / cellSize) }
}

export function cellIndexOf(layout: DotGridLayout, positionX: number, positionY: number): number {
  const column = Math.min(layout.columns - 1, Math.max(0, Math.floor(positionX / layout.cellSize)))
  const row = Math.min(layout.rows - 1, Math.max(0, Math.floor(positionY / layout.cellSize)))
  return row * layout.columns + column
}

/** Words per dot in the frame's dot buffer: x, y, angle, meta, organism id. */
const WORDS_PER_DOT = 5

/** How many dots lie in each cell (row-major, `columns × rows` entries). `into` is reused when it has the right size. */
export function countDotsPerCell(dotWords: Float32Array, dotCount: number, layout: DotGridLayout, into?: Uint32Array): Uint32Array {
  const cellCount = layout.columns * layout.rows
  const counts = into && into.length === cellCount ? into.fill(0) : new Uint32Array(cellCount)
  for (let dotIndex = 0; dotIndex < dotCount; dotIndex++) {
    counts[cellIndexOf(layout, dotWords[dotIndex * WORDS_PER_DOT]!, dotWords[dotIndex * WORDS_PER_DOT + 1]!)]!++
  }
  return counts
}

/** Fill strength 0..0.5 of a cell: empty cells stay clear, the fullest cell is the strongest. */
export function occupancyAlpha(count: number, maximumCount: number): number {
  if (count <= 0 || maximumCount <= 0) return 0
  return 0.08 + 0.42 * Math.min(1, count / maximumCount)
}

/** The count labels are only drawn when a cell is big enough on screen to hold them. */
export const MINIMUM_LABEL_CELL_PIXELS = 30
