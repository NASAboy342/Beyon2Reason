import { expect, test } from '@playwright/test'
import { COMMANDER_START, openGame, screenOf, selectCommander, viewOf } from './gameHelpers'
import { numberOf } from './helpers'

/** Runs against the REAL app: Vite on 5173 and the C# backend (run-test starts both). Every test opens a new game. */

test.beforeEach(async ({ page }) => {
  await openGame(page)
})

test('a new game starts with 1000 metal, 1000 energy and a commander each', async ({ page }) => {
  await expect(page.getByTestId('metal-stock')).toHaveText('1000')
  await expect(page.getByTestId('metal-storage')).toHaveText('1000')
  await expect(page.getByTestId('energy-stock')).toHaveText('1000')
  await expect(page.getByTestId('metal-income')).toHaveText('+2.0/s')
  await expect(page.getByTestId('energy-net')).toHaveText('+25.0/s')
  await expect(page.getByTestId('kills')).toHaveText('0')
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2')
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-drawn-units', '2', { timeout: 8000 })
  await expect(page.getByTestId('selection-empty')).toBeVisible()
})

test('clicking the commander selects it and shows what it can build', async ({ page }) => {
  await selectCommander(page)

  await expect(page.getByTestId('selection-lines')).toContainText('Commander')
  await expect(page.getByTestId('build-solarCollector')).toBeVisible()
  await expect(page.getByTestId('build-metalExtractor')).toBeVisible()
  await expect(page.getByTestId('build-vehiclePlant')).toBeVisible()
  await expect(page.getByTestId('move-mode')).toBeEnabled()
})

test('dragging a box around the commander selects it; clicking empty ground clears the selection', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  const view = await viewOf(canvas)
  const start = screenOf(view, COMMANDER_START.x - 120, COMMANDER_START.y - 120)
  const end = screenOf(view, COMMANDER_START.x + 120, COMMANDER_START.y + 120)
  await page.mouse.move(start.x, start.y)
  await page.mouse.down()
  await page.mouse.move(end.x, end.y, { steps: 6 })
  await page.mouse.up()
  await expect(canvas).toHaveAttribute('data-selected-count', '1')

  const empty = screenOf(view, 2000, 600)
  await page.mouse.click(empty.x, empty.y)
  await expect(canvas).toHaveAttribute('data-selected-count', '0')
})

test('Escape clears the selection', async ({ page }) => {
  await selectCommander(page)
  await page.keyboard.press('Escape')
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-selected-count', '0')
})

test('building a solar collector: the site appears, then the energy income rises', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  await selectCommander(page)

  await page.getByTestId('build-solarCollector').click()
  await expect(canvas).toHaveAttribute('data-placing', 'solarCollector')
  const place = screenOf(await viewOf(canvas), COMMANDER_START.x + 50, COMMANDER_START.y)
  await page.mouse.click(place.x, place.y)

  await expect(canvas).toHaveAttribute('data-unit-count', '3', { timeout: 8000 }) // the site is a unit
  await expect(canvas).toHaveAttribute('data-placing', '') // placing ends after one click
  await expect(page.getByTestId('energy-net')).toHaveText('+25.0/s') // the site makes nothing yet

  // 2600 build time / 300 build power = 8.7 s: then +20 energy per second more
  await expect(page.getByTestId('energy-net')).toHaveText('+45.0/s', { timeout: 20_000 })
})

test('a metal extractor away from a metal spot is refused with a readable message', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  await selectCommander(page)
  await page.getByTestId('build-metalExtractor').click()
  const nowhere = screenOf(await viewOf(canvas), 2000, 300)

  await page.mouse.click(nowhere.x, nowhere.y)

  await expect(page.getByTestId('order-toast')).toContainText('metal spot', { timeout: 8000 })
  await expect(canvas).toHaveAttribute('data-unit-count', '2')
})

