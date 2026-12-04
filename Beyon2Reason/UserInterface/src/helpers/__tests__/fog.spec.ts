import { describe, expect, it } from 'vitest'
import { countFog, decodeFogCells, FOG_ALPHA, fillFogImage, parseFogFrame, FOG_EXPLORED, FOG_RADAR, FOG_UNEXPLORED, FOG_VISIBLE } from '../fog'

/** The server's packing: two bits per cell, cell k in bits 2·(k mod 4) of byte k / 4, as base64. */
function encode(states: number[]): string {
  const bytes = new Uint8Array(Math.ceil(states.length / 4))
  states.forEach((state, cell) => (bytes[cell >> 2]! |= state << (2 * (cell & 3))))
  return btoa(String.fromCharCode(...bytes))
}

describe('fog frame', () => {
  it('decodes two bits per cell, the way the server packs them', () => {
    const states = [FOG_UNEXPLORED, FOG_EXPLORED, FOG_RADAR, FOG_VISIBLE, FOG_VISIBLE, FOG_UNEXPLORED, FOG_RADAR, FOG_EXPLORED]
    expect([...decodeFogCells(encode(states), 8)!]).toEqual(states)
  })

  it('round trips a whole 128 × 128 map', () => {
    const states = Array.from({ length: 128 * 128 }, (_, cell) => (cell * 7 + (cell >> 3)) & 3)
    expect([...decodeFogCells(encode(states), states.length)!]).toEqual(states)
  })

  it('refuses text that is not base64 or has the wrong length', () => {
    expect(decodeFogCells('***', 8)).toBeNull()
    expect(decodeFogCells(encode([1, 2, 3, 0]), 8)).toBeNull()
  })

  it('parses the frame of the server', () => {
    const frame = parseFogFrame({ type: 'fog', viewerTeam: 0, columns: 2, rows: 2, cells: encode([0, 1, 2, 3]) })
    expect(frame).toMatchObject({ viewerTeam: 0, columns: 2, rows: 2 })
    expect([...frame!.cells]).toEqual([0, 1, 2, 3])
  })

  it('ignores anything that is not a fog frame', () => {
    expect(parseFogFrame(null)).toBeNull()
    expect(parseFogFrame({ type: 'economy' })).toBeNull()
    expect(parseFogFrame({ type: 'fog', viewerTeam: 0, columns: 2, rows: 2, cells: 'AAAA' })).toBeNull() // 3 bytes for 4 cells
    expect(parseFogFrame({ type: 'fog', viewerTeam: 0, columns: 0, rows: 2, cells: '' })).toBeNull()
    expect(parseFogFrame({ type: 'fog', viewerTeam: 0, columns: 'x', rows: 2, cells: 'AA==' })).toBeNull()
    expect(parseFogFrame({ type: 'fog', viewerTeam: 0, columns: 5000, rows: 5000, cells: 'AA==' })).toBeNull()
  })
})

describe('painting the fog', () => {
  it('is thickest where nothing was seen, thinner where it was seen before or radar covers, and clear in sight', () => {
    const image = new Uint8ClampedArray(16)
    fillFogImage(Uint8Array.of(FOG_UNEXPLORED, FOG_EXPLORED, FOG_RADAR, FOG_VISIBLE), image)
    expect([image[3], image[7], image[11], image[15]]).toEqual([...FOG_ALPHA])
    expect(FOG_ALPHA[0]).toBeGreaterThan(FOG_ALPHA[1])
    expect(FOG_ALPHA[1]).toBeGreaterThan(FOG_ALPHA[2])
    expect(FOG_ALPHA[2]).toBeGreaterThan(FOG_ALPHA[3])
    expect(FOG_ALPHA[3]).toBe(0)
  })

  it('counts the cells of each state', () => {
    expect(countFog(Uint8Array.of(0, 0, 1, 2, 3, 3, 3))).toEqual({ unexplored: 2, explored: 1, radar: 1, visible: 3 })
  })
})
