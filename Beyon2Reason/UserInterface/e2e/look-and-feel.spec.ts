import { expect, test, type Page } from '@playwright/test'
import { COMMANDER_START, GAME_ROUTE, openGame, screenOf, viewOf } from './gameHelpers'

/**
 * The look and feel pass: the factory status panel, the painted textures, shots and explosions you can see, and drawing a formation.
 * The server's frames are rewritten on their way where the real thing would take minutes (a finished factory, a fight): these tests
 * check what the PAGE does with such frames; the world's own rules are tested by the backend tests.
 */
const SNAPSHOT_MAGIC = 0x50414e53
const EFFECTS_MAGIC = 0x58465845

async function typeIndexOf(page: Page, identifier: string): Promise<number> {
  const response = await page.request.get('/api/game/definitions')
  const body = (await response.json()) as { unitDefinitions: { identifier: string }[] }
  return body.unitDefinitions.findIndex((definition) => definition.identifier === identifier)
}

const isSnapshot = (bytes: Buffer) => bytes.length >= 32 && bytes.readUInt32LE(0) === SNAPSHOT_MAGIC

/** A snapshot with extra units appended (they get the next indices). */
function withExtraUnits(bytes: Buffer, extra: { x: number; y: number; meta: number }[]): Buffer {
  const count = bytes.readUInt32LE(8)
  const rewritten = Buffer.alloc(bytes.length + extra.length * 12)
  bytes.copy(rewritten)
  rewritten.writeUInt32LE(count + extra.length, 8)
  extra.forEach((unit, position) => {
    const offset = 32 + (count + position) * 12
    rewritten.writeFloatLE(unit.x, offset)
    rewritten.writeFloatLE(unit.y, offset + 4)
    rewritten.writeUInt32LE(unit.meta >>> 0, offset + 8)
  })
  return rewritten
}

/** An effects frame the way the server writes it (Helper/EffectsLayout.cs). */
function effectsFrame(records: { floats: [number, number, number, number]; meta: number }[], counts: [number, number, number], tick = 1): Buffer {
  const frame = Buffer.alloc(20 + records.length * 20)
  frame.writeUInt32LE(EFFECTS_MAGIC, 0)
  frame.writeUInt32LE(tick, 4)
  counts.forEach((count, position) => frame.writeUInt32LE(count, 8 + position * 4))
  records.forEach((record, position) => {
    record.floats.forEach((value, index) => frame.writeFloatLE(value, 20 + position * 20 + index * 4))
    frame.writeUInt32LE(record.meta >>> 0, 20 + position * 20 + 16)
  })
  return frame
}

async function zoomIn(page: Page, worldX: number, worldY: number, notches: number) {
  const canvas = page.getByTestId('game-canvas')
  const at = screenOf(await viewOf(canvas), worldX, worldY)
  await page.mouse.move(at.x, at.y)
  for (let notch = 0; notch < notches; notch++) await page.mouse.wheel(0, -120)
  await expect.poll(async () => (await viewOf(canvas)).zoom).toBeGreaterThan(0.2)
  // The wheel events may still be on their way (a busy page) and the readout is only refreshed 4 times a second:
  // wait until the camera has not changed for four readings in a row.
  let last = -1
  let steady = 0
  await expect.poll(async () => {
    const zoom = (await viewOf(canvas)).zoom
    steady = zoom === last ? steady + 1 : 0
    last = zoom
    return steady
  }, { intervals: [300], timeout: 20_000 }).toBeGreaterThanOrEqual(4)
}

// ------------------------------------------------------------------------------------------------ the factory status

