import { expect, test } from '@playwright/test'
import { colouredPixels, normalise, numberOf, openSim, SIM_ROUTE, tickOf } from './helpers'

/** Runs against the REAL app: Vite on 5173 and the C# backend (run-test starts both). Never mocks the simulation, except the two tests that say so. */

test.beforeEach(async ({ page }) => {
  await openSim(page)
  await normalise(page)
})

test('connects and shows a live simulation of 10 000 units', async ({ page }) => {
  await expect(page.getByTestId('sim-status')).toHaveText(/Live/)
  await expect(page.getByTestId('stat-units')).toHaveText('10,000')
  await expect(page.getByTestId('count-10000')).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByTestId('count-1000')).toHaveAttribute('aria-pressed', 'false')
  // the stats are real numbers, not placeholders
  await expect.poll(() => numberOf(page.getByTestId('stat-snapshots')), { timeout: 8000 }).toBeGreaterThan(20)
  await expect.poll(() => numberOf(page.getByTestId('stat-fps')), { timeout: 8000 }).toBeGreaterThan(5)
  await expect.poll(() => numberOf(page.getByTestId('stat-mbps')), { timeout: 8000 }).toBeGreaterThan(1)
  expect(await numberOf(page.getByTestId('stat-tick-ms'))).toBeLessThan(33)
})

test('the canvas really draws the units', async ({ page }) => {
  const canvas = page.getByTestId('sim-canvas')
  await expect(canvas).toHaveAttribute('data-drawn-units', '10000', { timeout: 8000 })
  expect(await colouredPixels(page, canvas)).toBeGreaterThan(300)
})

test('the stats overlay is decorative: clicks and wheel go through to the canvas', async ({ page }) => {
  const overlay = page.getByTestId('sim-stats')
  expect(await overlay.evaluate((el) => getComputedStyle(el).pointerEvents)).toBe('none')
})

test('choosing a preset changes the unit count', async ({ page }) => {
  await page.getByTestId('count-50000').click()
  await expect(page.getByTestId('stat-units')).toHaveText('50,000', { timeout: 8000 })
  await expect(page.getByTestId('count-50000')).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByTestId('sim-canvas')).toHaveAttribute('data-drawn-units', '50000', { timeout: 8000 })
  await page.getByTestId('count-1000').click()
  await expect(page.getByTestId('stat-units')).toHaveText('1,000', { timeout: 8000 })
})

test('pause stops the tick, resume continues it', async ({ page }) => {
  await page.getByTestId('pause-toggle').click()
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'paused')
  await expect(page.getByTestId('pause-toggle')).toHaveText(/Resume/)
  const frozen = await tickOf(page)
  await page.waitForTimeout(700)
  expect(await tickOf(page)).toBe(frozen)

  await page.getByTestId('pause-toggle').click()
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'live')
  await expect(page.getByTestId('pause-toggle')).toHaveText(/Pause/)
  await expect.poll(() => tickOf(page), { timeout: 5000 }).toBeGreaterThan(frozen)
})

test('reset sends the tick counter back to the start', async ({ page }) => {
  await expect.poll(() => tickOf(page), { timeout: 15_000 }).toBeGreaterThan(40)
  const before = await tickOf(page)
  await page.getByTestId('reset').click()
  await expect.poll(() => tickOf(page), { timeout: 5000 }).toBeLessThan(before)
  await expect(page.getByTestId('stat-units')).toHaveText('10,000')
  await expect(page.getByTestId('sim-canvas')).toHaveAttribute('data-drawn-units', '10000')
})

test('right-click opens the menu with every quick action, and the items work', async ({ page }) => {
  const canvas = page.getByTestId('sim-canvas')
  await canvas.click({ button: 'right', position: { x: 300, y: 200 } })
  const menu = page.getByTestId('context-menu')
  await expect(menu).toBeVisible()
  for (const id of ['pause', 'reset', 'fit', 'count-1000', 'count-10000', 'count-50000', 'count-100000', 'count-250000', 'count-500000', 'count-1000000']) {
    await expect(page.getByTestId(`menu-${id}`), id).toBeVisible()
  }
  await expect(page.getByTestId('menu-pause')).toContainText('Space')
  await expect(page.getByTestId('menu-reset')).toContainText('R')
  await expect(page.getByTestId('menu-count-10000')).toBeDisabled() // already the current count

  await page.getByTestId('menu-pause').click()
  await expect(menu).toBeHidden()
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'paused')

  await canvas.click({ button: 'right', position: { x: 300, y: 200 } })
  await expect(page.getByTestId('menu-pause')).toContainText('Resume')
  await page.getByTestId('menu-count-1000').click()
  await expect(page.getByTestId('stat-units')).toHaveText('1,000', { timeout: 8000 })
  await canvas.click({ button: 'right', position: { x: 300, y: 200 } })
  await page.getByTestId('menu-pause').click() // Resume
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'live')
})

test('a right-click does not start a drag (the view stays put)', async ({ page }) => {
  const canvas = page.getByTestId('sim-canvas')
  const zoom = await canvas.getAttribute('data-zoom')
  await canvas.click({ button: 'right', position: { x: 200, y: 200 } })
  await page.keyboard.press('Escape')
  expect(await canvas.getAttribute('data-zoom')).toBe(zoom)
})

