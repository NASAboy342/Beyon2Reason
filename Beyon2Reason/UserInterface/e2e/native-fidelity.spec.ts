import { expect, test } from '@playwright/test'

/**
 * Runs in WebKit (the macOS desktop window is a WKWebView; Windows uses WebView2/Chromium).
 * Native <select>s (the Design page's dot type, the Creature tool's list) are styled `appearance-none` with an own chevron; the geometry check is in the Design test below.
 */
test('smoke in WebKit: no horizontal overflow', async ({ page }) => {
  await page.goto('/')
  await expect(page.getByTestId('app-shell')).toBeVisible()
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)
  expect(overflow).toBeLessThanOrEqual(0)
})

test('Design page in WebKit: no horizontal overflow, and a dot type bar drops onto a place (pointer events)', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.goto('/#/design')
  await expect(page.getByTestId('design-header')).toBeVisible({ timeout: 15_000 })
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0)

  const bar = (await page.getByTestId('palette-mouth').boundingBox())!
  await page.mouse.move(bar.x + bar.width / 2, bar.y + bar.height / 2)
  await page.mouse.down()
  const slot = (await page.getByTestId('slot-0-0').boundingBox())!
  await page.mouse.move(slot.x + slot.width / 2, slot.y + slot.height / 2, { steps: 12 })
  await page.mouse.up()
  await expect(page.getByTestId('body-canvas')).toHaveAttribute('data-dot-count', '2')

  // the native select keeps its icon clear of the text (appearance-none + own chevron)
  await page.getByTestId('dot-1').click()
  const select = page.getByTestId('inspector-type')
  expect(await select.evaluate((element) => getComputedStyle(element).paddingLeft)).toBe('32px')
  expect(await select.evaluate((element) => getComputedStyle(element).appearance)).toBe('none')
})
