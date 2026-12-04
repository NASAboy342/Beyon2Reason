import type { UnitDefinitionDto } from './gameTypes'
import { paintSprite, SPRITE_ART_RADIUS, SPRITE_SIZE } from './spritePainters'
import { FRAMES_PER_TYPE, MAXIMUM_SPRITE_TYPES, shaderSpecFor, spriteLayer, spriteSpecFor } from './spriteSpecs'

/** The art of a unit is `SPRITE_ART_RADIUS` of the half cell `SPRITE_SIZE / 2`: a quad this many times the unit's radius shows the art at its true size. */
export const SPRITE_QUAD_SCALE = SPRITE_SIZE / 2 / SPRITE_ART_RADIUS

export interface SpriteSheet {
  /** A 2D texture array: one layer for every unit type and frame, in colour. */
  base: WebGLTexture
  /** The same layers as masks: white where the team colour goes. */
  mask: WebGLTexture
  /** Four numbers per unit type for the vertex shader (see shaderSpecFor). */
  specs: Float32Array
}

function createLayerTexture(gl: WebGL2RenderingContext): WebGLTexture {
  const texture = gl.createTexture()!
  gl.bindTexture(gl.TEXTURE_2D_ARRAY, texture)
  const levels = Math.floor(Math.log2(SPRITE_SIZE)) + 1
  gl.texStorage3D(gl.TEXTURE_2D_ARRAY, levels, gl.RGBA8, SPRITE_SIZE, SPRITE_SIZE, MAXIMUM_SPRITE_TYPES * FRAMES_PER_TYPE)
  gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR)
  gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MAG_FILTER, gl.LINEAR)
  gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE)
  gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE)
  return texture
}

/** Paints every unit type of the game (in colour and as a mask) and uploads it. Types beyond `MAXIMUM_SPRITE_TYPES` are not drawn. */
export function buildSpriteSheet(gl: WebGL2RenderingContext, definitions: UnitDefinitionDto[]): SpriteSheet {
  const scratch = document.createElement('canvas')
  scratch.width = scratch.height = SPRITE_SIZE
  const context = scratch.getContext('2d')!

  const base = createLayerTexture(gl)
  const mask = createLayerTexture(gl)
  const specs = new Float32Array(MAXIMUM_SPRITE_TYPES * 4)
  gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false)
  gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false)

  definitions.slice(0, MAXIMUM_SPRITE_TYPES).forEach((definition, typeIndex) => {
    const spec = spriteSpecFor(definition)
    specs.set(shaderSpecFor(spec), typeIndex * 4)
    for (let frame = 0; frame < spec.frames; frame++) {
      for (const [mode, texture] of [['color', base], ['mask', mask]] as const) {
        paintSprite(context, spec.painter, frame, mode)
        gl.bindTexture(gl.TEXTURE_2D_ARRAY, texture)
        gl.texSubImage3D(gl.TEXTURE_2D_ARRAY, 0, 0, 0, spriteLayer(typeIndex, frame), SPRITE_SIZE, SPRITE_SIZE, 1, gl.RGBA, gl.UNSIGNED_BYTE, scratch)
      }
    }
  })
  for (const texture of [base, mask]) {
    gl.bindTexture(gl.TEXTURE_2D_ARRAY, texture)
    gl.generateMipmap(gl.TEXTURE_2D_ARRAY)
  }
  return { base, mask, specs }
}
