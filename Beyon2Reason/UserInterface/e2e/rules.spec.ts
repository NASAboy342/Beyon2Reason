import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/** The World rules page against the REAL backend. The rules are shared live state: every test puts them back. */
test.use({ viewport: { width: 1440, height: 900 } })

interface Rule { key: string; value: number; shippedValue: number; isChanged: boolean }
const rulesOf = async (request: APIRequestContext) => (await (await request.get('/api/evo/rules')).json()) as { rules: Rule[]; hasOverrides: boolean; presets: { id: string; values: Record<string, number> }[] }
const valueOf = async (request: APIRequestContext, key: string) => (await rulesOf(request)).rules.find((rule) => rule.key === key)!.value

async function openRules(page: Page) {
  await page.goto('/#/rules')
  await expect(page.getByTestId('rules-view')).toBeVisible()
  await expect(page.getByTestId('rule-photonEnergy')).toBeVisible({ timeout: 10_000 })
}

test.afterEach(async ({ request }) => {
  await request.post('/api/evo/rules/reset')
})

test.beforeEach(async ({ request }) => {
  await request.post('/api/evo/rules/reset')
})

test('every editable rule has a row in its group, with a slider, a number and a reset button', async ({ page, request }) => {
  await openRules(page)
  const { rules } = await rulesOf(request)
  expect(rules.length).toBe(18)
  for (const rule of rules) {
    const row = page.getByTestId(`rule-${rule.key}`)
    await expect(row).toBeVisible()
    await expect(row.getByTestId(`rule-${rule.key}-slider`)).toBeVisible()
    await expect(row.getByTestId(`rule-${rule.key}-input`)).toHaveValue(String(rule.value))
    await expect(row.getByTestId(`rule-${rule.key}-reset`)).toBeDisabled() // nothing changed yet
  }
  for (const group of ['light', 'life', 'hunting', 'movement']) await expect(page.getByTestId(`rules-group-${group}`)).toBeVisible()
  await expect(page.getByTestId('rules-status')).toContainText('remembered')
  await expect(page.getByTestId('rules-reset-all')).toBeDisabled()
})

test('typing a number applies it to the world, marks the row changed, and a reload keeps it', async ({ page, request }) => {
  await openRules(page)
  const input = page.getByTestId('rule-photonEnergy-input')
  await input.fill('0.5')
  await input.press('Tab')
  await expect(page.getByTestId('rules-status')).toHaveAttribute('data-status', 'saved', { timeout: 8000 })
  expect(await valueOf(request, 'photonEnergy')).toBe(0.5)
  await expect(page.getByTestId('rule-photonEnergy')).toHaveAttribute('data-changed', 'true')
  await expect(page.getByTestId('rule-photonEnergy-changed')).toBeVisible()
  await expect(page.getByTestId('rules-reset-all')).toBeEnabled()

  await page.reload()
  await expect(page.getByTestId('rule-photonEnergy-input')).toHaveValue('0.5')
  await expect(page.getByTestId('rule-photonEnergy')).toHaveAttribute('data-changed', 'true')
})

test('the slider changes the world after a moment, a value outside the range is brought inside, and a whole-number rule stays whole', async ({ page, request }) => {
  await openRules(page)
  await page.getByTestId('rule-maximumSpeed-slider').fill('100')
  await expect.poll(() => valueOf(request, 'maximumSpeed'), { timeout: 8000 }).toBe(100)

  await page.getByTestId('rule-mouthBiteDamage-input').fill('50')
  await page.getByTestId('rule-mouthBiteDamage-input').press('Tab')
  await expect.poll(() => valueOf(request, 'mouthBiteDamage'), { timeout: 8000 }).toBe(3) // the range's maximum

  await page.getByTestId('rule-maximumOrganismCount-input').fill('333')
  await page.getByTestId('rule-maximumOrganismCount-input').press('Tab')
  await expect.poll(() => valueOf(request, 'maximumOrganismCount'), { timeout: 8000 }).toBe(350) // on the step of 50
})

test('the per-rule reset and the right-click menu bring a rule back to its shipped value', async ({ page, request }) => {
  await openRules(page)
  const row = page.getByTestId('rule-airDragPerSecond')
  await row.getByTestId('rule-airDragPerSecond-input').fill('3')
  await row.getByTestId('rule-airDragPerSecond-input').press('Tab')
  await expect.poll(() => valueOf(request, 'airDragPerSecond'), { timeout: 8000 }).toBe(3)

  await row.getByTestId('rule-airDragPerSecond-reset').click()
  await expect.poll(async () => Math.abs((await valueOf(request, 'airDragPerSecond')) - 1.6) < 0.0001, { timeout: 8000 }).toBe(true)
  await expect(row).toHaveAttribute('data-changed', 'false')

  await row.getByTestId('rule-airDragPerSecond-input').fill('4')
  await row.getByTestId('rule-airDragPerSecond-input').press('Tab')
  await expect.poll(() => valueOf(request, 'airDragPerSecond'), { timeout: 8000 }).toBe(4)
  await row.click({ button: 'right' })
  const item = page.getByRole('menuitem', { name: /Reset “Drag” to 1.6/ })
  expect(await item.locator('svg[data-icon]').count()).toBe(1)
  await item.click()
  await expect.poll(async () => Math.abs((await valueOf(request, 'airDragPerSecond')) - 1.6) < 0.0001, { timeout: 8000 }).toBe(true)
})