async function openGameWithACommanderThatLooksLikeAPlant(page: Page, production: object | null) {
  const plantType = await typeIndexOf(page, 'vehiclePlant')
  await page.routeWebSocket('**/sim', (ws) => {
    const server = ws.connectToServer()
    server.onMessage((message) => {
      if (typeof message === 'string') {
        if (message.includes('"type":"production"')) return // the real (empty) report is replaced by the one below
        ws.send(message)
        if (production && message.includes('"type":"economy"')) ws.send(JSON.stringify(production))
        return
      }
      const bytes = Buffer.from(message)
      // unit 0 (your commander) is made to look like a finished vehicle plant: team 0, full health
      if (isSnapshot(bytes) && bytes.length >= 44) bytes.writeUInt32LE(((plantType << 8) | (63 << 24)) >>> 0, 32 + 8)
      ws.send(bytes)
    })
    ws.onMessage((message) => server.send(message))
  })
  await page.goto(GAME_ROUTE)
  await expect(page.getByTestId('game-canvas')).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
}

const workingFactory = {
  type: 'production',
  tick: 100,
  factories: [
    {
      unitIndex: 0,
      team: 0,
      currentUnitTypeIdentifier: 'raider',
      progress: 0.42,
      secondsLeft: 10.4,
      isWaitingForResources: false,
      queue: [{ unitTypeIdentifier: 'raider', count: 2 }, { unitTypeIdentifier: 'artilleryTank', count: 1 }],
    },
  ],
}

async function selectTheFakePlant(page: Page) {
  const canvas = page.getByTestId('game-canvas')
  const at = screenOf(await viewOf(canvas), COMMANDER_START.x, COMMANDER_START.y)
  await page.mouse.click(at.x, at.y)
  await expect(canvas).toHaveAttribute('data-selected-count', '1')
}

test('a selected factory shows what it makes now, how far it is, how long it takes and what is queued', async ({ page }) => {
  await openGameWithACommanderThatLooksLikeAPlant(page, workingFactory)
  await selectTheFakePlant(page)

  const status = page.getByTestId('factory-status')
  await expect(status).toHaveAttribute('data-state', 'working', { timeout: 10_000 })
  await expect(page.getByTestId('factory-current')).toHaveText('Raider')
  await expect(page.getByTestId('factory-percent')).toHaveText('42 %')
  await expect(page.getByTestId('factory-eta')).toContainText('11 s')
  await expect(page.getByTestId('factory-queued')).toContainText('3 queued')
  await expect(page.getByTestId('factory-progress')).toHaveAttribute('aria-valuenow', '42')
  await expect(page.getByTestId('factory-queue').locator('li')).toHaveCount(2)
  await expect(page.getByTestId('factory-queue').locator('li').first()).toContainText('2 × Raider')
  await expect(page.getByTestId('factory-waiting')).toHaveCount(0)
})

test('a factory that cannot pay says so', async ({ page }) => {
  await openGameWithACommanderThatLooksLikeAPlant(page, { ...workingFactory, factories: [{ ...workingFactory.factories[0], isWaitingForResources: true }] })
  await selectTheFakePlant(page)

  await expect(page.getByTestId('factory-status')).toHaveAttribute('data-state', 'waiting', { timeout: 10_000 })
  await expect(page.getByTestId('factory-waiting')).toContainText('Waiting for metal or energy')
})

test('a factory with nothing queued says it is idle', async ({ page }) => {
  await openGameWithACommanderThatLooksLikeAPlant(page, null)
  await selectTheFakePlant(page)

  await expect(page.getByTestId('factory-status')).toHaveAttribute('data-state', 'idle')
  await expect(page.getByTestId('factory-idle')).toContainText('nothing is queued')
})

test('the status of a real factory: a real Commander has none (only factories show it)', async ({ page }) => {
  await openGame(page)
  const canvas = page.getByTestId('game-canvas')
  const at = screenOf(await viewOf(canvas), COMMANDER_START.x, COMMANDER_START.y)
  await page.mouse.click(at.x, at.y)
  await expect(canvas).toHaveAttribute('data-selected-count', '1')

  await expect(page.getByTestId('factory-status')).toHaveCount(0)
})

// ------------------------------------------------------------------------------------------------ textures

