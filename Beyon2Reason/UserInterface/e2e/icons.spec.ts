import { expect, test, type Page } from '@playwright/test'

/**
 * Icon audit — house rule: every clickable thing has an icon.
 * Copy to e2e/icons.spec.ts, list your routes, and add a step for every STATE that shows different controls
 * (offline/connected, banners, dialogs, after an action). Fails with the offending controls listed.
 *
 * A control that is genuinely not a labelled button (e.g. a drag grip) opts out with data-icon-exempt="<reason>".
 * Native <select>/<input> are not buttons: give them a leading field icon (checked in the last test).
 */
const CLICKABLE = 'button, a[href], [role="radio"], [role="tab"], [role="menuitem"], [role="slider"], summary'

export async function withoutIcon(page: Page): Promise<string[]> {
  return page.evaluate((selector) => {
    const bad: string[] = []
    for (const el of Array.from(document.querySelectorAll<HTMLElement>(selector))) {
      const r = el.getBoundingClientRect()
      if (r.width === 0 || r.height === 0 || getComputedStyle(el).visibility === 'hidden') continue
      if (el.hasAttribute('data-icon-exempt') || el.querySelector('svg[data-icon]')) continue
      bad.push(`${el.tagName.toLowerCase()}[${el.getAttribute('data-testid') ?? el.textContent?.trim().slice(0, 30)}]`)
    }
    return bad
  }, CLICKABLE)
}

const ROUTES = ['/#/', '/#/simulation', '/#/game?ai=off&fog=off', '/#/evolution']

for (const route of ROUTES) {
  test(`${route}: every clickable has an icon`, async ({ page }) => {
    await page.goto(route)
    await expect(page.getByTestId('app-shell')).toBeVisible()
    if (route.endsWith('simulation')) await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused|offline/, { timeout: 15_000 })
    if (route.includes('evolution')) await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused|offline/, { timeout: 15_000 })
    if (route.includes('/game')) await expect(page.getByTestId('game-status')).toHaveAttribute('data-status', /live|paused|offline/, { timeout: 15_000 })
    if (route.includes('evolution')) {
      await page.getByTestId('save-name').fill('icon audit')
      await page.getByTestId('save-world').click()
      await expect(page.getByTestId('save-icon-audit')).toBeVisible({ timeout: 8000 })
    }
    expect(await withoutIcon(page)).toEqual([])
    if (route.includes('evolution')) {
      await page.getByTestId('delete-icon-audit').click()
      await page.getByTestId('delete-icon-audit').click()
    }
  })
}

test('simulation: the open right-click menu has icons on every item', async ({ page }) => {
  await page.goto('/#/simulation')
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await page.getByTestId('sim-canvas').click({ button: 'right', position: { x: 200, y: 200 } })
  await expect(page.getByTestId('context-menu')).toBeVisible()
  expect(await withoutIcon(page)).toEqual([])
})

test('evolution: every visible clickable is keyboard-focusable (rule 9) and Enter activates a tool button', async ({ page }) => {
  await page.goto('/#/evolution')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  const notFocusable = await page.evaluate(() => {
    const bad: string[] = []
    for (const el of Array.from(document.querySelectorAll<HTMLElement>('button, a[href], [role="menuitem"], [tabindex]'))) {
      const r = el.getBoundingClientRect()
      if (r.width === 0 || r.height === 0 || el.hasAttribute('data-icon-exempt')) continue
      if (el.tabIndex < 0) bad.push(el.getAttribute('data-testid') ?? el.tagName)
    }
    return bad
  })
  expect(notFocusable).toEqual([])
  await page.getByTestId('tool-food').focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('evolution-canvas')).toHaveAttribute('data-tool', 'food')
})

