import { expect, type Locator, type Page } from '@playwright/test'

/** Most tests play against an idle rival without fog (?ai=off&fog=off): their unit counts and what they see must stay predictable. */
export const GAME_ROUTE = '/#/game?ai=off&fog=off'
export const GAME_ROUTE_WITH_AI = '/#/game?ai=on&fog=off'
export const GAME_ROUTE_WITH_FOG = '/#/game?ai=off&fog=on'

/** Where team 0's commander starts (Beyon2Reason/GameData/gameRules.json). */
export const COMMANDER_START = { x: 512, y: 2048 }

/** Opens the game and waits until a new game runs: two commanders on the map and the first economy report on the bar. */
export async function openGame(page: Page) {
  await page.goto(GAME_ROUTE)
  await expect(page.getByTestId('game-status')).toHaveAttribute('data-status', /live/, { timeout: 15_000 })
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
  await expect(page.getByTestId('metal-stock')).not.toHaveText('–', { timeout: 15_000 })
}

export interface View {
  cx: number
  cy: number
  zoom: number
  left: number
  top: number
  width: number
  height: number
}

/** The camera the canvas reports, plus where the canvas is on the page. Stable while nobody pans or zooms. */
export async function viewOf(canvas: Locator): Promise<View> {
  const box = (await canvas.boundingBox())!
  const number = async (name: string) => Number(await canvas.getAttribute(name))
  return {
    cx: await number('data-camera-cx'),
    cy: await number('data-camera-cy'),
    zoom: await number('data-camera-zoom'),
    left: box.x,
    top: box.y,
    width: box.width,
    height: box.height,
  }
}

/** World point → page pixel, the same maths as the renderer (see helpers/camera.ts). */
export const screenOf = (view: View, worldX: number, worldY: number) => ({
  x: view.left + view.width / 2 + (worldX - view.cx) * view.zoom,
  y: view.top + view.height / 2 + (worldY - view.cy) * view.zoom,
})

export async function selectCommander(page: Page) {
  const canvas = page.getByTestId('game-canvas')
  const point = screenOf(await viewOf(canvas), COMMANDER_START.x, COMMANDER_START.y)
  await page.mouse.click(point.x, point.y)
  await expect(canvas).toHaveAttribute('data-selected-count', '1')
}
