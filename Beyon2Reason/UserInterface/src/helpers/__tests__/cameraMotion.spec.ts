import { describe, expect, it } from 'vitest'
import { screenToWorld } from '../camera'
import { addShake, approach, easeZoom, followStep, GLIDE_STOP_SPEED, shakeOffset, SHAKE_MAXIMUM, stepGlide, stepShake, trackVelocity } from '../cameraMotion'
import { EFFECTS_LEVELS, effectsConfig, nextEffectsLevel, parseEffectsLevel } from '../effectsSettings'
import { minimapToWorld, viewportOnMinimap, worldToMinimap } from '../minimap'

const camera = { cx: 450, cy: 450, zoom: 1 }

describe('easing', () => {
  it('covers the same share of the way whatever the frame rate', () => {
    const oneStep = approach(8, 0.1)
    const twoSteps = 1 - (1 - approach(8, 0.05)) ** 2
    expect(oneStep).toBeCloseTo(twoSteps, 6)
  })

  it('eases the zoom toward the target and keeps the point under the pointer still', () => {
    const before = screenToWorld(camera, 200, 100, 800, 600)
    let next = camera
    for (let step = 0; step < 120; step++) next = easeZoom(next, 4, 200, 100, 800, 600, 1 / 60)
    expect(next.zoom).toBeCloseTo(4, 2)
    const after = screenToWorld(next, 200, 100, 800, 600)
    expect(after.x).toBeCloseTo(before.x, 3)
    expect(after.y).toBeCloseTo(before.y, 3)
  })

  it('goes one step at a time and never overshoots', () => {
    const step = easeZoom(camera, 4, 400, 300, 800, 600, 1 / 60)
    expect(step.zoom).toBeGreaterThan(1)
    expect(step.zoom).toBeLessThan(4)
  })
})

describe('glide', () => {
  it('keeps the world drifting after a drag, then stops', () => {
    let glide = { vx: 0, vy: 0 }
    for (let step = 0; step < 5; step++) glide = trackVelocity(glide, -10, 0, 1 / 60)
    expect(glide.vx).toBeLessThan(-300)
    let state = { camera, glide }
    for (let step = 0; step < 6; step++) state = stepGlide(state.camera, state.glide, 1 / 60)
    expect(state.camera.cx).toBeGreaterThan(450)
    for (let step = 0; step < 600; step++) state = stepGlide(state.camera, state.glide, 1 / 60)
    expect(state.glide).toEqual({ vx: 0, vy: 0 })
    expect(Math.hypot(state.glide.vx, state.glide.vy)).toBeLessThan(GLIDE_STOP_SPEED)
  })
})

describe('follow and shake', () => {
  it('follows a point without jumping', () => {
    const step = followStep(camera, 650, 450, 1 / 60)
    expect(step.cx).toBeGreaterThan(450)
    expect(step.cx).toBeLessThan(650)
    let next = camera
    for (let count = 0; count < 300; count++) next = followStep(next, 650, 450, 1 / 60)
    expect(next.cx).toBeCloseTo(650, 1)
  })

  it('adds up to a limit, fades and stops', () => {
    expect(addShake({ strength: 20 }, 14).strength).toBe(SHAKE_MAXIMUM)
    let shake = { strength: 10 }
    for (let step = 0; step < 120; step++) shake = stepShake(shake, 1 / 60)
    expect(shake.strength).toBe(0)
    expect(shakeOffset({ strength: 10 }, 1, 0)).toEqual({ x: 10, y: -10 })
    expect(shakeOffset({ strength: 0 }, 0.3, 0.9)).toEqual({ x: -0, y: 0 })
  })
})

describe('effects settings', () => {
  it('cycles Off → Low → Full → Off and falls back to Full for anything unknown', () => {
    expect(EFFECTS_LEVELS.map(nextEffectsLevel)).toEqual(['low', 'full', 'off'])
    expect(parseEffectsLevel('low')).toBe('low')
    expect(parseEffectsLevel('nonsense')).toBe('full')
    expect(parseEffectsLevel(null)).toBe('full')
  })

  it('turns the costly things off first', () => {
    expect(effectsConfig('off').particleLimit).toBe(0)
    expect(effectsConfig('off').interpolation).toBe(false)
    expect(effectsConfig('low').halos).toBe(false)
    expect(effectsConfig('low').particleLimit).toBeGreaterThan(0)
    expect(effectsConfig('full').particleLimit).toBeGreaterThan(effectsConfig('low').particleLimit)
    expect(effectsConfig('full').halos).toBe(true)
  })
})

describe('minimap geometry', () => {
  it('maps the world to the map and back', () => {
    expect(worldToMinimap(450, 225, 900, 900, 180, 180)).toEqual({ x: 90, y: 45 })
    expect(minimapToWorld(90, 45, 900, 900, 180, 180)).toEqual({ x: 450, y: 225 })
    expect(minimapToWorld(-20, 500, 900, 900, 180, 180)).toEqual({ x: 0, y: 900 })
  })

  it('draws the part of the world the camera shows', () => {
    const rect = viewportOnMinimap({ cx: 450, cy: 450, zoom: 1 }, 450, 450, 900, 900, 180, 180)
    expect(rect).toEqual({ x: 45, y: 45, width: 90, height: 90 })
  })
})
