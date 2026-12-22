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

const ROUTES = ['/#/']

for (const route of ROUTES) {
  test(`${route}: every clickable has an icon`, async ({ page }) => {
    await page.goto(route)
    await expect(page.getByTestId('app-shell')).toBeVisible()
    await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused|offline/, { timeout: 15_000 })
    {
      await page.getByTestId('saves-open').click()
      await page.getByTestId('save-name').fill('icon audit')
      await page.getByTestId('save-world').click()
      await expect(page.getByTestId('save-icon-audit')).toBeVisible({ timeout: 8000 })
    }
    expect(await withoutIcon(page)).toEqual([])
    {
      await page.getByTestId('delete-icon-audit').click()
      await page.getByTestId('delete-icon-audit').click()
    }
  })
}

test('evolution: every visible clickable is keyboard-focusable (rule 9) and Enter activates a tool button', async ({ page }) => {
  await page.goto('/#/')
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
