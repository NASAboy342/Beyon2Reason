import type { Camera } from './camera'

/** World point → pixel inside a minimap of `width` × `height` that shows the whole map. */
export const worldToMinimap = (x: number, y: number, mapWidth: number, mapHeight: number, width: number, height: number): { x: number; y: number } => ({
  x: (x / mapWidth) * width,
  y: (y / mapHeight) * height,
})

/** Minimap pixel → world point, kept inside the map. */
export const minimapToWorld = (pixelX: number, pixelY: number, mapWidth: number, mapHeight: number, width: number, height: number): { x: number; y: number } => ({
  x: Math.min(mapWidth, Math.max(0, (pixelX / width) * mapWidth)),
  y: Math.min(mapHeight, Math.max(0, (pixelY / height) * mapHeight)),
})

/** The part of the map the main view shows, as a rectangle in minimap pixels. */
export function cameraRectOnMinimap(
  camera: Camera,
  viewWidth: number,
  viewHeight: number,
  mapWidth: number,
  mapHeight: number,
  width: number,
  height: number,
): { x: number; y: number; width: number; height: number } {
  const worldWidth = viewWidth / camera.zoom
  const worldHeight = viewHeight / camera.zoom
  const topLeft = worldToMinimap(camera.cx - worldWidth / 2, camera.cy - worldHeight / 2, mapWidth, mapHeight, width, height)
  return { x: topLeft.x, y: topLeft.y, width: (worldWidth / mapWidth) * width, height: (worldHeight / mapHeight) * height }
}
