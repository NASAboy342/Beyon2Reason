import { expect, test, type Page } from '@playwright/test'
import { colouredPixels, numberOf } from './helpers'

/** Runs against the REAL app: Vite on 5173 and the C# backend. The evolution world is shared, so each test starts a new world. */

async function openEvolution(page: Page) {
  await page.goto('/#/evolution')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  if ((await page.getByTestId('evolution-status').getAttribute('data-status')) === 'paused') await page.getByTestId('pause-toggle').click()
  await page.getByTestId('reset').click()
  await expect(page.getByTestId('stat-organisms')).toContainText(/\d/, { timeout: 8000 })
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
  await page.getByTestId('pause-toggle').click() // a still world: the count only changes by our click
  const before = await numberOf(page.getByTestId('stat-organisms').locator('dd'))
  await page.getByTestId('tool-plant').click()
  await expect(page.getByTestId('evolution-canvas')).toHaveAttribute('data-tool', 'plant')
  await page.getByTestId('evolution-canvas').click({ position: { x: 150, y: 150 } })
  await page.getByTestId('pause-toggle').click()
  await expect.poll(() => numberOf(page.getByTestId('stat-organisms').locator('dd')), { timeout: 8000 }).toBeGreaterThan(before)
})

test('clicking an organism inspects it and the inspector can be closed', async ({ page }) => {
  await page.getByTestId('pause-toggle').click()
  await page.getByTestId('tool-grazer').click()
  const canvas = page.getByTestId('evolution-canvas')
  await canvas.click({ position: { x: 200, y: 200 } })
  await page.getByTestId('tool-select').click()
  await page.getByTestId('pause-toggle').click()
  await page.getByTestId('pause-toggle').click()
  await page.waitForTimeout(400)
  await page.getByTestId('pause-toggle').click()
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

test('the overlay is decorative and the other views still work', async ({ page }) => {
  expect(await page.getByTestId('evolution-overlay').evaluate((el) => getComputedStyle(el).pointerEvents)).toBe('none')
  await page.getByTestId('nav-simulation').click()
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await page.getByTestId('nav-evolution').click()
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
})
