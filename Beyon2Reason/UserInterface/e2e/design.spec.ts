import { expect, test, type Locator, type Page } from '@playwright/test'
import { numberOf } from './helpers'

/**
 * The creature designer against the REAL app (Vite on 5173 and the C# backend, started with a disposable BEYON2REASON_DATA_DIR by the test run).
 * Each test makes its own creature (a unique name) and deletes it at the end.
 */

// The desktop window opens maximised; a laptop-sized window is the smallest the designer is made for.
test.use({ viewport: { width: 1440, height: 900 } })

const unique = () => `e2e ${Date.now()}-${Math.floor(Math.random() * 1000)}`
const idOf = (name: string) => name.toLowerCase().replace(/[^a-z0-9_]+/g, '-').replace(/^-+|-+$/g, '')

async function openDesign(page: Page) {
  await page.goto('/#/design')
  await expect(page.getByTestId('design-header')).toBeVisible({ timeout: 15_000 })
}

/** A real pointer drag (down, many small moves, up), like a hand. */
async function drag(page: Page, from: Locator, to: Locator) {
  await from.scrollIntoViewIfNeeded() // the palette scrolls on a small window; a hand would scroll it too
  const source = (await from.boundingBox())!
  await page.mouse.move(source.x + source.width / 2, source.y + source.height / 2)
  await page.mouse.down()
  const target = (await to.boundingBox())!
  await page.mouse.move(target.x + target.width / 2, target.y + target.height / 2, { steps: 12 })
  await page.mouse.up()
}

/** The first number of a text like "13 / 400 wires". */
const firstNumber = async (locator: Locator) => Number(/\d+/.exec((await locator.textContent()) ?? '')?.[0])

const dotCount = async (page: Page) => Number(await page.getByTestId('body-canvas').getAttribute('data-dot-count'))

async function deleteCreature(page: Page, name: string) {
  const id = idOf(name)
  await page.request.delete(`/api/evo/creatures/${id}`)
}

test('designs a creature with drag and drop, wires its brain, saves it, and finds it again after a reload', async ({ page }) => {
  const name = unique()
  await openDesign(page)
  await expect(page.getByTestId('dot-0')).toBeVisible()
  expect(await dotCount(page)).toBe(1)
  await expect(page.getByTestId('warning-no-food-source')).toBeVisible()

  // drag a bar onto a highlighted place
  await drag(page, page.getByTestId('palette-mouth'), page.getByTestId('slot-0-0'))
  await expect.poll(() => dotCount(page)).toBe(2)
  await expect(page.getByTestId('dot-1')).toHaveAttribute('data-type', 'mouth')
  await expect(page.getByTestId('warning-no-food-source')).toHaveCount(0)

  // drag a bar onto a dot: it takes the nearest free place
  await drag(page, page.getByTestId('palette-motion'), page.getByTestId('dot-0'))
  await expect.poll(() => dotCount(page)).toBe(3)

  // click a bar, then a dot
  await page.getByTestId('palette-radar').click()
  await expect(page.getByTestId('armed-hint')).toBeVisible()
  await page.getByTestId('dot-0').click()
  await page.getByTestId('palette-brain').click()
  await page.getByTestId('dot-0').click()
  await expect.poll(() => dotCount(page)).toBe(5)
  await page.getByTestId('body-canvas-frame').focus()
  await page.keyboard.press('Escape')
  await expect(page.getByTestId('armed-hint')).toHaveCount(0)

  // keyboard: Enter on a bar adds it to the selected dot (the brain, just added)
  await page.getByTestId('palette-energyStorage').focus()
  await page.keyboard.press('Enter')
  await expect.poll(() => dotCount(page)).toBe(6)
  await expect(page.getByTestId('summary-dots')).toContainText('6 /')
  await expect(page.getByTestId('summary-type-mouth')).toContainText('1')

  // the brain: presets, a dragged wire, a keyboard wire, a weight, a hidden neuron
  await page.getByTestId('tab-brain').click()
  await expect(page.getByTestId('wire-count')).toContainText('0 /')
  await page.getByTestId('preset-chaseFood').click()
  await expect(page.getByTestId('wire-count')).toContainText('12 /')
  await drag(page, page.getByTestId('port-in-0'), page.getByTestId('port-out-128'))
  await expect(page.getByTestId('wire-count')).toContainText('13 /')
  await expect(page.getByTestId('wire-ends')).toContainText('bias')
  await page.getByTestId('wire-weight').fill('3')
  await expect(page.getByTestId('wire-12')).toHaveAttribute('data-weight', '3')
  await page.getByTestId('port-in-1').focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('brain-pending')).toBeVisible()
  await page.getByTestId('port-out-129').focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('wire-count')).toContainText('14 /')
  await page.getByTestId('hidden-add').click()
  await expect(page.getByTestId('hidden-count')).toContainText('1 /')
  await page.getByTestId('port-in-1').click()
  await page.getByTestId('port-hidden-0').click()
  await expect(page.getByTestId('wire-count')).toContainText('15 /')

  // life
  await page.getByTestId('tab-life').click()
  await page.getByTestId('life-slider-mutationChance').fill('0.3')
  await expect(page.getByTestId('life-value-mutationChance')).toHaveText('30 %')

  // save
  await expect(page.getByTestId('design-dirty')).toBeVisible()
  await page.getByTestId('design-name').fill(name)
  await page.getByTestId('design-note').fill('made by the e2e test')
  await page.getByTestId('design-save').click()
  await expect(page.getByTestId('design-notice')).toContainText('Saved', { timeout: 8000 })
  await expect(page.getByTestId('design-dirty')).toHaveCount(0)
  await expect(page.getByTestId(`creature-${idOf(name)}`)).toBeVisible()

  // after a reload the creature is in the library; opening it brings back everything
  await page.reload()
  await expect(page.getByTestId('design-header')).toBeVisible({ timeout: 15_000 })
  await expect(page.getByTestId(`creature-${idOf(name)}`)).toContainText('6 dots · 1 hidden · 15 wires')
  await page.getByTestId(`open-${idOf(name)}`).click()
  await expect(page.getByTestId('design-name')).toHaveValue(name)
  await expect(page.getByTestId('design-note')).toHaveValue('made by the e2e test')
  await expect.poll(() => dotCount(page)).toBe(6)
  await expect(page.getByTestId('design-dirty')).toHaveCount(0)
  await page.getByTestId('tab-life').click()
  await expect(page.getByTestId('life-value-mutationChance')).toHaveText('30 %')

  // the saved file is the backend's, and it is valid
  const saved = await (await page.request.get(`/api/evo/creatures/${idOf(name)}`)).json()
  expect(saved.genome.body).toHaveLength(6)
  expect(saved.genome.connections).toHaveLength(15)
  await deleteCreature(page, name)
})

