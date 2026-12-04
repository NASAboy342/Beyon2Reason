import { describe, expect, it } from 'vitest'
import { binaryFrameKind, EFFECTS_MAGIC, effectIsSplash, effectKind, effectTeam, effectUnitType, EVENT_IMPACT, parseEffectsFrame } from '../effects'
import { EffectsEngine } from '../effectsEngine'

/** Builds a frame the way the server does (Helper/EffectsLayout.cs): header + 20-byte records. */
function buildFrame(records: { floats: [number, number, number, number]; meta: number }[], counts: [number, number, number], tick = 5): ArrayBuffer {
  const buffer = new ArrayBuffer(20 + records.length * 20)
  const view = new DataView(buffer)
  view.setUint32(0, EFFECTS_MAGIC, true)
  view.setUint32(4, tick, true)
  counts.forEach((count, index) => view.setUint32(8 + index * 4, count, true))
  records.forEach((record, index) => {
    record.floats.forEach((value, position) => view.setFloat32(20 + index * 20 + position * 4, value, true))
    view.setUint32(20 + index * 20 + 16, record.meta, true)
  })
  return buffer
}

describe('effects frame', () => {
  it('tells the two binary frames apart', () => {
    expect(binaryFrameKind(buildFrame([], [0, 0, 0]))).toBe('effects')
    const snapshot = new ArrayBuffer(32)
    new DataView(snapshot).setUint32(0, 0x50414e53, true)
    expect(binaryFrameKind(snapshot)).toBe('snapshot')
    expect(binaryFrameKind(new ArrayBuffer(8))).toBe('unknown')
    expect(binaryFrameKind(new ArrayBuffer(2))).toBe('unknown')
  })

  it('reads projectiles, events and beams in order', () => {
    const buffer = buildFrame(
      [
        { floats: [10, 20, 800, 0], meta: 1 | (3 << 16) },
        { floats: [30, 40, 60, 25], meta: 1 | (EVENT_IMPACT << 8) },
        { floats: [1, 2, 3, 4], meta: 0 },
      ],
      [1, 1, 1],
      77,
    )
    const frame = parseEffectsFrame(buffer)!
    expect(frame.tick).toBe(77)
    expect([frame.projectileCount, frame.eventCount, frame.beamCount]).toEqual([1, 1, 1])
    expect(frame.f32[2]).toBe(800)
    expect(effectTeam(frame.u32[4]!)).toBe(1)
    expect(effectUnitType(frame.u32[4]!)).toBe(3)
    expect(effectKind(frame.u32[9]!)).toBe(EVENT_IMPACT)
    expect(frame.f32[8]).toBe(25)
  })

  it('knows a splash projectile', () => {
    expect(effectIsSplash(0x1000)).toBe(true)
    expect(effectIsSplash(0x0001)).toBe(false)
  })

  it('drops frames that are cut short or have the wrong magic', () => {
    expect(parseEffectsFrame(new ArrayBuffer(10))).toBeNull()
    const cut = buildFrame([{ floats: [0, 0, 0, 0], meta: 0 }], [1, 0, 0]).slice(0, 30)
    expect(parseEffectsFrame(cut)).toBeNull()
    expect(parseEffectsFrame(new ArrayBuffer(40))).toBeNull()
  })
})

describe('effects engine', () => {
  const impactFrame = (kind: number, splash: number) =>
    parseEffectsFrame(buildFrame([{ floats: [100, 100, splash, 25], meta: 0 | (kind << 8) }], [0, 1, 0]))!

  it('turns an impact into flashes, rings and sparks, and a death into fire, smoke and debris', () => {
    const engine = new EffectsEngine()
    engine.setViewZoom(1, [])
    engine.push(impactFrame(EVENT_IMPACT, 0), 1000)
    const afterImpact = engine.particleCount
    expect(afterImpact).toBeGreaterThanOrEqual(3)

    engine.push(impactFrame(3, 12), 1000)
    expect(engine.particleCount).toBeGreaterThan(afterImpact + 5)
  })

  it('draws fewer particles when zoomed far out, and only explosions at the farthest', () => {
    const near = new EffectsEngine()
    near.setViewZoom(1, [])
    near.push(impactFrame(EVENT_IMPACT, 40), 0)
    const far = new EffectsEngine()
    far.setViewZoom(0.1, [])
    far.push(impactFrame(EVENT_IMPACT, 40), 0)
    const farthest = new EffectsEngine()
    farthest.setViewZoom(0.03, [])
    farthest.push(impactFrame(EVENT_IMPACT, 40), 0)

    expect(far.particleCount).toBeLessThan(near.particleCount)
    expect(farthest.particleCount).toBe(0)
    farthest.push(impactFrame(3, 12), 0)
    expect(farthest.particleCount).toBeGreaterThan(0)
  })

  it('never keeps more than its particle budget and forgets everything on clear', () => {
    const engine = new EffectsEngine()
    engine.setViewZoom(1, [])
    for (let index = 0; index < 400; index++) engine.push(impactFrame(3, 30), 0)
    expect(engine.particleCount).toBeLessThanOrEqual(2500)
    engine.clear()
    expect(engine.particleCount).toBe(0)
    expect(engine.projectileCount).toBe(0)
  })
})