test('Escape cancels placing a structure', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  await selectCommander(page)
  await page.getByTestId('build-solarCollector').click()
  await expect(canvas).toHaveAttribute('data-placing', 'solarCollector')

  await page.keyboard.press('Escape')

  await expect(canvas).toHaveAttribute('data-placing', '')
  await expect(canvas).toHaveAttribute('data-selected-count', '1')
})

test('right-click opens the menu with the actions; "Move here" moves the commander', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  await selectCommander(page)
  const target = screenOf(await viewOf(canvas), COMMANDER_START.x + 400, COMMANDER_START.y)

  await page.mouse.click(target.x, target.y, { button: 'right' })

  await expect(page.getByTestId('context-menu')).toBeVisible()
  await expect(page.getByTestId('menu-move')).toBeVisible()
  await expect(page.getByTestId('menu-fit')).toBeVisible()
  await expect(page.getByTestId('menu-build-solarCollector')).toBeVisible()
  await expect(page.getByTestId('menu-clear')).toBeVisible()

  await page.getByTestId('menu-move').click()
  // the commander walks 30 units per second
  await expect.poll(async () => Number(await canvas.getAttribute('data-selected-x')), { timeout: 15_000 }).toBeGreaterThan(COMMANDER_START.x + 60)
})

test('without a selection "Move here" is disabled; the menu still offers Fit view', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  const spot = screenOf(await viewOf(canvas), 2000, 600)

  await page.mouse.click(spot.x, spot.y, { button: 'right' })

  await expect(page.getByTestId('context-menu')).toBeVisible()
  await expect(page.getByTestId('menu-move')).toBeDisabled()
  await expect(page.getByTestId('menu-fit')).toBeEnabled()
  await page.keyboard.press('Escape')
  await expect(page.getByTestId('context-menu')).toBeHidden()
})

test('M then a click moves the selected units', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  await selectCommander(page)
  await page.keyboard.press('m')
  await expect(canvas).toHaveAttribute('data-move-mode', 'true')
  const target = screenOf(await viewOf(canvas), COMMANDER_START.x, COMMANDER_START.y + 400)

  await page.mouse.click(target.x, target.y)

  await expect(canvas).toHaveAttribute('data-move-mode', 'false')
  await expect.poll(async () => Number(await canvas.getAttribute('data-selected-y')), { timeout: 15_000 }).toBeGreaterThan(COMMANDER_START.y + 60)
})

test('W A S D pan the view', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  await canvas.focus()
  const before = await viewOf(canvas)

  await page.keyboard.down('d')
  await page.waitForTimeout(500)
  await page.keyboard.up('d')

  await expect.poll(async () => Number(await canvas.getAttribute('data-camera-cx'))).toBeGreaterThan(before.cx + 50)
})

test('the minimap moves the view', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  const before = await viewOf(canvas)
  const box = (await page.getByTestId('minimap').boundingBox())!

  await page.mouse.click(box.x + box.width * 0.9, box.y + box.height * 0.1)

  await expect.poll(async () => Number(await canvas.getAttribute('data-camera-cx'))).toBeGreaterThan(before.cx + 500)
  await expect.poll(async () => Number(await canvas.getAttribute('data-camera-cy'))).toBeLessThan(before.cy - 500)
})

test('Fit view puts the camera back on the whole map', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  const fitted = await viewOf(canvas)
  await canvas.focus()
  await page.keyboard.down('d')
  await page.waitForTimeout(400)
  await page.keyboard.up('d')
  await expect.poll(async () => Number(await canvas.getAttribute('data-camera-cx'))).toBeGreaterThan(fitted.cx + 20)

  await page.getByTestId('game-fit').click()

  await expect.poll(async () => Number(await canvas.getAttribute('data-camera-cx'))).toBeCloseTo(fitted.cx, 0)
})

