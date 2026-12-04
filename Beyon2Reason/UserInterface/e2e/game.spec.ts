import { expect, test } from '@playwright/test'
import { COMMANDER_START, GAME_ROUTE_WITH_AI, GAME_ROUTE_WITH_FOG, openGame, screenOf, selectCommander, viewOf } from './gameHelpers'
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
  expect(coloured).toBeGreaterThan(60) // the ground is a muted olive texture: what is strongly coloured is the units and the golden ore of the metal spots
})

test('leaving the game: the simulation view shows the wandering units again', async ({ page }) => {
  await page.getByTestId('nav-simulation').click()

  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await expect.poll(() => numberOf(page.getByTestId('stat-units')), { timeout: 15_000 }).toBeGreaterThan(100)
})

test('going back to the game starts a new game', async ({ page }) => {
  await page.getByTestId('nav-simulation').click()
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })

  await page.getByTestId('nav-game').click() // no ?ai=off here: the AI plays, so the AI's first site may already be there

  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', /^[23]$/, { timeout: 15_000 })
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

// ---- the endless loop (milestone 5): Dominance, respawn, the AI opponent ----

test('the Dominance card starts at 0 against 0 and says the war is even', async ({ page }) => {
  await expect(page.getByTestId('dominance')).toHaveText('0')
  await expect(page.getByTestId('rival-dominance')).toHaveText('0')
  await expect(page.getByTestId('top-dog')).toHaveText('Even')
  await expect(page.getByTestId('spots-held')).toHaveText('0')
})

test('the Dominance card and the respawn banners show what the server says', async ({ page }) => {
  // The server's economy frames are rewritten on the way: you lead 1234 to 567, your Commander is down for 12.4 s, the rival's for 3 s.
  await page.routeWebSocket('**/sim', (ws) => {
    const server = ws.connectToServer()
    server.onMessage((message) => {
      if (typeof message === 'string' && message.includes('"type":"economy"')) {
        const frame = JSON.parse(message)
        frame.teams[0].dominance = 1234
        frame.teams[0].respawnSecondsLeft = 12.4
        frame.teams[0].metalSpotsHeld = 3
        frame.teams[1].dominance = 567
        frame.teams[1].respawnSecondsLeft = 3
        ws.send(JSON.stringify(frame))
      } else ws.send(message)
    })
    ws.onMessage((message) => server.send(message))
  })
  await page.reload()

  await expect(page.getByTestId('dominance')).toHaveText('1,234', { timeout: 15_000 })
  await expect(page.getByTestId('rival-dominance')).toHaveText('567')
  await expect(page.getByTestId('top-dog')).toHaveText('You lead')
  await expect(page.getByTestId('dominance-card')).toHaveAttribute('data-leader', 'you')
  await expect(page.getByTestId('spots-held')).toHaveText('3')
  await expect(page.getByTestId('respawn-banner')).toContainText('returns in 13 s')
  await expect(page.getByTestId('rival-respawn-banner')).toContainText('returns in 3 s')
})

test('the banners are decorative: they never take clicks from the map', async ({ page }) => {
  await page.routeWebSocket('**/sim', (ws) => {
    const server = ws.connectToServer()
    server.onMessage((message) => {
      if (typeof message === 'string' && message.includes('"type":"economy"')) {
        const frame = JSON.parse(message)
        frame.teams[0].respawnSecondsLeft = 9
        ws.send(JSON.stringify(frame))
      } else ws.send(message)
    })
    ws.onMessage((message) => server.send(message))
  })
  await page.reload()
  const banner = page.getByTestId('respawn-banner')
  await expect(banner).toBeVisible({ timeout: 15_000 })

  const box = (await banner.boundingBox())!
  expect(await banner.evaluate((element) => getComputedStyle(element.parentElement!).pointerEvents)).toBe('none')
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2, { button: 'right' })
  await expect(page.getByTestId('context-menu')).toBeVisible() // the right-click went through to the map
})

test('the opponent switch: Idle keeps the other side still, AI wakes it up', async ({ page }) => {
  test.setTimeout(90_000)
  const canvas = page.getByTestId('game-canvas')
  await expect(page.getByTestId('opponent-toggle')).toContainText('Idle')
  await page.waitForTimeout(2500)
  await expect(canvas).toHaveAttribute('data-unit-count', '2')

  await page.getByTestId('opponent-toggle').click()

  await expect(page.getByTestId('opponent-toggle')).toContainText('AI')
  await expect(canvas).toHaveAttribute('data-unit-count', /^([3-9]|\d\d+)$/, { timeout: 20_000 }) // the AI's first building site

  await page.getByTestId('opponent-toggle').click()
  await expect(page.getByTestId('opponent-toggle')).toContainText('Idle')
  await expect(canvas).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 }) // a new game without the AI
})