test('simulation: every visible clickable is keyboard-focusable (rule 9)', async ({ page }) => {
  await page.goto('/#/simulation')
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  const notFocusable = await page.evaluate(() => {
    const bad: string[] = []
    for (const el of Array.from(document.querySelectorAll<HTMLElement>('button, a[href], [role="menuitem"], [tabindex]'))) {
      const r = el.getBoundingClientRect()
      if (r.width === 0 || r.height === 0) continue
      if (el.hasAttribute('data-icon-exempt')) continue
      if (el.tabIndex < 0) bad.push(el.getAttribute('data-testid') ?? el.tagName)
    }
    return bad
  })
  expect(notFocusable).toEqual([])
  // the canvas is one of them
  expect(await page.getByTestId('sim-canvas').evaluate((el) => (el as HTMLElement).tabIndex)).toBeGreaterThanOrEqual(0)
})

test('game: with a commander selected every clickable has an icon, and the menu items too', async ({ page }) => {
  await page.goto('/#/game?ai=off&fog=off')
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
  const canvas = page.getByTestId('game-canvas')
  await expect(canvas).not.toHaveAttribute('data-camera-zoom', '1.00000')
  const box = (await canvas.boundingBox())!
  const zoom = Number(await canvas.getAttribute('data-camera-zoom'))
  const cx = Number(await canvas.getAttribute('data-camera-cx'))
  const cy = Number(await canvas.getAttribute('data-camera-cy'))
  await page.mouse.click(box.x + box.width / 2 + (512 - cx) * zoom, box.y + box.height / 2 + (2048 - cy) * zoom)
  await expect(canvas).toHaveAttribute('data-selected-count', '1')
  await expect(page.getByTestId('build-options')).toBeVisible()
  expect(await withoutIcon(page)).toEqual([])

  await canvas.click({ button: 'right', position: { x: 400, y: 150 } })
  await expect(page.getByTestId('context-menu')).toBeVisible()
  expect(await withoutIcon(page)).toEqual([])
})

test('game: every visible clickable is keyboard-focusable and Enter activates a build button', async ({ page }) => {
  await page.goto('/#/game?ai=off&fog=off')
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
  const canvas = page.getByTestId('game-canvas')
  await expect(canvas).not.toHaveAttribute('data-camera-zoom', '1.00000')
  const box = (await canvas.boundingBox())!
  const zoom = Number(await canvas.getAttribute('data-camera-zoom'))
  const cx = Number(await canvas.getAttribute('data-camera-cx'))
  const cy = Number(await canvas.getAttribute('data-camera-cy'))
  await page.mouse.click(box.x + box.width / 2 + (512 - cx) * zoom, box.y + box.height / 2 + (2048 - cy) * zoom)
  await expect(page.getByTestId('build-solarCollector')).toBeVisible()
  const notFocusable = await page.evaluate(() => {
    const bad: string[] = []
    for (const el of Array.from(document.querySelectorAll<HTMLElement>('button, a[href], [role="menuitem"], [tabindex]'))) {
      const r = el.getBoundingClientRect()
      if (r.width === 0 || r.height === 0 || el.hasAttribute('data-icon-exempt')) continue
      if (el.tabIndex < 0) bad.push(el.getAttribute('data-testid') ?? el.tagName)
    }
    return bad
  })
  expect(notFocusable).toEqual([])

  await page.getByTestId('build-solarCollector').focus()
  await page.keyboard.press('Enter')
  await expect(canvas).toHaveAttribute('data-placing', 'solarCollector')
})

test('the audit really looks at the controls (not an empty selection)', async ({ page }) => {
  await page.goto(ROUTES[0])
  const visible = await page.locator(CLICKABLE).evaluateAll((els) => els.filter((e) => e.getBoundingClientRect().width > 0).length)
  expect(visible).toBeGreaterThanOrEqual(3)
})

test('the audit itself catches an icon-less button', async ({ page }) => {
  await page.goto(ROUTES[0])
  await page.evaluate(() => {
    const b = document.createElement('button')
    b.textContent = 'Text only'
    b.dataset.testid = 'rogue'
    document.body.append(b)
  })
  expect(await withoutIcon(page)).toContain('button[rogue]')
})

// The app has no form fields yet. When one is added: expect its wrapper to contain one svg[data-icon] (leading icon).
