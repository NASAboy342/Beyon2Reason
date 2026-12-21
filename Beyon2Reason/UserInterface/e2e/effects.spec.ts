import { expect, test, type Page } from '@playwright/test'
import { numberOf } from './helpers'

/**
 * The visual effects against the REAL app: the Effects switch, hover card, minimap, follow, toasts, particles and the brush.
 * What is drawn in WebGL cannot be read from the DOM, so these check the DOM around it and the readouts the canvas publishes
 * (data-effects, data-particles, data-center, data-follow).
 */
test.use({ viewport: { width: 1440, height: 900 } })

const canvas = (page: Page) => page.getByTestId('evolution-canvas')

async function openEvolution(page: Page) {
  await page.goto('/#/')
  await page.evaluate(() => {
    localStorage.removeItem('beyon2reason-effects')
    localStorage.removeItem('beyon2reason-show-minimap')
  })
  await page.reload()
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  if ((await page.getByTestId('evolution-status').getAttribute('data-status')) === 'paused') await page.getByTestId('pause-toggle').click()
  await page.getByTestId('speed-1').click()
  await page.getByTestId('reset').click()
  await expect(page.getByTestId('stat-organisms')).toContainText(/\d/, { timeout: 8000 })
}

test.beforeEach(async ({ page }) => {
  await openEvolution(page)
})

test('the Effects button cycles Full, Off, Low and is remembered; Q does the same', async ({ page }) => {
  const button = page.getByTestId('effects-toggle')
  await expect(canvas(page)).toHaveAttribute('data-effects', 'full')
  await button.click()
  await expect(canvas(page)).toHaveAttribute('data-effects', 'off')
  await expect(button).toContainText('off')
  await button.click()
  await expect(canvas(page)).toHaveAttribute('data-effects', 'low')
  await page.reload()
  await expect(canvas(page)).toHaveAttribute('data-effects', 'low')
  await canvas(page).focus()
  await page.keyboard.press('q')
  await expect(canvas(page)).toHaveAttribute('data-effects', 'full')
  await button.focus()
  await page.keyboard.press('Enter')
  await expect(canvas(page)).toHaveAttribute('data-effects', 'off')
})

test('a disaster bursts into particles on Full and into nothing on Off', async ({ page }) => {
  await page.getByTestId('tool-smite').click()
  await canvas(page).click({ position: { x: 300, y: 300 } })
  await expect.poll(async () => Number(await canvas(page).getAttribute('data-particles')), { timeout: 3000 }).toBeGreaterThan(20)
  await page.getByTestId('effects-toggle').click() // Off
  await expect.poll(async () => Number(await canvas(page).getAttribute('data-particles')), { timeout: 3000 }).toBe(0)
  await canvas(page).click({ position: { x: 320, y: 320 } })
  await page.waitForTimeout(500)
  expect(Number(await canvas(page).getAttribute('data-particles'))).toBe(0)
  await expect(page.getByTestId('world-toasts')).toHaveCount(0) // no messages when the effects are off
})

test('hovering an organism shows what it is made of, and leaving hides the card', async ({ page }) => {
  await page.getByTestId('pause-toggle').click()
  await page.getByTestId('tool-grazer').click()
  await canvas(page).click({ position: { x: 400, y: 380 } })
  await page.getByTestId('tool-select').click()
  await page.getByTestId('pause-toggle').click()
  await page.waitForTimeout(500)
  await page.mouse.move(0, 0)
  const box = (await canvas(page).boundingBox())!
  await expect(page.getByTestId('hover-card')).toHaveCount(0)
  await expect
    .poll(
      async () => {
        for (let offset = -6; offset <= 6; offset += 3) await page.mouse.move(box.x + 400 + offset, box.y + 380 + offset)
        return page.getByTestId('hover-card').count()
      },
      { timeout: 8000 },
    )
    .toBe(1)
  await expect(page.getByTestId('hover-card')).toContainText('Organism #')
  expect(await numberOf(page.getByTestId('hover-dots'))).toBeGreaterThan(2)
  await page.mouse.move(box.x + 5, box.y + box.height - 5)
  await expect(page.getByTestId('hover-card')).toHaveCount(0)
})

test('the minimap moves the camera: press, drag, and Enter centres the world; it can be hidden and stays hidden', async ({ page }) => {
  const map = page.getByTestId('minimap-canvas')
  await expect(map).toBeVisible()
  await canvas(page).hover()
  for (let step = 0; step < 4; step++) {
    await page.mouse.wheel(0, -300)
    await page.waitForTimeout(40)
  }
  await page.waitForTimeout(500)
  const centre = async () => (await canvas(page).getAttribute('data-center'))!.split(',').map(Number) as [number, number]
  const mapBox = (await map.boundingBox())!
  await page.mouse.click(mapBox.x + 10, mapBox.y + 10) // top-left of the map
  await expect.poll(async () => (await centre())[0], { timeout: 5000 }).toBeLessThan(150)
  expect((await centre())[1]).toBeLessThan(150)
  await page.mouse.click(mapBox.x + mapBox.width - 10, mapBox.y + mapBox.height - 10)
  await expect.poll(async () => (await centre())[0], { timeout: 5000 }).toBeGreaterThan(750)

  await map.focus()
  await page.keyboard.press('Enter')
  await expect.poll(async () => Math.abs((await centre())[0] - 450), { timeout: 5000 }).toBeLessThan(20)

  await page.getByTestId('minimap-toggle').click()
  await expect(page.getByTestId('minimap')).toHaveCount(0)
  await page.reload()
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await expect(page.getByTestId('minimap')).toHaveCount(0)
  await canvas(page).focus()
  await page.keyboard.press('m')
  await expect(page.getByTestId('minimap')).toBeVisible()
})