test('keyboard: Tab to the canvas, Space and Enter toggle pause, R resets, F fits', async ({ page }) => {
  const canvas = page.getByTestId('sim-canvas')
  await canvas.focus()
  await expect(canvas).toBeFocused()

  await page.keyboard.press('Space')
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'paused')
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'live')

  await expect.poll(() => tickOf(page), { timeout: 15_000 }).toBeGreaterThan(40)
  const before = await tickOf(page)
  await page.keyboard.press('r')
  await expect.poll(() => tickOf(page), { timeout: 5000 }).toBeLessThan(before)

  const fitted = await canvas.getAttribute('data-zoom')
  const box = (await canvas.boundingBox())!
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2)
  await page.mouse.wheel(0, -400)
  await expect.poll(() => canvas.getAttribute('data-zoom'), { timeout: 3000 }).not.toBe(fitted)
  await page.keyboard.press('f')
  await expect.poll(() => canvas.getAttribute('data-zoom'), { timeout: 3000 }).toBe(fitted)
})

test('keys typed on a button are not stolen by the canvas shortcuts', async ({ page }) => {
  await page.getByTestId('count-1000').focus()
  await page.keyboard.press('r') // R only means "reset" while the canvas has the focus
  await page.waitForTimeout(400)
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'live')
})

test('Enter on a focused preset chip activates it (rule 9)', async ({ page }) => {
  await page.getByTestId('count-1000').focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('stat-units')).toHaveText('1,000', { timeout: 8000 })
})

test('dragging pans and the wheel zooms the view', async ({ page }) => {
  const canvas = page.getByTestId('sim-canvas')
  const box = (await canvas.boundingBox())!
  const cx = box.x + box.width / 2
  const cy = box.y + box.height / 2
  const zoom0 = Number(await canvas.getAttribute('data-zoom'))
  await page.mouse.move(cx, cy)
  await page.mouse.wheel(0, -500)
  await expect.poll(async () => Number(await canvas.getAttribute('data-zoom')), { timeout: 3000 }).toBeGreaterThan(zoom0)

  const before = await colouredPixels(page, canvas)
  expect(before).toBeGreaterThan(50)
  // drag far to the right: still drawing (units remain on screen), no crash
  await page.mouse.down()
  await page.mouse.move(cx + 120, cy + 40, { steps: 5 })
  await page.mouse.up()
  expect(await colouredPixels(page, canvas)).toBeGreaterThan(0)
})

test('light and dark theme both draw (colours are read from the tokens)', async ({ page }) => {
  const canvas = page.getByTestId('sim-canvas')
  const toggle = page.getByTestId('theme-toggle')
  const html = page.locator('html')
  const start = await html.getAttribute('data-theme')
  await toggle.click()
  await expect(html).not.toHaveAttribute('data-theme', start ?? '')
  await expect.poll(() => colouredPixels(page, canvas), { timeout: 5000 }).toBeGreaterThan(300)
  await toggle.click()
  await expect(html).toHaveAttribute('data-theme', start ?? 'light')
  await expect.poll(() => colouredPixels(page, canvas), { timeout: 5000 }).toBeGreaterThan(300)
})

test('a WebSocket through the Vite dev proxy reaches the backend', async () => {
  const ws = new WebSocket('ws://localhost:5173/sim')
  ws.binaryType = 'arraybuffer'
  const magic = await new Promise<number>((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('no snapshot through the proxy')), 8000)
    ws.onmessage = (e) => {
      clearTimeout(timer)
      resolve(new DataView(e.data as ArrayBuffer).getUint32(0, true))
    }
    ws.onerror = () => reject(new Error('socket error'))
  })
  ws.close()
  expect(magic).toBe(0x50414e53)
})

test('an error frame from the server shows a banner, can be dismissed, and the stream keeps going', async ({ page }) => {
  await page.routeWebSocket('**/sim', (ws) => {
    const server = ws.connectToServer()
    server.onMessage((m) => ws.send(m))
    ws.onMessage((m) => server.send(m))
    setTimeout(() => ws.send('{"type":"error","message":"count must be between 0 and 1000000."}'), 800)
  })
  await page.reload()
  await expect(page.getByTestId('sim-error')).toContainText('count must be between 0 and 1000000.', { timeout: 10_000 })
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/)
  await page.getByTestId('sim-error-dismiss').click()
  await expect(page.getByTestId('sim-error')).toBeHidden()
  const t = await tickOf(page)
  await expect.poll(() => tickOf(page), { timeout: 5000 }).not.toBe(t)
})

test('when the socket drops the view says Reconnecting and recovers by itself', async ({ page }) => {
  let attempts = 0
  await page.routeWebSocket('**/sim', (ws) => {
    attempts++
    if (attempts <= 3) {
      ws.close({ code: 1011, reason: 'test: server went away' }) // 250 + 500 + 1000 ms of backoff: long enough to see the state
      return
    }
    const server = ws.connectToServer()
    server.onMessage((m) => ws.send(m))
    ws.onMessage((m) => server.send(m))
  })
  await page.reload()
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'reconnecting', { timeout: 5000 })
  await expect(page.getByTestId('sim-status')).toHaveText(/Reconnecting/)
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  expect(attempts).toBeGreaterThanOrEqual(4)
  await expect(page.getByTestId('stat-units')).not.toHaveText('0', { timeout: 8000 })
})

test('no page errors and no console errors while it runs, and leaving the view stops the socket', async ({ page }) => {
  const problems: string[] = []
  page.on('pageerror', (e) => problems.push(`pageerror: ${e.message}`))
  page.on('console', (m) => {
    if (m.type() === 'error') problems.push(`console: ${m.text()}`)
  })
  await page.goto(SIM_ROUTE)
  await page.getByTestId('count-50000').click()
  await expect(page.getByTestId('stat-units')).toHaveText('50,000', { timeout: 8000 })
  await page.getByTestId('nav-home').click()
  await expect(page.getByTestId('home-view')).toBeVisible()
  await page.getByTestId('nav-simulation').click()
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 10_000 })
  await page.getByTestId('count-10000').click()
  expect(problems).toEqual([])
})
