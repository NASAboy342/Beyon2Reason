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