test('follow needs an inspected organism, then keeps the camera on it', async ({ page }) => {
  const follow = page.getByTestId('follow-toggle')
  await follow.click()
  await expect(page.getByTestId('evolution-error')).toContainText('Inspect an organism first')
  await page.getByTestId('evolution-error-dismiss').click()
  await expect(follow).toHaveAttribute('aria-pressed', 'false')

  await page.getByTestId('pause-toggle').click()
  await page.getByTestId('tool-grazer').click()
  await canvas(page).click({ position: { x: 250, y: 250 } })
  await page.getByTestId('tool-select').click()
  await page.getByTestId('pause-toggle').click()
  await page.waitForTimeout(500)
  await page.getByTestId('pause-toggle').click()
  await canvas(page).click({ position: { x: 250, y: 250 } })
  await expect(page.getByTestId('organism-inspector')).toBeVisible({ timeout: 5000 })

  const before = (await canvas(page).getAttribute('data-center'))!.split(',').map(Number)
  await follow.click()
  await expect(follow).toHaveAttribute('aria-pressed', 'true')
  await expect(canvas(page)).toHaveAttribute('data-follow', 'true')
  await expect.poll(async () => (await canvas(page).getAttribute('data-center')) !== before.join(','), { timeout: 5000 }).toBe(true)

  await canvas(page).focus()
  await page.keyboard.press('t') // the key switches it off again
  await expect(follow).toHaveAttribute('aria-pressed', 'false')
  await page.keyboard.press('t')
  await expect(follow).toHaveAttribute('aria-pressed', 'true')
  await page.getByTestId('inspector-close').click() // nothing left to follow
  await expect(follow).toHaveAttribute('aria-pressed', 'false')
})

test('Shift and drag paints food along the way', async ({ page }) => {
  await page.getByTestId('tool-food').click()
  const box = (await canvas(page).boundingBox())!
  const before = await numberOf(page.getByTestId('overlay-dots'))
  await page.keyboard.down('Shift')
  await page.mouse.move(box.x + 120, box.y + 200)
  await page.mouse.down()
  await page.mouse.move(box.x + 420, box.y + 260, { steps: 24 })
  await page.mouse.up()
  await page.keyboard.up('Shift')
  await expect.poll(() => numberOf(page.getByTestId('overlay-dots')), { timeout: 6000 }).toBeGreaterThan(before + 40)
  // and a plain drag still pans, it does not paint
  const centre = await canvas(page).getAttribute('data-center')
  await page.mouse.move(box.x + 300, box.y + 300)
  await page.mouse.down()
  await page.mouse.move(box.x + 360, box.y + 340, { steps: 8 })
  await page.mouse.up()
  await page.waitForTimeout(500)
  expect(await canvas(page).getAttribute('data-center')).not.toBe(centre)
})

test('the right-click menu has follow, effects and map, and they work', async ({ page }) => {
  await canvas(page).click({ button: 'right', position: { x: 200, y: 200 } })
  await expect(page.getByRole('menuitem', { name: /Follow the inspected organism/ })).toBeVisible()
  await expect(page.getByRole('menuitem', { name: /Hide the map/ })).toBeVisible()
  await page.getByRole('menuitem', { name: /Effects full/ }).click()
  await expect(canvas(page)).toHaveAttribute('data-effects', 'off')
  await canvas(page).click({ button: 'right', position: { x: 200, y: 200 } })
  await page.getByRole('menuitem', { name: /Hide the map/ }).click()
  await expect(page.getByTestId('minimap')).toHaveCount(0)
})

test('the new controls have icons, are focusable and the map is operable from the keyboard', async ({ page }) => {
  for (const id of ['effects-toggle', 'follow-toggle', 'minimap-toggle']) {
    const control = page.getByTestId(id)
    await expect(control.locator('svg[data-icon]')).toHaveCount(1)
    expect(await control.evaluate((element) => (element as HTMLElement).tabIndex)).toBeGreaterThanOrEqual(0)
  }
  const map = page.getByTestId('minimap-canvas')
  expect(await map.evaluate((element) => (element as HTMLElement).tabIndex)).toBe(0)
  expect(await map.getAttribute('role')).toBe('button')
  expect(await map.getAttribute('aria-label')).toBeTruthy()
})

test('the world keeps drawing on every level (the canvas draws dots)', async ({ page }) => {
  for (let level = 0; level < 3; level++) {
    await expect.poll(async () => Number(await canvas(page).getAttribute('data-drawn-dots')), { timeout: 8000 }).toBeGreaterThan(200)
    await page.getByTestId('effects-toggle').click()
  }
})
