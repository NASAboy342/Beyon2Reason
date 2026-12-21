/** Geometry of the minimap: the whole world drawn small, with the part the camera shows as a rectangle. Pure. */
import { screenToWorld, type Camera } from '@/helpers/camera'

export interface MinimapRect {
  x: number
  y: number
  width: number
  height: number
}

/** World point → minimap pixel. */
export const worldToMinimap = (worldX: number, worldY: number, worldWidth: number, worldHeight: number, mapWidth: number, mapHeight: number): { x: number; y: number } => ({
  x: (worldX / worldWidth) * mapWidth,
  y: (worldY / worldHeight) * mapHeight,
})

/** Minimap pixel → world point, kept inside the world. */
export const minimapToWorld = (mapX: number, mapY: number, worldWidth: number, worldHeight: number, mapWidth: number, mapHeight: number): { x: number; y: number } => ({
  x: Math.min(worldWidth, Math.max(0, (mapX / mapWidth) * worldWidth)),
  y: Math.min(worldHeight, Math.max(0, (mapY / mapHeight) * worldHeight)),
})

/** The part of the world the camera shows, in minimap pixels (may reach outside the map when the view is wider than the world). */
export function viewportOnMinimap(camera: Camera, viewWidth: number, viewHeight: number, worldWidth: number, worldHeight: number, mapWidth: number, mapHeight: number): MinimapRect {
  const topLeft = screenToWorld(camera, 0, 0, viewWidth, viewHeight)
  const bottomRight = screenToWorld(camera, viewWidth, viewHeight, viewWidth, viewHeight)
  const from = worldToMinimap(topLeft.x, topLeft.y, worldWidth, worldHeight, mapWidth, mapHeight)
  const to = worldToMinimap(bottomRight.x, bottomRight.y, worldWidth, worldHeight, mapWidth, mapHeight)
  return { x: from.x, y: from.y, width: to.x - from.x, height: to.y - from.y }
}
