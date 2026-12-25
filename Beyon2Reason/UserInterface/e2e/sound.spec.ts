import { expect, test, type Page } from '@playwright/test'

/** Sound: off by default, remembered, and it plays something for a disaster (the voices scheduled are counted on the canvas). */
test.use({ viewport: { width: 1440, height: 900 } })

const canvas = (page: Page) => page.getByTestId('evolution-canvas')

async function openWorld(page: Page) {
  await page.goto('/#/')
  await page.evaluate(() => localStorage.removeItem('beyon2reason-sound'))
  await page.reload()
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
}

test('sound is off by default and the button, the S key and the menu turn it on and off; the choice is remembered', async ({ page }) => {
  await openWorld(page)
  const button = page.getByTestId('sound-toggle')
  await expect(button).toHaveAttribute('aria-pressed', 'false')
  await expect(canvas(page)).toHaveAttribute('data-sound', 'off')
  expect(await button.locator('svg[data-icon]').count()).toBe(1)

  await button.click()
  await expect(button).toHaveAttribute('aria-pressed', 'true')
  await expect(canvas(page)).toHaveAttribute('data-sound', 'on')

  await page.reload()
  await expect(page.getByTestId('sound-toggle')).toHaveAttribute('aria-pressed', 'true') // remembered
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })

  await canvas(page).focus()
  await page.keyboard.press('s')
  await expect(page.getByTestId('sound-toggle')).toHaveAttribute('aria-pressed', 'false')
  await page.keyboard.press('s')
  await expect(page.getByTestId('sound-toggle')).toHaveAttribute('aria-pressed', 'true')

  await canvas(page).click({ button: 'right', position: { x: 200, y: 200 } })
  const item = page.getByRole('menuitem', { name: /Turn the sound off/ })
  expect(await item.locator('svg[data-icon]').count()).toBe(1)
  await item.click()
  await expect(page.getByTestId('sound-toggle')).toHaveAttribute('aria-pressed', 'false')

  await page.getByTestId('sound-toggle').focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('sound-toggle')).toHaveAttribute('aria-pressed', 'true')
})

test('with sound on a disaster plays voices; with sound off nothing is scheduled', async ({ page }) => {
  await openWorld(page)
  const scheduled = async () => Number(await canvas(page).getAttribute('data-sounds'))
  const box = (await canvas(page).boundingBox())!

  await page.getByTestId('tool-smite').click()
  await canvas(page).click({ position: { x: box.width / 2, y: box.height / 2 } })
  await page.waitForTimeout(600)
  expect(await scheduled()).toBe(0) // off

  await page.getByTestId('sound-toggle').click()
  await expect(canvas(page)).toHaveAttribute('data-sound', 'on')
  await canvas(page).click({ position: { x: box.width / 2, y: box.height / 2 } })
  await expect.poll(scheduled, { timeout: 4000 }).toBeGreaterThanOrEqual(2) // the boom and its noise burst

  // the world's own events add voices too (births, deaths happen all the time)
  const afterDisaster = await scheduled()
  await page.getByTestId('speed-8').click()
  await expect.poll(scheduled, { timeout: 20_000 }).toBeGreaterThan(afterDisaster + 2)
  await page.getByTestId('speed-1').click()

  await page.getByTestId('sound-toggle').click()
  await page.waitForTimeout(600) // the readout refreshes every 250 ms
  const whenOff = await scheduled()
  await page.waitForTimeout(1500)
  await canvas(page).click({ position: { x: box.width / 2, y: box.height / 2 } })
  await page.waitForTimeout(500)
  expect(await scheduled()).toBe(whenOff)
})
