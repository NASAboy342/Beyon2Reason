import { describe, expect, it } from 'vitest'
import { parseEvolutionFrame } from '../evolutionFrame'
import { DotEffectTimes, FrameTracker } from '../frameDiff'
import { makeEvolutionFrame, type TestDot } from './testEvolutionFrame'

const frame = (dots: TestDot[], tick = 1) => parseEvolutionFrame(makeEvolutionFrame({ dots, tick }))
const organism = (id: number, x: number, y: number, count = 2, species = 1): TestDot[] =>
  Array.from({ length: count }, (_, position) => ({ x: x + position * 2, y, type: position === 0 ? 0 : 1, organism: id, species }))

describe('FrameTracker', () => {
  it('has nothing to compare on the first frame', () => {
    const diff = new FrameTracker().update(frame(organism(1, 10, 10)))
    expect([...diff.matches]).toEqual([-1, -1])
    expect(diff.events).toEqual([])
    expect(diff.reloaded).toBe(false)
  })

  it('matches the dots of an organism that moved a little', () => {
    const tracker = new FrameTracker()
    tracker.update(frame([...organism(1, 10, 10), ...organism(2, 50, 50)]))
    const diff = tracker.update(frame([...organism(1, 11, 10), ...organism(2, 51, 50)], 2))
    expect([...diff.matches]).toEqual([0, 1, 2, 3])
    expect(diff.events).toEqual([])
    expect(diff.newDots).toEqual([])
  })

  it('matches the organisms that live on when another one dies and the indexes shift', () => {
    const tracker = new FrameTracker()
    tracker.update(frame([...organism(1, 10, 10), ...organism(2, 50, 50), ...organism(3, 90, 90)]))
    const diff = tracker.update(frame([...organism(1, 10, 10), ...organism(3, 90, 90)], 2))
    expect([...diff.matches]).toEqual([0, 1, 4, 5])
    expect(diff.events).toEqual([{ kind: 'death', x: 51, y: 50, species: 1, dots: 2 }])
  })

  it('reports a birth with its place and marks its dots as new', () => {
    const tracker = new FrameTracker()
    tracker.update(frame([...organism(1, 10, 10), ...organism(2, 30, 30), ...organism(3, 50, 50), ...organism(4, 70, 70)]))
    const diff = tracker.update(frame([...organism(1, 10, 10), ...organism(2, 30, 30), ...organism(3, 50, 50), ...organism(4, 70, 70), ...organism(5, 90, 90, 1, 2)], 2))
    expect(diff.events.filter((event) => event.kind === 'birth')).toEqual([{ kind: 'birth', x: 90, y: 90, species: 2 }])
    expect(diff.newDots).toEqual([8])
  })

  it('reports a dot that lost health at the dot', () => {
    const tracker = new FrameTracker()
    tracker.update(frame([{ x: 10, y: 10, organism: 1, type: 0 }, { x: 12, y: 10, organism: 1, type: 7, healthSteps: 7 }]))
    const diff = tracker.update(frame([{ x: 10, y: 10, organism: 1, type: 0 }, { x: 12, y: 10, organism: 1, type: 7, healthSteps: 4 }], 2))
    expect(diff.hitDots).toEqual([1])
    expect(diff.events).toEqual([{ kind: 'hit', x: 12, y: 10, species: 1 }])
  })

  it('tells a lost dot from a grown one when the dot count changes', () => {
    const tracker = new FrameTracker()
    tracker.update(frame(organism(1, 10, 10, 3)))
    const lost = tracker.update(frame([organism(1, 10, 10, 3)[0]!, organism(1, 10, 10, 3)[2]!], 2))
    expect(lost.events).toEqual([{ kind: 'lost', x: 12, y: 10, species: 1 }])
    expect([...lost.matches]).toEqual([0, 2])
    const grown = tracker.update(frame([...organism(1, 10, 10, 2), { x: 20, y: 10, organism: 1, type: 1 }], 3))
    expect(grown.events.map((event) => event.kind)).toEqual(['grown'])
    expect(grown.newDots).toEqual([2])
  })

  it('does not blend a dot with one that is too far away or of another type', () => {
    const tracker = new FrameTracker()
    tracker.update(frame([{ x: 10, y: 10, organism: 1, type: 0 }, { x: 12, y: 10, organism: 1, type: 1 }]))
    const diff = tracker.update(frame([{ x: 10, y: 10, organism: 1, type: 0 }, { x: 300, y: 10, organism: 1, type: 1 }], 2))
    expect([...diff.matches]).toEqual([0, -1])
  })

  it('announces a new kind once, and a kind that died out', () => {
    const tracker = new FrameTracker()
    tracker.update(frame([...organism(1, 10, 10, 1, 1), ...organism(2, 30, 30, 1, 2), ...organism(3, 50, 50, 1, 1)]))
    const born = tracker.update(frame([...organism(1, 10, 10, 1, 1), ...organism(2, 30, 30, 1, 2), ...organism(3, 50, 50, 1, 1), ...organism(4, 70, 70, 1, 9)], 2))
    expect(born.events.filter((event) => event.kind === 'newKind')).toEqual([{ kind: 'newKind', species: 9 }])
    const again = tracker.update(frame([...organism(1, 10, 10, 1, 1), ...organism(2, 30, 30, 1, 2), ...organism(3, 50, 50, 1, 1), ...organism(4, 70, 70, 1, 9)], 3))
    expect(again.events).toEqual([])
    const gone = tracker.update(frame([...organism(1, 10, 10, 1, 1), ...organism(3, 50, 50, 1, 1), ...organism(4, 70, 70, 1, 9)], 4))
    expect(gone.events.filter((event) => event.kind === 'extinctKind')).toEqual([{ kind: 'extinctKind', species: 2 }])
  })

  it('calls many deaths in one frame a die-off', () => {
    const tracker = new FrameTracker()
    const crowd: TestDot[] = []
    for (let id = 1; id <= 20; id++) crowd.push(...organism(id, id * 10, 10, 1))
    tracker.update(frame(crowd))
    const diff = tracker.update(frame(crowd.slice(7), 2))
    expect(diff.events.find((event) => event.kind === 'dieOff')).toMatchObject({ kind: 'dieOff', count: 7 })
  })

  it('treats a world that changed all at once as a reload: no matches, no events', () => {
    const tracker = new FrameTracker()
    tracker.update(frame([...organism(1, 10, 10), ...organism(2, 50, 50), ...organism(3, 90, 90)]))
    const diff = tracker.update(frame([...organism(11, 10, 10), ...organism(12, 50, 50), ...organism(13, 90, 90)], 2))
    expect(diff.reloaded).toBe(true)
    expect(diff.events).toEqual([])
    expect(diff.matches.every((match) => match === -1)).toBe(true)
  })

  it('treats a tick that went backwards as a reload', () => {
    const tracker = new FrameTracker()
    tracker.update(frame(organism(1, 10, 10), 500))
    expect(tracker.update(frame(organism(1, 10, 10), 3)).reloaded).toBe(true)
  })

  it('follows loose food by place', () => {
    const tracker = new FrameTracker()
    tracker.update(frame([{ x: 100, y: 100, loose: true }, { x: 200, y: 200, loose: true }]))
    const diff = tracker.update(frame([{ x: 200.5, y: 200, loose: true }, { x: 100.2, y: 100, loose: true }, { x: 400, y: 400, loose: true }], 2))
    expect([...diff.matches]).toEqual([1, 0, -1])
    expect(diff.newDots).toEqual([2])
  })
})

