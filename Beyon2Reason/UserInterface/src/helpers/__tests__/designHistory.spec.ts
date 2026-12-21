import { describe, expect, it } from 'vitest'
import { DesignHistory } from '../designHistory'

describe('design history', () => {
  it('undoes and redoes through the states', () => {
    const history = new DesignHistory<number>()
    history.record(1) // state 1, then changed to 2
    history.record(2) // then to 3
    expect(history.undo(3)).toBe(2)
    expect(history.undo(2)).toBe(1)
    expect(history.undo(1)).toBeNull()
    expect(history.canRedo).toBe(true)
    expect(history.redo(1)).toBe(2)
    expect(history.redo(2)).toBe(3)
    expect(history.redo(3)).toBeNull()
  })

  it('a new change forgets the redo branch', () => {
    const history = new DesignHistory<string>()
    history.record('a')
    history.undo('b')
    history.record('a')
    expect(history.canRedo).toBe(false)
    expect(history.canUndo).toBe(true)
  })

  it('keeps only the newest states past its limit and can be cleared', () => {
    const history = new DesignHistory<number>(3)
    for (let step = 0; step < 10; step++) history.record(step)
    const seen: number[] = []
    let current = 10
    for (let next = history.undo(current); next !== null; next = history.undo(current)) {
      seen.push(next)
      current = next
    }
    expect(seen).toEqual([9, 8, 7])
    history.clear()
    expect(history.canUndo || history.canRedo).toBe(false)
  })
})
