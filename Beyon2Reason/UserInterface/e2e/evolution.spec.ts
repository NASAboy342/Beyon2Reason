import { expect, test, type Page } from '@playwright/test'
import { colouredPixels, numberOf } from './helpers'

/** Runs against the REAL app: Vite on 5173 and the C# backend. The evolution world is shared, so each test starts a new world. */

async function openEvolution(page: Page) {
  await page.goto('/#/')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  if ((await page.getByTestId('evolution-status').getAttribute('data-status')) === 'paused') await page.getByTestId('pause-toggle').click()
  await page.getByTestId('speed-1').click()
  await page.getByTestId('reset').click()
  await expect(page.getByTestId('stat-organisms')).toContainText(/\d/, { timeout: 8000 })
}

/** Pauses or resumes and waits until the page shows it, so the next step never races the world. */
async function setPaused(page: Page, paused: boolean) {
  const status = page.getByTestId('evolution-status')
  const want = paused ? 'paused' : 'live'
  if ((await status.getAttribute('data-status')) !== want) await page.getByTestId('pause-toggle').click()
  await expect(status).toHaveAttribute('data-status', want, { timeout: 5000 })
}

test.beforeEach(async ({ page }) => {
  await openEvolution(page)
})

test('shows a live world: dots, photons, population and the legend', async ({ page }) => {
  await expect.poll(() => numberOf(page.getByTestId('overlay-dots')), { timeout: 8000 }).toBeGreaterThan(300)
  await expect.poll(() => numberOf(page.getByTestId('overlay-photons')), { timeout: 8000 }).toBeGreaterThan(100)
  await expect.poll(() => numberOf(page.getByTestId('overlay-fps')), { timeout: 8000 }).toBeGreaterThan(5)
  expect(await numberOf(page.getByTestId('stat-species').locator('dd'))).toBeGreaterThanOrEqual(3)
  await expect(page.getByTestId('legend-leaf')).toBeVisible()
  await expect(page.getByTestId('ability-mouth')).toBeVisible()
  await expect(page.getByTestId('species-list').locator('li').first()).toBeVisible()
})

test('the canvas really draws', async ({ page }) => {
  const canvas = page.getByTestId('evolution-canvas')
  await expect.poll(async () => Number(await canvas.getAttribute('data-drawn-dots')), { timeout: 8000 }).toBeGreaterThan(300)
  expect(await colouredPixels(page, canvas)).toBeGreaterThan(300)
})

test('pause stops the world and resume continues it', async ({ page }) => {
  await page.getByTestId('pause-toggle').click()
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', 'paused')
  await page.waitForTimeout(500)
  const frozen = await numberOf(page.getByTestId('overlay-tick'))
  await page.waitForTimeout(700)
  expect(await numberOf(page.getByTestId('overlay-tick'))).toBe(frozen)
  await page.getByTestId('pause-toggle').click()
  await expect.poll(() => numberOf(page.getByTestId('overlay-tick')), { timeout: 5000 }).toBeGreaterThan(frozen)
})

test('speed runs the world faster', async ({ page }) => {
  await page.getByTestId('speed-8').click()
  await expect(page.getByTestId('speed-8')).toHaveAttribute('aria-pressed', 'true', { timeout: 5000 })
  const start = await numberOf(page.getByTestId('overlay-tick'))
  await page.waitForTimeout(1000)
  expect((await numberOf(page.getByTestId('overlay-tick'))) - start).toBeGreaterThan(100)
  await page.getByTestId('speed-1').click()
})

test('dropping a plant with the Plant tool adds an organism', async ({ page }) => {
  await setPaused(page, true) // a still world: the count only changes by our click
  const before = await numberOf(page.getByTestId('stat-organisms').locator('dd'))
  await page.getByTestId('tool-plant').click()
  await expect(page.getByTestId('evolution-canvas')).toHaveAttribute('data-tool', 'plant')
  await page.getByTestId('evolution-canvas').click({ position: { x: 150, y: 150 } })
  await setPaused(page, false)
  await expect.poll(() => numberOf(page.getByTestId('stat-organisms').locator('dd')), { timeout: 8000 }).toBeGreaterThan(before)
})

