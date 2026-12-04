import { expect, test } from '@playwright/test'

/**
 * Runs in WebKit (the macOS desktop window is a WKWebView; Windows uses WebView2/Chromium).
 * The app has no native <select> yet. When one is added, copy the select geometry checks from
 * `UI templates/components/app-icon/native-fidelity.spec.ts` (appearance none, padding clears the icon, same height as inputs).
 */
test('smoke in WebKit: no horizontal overflow', async ({ page }) => {
  await page.goto('/')
  await expect(page.getByTestId('app-shell')).toBeVisible()
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)
  expect(overflow).toBeLessThanOrEqual(0)
})

test('simulation in WebKit: no overflow, and WebGL2 renders the units when WebKit offers it', async ({ page }) => {
  await page.goto('/#/simulation')
  await expect(page.getByTestId('sim-canvas')).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(0)

  const webgl2 = await page.evaluate(() => !!document.createElement('canvas').getContext('webgl2'))
  test.info().annotations.push({ type: 'webgl2', description: webgl2 ? 'available in this WebKit' : 'NOT available in this headless WebKit' })
  if (!webgl2) {
    // The honest fallback: the view must say so instead of showing a blank box.
    await expect(page.getByTestId('sim-error')).toContainText(/WebGL2/)
    return
  }
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await expect(page.getByTestId('sim-canvas')).not.toHaveAttribute('data-drawn-units', '0', { timeout: 8000 })
})

test('game in WebKit: no overflow, and the game runs (selection, build panel) when WebKit offers WebGL2', async ({ page }) => {
  await page.goto('/#/game?ai=off&fog=off')
  await expect(page.getByTestId('game-canvas')).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(0)

  const webgl2 = await page.evaluate(() => !!document.createElement('canvas').getContext('webgl2'))
  if (!webgl2) {
    await expect(page.getByTestId('game-error')).toContainText(/WebGL2/)
    return
  }
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
  await expect(page.getByTestId('metal-stock')).toHaveText('1000', { timeout: 15_000 })
  const canvas = page.getByTestId('game-canvas')
  await expect(canvas).not.toHaveAttribute('data-camera-zoom', '1.00000')
  const box = (await canvas.boundingBox())!
  const zoom = Number(await canvas.getAttribute('data-camera-zoom'))
  const cx = Number(await canvas.getAttribute('data-camera-cx'))
  const cy = Number(await canvas.getAttribute('data-camera-cy'))
  await page.mouse.click(box.x + box.width / 2 + (512 - cx) * zoom, box.y + box.height / 2 + (2048 - cy) * zoom)
  await expect(canvas).toHaveAttribute('data-selected-count', '1')
  await expect(page.getByTestId('build-solarCollector')).toBeVisible()
})
