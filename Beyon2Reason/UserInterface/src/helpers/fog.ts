/** The "fog" text frame of the server: what the viewer's team knows of the map (see Services/VisibilityMap.cs). */
export const FOG_UNEXPLORED = 0
export const FOG_EXPLORED = 1
export const FOG_RADAR = 2
export const FOG_VISIBLE = 3

export interface FogFrame {
  viewerTeam: number
  columns: number
  rows: number
  /** One state per cell (0 to 3), row by row. */
  cells: Uint8Array
}

/** Two bits per cell, cell k in bits 2·(k mod 4) of byte k / 4. Null when the text is not valid base64 or has the wrong length. */
export function decodeFogCells(base64: string, cellCount: number): Uint8Array | null {
  let binary: string
  try {
    binary = atob(base64)
  } catch {
    return null
  }
  if (binary.length !== Math.ceil(cellCount / 4)) return null
  const cells = new Uint8Array(cellCount)
  for (let cell = 0; cell < cellCount; cell++) cells[cell] = (binary.charCodeAt(cell >> 2) >> (2 * (cell & 3))) & 3
  return cells
}

/** A frame that is not shaped like a fog frame is ignored (null) instead of breaking the view. */
export function parseFogFrame(value: unknown): FogFrame | null {
  if (typeof value !== 'object' || value === null) return null
  const frame = value as { type?: unknown; viewerTeam?: unknown; columns?: unknown; rows?: unknown; cells?: unknown }
  if (frame.type !== 'fog' || typeof frame.viewerTeam !== 'number' || typeof frame.cells !== 'string') return null
  if (!Number.isInteger(frame.columns) || !Number.isInteger(frame.rows)) return null
  const columns = frame.columns as number
  const rows = frame.rows as number
  if (columns < 1 || rows < 1 || columns * rows > 1_000_000) return null
  const cells = decodeFogCells(frame.cells, columns * rows)
  return cells ? { viewerTeam: frame.viewerTeam, columns, rows, cells } : null
}

/** How dark each state is painted over the map (0 to 255): never seen, seen before, only radar, in sight. */
export const FOG_ALPHA = [185, 105, 45, 0] as const

/** Paints the fog into RGBA pixels (one per cell): a dark veil, thickest where nothing was ever seen. */
export function fillFogImage(cells: Uint8Array, out: Uint8ClampedArray): void {
  for (let cell = 0; cell < cells.length; cell++) {
    const offset = cell * 4
    out[offset] = 18
    out[offset + 1] = 22
    out[offset + 2] = 30
    out[offset + 3] = FOG_ALPHA[cells[cell]! & 3]!
  }
}

export interface FogCounts {
  unexplored: number
  explored: number
  radar: number
  visible: number
}

export function countFog(cells: Uint8Array): FogCounts {
  const counts: FogCounts = { unexplored: 0, explored: 0, radar: 0, visible: 0 }
  for (const state of cells) {
    if (state === FOG_VISIBLE) counts.visible++
    else if (state === FOG_RADAR) counts.radar++
    else if (state === FOG_EXPLORED) counts.explored++
    else counts.unexplored++
  }
  return counts
}
