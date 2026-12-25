import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { expect, test, type Page } from '@playwright/test'

/**
 * Makes the screenshots of the landing page: Landing/screenshots/<name>-light.png and <name>-dark.png.
 * NOT a regression test: skipped unless LANDING=1.   LANDING=1 npx playwright test e2e/landing-screenshots.spec.ts --project=chromium
 *
 * Rules (CLAUDE.md 1 and 6): the backend must run on an EMPTY, disposable data folder (BEYON2REASON_DATA_DIR), and everything on the
 * screenshots is INVENTED demo data seeded here through the API. A second run needs a fresh data folder.
 */
test.skip(!process.env.LANDING, 'screenshots for the landing page only: run with LANDING=1')
test.describe.configure({ mode: 'serial' })

const OUT = process.env.LANDING_OUT ?? path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../../Landing/screenshots')
const VIEWPORT = { width: 1280, height: 800 }
const THEME_KEY = 'beyon2reason-theme'

interface Template {
  name: string
  genome: Record<string, unknown>
}

test('landing page screenshots', async ({ browser, request }) => {
  test.setTimeout(240_000)
  fs.mkdirSync(OUT, { recursive: true })

  // 0) refuse to run on real data
  const creatures = (await (await request.get('/api/evo/creatures')).json()) as unknown[]
  const saves = (await (await request.get('/api/evo/saves')).json()) as unknown[]
  if (creatures.length || saves.length) throw new Error('The data folder is not empty: start the backend with a fresh data folder (BEYON2REASON_DATA_DIR).')

  // 1) invented demo data: three designed creatures and three saved worlds
  const templates = (await (await request.get('/api/evo/design/templates')).json()) as Template[]
  const genomeOf = (name: string) => templates.find((template) => template.name === name)!.genome
  const demoCreatures = [
    { name: 'Meadow grazer', description: 'Eats whatever drifts by, breeds early and often.', genome: genomeOf('grazer') },
    { name: 'Shadow hunter', description: 'Armoured, slow to breed, hunts other kinds.', genome: genomeOf('hunter') },
    { name: 'Sunbloom', description: 'A plant that spreads far and mutates freely.', genome: genomeOf('plant') },
  ]
  for (const creature of demoCreatures) expect((await request.put('/api/evo/creatures', { data: creature })).ok()).toBe(true)
  for (const name of ['Meadow after one minute', 'A crowded morning', 'The quiet before the hunters']) {
    await new Promise((resolve) => setTimeout(resolve, 4000)) // the world moves on between the saves
    expect((await request.post('/api/evo/saves', { data: { name } })).ok()).toBe(true)
  }

  async function openWorld(page: Page) {
    await page.goto('/#/')
    await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 20_000 })
    if ((await page.getByTestId('evolution-status').getAttribute('data-status')) === 'paused') await page.getByTestId('pause-toggle').click()
    await page.getByTestId('speed-1').click()
  }

  async function shoot(theme: 'light' | 'dark') {
    const context = await browser.newContext({ viewport: VIEWPORT, deviceScaleFactor: 1, colorScheme: theme, locale: 'en-US' })
    await context.addInitScript(([key, value]) => localStorage.setItem(key, value), [THEME_KEY, theme] as const)
    const page = await context.newPage()
    const save = (name: string) => page.screenshot({ path: path.join(OUT, `${name}-${theme}.png`) })

    // the world, as it looks a few seconds after a new one starts (the hero)
    await openWorld(page)
    await page.getByTestId('reset').click()
    await page.waitForTimeout(5000)
    await save('world')

    // close to a few organisms, one inspected: zoom first, then drop them where the view is, so they cannot drift out of reach
    const canvas = page.getByTestId('evolution-canvas')
    const box = (await canvas.boundingBox())!
    const middle = { x: box.width / 2, y: box.height / 2 }
    await page.getByTestId('reset').click()
    await page.waitForTimeout(800)
    await page.mouse.move(box.x + middle.x, box.y + middle.y)
    for (let tick = 0; tick < 7; tick++) {
      await page.mouse.wheel(0, -300)
      await page.waitForTimeout(80)
    }
    await page.waitForTimeout(1200)
    await page.getByTestId('tool-grazer').click()
    await canvas.click({ position: { x: middle.x - 40, y: middle.y } })
    await page.getByTestId('tool-hunter').click()
    await canvas.click({ position: { x: middle.x + 60, y: middle.y + 30 } })
    await page.getByTestId('tool-select').click()
    await page.waitForTimeout(700)
    await page.getByTestId('pause-toggle').click() // still, but everything keeps animating
    await canvas.focus()
    await page.keyboard.press('Enter') // inspects the organism nearest to the middle of the view
    await expect(page.getByTestId('organism-inspector')).toBeVisible({ timeout: 5000 })
    await page.waitForTimeout(900)
    await save('organism')
    await page.getByTestId('pause-toggle').click()
    await page.getByTestId('inspector-close').click()
    await canvas.focus()
    await page.keyboard.press('0') // back to the whole world

    // a disaster, a moment after the click
    await page.getByTestId('reset').click()
    await page.waitForTimeout(3500)
    await page.mouse.move(box.x + middle.x, box.y + middle.y)
    for (let tick = 0; tick < 3; tick++) {
      await page.mouse.wheel(0, -300)
      await page.waitForTimeout(80)
    }
    await page.waitForTimeout(1200)
    await page.getByTestId('tool-smite').click()
    await canvas.click({ position: { x: middle.x, y: middle.y } })
    await page.waitForTimeout(220)
    await save('disaster')

    // the saved worlds pop-up
    await page.getByTestId('tool-select').click()
    await page.getByTestId('saves-open').click()
    await expect(page.getByTestId('save-meadow-after-one-minute')).toBeVisible()
    await save('saves')
    await page.keyboard.press('Escape')

    // the creatures you saved, to load one for the Creature tool
    await page.getByTestId('creatures-open').click()
    await expect(page.getByTestId('creature-meadow-grazer')).toBeVisible()
    await save('creatures')
    await page.keyboard.press('Escape')

    // the world's rules, with a preset applied (the rules are reset at the end so the data folder stays as it was)
    await page.getByTestId('nav-rules').click()
    await expect(page.getByTestId('rules-view')).toBeVisible()
    await page.getByTestId('preset-lush-garden').click()
    await expect(page.getByTestId('rules-status')).toHaveAttribute('data-status', 'saved', { timeout: 8000 })
    await page.waitForTimeout(400)
    await save('rules')
    await request.post('/api/evo/rules/reset')

    // the designer: a saved creature, then its brain
    await page.getByTestId('nav-design').click()
    await expect(page.getByTestId('creature-meadow-grazer')).toBeVisible({ timeout: 10_000 })
    await page.getByTestId('open-meadow-grazer').click()
    await expect(page.getByTestId('design-name')).toHaveValue('Meadow grazer')
    await page.getByTestId('dot-1').click()
    await page.waitForTimeout(500)
    await save('design')
    await page.getByTestId('tab-brain').click()
    await page.getByTestId('wire-0').click({ force: true })
    await page.waitForTimeout(500)
    await save('brain')

    await context.close()
  }

  await shoot('light')
  await shoot('dark')

  // the GitHub README uses the same shots (dark), so the two pages can never show different versions of the app
  const readmeAssets = path.resolve(OUT, '../../.github/assets')
  if (fs.existsSync(readmeAssets)) {
    for (const name of ['world', 'design', 'brain']) fs.copyFileSync(path.join(OUT, `${name}-dark.png`), path.join(readmeAssets, `screenshot-${name}.png`))
  }
})
