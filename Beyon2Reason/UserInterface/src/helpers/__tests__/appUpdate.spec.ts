import { describe, expect, it } from 'vitest'
import { formatPublished, repositoryPageFrom } from '../appUpdate'

describe('repositoryPageFrom', () => {
  it('cuts a release address down to the repository page', () => {
    expect(repositoryPageFrom('https://github.com/NASAboy342/Beyon2Reason/releases/tag/v0.2.0')).toBe('https://github.com/NASAboy342/Beyon2Reason')
    expect(repositoryPageFrom('https://github.com/owner/repo')).toBe('https://github.com/owner/repo')
    expect(repositoryPageFrom('https://github.com/owner/repo/?tab=readme')).toBe('https://github.com/owner/repo')
  })

  it('gives null for anything that is not a github repository address', () => {
    expect(repositoryPageFrom(undefined)).toBeNull()
    expect(repositoryPageFrom('')).toBeNull()
    expect(repositoryPageFrom('http://github.com/owner/repo')).toBeNull()
    expect(repositoryPageFrom('https://evil.com/github.com/owner/repo')).toBeNull()
    expect(repositoryPageFrom('https://github.com/owner')).toBeNull()
  })
})

describe('formatPublished', () => {
  it('writes the date for the reader and nothing for nothing', () => {
    expect(formatPublished('2026-12-20T10:00:00Z', 'en-US')).toBe('December 20, 2026')
    expect(formatPublished(undefined)).toBe('')
    expect(formatPublished('not a date')).toBe('')
  })
})