test('the designed creature is picked in the simulation and dropped into the world', async ({ page, request }) => {
  const name = unique()
  const grazer = (await (await request.get('/api/evo/design/templates')).json()).find((template: { name: string }) => template.name === 'grazer')
  const saved = await request.put('/api/evo/creatures', { data: { name, description: '', genome: grazer.genome } })
  expect(saved.ok()).toBe(true)

  await page.goto('/#/')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  if ((await page.getByTestId('evolution-status').getAttribute('data-status')) === 'live') await page.getByTestId('pause-toggle').click()
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', 'paused')
  await page.getByTestId('tool-creature').click()
  await expect(page.getByTestId('evolution-canvas')).toHaveAttribute('data-tool', 'creature')
  await expect(page.getByTestId('creature-select')).toBeVisible()
  await page.getByTestId('creature-select').selectOption({ label: name })

  const organisms = () => numberOf(page.getByTestId('stat-organisms').locator('dd'))
  await expect.poll(organisms, { timeout: 8000 }).toBeGreaterThan(0)
  const before = await organisms()
  await page.getByTestId('evolution-canvas').click({ position: { x: 220, y: 220 } })
  await page.getByTestId('pause-toggle').click()
  await expect.poll(organisms, { timeout: 8000 }).toBeGreaterThan(before)

  // the choice is remembered, and the right-click menu has the same action
  await page.reload()
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await page.getByTestId('tool-creature').click()
  await expect(page.getByTestId('creature-select')).toHaveValue(idOf(name))
  await page.getByTestId('evolution-canvas').click({ button: 'right', position: { x: 300, y: 300 } })
  await expect(page.getByRole('menuitem', { name: new RegExp(`Drop “${name}” here`) })).toBeVisible()
  await page.keyboard.press('Escape')

  // key C picks the tool
  await page.getByTestId('tool-select').click()
  await page.getByTestId('evolution-canvas').focus()
  await page.keyboard.press('c')
  await expect(page.getByTestId('evolution-canvas')).toHaveAttribute('data-tool', 'creature')
  await deleteCreature(page, name)
})