test('against the AI the rival takes metal spots and its Dominance rises', async ({ page }, testInfo) => {
  test.setTimeout(120_000)
  await page.goto(GAME_ROUTE_WITH_AI)
  await page.reload() // only the hash changed: reload so that the view starts a new game with the AI
  await expect(page.getByTestId('opponent-toggle')).toContainText('AI')
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', /^([3-9]|\d\d+)$/, { timeout: 20_000 })

  // an extractor on a spot is walked to, built (1800 / 300 = 6 s) and then counts
  await expect.poll(async () => numberOf(page.getByTestId('rival-dominance')), { timeout: 90_000 }).toBeGreaterThan(0)
  await expect(page.getByTestId('top-dog')).toHaveText('Rival leads')
  await page.screenshot({ path: testInfo.outputPath('game-against-ai.png') })
})

// ---- the scale pass (milestone 6): the whole stack with tens of thousands of units ----

test('the stats overlay shows the real numbers of the stream and is decorative', async ({ page }) => {
  expect(await page.getByTestId('game-stats').evaluate((element) => getComputedStyle(element).pointerEvents)).toBe('none')
  await expect.poll(() => numberOf(page.getByTestId('game-stat-snapshots')), { timeout: 8000 }).toBeGreaterThan(20)
  await expect(page.getByTestId('game-stat-units')).toHaveText('2')
  expect(await numberOf(page.getByTestId('game-stat-tick-ms'))).toBeLessThan(33)
})

test('the menu offers the stress test too', async ({ page }) => {
  const spot = screenOf(await viewOf(page.getByTestId('game-canvas')), 2000, 600)

  await page.mouse.click(spot.x, spot.y, { button: 'right' })

  await expect(page.getByTestId('menu-armies-5000')).toBeVisible()
  await page.getByTestId('menu-armies-1000').click()
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2002', { timeout: 10_000 })
})

test('5 000 units per side: the stream keeps running', async ({ page }) => {
  await page.getByTestId('armies-5000').click()

  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '10002', { timeout: 15_000 })
  await expect.poll(() => numberOf(page.getByTestId('game-stat-snapshots')), { timeout: 10_000 }).toBeGreaterThan(10)
  expect(await numberOf(page.getByTestId('game-stat-tick-ms'))).toBeLessThan(33)
})

test('20 000 units per side (40 002 units): the armies march, meet and fight, and the page stays healthy', async ({ page }, testInfo) => {
  test.setTimeout(180_000)
  const canvas = page.getByTestId('game-canvas')

  await page.getByTestId('armies-20000').click()

  await expect(canvas).toHaveAttribute('data-unit-count', '40002', { timeout: 30_000 })
  // the armies meet in the middle after about 30 s; wait for the first hundreds of kills
  await expect.poll(() => numberOf(page.getByTestId('kills')), { timeout: 120_000, intervals: [2000] }).toBeGreaterThan(100)

  const tickMs = await numberOf(page.getByTestId('game-stat-tick-ms'))
  const snapshots = await numberOf(page.getByTestId('game-stat-snapshots'))
  const megabytes = await numberOf(page.getByTestId('game-stat-mbps'))
  const fps = await numberOf(page.getByTestId('game-stat-fps'))
  const summary = `40 002 units in a fight: server tick ${tickMs} ms (budget 33), ${snapshots} snapshots/s, ${megabytes} MB/s, ${fps} fps in headless Chromium (software GL)`
  testInfo.annotations.push({ type: 'scale', description: summary })
  console.log(summary)
  await page.screenshot({ path: testInfo.outputPath('game-40k-units.png') })
  // These numbers are printed, not asserted: headless Chromium draws 40 000 units in SOFTWARE GL, which saturates every core and starves the
  // server and the page alike (the same server gave 15 ms in one run and 55 ms in another). The tick budget is asserted where it can be
  // measured fairly: the benchmarks (200 000 units in 5 ms) and StreamRateTests (a raw client gets 30 snapshots per second).
  await expect(page.getByTestId('game-error')).toBeHidden()
})

// ---- the second tier, fog of war and radar (milestone 7) ----