/** Reads the pixels of a part of the page as [r, g, b, a] arrays. */
async function pixelsOf(page: Page, clip: { x: number; y: number; width: number; height: number }) {
  const png = (await page.screenshot({ clip })).toString('base64')
  return page.evaluate(async (base64) => {
    const bitmap = await createImageBitmap(await (await fetch(`data:image/png;base64,${base64}`)).blob())
    const drawing = document.createElement('canvas')
    drawing.width = bitmap.width
    drawing.height = bitmap.height
    const context = drawing.getContext('2d')!
    context.drawImage(bitmap, 0, 0)
    return Array.from(context.getImageData(0, 0, drawing.width, drawing.height).data)
  }, png)
}

test('the ground is a painted texture, not one flat colour', async ({ page }) => {
  await openGame(page)
  const canvas = page.getByTestId('game-canvas')
  const view = await viewOf(canvas)
  // an empty stretch of ground below the commanders
  const at = screenOf(view, 2048, 3200)
  const data = await pixelsOf(page, { x: at.x - 60, y: at.y - 40, width: 120, height: 80 })

  const lights = new Set<number>()
  for (let index = 0; index < data.length; index += 4) lights.add(Math.round((data[index]! + data[index + 1]! + data[index + 2]!) / 3))
  expect(lights.size, 'many different shades of ground').toBeGreaterThan(12)
})

test('a unit is a painted sprite in its team colour, not a flat disc', async ({ page }) => {
  await openGame(page)
  await zoomIn(page, COMMANDER_START.x, COMMANDER_START.y, 14)
  const canvas = page.getByTestId('game-canvas')
  const view = await viewOf(canvas)
  const at = screenOf(view, COMMANDER_START.x, COMMANDER_START.y)
  const data = await pixelsOf(page, { x: at.x - 40, y: at.y - 40, width: 80, height: 80 })

  const colours = new Set<string>()
  let blueish = 0
  for (let index = 0; index < data.length; index += 4) {
    colours.add(`${data[index]! >> 4},${data[index + 1]! >> 4},${data[index + 2]! >> 4}`)
    if (data[index + 2]! > data[index]! + 50 && data[index + 2]! > 130) blueish++
  }
  expect(colours.size, 'a painted sprite has shading and detail').toBeGreaterThan(25)
  expect(blueish, 'team 0 is blue').toBeGreaterThan(25)
})

// ------------------------------------------------------------------------------------------------ effects

test('shots, impacts, explosions and build beams from the server are drawn', async ({ page }) => {
  const raider = await typeIndexOf(page, 'raider')
  await page.routeWebSocket('**/sim', (ws) => {
    const server = ws.connectToServer()
    server.onMessage((message) => {
      if (typeof message === 'string') return ws.send(message)
      const bytes = Buffer.from(message)
      if (isSnapshot(bytes)) {
        // one effects frame before every snapshot: a bolt in flight, a muzzle flash, a splash impact, a death and a build beam
        ws.send(
          effectsFrame(
            [
              { floats: [1500, 1800, 800, 0], meta: 0 | (raider << 16) },
              { floats: [1400, 1800, 1, 0], meta: 0 | (1 << 8) | (raider << 16) },
              { floats: [1700, 1800, 60, 100], meta: 1 | (2 << 8) },
              { floats: [1500, 2000, 20, 1], meta: 1 | (3 << 8) },
              { floats: [1300, 1700, 1400, 1700], meta: 0 },
            ],
            [1, 3, 1],
          ),
        )
      }
      ws.send(bytes)
    })
    ws.onMessage((message) => server.send(message))
  })
  await page.goto(GAME_ROUTE)
  const canvas = page.getByTestId('game-canvas')
  await expect(canvas).toHaveAttribute('data-unit-count', '2', { timeout: 15_000 })
  await zoomIn(page, 1500, 1800, 5)

  await expect(canvas).toHaveAttribute('data-projectiles', '1', { timeout: 8000 })
  await expect.poll(async () => Number(await canvas.getAttribute('data-effect-particles'))).toBeGreaterThan(5)

  // the bolt really is drawn: bright white pixels right at it
  const view = await viewOf(canvas)
  const at = screenOf(view, 1500, 1800)
  const near = await pixelsOf(page, { x: at.x - 40, y: at.y - 25, width: 80, height: 50 })
  let white = 0
  for (let index = 0; index < near.length; index += 4) if (near[index]! > 205 && near[index + 1]! > 205 && near[index + 2]! > 205) white++
  expect(white, 'the white core of the bolt').toBeGreaterThan(3)
})

