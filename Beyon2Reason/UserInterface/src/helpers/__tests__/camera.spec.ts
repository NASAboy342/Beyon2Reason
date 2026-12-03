import { describe, expect, it } from 'vitest'
import { cameraUniforms, clampZoom, fitCamera, MAX_ZOOM, MIN_ZOOM, pan, screenToWorld, wheelFactor, worldToScreen, zoomAt } from '../camera'

describe('camera', () => {
  it('fit shows the whole world centred with a margin', () => {
    const c = fitCamera(4096, 4096, 816, 616, 16)
    expect(c.cx).toBe(2048)
    expect(c.cy).toBe(2048)
    expect(c.zoom).toBeCloseTo(584 / 4096, 6) // limited by the height
    const tl = worldToScreen(c, 0, 0, 816, 616)
    expect(tl.y).toBeCloseTo(16, 4)
  })

  it('screenToWorld and worldToScreen are inverses', () => {
    const c = { cx: 1000, cy: 500, zoom: 0.7 }
    const w = screenToWorld(c, 123, 456, 800, 600)
    const s = worldToScreen(c, w.x, w.y, 800, 600)
    expect(s.x).toBeCloseTo(123, 4)
    expect(s.y).toBeCloseTo(456, 4)
  })

  it('the screen centre is the camera centre', () => {
    expect(screenToWorld({ cx: 10, cy: 20, zoom: 2 }, 400, 300, 800, 600)).toEqual({ x: 10, y: 20 })
  })

  it('pan moves the world with the pointer', () => {
    const c = { cx: 100, cy: 100, zoom: 2 }
    const p = pan(c, 20, -10) // dragged right/up by 20/-10 px
    const before = worldToScreen(c, 150, 150, 800, 600)
    const after = worldToScreen(p, 150, 150, 800, 600)
    expect(after.x - before.x).toBeCloseTo(20, 5)
    expect(after.y - before.y).toBeCloseTo(-10, 5)
  })

  it('zoomAt keeps the world point under the pointer fixed', () => {
    const c = { cx: 2048, cy: 2048, zoom: 0.2 }
    const sx = 600, sy = 150
    const under = screenToWorld(c, sx, sy, 800, 600)
    const z = zoomAt(c, 3, sx, sy, 800, 600)
    expect(z.zoom).toBeCloseTo(0.6, 6)
    const after = worldToScreen(z, under.x, under.y, 800, 600)
    expect(after.x).toBeCloseTo(sx, 4)
    expect(after.y).toBeCloseTo(sy, 4)
  })

  it('zoom is clamped', () => {
    expect(clampZoom(1e-9)).toBe(MIN_ZOOM)
    expect(clampZoom(1e9)).toBe(MAX_ZOOM)
    expect(zoomAt({ cx: 0, cy: 0, zoom: MAX_ZOOM }, 10, 0, 0, 100, 100).zoom).toBe(MAX_ZOOM)
  })

  it('wheel: scrolling up zooms in, down zooms out, and a flick is bounded', () => {
    expect(wheelFactor(-100)).toBeGreaterThan(1)
    expect(wheelFactor(100)).toBeLessThan(1)
    expect(wheelFactor(0)).toBe(1)
    expect(wheelFactor(-1e6)).toBeCloseTo(wheelFactor(-300), 10)
  })

  it('uniforms: world centre maps to clip 0, Y is flipped', () => {
    const out = new Float32Array(4)
    cameraUniforms({ cx: 50, cy: 80, zoom: 2 }, 400, 200, out)
    expect(out[0]).toBe(50)
    expect(out[1]).toBe(80)
    expect(out[2]).toBeCloseTo(0.01, 6) // stored as float32
    expect(out[3]).toBeCloseTo(-0.02, 6)
    expect((50 - out[0]!) * out[2]!).toBe(0)
    expect((90 - out[1]!) * out[3]!).toBeCloseTo(-0.2, 6) // below the centre → negative clip Y
  })
})