/** The brightness (0 to 255) of the canvas around a world point, read from a screenshot of the canvas. */
async function brightnessAt(page: import('@playwright/test').Page, worldX: number, worldY: number): Promise<number> {
  const canvas = page.getByTestId('game-canvas')
  const view = await viewOf(canvas)
  const point = screenOf(view, worldX, worldY)
  const png = (await canvas.screenshot()).toString('base64')
  return page.evaluate(
    async ({ base64, x, y }) => {
      const bitmap = await createImageBitmap(await (await fetch(`data:image/png;base64,${base64}`)).blob())
      const drawing = document.createElement('canvas')
      drawing.width = bitmap.width
      drawing.height = bitmap.height
      const context = drawing.getContext('2d')!
      context.drawImage(bitmap, 0, 0)
      const data = context.getImageData(Math.max(0, Math.round(x) - 3), Math.max(0, Math.round(y) - 3), 6, 6).data
      let sum = 0
      for (let index = 0; index < data.length; index += 4) sum += (data[index]! + data[index + 1]! + data[index + 2]!) / 3
      return sum / (data.length / 4)
    },
    { base64: png, x: point.x - view.left, y: point.y - view.top },
  )
}

test('without fog nothing is hidden and the toggle says so', async ({ page }) => {
  await expect(page.getByTestId('fog-toggle')).toContainText('Off')
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-fog', 'off')
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-hidden-units', '0')
})

test('with fog the rival Commander is hidden, and the fog is drawn over the map', async ({ page }, testInfo) => {
  await page.goto(GAME_ROUTE_WITH_FOG)
  await page.reload() // only the hash changed: reload so that the view starts a new game with the fog
  const canvas = page.getByTestId('game-canvas')
  await expect(page.getByTestId('fog-toggle')).toContainText('On')
  await expect(canvas).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
  await expect(canvas).toHaveAttribute('data-fog', 'on', { timeout: 10_000 }) // the first fog frame
  await expect(canvas).toHaveAttribute('data-hidden-units', '1', { timeout: 10_000 }) // the rival Commander, far away
  await expect(canvas).toHaveAttribute('data-radar-dots', '0')

  // Far from every unit the map is dark; right next to your Commander it is not.
  await expect.poll(() => brightnessAt(page, 3000, 800), { timeout: 8000 }).toBeLessThan(60)
  // (the ground is a textured olive green now, not white: compare with the fogged part instead of a fixed brightness)
  expect(await brightnessAt(page, COMMANDER_START.x + 80, COMMANDER_START.y)).toBeGreaterThan((await brightnessAt(page, 3000, 800)) + 30)
  await page.screenshot({ path: testInfo.outputPath('game-fog.png') })
})

test('turning the fog on and off starts a new game each time', async ({ page }) => {
  const canvas = page.getByTestId('game-canvas')
  await expect(canvas).toHaveAttribute('data-hidden-units', '0')

  await page.getByTestId('fog-toggle').click()

  await expect(page.getByTestId('fog-toggle')).toContainText('On')
  await expect(canvas).toHaveAttribute('data-hidden-units', '1', { timeout: 15_000 })
  await expect(canvas).toHaveAttribute('data-fog', 'on', { timeout: 10_000 })

  await page.getByTestId('fog-toggle').click()
  await expect(page.getByTestId('fog-toggle')).toContainText('Off')
  await expect(canvas).toHaveAttribute('data-hidden-units', '0', { timeout: 15_000 })
  await expect(canvas).toHaveAttribute('data-fog', 'off', { timeout: 10_000 })
})

test('an enemy that only radar detects arrives as an anonymous dot (the snapshot is rewritten to show it)', async ({ page }) => {
  // Real radar needs a tower 1500 units from the rival Commander, minutes of play: the snapshot is rewritten on its way instead,
  // so this tests what the page does with a radar-dot record (bit 16: team 1, type 0, full health).
  await page.routeWebSocket('**/sim', (ws) => {
    const server = ws.connectToServer()
    server.onMessage((message) => {
      if (typeof message !== 'string') {
        const bytes = Buffer.from(message)
        if (bytes.length >= 32 + 24) bytes.writeUInt32LE((1 | (1 << 16) | (63 << 24)) >>> 0, 32 + 12 + 8)
        ws.send(bytes)
      } else ws.send(message)
    })
    ws.onMessage((message) => server.send(message))
  })
  await page.reload()

  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-radar-dots', '1', { timeout: 15_000 })
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-hidden-units', '0')
})

test('the Commander can build a radar tower, but not the second-tier factory', async ({ page }) => {
  await selectCommander(page)

  await expect(page.getByTestId('build-radarTower')).toBeVisible()
  await expect(page.getByTestId('build-advancedVehiclePlant')).toHaveCount(0)
})

test('the menu can switch the fog and the opponent too', async ({ page }) => {
  const spot = screenOf(await viewOf(page.getByTestId('game-canvas')), 2000, 600)

  await page.mouse.click(spot.x, spot.y, { button: 'right' })

  await expect(page.getByTestId('menu-fog')).toBeVisible()
  await expect(page.getByTestId('menu-opponent')).toBeVisible()
  await page.getByTestId('menu-fog').click()
  await expect(page.getByTestId('fog-toggle')).toContainText('On')
})