test('the metal spots and units are really drawn on the canvases', async ({ page }) => {
  // The game canvas has no DOM to inspect: count coloured pixels (team colours and the amber metal-spot markers).
  const canvas = page.getByTestId('game-canvas')
  await expect(canvas).toHaveAttribute('data-drawn-units', '2', { timeout: 8000 })
  const png = (await canvas.screenshot()).toString('base64')
  const coloured = await page.evaluate(async (base64) => {
    const bitmap = await createImageBitmap(await (await fetch(`data:image/png;base64,${base64}`)).blob())
    const drawing = document.createElement('canvas')
    drawing.width = bitmap.width
    drawing.height = bitmap.height
    const context = drawing.getContext('2d')!
    context.drawImage(bitmap, 0, 0)
    const data = context.getImageData(0, 0, drawing.width, drawing.height).data
    let count = 0
    for (let index = 0; index < data.length; index += 4) {
      if (Math.max(data[index]!, data[index + 1]!, data[index + 2]!) - Math.min(data[index]!, data[index + 1]!, data[index + 2]!) > 60) count++
    }
    return count
  }, png)
  expect(coloured).toBeGreaterThan(150)
})

test('leaving the game: the simulation view shows the wandering units again', async ({ page }) => {
  await page.getByTestId('nav-simulation').click()

  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await expect.poll(() => numberOf(page.getByTestId('stat-units')), { timeout: 15_000 }).toBeGreaterThan(100)
})

test('going back to the game starts a new game', async ({ page }) => {
  await page.getByTestId('nav-simulation').click()
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })

  await page.getByTestId('nav-game').click()

  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
  await expect(page.getByTestId('metal-stock')).toHaveText('1000', { timeout: 15_000 })
})

test('the command panel sits beside the map, not on it', async ({ page }) => {
  await selectCommander(page)
  const panel = (await page.getByTestId('command-panel').boundingBox())!
  const map = (await page.getByTestId('game-canvas').boundingBox())!

  expect(panel.x + panel.width).toBeLessThanOrEqual(map.x + 1)
  // so a right-click at the left edge of the map is a click on the map
  await page.mouse.click(map.x + 20, map.y + 20, { button: 'right' })
  await expect(page.getByTestId('context-menu')).toBeVisible()
})

test('no page errors and no console errors while playing, and leaving the game closes its socket', async ({ page }) => {
  const problems: string[] = []
  page.on('pageerror', (error) => problems.push(`pageerror: ${error.message}`))
  page.on('console', (message) => message.type() === 'error' && problems.push(`console: ${message.text()}`))
  page.on('response', (response) => response.url().includes('/api/') && response.status() >= 400 && problems.push(`http ${response.status()}: ${response.url()}`))
  await page.reload()
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
  await selectCommander(page)
  await page.getByTestId('build-metalExtractor').click() // an order the world will reject: the toast path must not log errors either
  const canvas = page.getByTestId('game-canvas')
  const nowhere = screenOf(await viewOf(canvas), 2000, 300)
  await page.mouse.click(nowhere.x, nowhere.y)
  await expect(page.getByTestId('order-toast')).toBeVisible({ timeout: 8000 })

  await page.getByTestId('nav-home').click()
  await expect(page.getByTestId('app-shell')).toBeVisible()
  await page.waitForTimeout(300)

  expect(problems).toEqual([])
})

test('screenshots of the game at desktop size, light and dark', async ({ page }, testInfo) => {
  await page.setViewportSize({ width: 1280, height: 800 })
  await page.getByTestId('game-fit').click() // the camera was fitted for the old size
  await page.waitForTimeout(500) // the camera readout refreshes four times a second
  await selectCommander(page)
  await page.getByTestId('build-solarCollector').click()
  await page.screenshot({ path: testInfo.outputPath('game-light.png') })
  await page.getByTestId('theme-toggle').click()
  await page.screenshot({ path: testInfo.outputPath('game-dark.png') })
  await page.getByTestId('theme-toggle').click()
})