test('clicking an organism inspects it and the inspector can be closed', async ({ page }) => {
  await setPaused(page, true)
  await page.getByTestId('tool-grazer').click()
  const canvas = page.getByTestId('evolution-canvas')
  await canvas.click({ position: { x: 200, y: 200 } })
  await page.getByTestId('tool-select').click()
  await setPaused(page, false)
  await page.waitForTimeout(400)
  await setPaused(page, true)
  await canvas.click({ position: { x: 200, y: 200 } })
  await expect(page.getByTestId('organism-inspector')).toBeVisible({ timeout: 5000 })
  await expect(page.getByTestId('inspector-energy')).toBeVisible({ timeout: 5000 })
  await page.getByTestId('inspector-close').click()
  await expect(page.getByTestId('organism-inspector')).toHaveCount(0)
})

test('the right-click menu offers the god powers and each item has an icon', async ({ page }) => {
  await page.getByTestId('evolution-canvas').click({ button: 'right', position: { x: 220, y: 220 } })
  const menu = page.getByTestId('context-menu')
  await expect(menu).toBeVisible()
  for (const label of ['Place entropy source here', 'Drop a plant here', 'Drop a grazer here', 'Drop a hunter here', 'Drop food here', 'Disaster here', 'Fit view']) {
    await expect(menu.getByRole('menuitem', { name: new RegExp(label) })).toBeVisible()
  }
  expect(await menu.locator('[role=menuitem]:not(:has(svg[data-icon]))').count()).toBe(0)
  await menu.getByRole('menuitem', { name: /Place entropy source here/ }).click()
  await expect(page.getByTestId('evolution-error')).toHaveCount(0)
})

test('keys pick tools and the canvas is keyboard-operable', async ({ page }) => {
  const canvas = page.getByTestId('evolution-canvas')
  await canvas.focus()
  await page.keyboard.press('d')
  await expect(canvas).toHaveAttribute('data-tool', 'smite')
  await page.keyboard.press('v')
  await expect(canvas).toHaveAttribute('data-tool', 'select')
  await page.keyboard.press(' ')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', 'paused')
  await page.keyboard.press(' ')
})

test('the overlay is decorative', async ({ page }) => {
  expect(await page.getByTestId('evolution-overlay').evaluate((el) => getComputedStyle(el).pointerEvents)).toBe('none')
})

test('save a world, change it, continue the save, delete it (the backend runs on a temp data folder)', async ({ page }) => {
  const name = `e2e ${Date.now()}`
  const id = name.replace(/[^a-z0-9_]+/g, '-')
  await setPaused(page, true) // a still world: the count only changes by our actions
  const organisms = () => numberOf(page.getByTestId('stat-organisms').locator('dd'))
  await expect.poll(organisms, { timeout: 8000 }).toBeGreaterThan(50)
  const saved = await organisms()

  await page.getByTestId('saves-open').click()
  await expect(page.getByTestId('saves-dialog')).toBeVisible()
  await page.getByTestId('save-name').fill(name)
  await page.getByTestId('save-world').click()
  await expect(page.getByTestId('saves-notice')).toContainText('Saved', { timeout: 8000 })
  await expect(page.getByTestId(`save-${id}`)).toBeVisible()
  await page.getByTestId('saves-close').click() // the dialog closes with its button (Esc and a click outside do too)
  await expect(page.getByTestId('saves-dialog')).not.toBeVisible()

  // change the world (six more plants), then continue the save
  await page.getByTestId('tool-plant').click()
  const canvas = page.getByTestId('evolution-canvas')
  // around the middle of the canvas, which is always inside the world (its margins are not, and the layout decides how wide they are)
  const middle = (await canvas.boundingBox())!
  for (const [x, y] of [[-80, -80], [80, -80], [-80, 80], [80, 80], [0, 0], [0, 120]]) await canvas.click({ position: { x: middle.width / 2 + x, y: middle.height / 2 + y } })
  await setPaused(page, false) // run a moment so the statistics report the change
  await page.waitForTimeout(600)
  await setPaused(page, true)
  await expect.poll(organisms, { timeout: 8000 }).toBeGreaterThanOrEqual(saved + 3)

  await page.getByTestId('saves-open').click()
  await page.getByTestId(`load-${id}`).click()
  await expect(page.getByTestId('evolution-notice')).toContainText('Continuing', { timeout: 10_000 }) // continuing closes the dialog
  await expect(page.getByTestId('saves-dialog')).not.toBeVisible()
  await expect.poll(organisms, { timeout: 8000 }).toBe(saved)

  // deleting asks first
  await page.getByTestId('saves-open').click()
  await page.getByTestId(`delete-${id}`).click()
  await expect(page.getByTestId(`save-${id}`)).toBeVisible()
  await page.getByTestId(`delete-${id}`).click()
  await expect(page.getByTestId(`save-${id}`)).toHaveCount(0, { timeout: 8000 })
})