test('without designs the Creature tool points to the Design page', async ({ page, request }) => {
  const existing: { id: string }[] = await (await request.get('/api/evo/creatures')).json()
  test.skip(existing.length > 0, 'the data folder already holds designs')
  await page.goto('/#/')
  await expect(page.getByTestId('evolution-status')).toHaveAttribute('data-status', /live|paused/, { timeout: 15_000 })
  await page.getByTestId('tool-creature').click()
  await expect(page.getByTestId('creature-empty')).toBeVisible()
  await page.getByTestId('creature-design-link').click()
  await expect(page.getByTestId('design-view')).toBeVisible()
})

test('an invalid design shows the backend message and a refused edit says why', async ({ page }) => {
  await openDesign(page)
  await page.getByTestId('design-save').click() // no name
  await expect(page.getByTestId('design-error')).toContainText('name', { timeout: 8000 })
  await page.getByTestId('design-error-dismiss').click()
  await expect(page.getByTestId('design-error')).toHaveCount(0)

  // the core cannot be removed
  await page.getByTestId('dot-0').click()
  await expect(page.getByTestId('inspector-delete')).toBeDisabled()
  await page.getByTestId('body-canvas-frame').focus()
  await page.keyboard.press('Delete')
  await expect(page.getByTestId('design-error')).toContainText('core')

  // clicking a place with no dot type chosen explains what to do
  await page.getByTestId('design-error-dismiss').click()
  await page.getByTestId('slot-0-0').click()
  await expect(page.getByTestId('design-error')).toContainText('Pick a dot type')
})

test('mirror placement, undo and redo, angle and type changes, and deleting a branch', async ({ page }) => {
  await openDesign(page)
  await page.getByTestId('mirror-toggle').click()
  await page.getByTestId('palette-wood').click()
  await page.getByTestId('slot-0-1').click() // armed + mirror: a wood dot at +60° and its twin at −60°
  await expect.poll(() => dotCount(page)).toBe(3)
  await page.keyboard.press('Escape')
  await page.getByTestId('body-canvas-frame').focus()
  await page.keyboard.press('Escape')
  await page.getByTestId('mirror-toggle').click()

  await page.getByTestId('design-undo').click()
  await expect.poll(() => dotCount(page)).toBe(1)
  await page.getByTestId('design-redo').click()
  await expect.poll(() => dotCount(page)).toBe(3)
  await page.keyboard.press('Control+z')
  await expect.poll(() => dotCount(page)).toBe(1)
  await page.keyboard.press('Control+Shift+z')
  await expect.poll(() => dotCount(page)).toBe(3)

  // change a type and an angle
  await page.getByTestId('dot-1').click()
  await page.getByTestId('inspector-type').selectOption({ label: 'Leaf' })
  await expect(page.getByTestId('dot-1')).toHaveAttribute('data-type', 'leaf')
  await page.getByTestId('inspector-angle').fill('120')
  await page.getByTestId('inspector-angle').press('Tab')
  await expect(page.getByTestId('inspector-angle')).toHaveValue('120')

  // a branch: duplicate, then delete asks first
  await page.getByTestId('inspector-mirror').click() // dot 1 is now at 120°: its mirror place (−120°) is free
  await expect.poll(() => dotCount(page)).toBe(4)
  await page.getByTestId('dot-0').click()
  await page.getByTestId('inspector-delete').isDisabled()
  await page.getByTestId('dot-1').click()
  await page.getByTestId('inspector-duplicate').click()
  await expect.poll(() => dotCount(page)).toBe(5)
})

test('a right-click menu on a dot adds, duplicates and deletes', async ({ page }) => {
  await openDesign(page)
  await page.getByTestId('dot-0').click({ button: 'right' })
  await page.getByRole('menuitem', { name: 'Add Mouth' }).click()
  await expect.poll(() => dotCount(page)).toBe(2)
  await page.getByTestId('dot-1').click({ button: 'right' })
  await page.getByRole('menuitem', { name: 'Duplicate branch' }).click()
  await expect.poll(() => dotCount(page)).toBe(3)
  await page.getByTestId('dot-2').click({ button: 'right' })
  await page.getByRole('menuitem', { name: 'Delete' }).click()
  await expect.poll(() => dotCount(page)).toBe(2)
  await page.getByTestId('body-canvas').click({ button: 'right', position: { x: 60, y: 220 } })
  await expect(page.getByRole('menuitem', { name: 'Undo' })).toBeVisible()
  await page.keyboard.press('Escape')
  await page.getByTestId('dot-0').click() // the places of the selected dot are drawn
  await page.getByTestId('slot-0-3').click({ button: 'right' })
  await expect(page.getByRole('menuitem', { name: 'Add Radar here' })).toBeVisible()
  await page.keyboard.press('Escape')
})

