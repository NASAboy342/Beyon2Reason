/**
 * Motion of the camera that makes the view feel alive: an eased wheel zoom, a glide after a pan, following an organism, a shake.
 * Pure functions over the plain camera of helpers/camera.ts; the renderer calls them once per animation frame with the elapsed seconds.
 */
import { clampZoom, screenToWorld, type Camera } from '@/helpers/camera'

/** Share of the remaining distance covered in `seconds` by something that approaches with the given speed (frame-rate independent). */
export const approach = (speed: number, seconds: number): number => 1 - Math.exp(-speed * seconds)

/** One step of the eased zoom toward `targetZoom`, keeping the world point under the anchor (a screen position) where it is. */
export function easeZoom(camera: Camera, targetZoom: number, anchorX: number, anchorY: number, viewWidth: number, viewHeight: number, seconds: number): Camera {
  const wanted = clampZoom(targetZoom)
  const close = Math.abs(wanted - camera.zoom) < camera.zoom * 0.0005
  const zoom = close ? wanted : camera.zoom * Math.pow(wanted / camera.zoom, approach(14, seconds))
  const before = screenToWorld(camera, anchorX, anchorY, viewWidth, viewHeight)
  return { zoom, cx: before.x - (anchorX - viewWidth / 2) / zoom, cy: before.y - (anchorY - viewHeight / 2) / zoom }
}

export interface Glide {
  /** Screen pixels per second. */
  vx: number
  vy: number
}

/** Tracks the pointer's speed while dragging (a smoothed estimate), so letting go can keep the world drifting. */
export function trackVelocity(glide: Glide, dx: number, dy: number, seconds: number): Glide {
  if (seconds <= 0) return glide
  const mix = 0.5
  return { vx: glide.vx * (1 - mix) + (dx / seconds) * mix, vy: glide.vy * (1 - mix) + (dy / seconds) * mix }
}

export const GLIDE_STOP_SPEED = 12

/** The glide after letting go: the speed fades out and the camera keeps moving. Returns the camera and the slowed glide. */
export function stepGlide(camera: Camera, glide: Glide, seconds: number): { camera: Camera; glide: Glide } {
  const speed = Math.hypot(glide.vx, glide.vy)
  if (speed < GLIDE_STOP_SPEED) return { camera, glide: { vx: 0, vy: 0 } }
  const keep = Math.exp(-4.5 * seconds)
  return {
    camera: { ...camera, cx: camera.cx - (glide.vx * seconds) / camera.zoom, cy: camera.cy - (glide.vy * seconds) / camera.zoom },
    glide: { vx: glide.vx * keep, vy: glide.vy * keep },
  }
}

/** One step of the camera following a world point (the picture centre moves toward it). */
export function followStep(camera: Camera, targetX: number, targetY: number, seconds: number): Camera {
  const share = approach(5, seconds)
  return { ...camera, cx: camera.cx + (targetX - camera.cx) * share, cy: camera.cy + (targetY - camera.cy) * share }
}

export interface Shake {
  /** Screen pixels of the biggest jolt now; fades by itself. */
  strength: number
}

export const SHAKE_MAXIMUM = 22

export const addShake = (shake: Shake, strength: number): Shake => ({ strength: Math.min(SHAKE_MAXIMUM, shake.strength + strength) })

export function stepShake(shake: Shake, seconds: number): Shake {
  const strength = shake.strength * Math.exp(-7 * seconds)
  return { strength: strength < 0.15 ? 0 : strength }
}

/** The jolt as a screen offset, from two random numbers in 0..1. */
export const shakeOffset = (shake: Shake, randomX: number, randomY: number): { x: number; y: number } => ({
  x: (randomX * 2 - 1) * shake.strength,
  y: (randomY * 2 - 1) * shake.strength,
})
