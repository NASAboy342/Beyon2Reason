import { expect, type Locator, type Page } from '@playwright/test'

export const SIM_ROUTE = '/#/simulation'

export async function openSim(page: Page) {
  await page.goto(SIM_ROUTE)
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
}

export const numberOf = async (loc: Locator): Promise<number> => Number(((await loc.textContent()) ?? '').replace(/[^\d.]/g, ''))

/** Puts the simulation into a known state (10 000 units, running) whatever an earlier test left behind. */
export async function normalise(page: Page) {
  if ((await page.getByTestId('sim-status').getAttribute('data-status')) === 'paused') await page.getByTestId('pause-toggle').click()
  await page.getByTestId('count-10000').click()
  await expect(page.getByTestId('stat-units')).toHaveText('10,000')
  await expect(page.getByTestId('sim-status')).toHaveAttribute('data-status', 'live')
}

/**
 * Counts saturated pixels (the team colours; the background and the floor are grey) in a screenshot of the canvas.
 * A canvas has no DOM, so "something is drawn" has to be read from the pixels.
 */
export async function colouredPixels(page: Page, canvas: Locator): Promise<number> {
  const png = (await canvas.screenshot()).toString('base64')
  return page.evaluate(async (b64) => {
    const bitmap = await createImageBitmap(await (await fetch(`data:image/png;base64,${b64}`)).blob())
    const c = document.createElement('canvas')
    c.width = bitmap.width
    c.height = bitmap.height
    const ctx = c.getContext('2d')!
    ctx.drawImage(bitmap, 0, 0)
    const data = ctx.getImageData(0, 0, c.width, c.height).data
    let n = 0
    for (let i = 0; i < data.length; i += 4) {
      const max = Math.max(data[i]!, data[i + 1]!, data[i + 2]!)
      const min = Math.min(data[i]!, data[i + 1]!, data[i + 2]!)
      if (max - min > 60) n++
    }
    return n
  }, png)
}

export const tickOf = (page: Page) => numberOf(page.getByTestId('stat-tick'))
