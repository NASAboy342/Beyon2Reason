import { describe, expect, it } from 'vitest'
import { DOT_KINDS, DOT_TYPES, dotTypeName, hslToRgb, speciesHue } from '../evolutionKinds'
import { FOOD_COUNT, SMITE_RADIUS, TOOLS, toolByKey, toolCommand } from '../evolutionTools'
import { ICONS } from '@/components/icons/icons'

describe('tools', () => {
  it('have unique keys and ids, and every icon exists', () => {
    expect(new Set(TOOLS.map((tool) => tool.key)).size).toBe(TOOLS.length)
    expect(new Set(TOOLS.map((tool) => tool.id)).size).toBe(TOOLS.length)
    for (const tool of TOOLS) expect(ICONS).toHaveProperty(tool.icon)
  })

  it('are picked by their key, in either case', () => {
    expect(toolByKey('p')?.id).toBe('plant')
    expect(toolByKey('P')?.id).toBe('plant')
    expect(toolByKey('q')).toBeUndefined()
  })

  it('turn a click into the command of the backend', () => {
    expect(toolCommand('addSource', 10.04, 20.06)).toEqual({ type: 'placeSource', positionX: 10, positionY: 20.1 })
    expect(toolCommand('removeSource', 1, 2)).toEqual({ type: 'removeSource', positionX: 1, positionY: 2 })
    expect(toolCommand('grazer', 5, 6)).toEqual({ type: 'spawn', organism: 'grazer', positionX: 5, positionY: 6 })
    expect(toolCommand('plant', 5, 6)).toMatchObject({ organism: 'plant' })
    expect(toolCommand('hunter', 5, 6)).toMatchObject({ organism: 'hunter' })
    expect(toolCommand('food', 5, 6)).toEqual({ type: 'dropFood', positionX: 5, positionY: 6, count: FOOD_COUNT })
    expect(toolCommand('smite', 5, 6)).toEqual({ type: 'smite', positionX: 5, positionY: 6, radius: SMITE_RADIUS })
  })

  it('send nothing for inspect (the canvas picks) and for the creature tool (it spawns over HTTP)', () => {
    expect(toolCommand('select', 1, 2)).toBeNull()
    expect(toolCommand('creature', 1, 2)).toBeNull()
    expect(toolByKey('c')?.id).toBe('creature')
  })
})

describe('dot kinds', () => {
  it('list the twelve types of the backend in wire order', () => {
    expect(DOT_TYPES).toEqual(['core', 'mouth', 'energyStorage', 'brain', 'motor', 'radar', 'touchSensor', 'armor', 'motion', 'leaf', 'wood', 'fat'])
    expect(dotTypeName(9)).toBe('leaf')
    expect(dotTypeName(99)).toBe('core')
  })

  it('give every type its own colour and an icon that exists', () => {
    const colours = new Set(DOT_TYPES.map((name) => DOT_KINDS[name].color.join(',')))
    expect(colours.size).toBe(DOT_TYPES.length)
    for (const name of DOT_TYPES) expect(ICONS).toHaveProperty(DOT_KINDS[name].icon)
  })

  it('spread species hues and convert them to colours', () => {
    expect(speciesHue(1)).not.toBeCloseTo(speciesHue(2), 0)
    expect(speciesHue(0)).toBe(0)
    const [r, g, b] = hslToRgb(0, 1, 0.5)
    expect([r, g, b]).toEqual([1, 0, 0])
    expect(hslToRgb(120, 1, 0.5)[1]).toBeCloseTo(1)
    for (const channel of hslToRgb(250, 0.75, 0.5)) expect(channel).toBeGreaterThanOrEqual(0)
  })
})
