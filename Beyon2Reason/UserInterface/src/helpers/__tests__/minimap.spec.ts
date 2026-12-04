import { describe, expect, it } from 'vitest'
import { cameraRectOnMinimap, minimapToWorld, worldToMinimap } from '../minimap'

describe('minimap mapping', () => {
  it('maps the corners and the centre of the map', () => {
    expect(worldToMinimap(0, 0, 4096, 4096, 160, 160)).toEqual({ x: 0, y: 0 })
    expect(worldToMinimap(4096, 4096, 4096, 4096, 160, 160)).toEqual({ x: 160, y: 160 })
    expect(worldToMinimap(2048, 1024, 4096, 4096, 160, 160)).toEqual({ x: 80, y: 40 })
  })

  it('is the inverse of worldToMinimap and clamps to the map', () => {
    const point = worldToMinimap(1500, 3000, 4096, 4096, 200, 200)
    const back = minimapToWorld(point.x, point.y, 4096, 4096, 200, 200)
    expect(back.x).toBeCloseTo(1500, 4)
    expect(back.y).toBeCloseTo(3000, 4)
    expect(minimapToWorld(-20, 999, 4096, 4096, 200, 200)).toEqual({ x: 0, y: 4096 })
  })

  it('draws the camera as the visible part of the map', () => {
    // 800 x 600 pixels at zoom 0.5 show 1600 x 1200 world units, centred on (2048, 2048)
    const rect = cameraRectOnMinimap({ cx: 2048, cy: 2048, zoom: 0.5 }, 800, 600, 4096, 4096, 160, 160)
    expect(rect.width).toBeCloseTo((1600 / 4096) * 160, 4)
    expect(rect.height).toBeCloseTo((1200 / 4096) * 160, 4)
    expect(rect.x + rect.width / 2).toBeCloseTo(80, 4)
    expect(rect.y + rect.height / 2).toBeCloseTo(80, 4)
  })
})