describe('DotEffectTimes', () => {
  it('carries hit and birth times through the matches and stamps new ones', () => {
    const times = new DotEffectTimes()
    const first = new FrameTracker()
    first.update(frame(organism(1, 10, 10)))
    times.clear(2)
    const diff = first.update(frame([{ x: 10, y: 10, organism: 1, type: 0, healthSteps: 7 }, { x: 12, y: 10, organism: 1, type: 1, healthSteps: 2 }, { x: 14, y: 10, organism: 1, type: 1 }], 2))
    times.update(diff, 3, 2, 5)
    expect(times.born[2]).toBe(5)
    expect(times.born[0]).toBe(DotEffectTimes.LONG_AGO)
    const next = first.update(frame([{ x: 10, y: 10, organism: 1, type: 0 }, { x: 12, y: 10, organism: 1, type: 1, healthSteps: 2 }, { x: 14, y: 10, organism: 1, type: 1 }], 3))
    times.update(next, 3, 3, 6)
    expect(times.born[2]).toBe(5) // carried, not renewed
  })
})

import { describeOrganism } from '../evolutionFrame'

describe('describeOrganism', () => {
  it('counts the dots by type and finds the middle', () => {
    const summary = describeOrganism(frame([{ x: 0, y: 0, organism: 4, type: 0, species: 7 }, { x: 4, y: 0, organism: 4, type: 5, species: 7 }, { x: 8, y: 0, organism: 4, type: 5, species: 7 }, { x: 99, y: 99, organism: 5 }]), 4)!
    expect(summary).toMatchObject({ dots: 3, species: 7, x: 4, y: 0 })
    expect(summary.byType[5]).toBe(2)
    expect(summary.byType[0]).toBe(1)
    expect(describeOrganism(frame([{ x: 0, y: 0, organism: 4 }]), 9)).toBeNull()
  })
})
