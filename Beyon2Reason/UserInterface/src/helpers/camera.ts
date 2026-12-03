/**
 * The view onto the world: `cx, cy` is the world point at the centre of the screen, `zoom` is CSS pixels per world unit.
 * Pure maths, no DOM, so it is unit-tested; the renderer only feeds it pointer events and reads the uniforms.
 */
export interface Camera {
  cx: number
  cy: number
  zoom: number
}

export const MIN_ZOOM = 0.02
export const MAX_ZOOM = 40

export const clampZoom = (z: number): number => Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, z))

/** The whole world visible, centred, with a margin (in CSS pixels). */
export function fitCamera(worldW: number, worldH: number, viewW: number, viewH: number, margin = 16): Camera {
  const availW = Math.max(1, viewW - margin * 2)
  const availH = Math.max(1, viewH - margin * 2)
  return { cx: worldW / 2, cy: worldH / 2, zoom: clampZoom(Math.min(availW / worldW, availH / worldH)) }
}

/** Screen pixel (relative to the canvas top-left) → world. */
export function screenToWorld(cam: Camera, sx: number, sy: number, viewW: number, viewH: number): { x: number; y: number } {
  return { x: cam.cx + (sx - viewW / 2) / cam.zoom, y: cam.cy + (sy - viewH / 2) / cam.zoom }
}

export function worldToScreen(cam: Camera, x: number, y: number, viewW: number, viewH: number): { x: number; y: number } {
  return { x: (x - cam.cx) * cam.zoom + viewW / 2, y: (y - cam.cy) * cam.zoom + viewH / 2 }
}

/** Drag by (dx, dy) screen pixels: the world follows the pointer. */
export function pan(cam: Camera, dx: number, dy: number): Camera {
  return { ...cam, cx: cam.cx - dx / cam.zoom, cy: cam.cy - dy / cam.zoom }
}

/** Zoom by `factor` keeping the world point under the pointer where it is. */
export function zoomAt(cam: Camera, factor: number, sx: number, sy: number, viewW: number, viewH: number): Camera {
  const zoom = clampZoom(cam.zoom * factor)
  const before = screenToWorld(cam, sx, sy, viewW, viewH)
  return {
    zoom,
    cx: before.x - (sx - viewW / 2) / zoom,
    cy: before.y - (sy - viewH / 2) / zoom,
  }
}

/** A wheel notch (deltaY, any unit) → zoom factor. Smooth: a bigger delta zooms proportionally more. */
export const wheelFactor = (deltaY: number): number => Math.exp(-Math.max(-300, Math.min(300, deltaY)) * 0.0015)

/**
 * Uniforms for the shaders, written into `out` (no allocation): [cx, cy, scaleX, scaleY] where
 * clip = (world − centre) × scale, with the Y axis flipped (world Y grows downwards). `dpr` only matters for pixel-sized things.
 */
export function cameraUniforms(cam: Camera, viewW: number, viewH: number, out: Float32Array): void {
  out[0] = cam.cx
  out[1] = cam.cy
  out[2] = (2 * cam.zoom) / viewW
  out[3] = (-2 * cam.zoom) / viewH
}
