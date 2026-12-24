import { expect, test } from '@playwright/test'

test.describe('collapsible sidebar (factory standard)', () => {
  test('the brand is the real app logo (the same file as the OS icon), expanded and collapsed', async ({ page }) => {
    await page.goto('/#/')
    const logo = page.getByTestId('sidebar-logo')
    await expect(logo).toBeVisible()
    expect(await logo.getAttribute('src')).toBe('/app-icon.svg')
    expect(await logo.evaluate((image: HTMLImageElement) => image.complete && image.naturalWidth > 0)).toBe(true)
    // it is the very file the packaging derives app.ico / app.icns from
    const served = await (await page.request.get('/app-icon.svg')).text()
    const master = (await import('node:fs')).readFileSync(new URL('../../AppIcon/icon.svg', import.meta.url), 'utf8')
    expect(served).toBe(master)
    await page.getByTestId('sidebar-toggle').click()
    await expect(logo).toBeVisible()
    await page.getByTestId('sidebar-toggle').click()
  })

  test('collapses to an accessible icon rail, remembers it, and the shortcut and menu do the same', async ({ page }) => {
    await page.goto('/#/')
    await page.evaluate(() => localStorage.removeItem('beyon2reason-sidebar-collapsed'))
    await page.reload()
    const sidebar = page.getByTestId('sidebar')
    await expect(sidebar).toHaveAttribute('data-collapsed', 'false')
    const wide = (await sidebar.boundingBox())!.width

    await page.getByTestId('sidebar-toggle').click()
    await expect(sidebar).toHaveAttribute('data-collapsed', 'true')
    await expect.poll(async () => (await sidebar.boundingBox())!.width).toBeLessThan(wide / 2)
    await expect(page.getByTestId('sidebar-brand')).toHaveCount(0)
    for (const id of ['nav-evolution', 'nav-design']) {
      const item = page.getByTestId(id)
      await expect(item).toBeVisible()
      expect(await item.getAttribute('aria-label')).toBeTruthy()
      expect(await item.getAttribute('title')).toBeTruthy()
    }

    await page.reload() // remembered
    await expect(page.getByTestId('sidebar')).toHaveAttribute('data-collapsed', 'true')

    await page.keyboard.press('Control+b') // the shortcut expands again
    await expect(page.getByTestId('sidebar')).toHaveAttribute('data-collapsed', 'false')

    await page.getByTestId('sidebar').click({ button: 'right', position: { x: 40, y: 300 } }) // and so does the right-click menu
    const menu = page.getByTestId('context-menu')
    await expect(menu.getByRole('menuitem', { name: /Collapse sidebar/ })).toBeVisible()
    expect(await menu.locator('[role=menuitem]:not(:has(svg[data-icon]))').count()).toBe(0)
    await menu.getByRole('menuitem', { name: /Collapse sidebar/ }).click()
    await expect(page.getByTestId('sidebar')).toHaveAttribute('data-collapsed', 'true')
    await page.getByTestId('nav-evolution').click() // navigation still works collapsed
    await expect(page.getByTestId('evolution-view')).toBeVisible()
    await page.getByTestId('sidebar-toggle').click()
  })

  test('every clickable of the collapsed sidebar has an icon', async ({ page }) => {
    await page.goto('/#/')
    await page.getByTestId('sidebar-toggle').click()
    const bad = await page.evaluate(() =>
      Array.from(document.querySelectorAll<HTMLElement>('[data-testid="sidebar"] a, [data-testid="sidebar"] button')).filter((el) => !el.querySelector('svg[data-icon]')).map((el) => el.getAttribute('data-testid')),
    )
    expect(bad).toEqual([])
    await page.getByTestId('sidebar-toggle').click()
  })
})