test('a preset changes the rules it names, and the page shows them as changed', async ({ page, request }) => {
  await openRules(page)
  const preset = (await rulesOf(request)).presets.find((candidate) => candidate.id === 'harsh-desert')!
  await page.getByTestId('preset-harsh-desert').click()
  await expect(page.getByTestId('rules-status')).toHaveAttribute('data-status', 'saved', { timeout: 8000 })
  const after = await rulesOf(request)
  for (const [key, value] of Object.entries(preset.values)) expect(after.rules.find((rule) => rule.key === key)!.value).toBeCloseTo(value, 5)
  expect(after.rules.filter((rule) => rule.isChanged).length).toBe(Object.keys(preset.values).length)
  await expect(page.locator('[data-testid^="rule-"][data-changed="true"]')).toHaveCount(Object.keys(preset.values).length)

  // a second preset replaces the first (a preset is a whole set), it does not pile up
  await page.getByTestId('preset-slow-motion-life').click()
  await expect.poll(async () => (await rulesOf(request)).rules.find((rule) => rule.key === 'photonsPerSourcePerSecond')!.isChanged, { timeout: 8000 }).toBe(false)
  expect((await rulesOf(request)).rules.find((rule) => rule.key === 'maximumSpeed')!.value).toBeLessThan(60)
})

test('Reset all asks twice, then puts everything back and forgets the changes', async ({ page, request }) => {
  await openRules(page)
  await page.getByTestId('preset-lush-garden').click()
  await expect(page.getByTestId('rules-reset-all')).toBeEnabled({ timeout: 8000 })
  await page.getByTestId('rules-reset-all').click()
  await expect(page.getByTestId('rules-reset-all')).toContainText('Sure')
  expect((await rulesOf(request)).hasOverrides).toBe(true) // the first press did nothing yet
  await page.getByTestId('rules-reset-all').click()
  await expect.poll(async () => (await rulesOf(request)).hasOverrides, { timeout: 8000 }).toBe(false)
  await expect(page.locator('[data-testid^="rule-"][data-changed="true"]')).toHaveCount(0)

  // the menu of the page only asks; the button then confirms
  await page.getByTestId('preset-lush-garden').click()
  await expect(page.getByTestId('rules-reset-all')).toBeEnabled({ timeout: 8000 })
  await page.getByTestId('rules-view').click({ button: 'right', position: { x: 2, y: 2 } })
  await page.getByRole('menuitem', { name: /Reset every rule/ }).click()
  await expect(page.getByTestId('rules-reset-all')).toContainText('Sure')
})

test('a refusal from the backend is shown and the value goes back to what the world has', async ({ page, request }) => {
  await openRules(page)
  await page.route('**/api/evo/rules', (route) => (route.request().method() === 'PUT' ? route.fulfill({ status: 400, contentType: 'application/json', body: JSON.stringify({ error: 'Time to starve: the value must be between 5 and 200.' }) }) : route.continue()))
  const input = page.getByTestId('rule-starvationSecondsBeforeDeath-input')
  await input.fill('150')
  await input.press('Tab')
  await expect(page.getByTestId('rules-status')).toHaveAttribute('data-status', 'error', { timeout: 8000 })
  await expect(page.getByTestId('rules-status')).toContainText('must be between 5 and 200')
  await expect(input).toHaveValue('40') // back to what the world has
  expect(await valueOf(request, 'starvationSecondsBeforeDeath')).toBe(40)
})

test('the rules really reach the running world: much less light means far fewer photons', async ({ page, request }) => {
  await request.put('/api/evo/rules', { data: { values: { photonsPerSourcePerSecond: 10 } } })
  await page.goto('/#/')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  if ((await page.getByTestId('evolution-status').getAttribute('data-status')) === 'paused') await page.getByTestId('pause-toggle').click()
  await page.getByTestId('reset').click()
  await page.waitForTimeout(4500)
  const dim = Number(((await page.getByTestId('overlay-photons').textContent()) ?? '').replace(/[^\d]/g, ''))

  await request.post('/api/evo/rules/reset')
  await page.getByTestId('reset').click()
  await page.waitForTimeout(4500)
  const bright = Number(((await page.getByTestId('overlay-photons').textContent()) ?? '').replace(/[^\d]/g, ''))
  expect(bright).toBeGreaterThan(dim * 2)
})

test('the sidebar item, icons and focus: every control of the page is reachable and has an icon', async ({ page }) => {
  await page.goto('/#/')
  await page.getByTestId('nav-rules').click()
  await expect(page.getByTestId('rules-view')).toBeVisible()
  await expect(page.getByTestId('rule-photonEnergy')).toBeVisible({ timeout: 10_000 })
  const problems = await page.getByTestId('rules-view').evaluate((view) => {
    const bad: string[] = []
    for (const element of Array.from(view.querySelectorAll<HTMLElement>('button, input'))) {
      const label = element.getAttribute('data-testid') ?? element.tagName
      if (element.tabIndex < 0) bad.push(`${label}: not focusable`)
      if (element.tagName === 'BUTTON' && !element.querySelector('svg[data-icon]')) bad.push(`${label}: no icon`)
    }
    return bad
  })
  expect(problems).toEqual([])
  await page.getByTestId('preset-lush-garden').focus()
  await page.keyboard.press('Enter') // Enter on a focused button applies it
  await expect(page.getByTestId('rules-status')).toHaveAttribute('data-status', 'saved', { timeout: 8000 })
})