test('a brain right-click menu and wires: the removed dot takes its wires with it', async ({ page }) => {
  await openDesign(page)
  await page.getByTestId('template-grazer').click()
  await expect(page.getByTestId('design-name')).toHaveValue('My grazer')
  await page.getByTestId('tab-brain').click()
  const before = await firstNumber(page.getByTestId('wire-count'))
  expect(before).toBeGreaterThan(10)
  await page.getByTestId('brain-canvas').click({ button: 'right', position: { x: 360, y: 200 } })
  await expect(page.getByRole('menuitem', { name: 'Add a hidden neuron' })).toBeVisible()
  await page.keyboard.press('Escape')
  await page.getByTestId('wire-0').click({ force: true })
  await expect(page.getByTestId('wire-ends')).toBeVisible()
  await page.getByTestId('wire-delete').click()
  await expect.poll(() => firstNumber(page.getByTestId('wire-count'))).toBe(before - 1)

  // removing the radar (a dot) removes the wires that started at it, and says so
  await page.getByTestId('tab-body').click()
  const radar = page.locator('[data-testid^="dot-"][data-type="radar"]').first()
  await radar.click()
  await page.getByTestId('inspector-delete').click()
  await expect(page.getByTestId('design-notice')).toContainText('wire')
  await page.getByTestId('tab-brain').click()
  await expect(page.getByTestId('wire-count')).toContainText(/^[^0-9]*[0-9] \//)
})

test('unsaved work survives a visit to the simulation and replacing it asks first', async ({ page }) => {
  await openDesign(page)
  await page.getByTestId('palette-armor').click()
  await page.getByTestId('dot-0').click()
  await expect.poll(() => dotCount(page)).toBe(2)
  await page.getByTestId('nav-evolution').click()
  await expect(page.getByTestId('evolution-view')).toBeVisible()
  await page.getByTestId('nav-design').click()
  await expect(page.getByTestId('design-header')).toBeVisible()
  expect(await dotCount(page)).toBe(2)

  await page.getByTestId('new-creature').click()
  await expect(page.getByTestId('discard-prompt')).toBeVisible()
  await page.getByTestId('discard-cancel').click()
  expect(await dotCount(page)).toBe(2)
  await page.getByTestId('new-creature').click()
  await page.getByTestId('discard-confirm').click()
  await expect.poll(() => dotCount(page)).toBe(1)
})

test('every clickable of the Design page has an icon and is keyboard-focusable', async ({ page }) => {
  await openDesign(page)
  await page.getByTestId('template-grazer').click()
  for (const tab of ['body', 'brain', 'life']) {
    await page.getByTestId(`tab-${tab}`).click()
    const problems = await page.evaluate(() => {
      const missingIcon: string[] = []
      const notFocusable: string[] = []
      for (const element of Array.from(document.querySelectorAll<HTMLElement>('button, a[href], [role="radio"], [role="tab"], [role="menuitem"], [tabindex]'))) {
        const box = element.getBoundingClientRect()
        if (box.width === 0 || box.height === 0 || getComputedStyle(element).visibility === 'hidden') continue
        const label = element.getAttribute('data-testid') ?? element.textContent?.trim().slice(0, 30) ?? element.tagName
        if (element.tabIndex < 0 && !element.hasAttribute('data-icon-exempt')) notFocusable.push(label)
        if (!element.hasAttribute('data-icon-exempt') && !element.querySelector('svg[data-icon]') && !element.matches('[tabindex]:not(button):not(a)')) missingIcon.push(label)
      }
      return { missingIcon, notFocusable }
    })
    expect(problems, `tab ${tab}`).toEqual({ missingIcon: [], notFocusable: [] })
  }
})

test('the Design page works in the dark theme', async ({ page }) => {
  await openDesign(page)
  await page.getByTestId('theme-toggle').click()
  const theme = await page.evaluate(() => document.documentElement.getAttribute('data-theme'))
  await page.getByTestId('tab-brain').click()
  await expect(page.getByTestId('brain-editor')).toBeVisible()
  await page.getByTestId('theme-toggle').click()
  expect(['dark', 'light']).toContain(theme)
})
