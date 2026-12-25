import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/** The "My creatures" pop-up of the simulation: load a saved creature for the Creature tool. Real backend, disposable data folder. */
test.use({ viewport: { width: 1440, height: 900 } })

const unique = Date.now().toString(36)
const names = [`Loadable A ${unique}`, `Loadable B ${unique}`]
const ids = names.map((name) => name.toLowerCase().replace(/[^a-z0-9_]+/g, '-').replace(/^-+|-+$/g, ''))

async function seed(request: APIRequestContext) {
  const templates = (await (await request.get('/api/evo/design/templates')).json()) as { name: string; genome: unknown }[]
  for (const name of names) {
    const response = await request.put('/api/evo/creatures', { data: { name, description: 'seeded by a test', genome: templates[1]!.genome } })
    expect(response.ok()).toBe(true)
  }
}

async function openWorld(page: Page) {
  await page.goto('/#/')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
}

test.beforeEach(async ({ page, request }) => {
  await seed(request)
  await openWorld(page)
})

test.afterAll(async ({ request }) => {
  for (const id of ids) await request.delete(`/api/evo/creatures/${id}`)
})

test('the button, the L key and the menu open the pop-up with every saved creature; Esc closes it', async ({ page }) => {
  await page.getByTestId('creatures-open').click()
  await expect(page.getByTestId('creatures-dialog')).toBeVisible()
  for (const id of ids) await expect(page.getByTestId(`creature-${id}`)).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(page.getByTestId('creatures-dialog')).toBeHidden()

  await page.getByTestId('evolution-canvas').focus()
  await page.keyboard.press('l')
  await expect(page.getByTestId('creatures-dialog')).toBeVisible()
  await page.getByTestId('creatures-close').click()
  await expect(page.getByTestId('creatures-dialog')).toBeHidden()

  await page.getByTestId('evolution-canvas').click({ button: 'right', position: { x: 200, y: 200 } })
  await page.getByRole('menuitem', { name: /My creatures/ }).click()
  await expect(page.getByTestId('creatures-dialog')).toBeVisible()
})

test('Use picks the creature in the Creature tool and switches to it; it can then be dropped', async ({ page, request }) => {
  await page.getByTestId('creatures-open').click()
  await page.getByTestId(`use-creature-${ids[1]}`).click()
  await expect(page.getByTestId('creatures-dialog')).toBeHidden()
  await expect(page.getByTestId('creature-select')).toHaveValue(ids[1]!)
  await expect(page.getByTestId('tool-creature')).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByTestId('evolution-notice')).toContainText(names[1]!)

  const box = (await page.getByTestId('evolution-canvas').boundingBox())!
  await page.getByTestId('evolution-canvas').click({ position: { x: box.width / 2, y: box.height / 2 } })
  await expect(page.getByTestId('evolution-error')).toHaveCount(0)

  // the choice is marked in the list the next time
  await page.getByTestId('creatures-open').click()
  await expect(page.getByTestId(`creature-${ids[1]}`)).toHaveAttribute('data-selected', 'true')
  expect((await request.get('/api/evo/creatures')).ok()).toBe(true)
})

test('Open in the designer goes to the Design page with that creature loaded', async ({ page }) => {
  await page.getByTestId('creatures-open').click()
  await page.getByTestId(`edit-creature-${ids[0]}`).click()
  await expect(page).toHaveURL(/#\/design/)
  await expect(page.getByTestId('design-name')).toHaveValue(names[0]!, { timeout: 8000 })
})

test('Delete asks twice; the right-click menu of a row has Use, Open and Delete', async ({ page, request }) => {
  await page.getByTestId('creatures-open').click()
  await page.getByTestId(`creature-${ids[0]}`).click({ button: 'right' })
  await expect(page.getByRole('menuitem', { name: /Use “/ })).toBeVisible()
  await expect(page.getByRole('menuitem', { name: /Open in the designer/ })).toBeVisible()
  await page.getByRole('menuitem', { name: 'Delete' }).click()
  await expect(page.getByTestId(`delete-creature-${ids[0]}`)).toContainText('Sure')
  expect((await request.get(`/api/evo/creatures/${ids[0]}`)).ok()).toBe(true) // not yet
  await page.getByTestId(`delete-creature-${ids[0]}`).click()
  await expect(page.getByTestId(`creature-${ids[0]}`)).toHaveCount(0)
  await expect.poll(async () => (await request.get(`/api/evo/creatures/${ids[0]}`)).ok()).toBe(false)
})

test('every control of the pop-up is focusable, has an icon, and Enter activates it', async ({ page }) => {
  await page.getByTestId('creatures-open').click()
  const buttons = page.getByTestId('creatures-dialog').locator('button')
  const count = await buttons.count()
  expect(count).toBeGreaterThan(3)
  for (let position = 0; position < count; position++) {
    const button = buttons.nth(position)
    expect(await button.evaluate((element) => element.tabIndex)).toBeGreaterThanOrEqual(0)
    expect(await button.locator('svg').count()).toBeGreaterThan(0)
  }
  await page.getByTestId(`use-creature-${ids[0]}`).focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('creature-select')).toHaveValue(ids[0]!)
})
