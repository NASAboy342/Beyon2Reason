import { expect, test, type Page } from '@playwright/test'

/** The inspector: keeping an organism as a design, and its live brain. Real backend on a disposable data folder. */
test.use({ viewport: { width: 1440, height: 900 } })

const canvas = (page: Page) => page.getByTestId('evolution-canvas')

async function openWorld(page: Page) {
  await page.goto('/#/')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  if ((await page.getByTestId('evolution-status').getAttribute('data-status')) === 'paused') await page.getByTestId('pause-toggle').click()
  await page.getByTestId('speed-1').click()
  await page.getByTestId('reset').click()
  await expect(page.getByTestId('stat-organisms')).toContainText(/\d/, { timeout: 8000 })
}

/** Drops one organism of a tool in the middle of the view and inspects it (Enter picks the one nearest the middle). */
async function dropAndInspect(page: Page, tool: 'tool-grazer' | 'tool-plant') {
  const box = (await canvas(page).boundingBox())!
  await page.getByTestId(tool).click()
  await canvas(page).click({ position: { x: box.width / 2, y: box.height / 2 } })
  await page.getByTestId('tool-select').click()
  await page.waitForTimeout(500)
  await canvas(page).focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('organism-inspector')).toBeVisible({ timeout: 5000 })
  return Number(/#(\d+)/.exec((await page.getByTestId('organism-inspector').locator('h2').first().textContent()) ?? '')![1])
}

const idOf = (name: string) => name.toLowerCase().replace(/[^a-z0-9_]+/g, '-').replace(/^-+|-+$/g, '')

test.beforeEach(async ({ page }) => {
  await openWorld(page)
})

test('Save as design keeps the organism: the Creature tool, the designer and the API all have it', async ({ page, request }) => {
  const organismId = await dropAndInspect(page, 'tool-grazer')
  await page.getByTestId('save-design-open').click()
  await expect(page.getByTestId('save-design-name')).toHaveValue(`Evolved #${organismId}`)
  await page.getByTestId('save-design-name').fill(`Kept grazer ${organismId}`)
  await page.getByTestId('save-design-submit').click()
  await expect(page.getByTestId('save-design-result')).toContainText('Saved “Kept grazer', { timeout: 8000 })
  expect(await page.getByTestId('save-design-result').getAttribute('role')).toBe('status')

  const id = idOf(`Kept grazer ${organismId}`)
  const design = await (await request.get(`/api/evo/creatures/${id}`)).json()
  expect(design.genome.body.length).toBeGreaterThan(3)
  expect(design.description).toContain('living organism')

  // the Creature tool lists it
  await page.getByTestId('tool-creature').click()
  await expect(page.getByTestId('creature-select').locator('option', { hasText: `Kept grazer ${organismId}` })).toHaveCount(1)

  // and the link leads to the designer, where it is in the library
  await page.getByTestId('open-in-designer').click()
  await expect(page.getByTestId('design-view')).toBeVisible()
  await expect(page.getByTestId(`creature-${id}`)).toBeVisible({ timeout: 8000 })
  await request.delete(`/api/evo/creatures/${id}`)
})

test('a refused save shows the backend message and keeps the form', async ({ page }) => {
  await dropAndInspect(page, 'tool-grazer')
  await page.getByTestId('save-design-open').click()
  await page.getByTestId('save-design-name').fill('')
  await page.getByTestId('save-design-submit').click()
  await expect(page.getByTestId('save-design-result')).toContainText('name', { timeout: 8000 })
  expect(await page.getByTestId('save-design-result').getAttribute('role')).toBe('alert')
  await expect(page.getByTestId('save-design-name')).toBeVisible()
  await page.getByTestId('save-design-cancel').click()
  await expect(page.getByTestId('save-design-open')).toBeVisible()
})

test('the right-click menu on an organism saves it with the default name', async ({ page, request }) => {
  const box = (await canvas(page).boundingBox())!
  await page.getByTestId('tool-grazer').click()
  await canvas(page).click({ position: { x: box.width / 2, y: box.height / 2 } })
  await page.getByTestId('tool-select').click()
  await page.waitForTimeout(500)
  await page.getByTestId('pause-toggle').click() // still, so the organism is where the pointer goes
  await canvas(page).click({ button: 'right', position: { x: box.width / 2, y: box.height / 2 } })
  const item = page.getByRole('menuitem', { name: /Save organism #\d+ as a design/ })
  await expect(item).toBeVisible()
  expect(await item.locator('svg[data-icon]').count()).toBe(1)
  const organismId = /#(\d+)/.exec((await item.textContent()) ?? '')![1]
  await item.click()
  await expect(page.getByTestId('evolution-notice')).toContainText(`Saved “Evolved #${organismId}”`, { timeout: 8000 })
  expect((await request.get(`/api/evo/creatures/evolved-${organismId}`)).ok()).toBe(true)
  await request.delete(`/api/evo/creatures/evolved-${organismId}`)
})

test('the brain of a grazer lights up, and lights up more when food is near', async ({ page }) => {
  await dropAndInspect(page, 'tool-grazer')
  const brain = page.getByTestId('brain-activity')
  await expect(brain).toHaveAttribute('data-ready', 'true', { timeout: 10_000 })
  const quiet = Number(await brain.getAttribute('data-active-count'))
  expect(quiet).toBeGreaterThan(0) // the core's bias is always on
  expect(await brain.locator('svg circle').count()).toBeGreaterThan(20)
  expect(await brain.locator('svg circle title').first().textContent()).toMatch(/core|radar|hidden|motion/)

  // food next to the organism: the radar sees it
  const box = (await canvas(page).boundingBox())!
  await page.getByTestId('tool-food').click()
  await canvas(page).click({ position: { x: box.width / 2 + 6, y: box.height / 2 } })
  await expect.poll(async () => Number(await brain.getAttribute('data-active-count')), { timeout: 8000 }).toBeGreaterThan(quiet)
})

test('a plant has no brain to show', async ({ page }) => {
  await dropAndInspect(page, 'tool-plant')
  await expect(page.getByTestId('brain-activity')).toHaveCount(0)
})

test('the new inspector controls have icons and are focusable', async ({ page }) => {
  await dropAndInspect(page, 'tool-grazer')
  await page.getByTestId('save-design-open').click()
  const problems = await page.getByTestId('organism-inspector').evaluate((inspector) => {
    const bad: string[] = []
    for (const element of Array.from(inspector.querySelectorAll<HTMLElement>('button, a[href]'))) {
      const label = element.getAttribute('data-testid') ?? element.tagName
      if (!element.querySelector('svg[data-icon]')) bad.push(`${label}: no icon`)
      if (element.tabIndex < 0) bad.push(`${label}: not focusable`)
    }
    return bad
  })
  expect(problems).toEqual([])
  await page.getByTestId('save-design-name').focus()
  await page.keyboard.press('Enter') // Enter in the field saves
  await expect(page.getByTestId('save-design-result')).toBeVisible({ timeout: 8000 })
})