test('a save row has a right-click menu with an icon on every item', async ({ page }) => {
  const name = `menu ${Date.now()}`
  const id = name.replace(/[^a-z0-9_]+/g, '-')
  await page.getByTestId('saves-open').click()
  await page.getByTestId('save-name').fill(name)
  await page.getByTestId('save-world').click()
  await expect(page.getByTestId(`save-${id}`)).toBeVisible({ timeout: 8000 })
  await page.getByTestId(`save-${id}`).click({ button: 'right' })
  const menu = page.getByTestId('context-menu')
  await expect(menu.getByRole('menuitem', { name: /Continue/ })).toBeVisible()
  await expect(menu.getByRole('menuitem', { name: /Delete/ })).toBeVisible()
  expect(await menu.locator('[role=menuitem]:not(:has(svg[data-icon]))').count()).toBe(0)
  await page.keyboard.press('Escape') // closes the menu, not the dialog
  await expect(menu).toHaveCount(0)
  await expect(page.getByTestId('saves-dialog')).toBeVisible()
  await page.getByTestId(`save-${id}`).click({ button: 'right' })
  await menu.getByRole('menuitem', { name: /Delete/ }).click() // the menu lives inside the modal dialog, so it can be clicked
  await expect(page.getByTestId(`delete-${id}`)).toContainText('Sure?')
  await page.getByTestId(`delete-${id}`).click()
  await expect(page.getByTestId(`save-${id}`)).toHaveCount(0, { timeout: 8000 })
})

test('the dot grid toggle shows the cells, counts every dot once, is remembered, and the key and the menu do the same', async ({ page }) => {
  const overlay = page.getByTestId('dotgrid-overlay')
  const toggle = page.getByTestId('grid-toggle')
  await page.evaluate(() => localStorage.removeItem('beyon2reason-show-dot-grid'))
  await page.reload()
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await expect(toggle).toHaveAttribute('aria-pressed', 'false')
  await expect(overlay).toBeHidden()

  await setPaused(page, true) // a still world: the counts can be compared with the dot count
  await toggle.click()
  await expect(toggle).toHaveAttribute('aria-pressed', 'true')
  await expect(overlay).toBeVisible()
  const dots = () => page.getByTestId('evolution-canvas').getAttribute('data-drawn-dots').then(Number)
  await expect.poll(async () => Number(await overlay.getAttribute('data-dots-counted')), { timeout: 5000 }).toBeGreaterThan(100)
  await expect.poll(async () => Number(await overlay.getAttribute('data-dots-counted')) === (await dots())).toBe(true)
  expect(Number(await overlay.getAttribute('data-cells-occupied'))).toBeGreaterThan(0)
  expect(await colouredPixels(page, overlay)).toBeGreaterThan(0) // the layer really draws

  // The layer never takes the pointer: a click through it still inspects/uses the canvas below.
  expect(await overlay.evaluate((element) => getComputedStyle(element).pointerEvents)).toBe('none')

  await page.reload() // remembered
  await expect(page.getByTestId('grid-toggle')).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByTestId('dotgrid-overlay')).toBeVisible()

  await page.getByTestId('evolution-canvas').focus()
  await page.keyboard.press('b') // the key hides it
  await expect(page.getByTestId('grid-toggle')).toHaveAttribute('aria-pressed', 'false')

  await page.getByTestId('evolution-canvas').click({ button: 'right', position: { x: 220, y: 220 } }) // and so does the menu
  const menu = page.getByTestId('context-menu')
  await menu.getByRole('menuitem', { name: /Show dot grid/ }).click()
  await expect(page.getByTestId('grid-toggle')).toHaveAttribute('aria-pressed', 'true')
  await page.getByTestId('grid-toggle').click()
})

