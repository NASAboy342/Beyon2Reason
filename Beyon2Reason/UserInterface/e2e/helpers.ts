import { expect, type Locator, type Page } from '@playwright/test'

export const numberOf = async (loc: Locator): Promise<number> => Number(((await loc.textContent()) ?? '').replace(/[^\d.]/g, ''))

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

