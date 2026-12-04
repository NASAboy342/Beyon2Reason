import { describe, expect, it } from 'vitest'
import { parseOrderRejected, rejectionText } from '../rejections'

describe('order rejections', () => {
  it('parses the frame of the server', () => {
    expect(parseOrderRejected({ type: 'orderRejected', command: 'build', reason: 'notOnFreeMetalSpot' })).toEqual({ command: 'build', reason: 'notOnFreeMetalSpot' })
  })

  it('ignores frames that are not rejections', () => {
    expect(parseOrderRejected({ type: 'economy' })).toBeNull()
    expect(parseOrderRejected({ type: 'orderRejected', command: 1, reason: 'x' })).toBeNull()
    expect(parseOrderRejected(undefined)).toBeNull()
  })

  it('has a readable sentence for every reason the server can send', () => {
    const reasons = [
      'notOnFreeMetalSpot', 'noBuilderCanDoIt', 'noUnitCanMove', 'unitDoesNotExist', 'targetIsNotUnderConstruction', 'notAFactory',
      'factoryCannotBuildThat', 'invalidCount', 'queueIsFull', 'unknownUnitType', 'outsideWorld',
    ]
    for (const reason of reasons) {
      const text = rejectionText({ command: 'build', reason })
      expect(text).not.toContain(reason)
      expect(text.endsWith('.')).toBe(true)
    }
  })

  it('falls back to a generic sentence that names an unknown reason', () => {
    expect(rejectionText({ command: 'build', reason: 'somethingNew' })).toContain('somethingNew')
  })
})