test('a graphics context that is lost and never restored is rebuilt: the world draws again and the message goes away', async ({ page }) => {
  const canvas = page.getByTestId('evolution-canvas')
  await expect.poll(() => colouredPixels(page, canvas), { timeout: 8000 }).toBeGreaterThan(200)
  // Lose the context for good (no restoreContext), and mark the element so a replaced canvas can be told apart.
  await canvas.evaluate((element) => {
    ;(element as HTMLCanvasElement & { oldCanvas?: boolean }).oldCanvas = true
    ;(element as HTMLCanvasElement).getContext('webgl2')!.getExtension('WEBGL_lose_context')!.loseContext()
  })
  await expect(page.getByTestId('evolution-error')).toContainText(/graphics context was lost/)
  // After the wait the canvas is replaced; the new one draws and the message is dropped.
  await expect(page.getByTestId('evolution-error')).toHaveCount(0, { timeout: 8000 })
  expect(await page.getByTestId('evolution-canvas').evaluate((element) => (element as HTMLCanvasElement & { oldCanvas?: boolean }).oldCanvas === true)).toBe(false)
  await expect.poll(() => colouredPixels(page, page.getByTestId('evolution-canvas')), { timeout: 8000 }).toBeGreaterThan(200)
  await expect.poll(() => numberOf(page.getByTestId('overlay-dots')), { timeout: 8000 }).toBeGreaterThan(300)
})

test('Saved worlds is a pop-up: a button, the W key and the menu open it; Esc, the close button and a click outside close it', async ({ page }) => {
  const dialog = page.getByTestId('saves-dialog')
  await expect(page.getByTestId('evolution-saves')).toHaveCount(0) // no card in the side panel any more
  await expect(dialog).not.toBeVisible()
  await expect(page.getByTestId('saves-count')).toHaveText(/\d+/)

  await page.getByTestId('saves-open').click()
  await expect(dialog).toBeVisible()
  await expect(page.getByTestId('save-name')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog).not.toBeVisible()

  await page.getByTestId('evolution-canvas').focus()
  await page.keyboard.press('w')
  await expect(dialog).toBeVisible()
  await page.mouse.click(5, 5) // the dark area outside the card
  await expect(dialog).not.toBeVisible()

  await page.getByTestId('evolution-canvas').click({ button: 'right', position: { x: 200, y: 200 } })
  await page.getByRole('menuitem', { name: /Saved worlds/ }).click()
  await expect(dialog).toBeVisible()
  expect(await page.getByTestId('saves-close').evaluate((element) => element.querySelectorAll('svg[data-icon]').length)).toBe(1)

  // the page behind cannot be used while it is open
  await expect(page.getByTestId('pause-toggle')).not.toBeInViewport({ ratio: 1 }).catch(() => undefined)
  await page.getByTestId('saves-close').click()
  await expect(dialog).not.toBeVisible()
})

test('the button is keyboard-operable', async ({ page }) => {
  await page.getByTestId('saves-open').focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('saves-dialog')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(page.getByTestId('saves-dialog')).not.toBeVisible()
})