test('with no fight there are no shots and no particles', async ({ page }) => {
  await openGame(page)
  const canvas = page.getByTestId('game-canvas')
  await expect(canvas).toHaveAttribute('data-projectiles', '0')
  await expect(canvas).toHaveAttribute('data-effect-particles', '0')
})

// ------------------------------------------------------------------------------------------------ drawing a formation

const FAKE_COUNT = 10

/** Opens the game with ten extra raiders of yours (they exist only in the snapshots the page sees), selects them and zooms in. */
async function openWithTenRaidersSelected(page: Page) {
  const raider = await typeIndexOf(page, 'raider')
  const sent: Record<string, unknown>[] = []
  await page.routeWebSocket('**/sim', (ws) => {
    const server = ws.connectToServer()
    server.onMessage((message) => {
      if (typeof message === 'string') return ws.send(message)
      const bytes = Buffer.from(message)
      if (!isSnapshot(bytes)) return ws.send(bytes)
      const extra = Array.from({ length: FAKE_COUNT }, (_, position) => ({ x: 1200 + (position % 5) * 18, y: 2200 + Math.floor(position / 5) * 18, meta: (raider << 8) | (63 << 24) }))
      ws.send(withExtraUnits(bytes, extra))
    })
    ws.onMessage((message) => {
      if (typeof message === 'string') sent.push(JSON.parse(message))
      server.send(message)
    })
  })
  await page.goto(GAME_ROUTE)
  const canvas = page.getByTestId('game-canvas')
  await expect(canvas).toHaveAttribute('data-unit-count', String(2 + FAKE_COUNT), { timeout: 15_000 })
  await zoomIn(page, 1240, 2220, 7)
  const view = await viewOf(canvas)
  const from = screenOf(view, 1170, 2180)
  const to = screenOf(view, 1320, 2270)
  await page.mouse.move(from.x, from.y)
  await page.mouse.down()
  await page.mouse.move(to.x, to.y, { steps: 6 })
  await page.mouse.up()
  await expect(canvas).toHaveAttribute('data-selected-count', String(FAKE_COUNT))
  return { sent, view, canvas }
}

const formationCommands = (sent: Record<string, unknown>[]) => sent.filter((command) => command.type === 'moveFormation') as { unitIndices: number[]; formationPoints: number[] }[]

test('dragging with the right button draws a line: every selected unit gets its own place along it, and no menu opens', async ({ page }) => {
  const { sent, view, canvas } = await openWithTenRaidersSelected(page)
  const start = screenOf(view, 1100, 1900)
  const end = screenOf(view, 1500, 1900)

  await page.mouse.move(start.x, start.y)
  await page.mouse.down({ button: 'right' })
  await page.mouse.move(start.x + (end.x - start.x) / 2, start.y, { steps: 6 })
  await expect(canvas).toHaveAttribute('data-drawing-formation', 'true')
  await page.mouse.move(end.x, end.y, { steps: 6 })
  await page.mouse.up({ button: 'right' })

  await expect.poll(() => formationCommands(sent).length).toBe(1)
  const command = formationCommands(sent)[0]!
  expect(command.unitIndices).toHaveLength(FAKE_COUNT)
  expect(command.formationPoints).toHaveLength(FAKE_COUNT * 2)
  const places = Array.from({ length: FAKE_COUNT }, (_, position) => ({ x: command.formationPoints[position * 2]!, y: command.formationPoints[position * 2 + 1]! }))
  expect(Math.max(...places.map((place) => Math.abs(place.y - 1900))), 'all on the drawn line').toBeLessThan(2)
  const xs = places.map((place) => place.x).sort((first, second) => first - second)
  expect(xs[0]).toBeCloseTo(1100, -1)
  expect(xs[xs.length - 1]).toBeCloseTo(1500, -1)
  const gaps = xs.slice(1).map((x, position) => x - xs[position]!)
  expect(Math.max(...gaps) - Math.min(...gaps), 'evenly spaced').toBeLessThan(2)

  await expect(page.getByRole('menu')).toHaveCount(0)
  await expect(canvas).toHaveAttribute('data-drawing-formation', 'false')
})

test('drawing a closed loop fills the inside with the units', async ({ page }) => {
  const { sent, view, canvas } = await openWithTenRaidersSelected(page)
  const center = { x: 1500, y: 1900 }
  const radius = 90
  const at = (angle: number) => screenOf(view, center.x + Math.cos(angle) * radius, center.y + Math.sin(angle) * radius)
  const first = at(0)

  await page.mouse.move(first.x, first.y)
  await page.mouse.down({ button: 'right' })
  for (let step = 1; step <= 20; step++) {
    const point = at((step / 20) * Math.PI * 2)
    await page.mouse.move(point.x, point.y)
  }
  await page.mouse.up({ button: 'right' })

  await expect.poll(() => formationCommands(sent).length).toBe(1)
  const points = formationCommands(sent)[0]!.formationPoints
  for (let position = 0; position < FAKE_COUNT; position++) {
    const distance = Math.hypot(points[position * 2]! - center.x, points[position * 2 + 1]! - center.y)
    expect(distance, `place ${position} lies inside the loop`).toBeLessThanOrEqual(radius + 4)
  }
  await expect(canvas).toHaveAttribute('data-drawing-formation', 'false')
})

test('a plain right-click still opens the menu, and it offers line and circle formations that send the command', async ({ page }) => {
  const { sent, view } = await openWithTenRaidersSelected(page)
  const at = screenOf(view, 1500, 2000)

  await page.mouse.click(at.x, at.y, { button: 'right' })
  const menu = page.getByRole('menu')
  await expect(menu).toBeVisible()
  await menu.getByRole('menuitem', { name: /Line formation here/ }).click()

  await expect.poll(() => formationCommands(sent).length).toBe(1)
  expect(formationCommands(sent)[0]!.formationPoints).toHaveLength(FAKE_COUNT * 2)

  await page.mouse.click(at.x, at.y, { button: 'right' })
  await page.getByRole('menu').getByRole('menuitem', { name: /Circle formation here/ }).click()
  await expect.poll(() => formationCommands(sent).length).toBe(2)
})

test('in move mode a left-drag draws the formation and a plain click is still one destination', async ({ page }) => {
  const { sent, view } = await openWithTenRaidersSelected(page)
  const start = screenOf(view, 1100, 1900)
  const end = screenOf(view, 1400, 1900)

  await page.keyboard.press('m')
  await page.mouse.move(start.x, start.y)
  await page.mouse.down()
  await page.mouse.move(end.x, end.y, { steps: 8 })
  await page.mouse.up()
  await expect.poll(() => formationCommands(sent).length).toBe(1)
  expect(sent.filter((command) => command.type === 'move')).toHaveLength(0)

  await page.keyboard.press('m')
  await page.mouse.click(start.x, start.y + 40)
  await expect.poll(() => sent.filter((command) => command.type === 'move').length).toBe(1)
  expect(formationCommands(sent)).toHaveLength(1)
})

test('Escape while drawing throws the formation away', async ({ page }) => {
  const { sent, view, canvas } = await openWithTenRaidersSelected(page)
  const start = screenOf(view, 1100, 1900)
  const end = screenOf(view, 1500, 1900)

  await page.mouse.move(start.x, start.y)
  await page.mouse.down({ button: 'right' })
  await page.mouse.move(end.x, end.y, { steps: 8 })
  await expect(canvas).toHaveAttribute('data-drawing-formation', 'true')
  await page.keyboard.press('Escape')
  await expect(canvas).toHaveAttribute('data-drawing-formation', 'false')
  await page.mouse.up({ button: 'right' })

  expect(formationCommands(sent)).toHaveLength(0)
})
