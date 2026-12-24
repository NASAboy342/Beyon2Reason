import { expect, test, type Page, type Route } from '@playwright/test'

/** About + the update check against the REAL app. GitHub's answers are faked at the route level (the tests never need the network), plus one real call. */
test.use({ viewport: { width: 1440, height: 900 } })

const UPDATE = '**/api/app/update'
const OPEN = '**/api/app/open-release'

const answer = (body: object) => (route: Route) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) })
const available = {
  currentVersion: '0.1.0',
  latestVersion: '0.9.0',
  status: 'updateAvailable',
  releaseUrl: 'https://github.com/someone/the-app/releases/tag/v0.9.0',
  downloadUrl: 'https://github.com/someone/the-app/releases/download/v0.9.0/The-App-0.9.0-osx-arm64.dmg',
  publishedAtUtc: '2026-12-20T10:00:00Z',
  message: 'Version 0.9.0 is available.',
}

async function openAbout(page: Page) {
  await page.getByTestId('about-open').click()
  await expect(page.getByTestId('about-dialog')).toBeVisible()
}

test.beforeEach(async ({ page }) => {
  await page.goto('/#/')
  await expect(page.getByTestId('app-shell')).toBeVisible()
})

test('the sidebar shows the running version, the rail keeps only the icon, and the About dialog opens and closes every way', async ({ page }) => {
  const version = (await (await page.request.get('/api/app/version')).json()).version as string
  await expect(page.getByTestId('about-open-version')).toHaveText(`v${version}`)

  await page.getByTestId('sidebar-toggle').click() // the icon rail
  await expect(page.getByTestId('about-open-version')).toHaveCount(0)
  const rail = page.getByTestId('about-open')
  await expect(rail).toBeVisible()
  expect(await rail.getAttribute('title')).toContain('About Beyon2Reason')
  expect(await rail.getAttribute('aria-label')).toContain(`v${version}`)
  expect(await rail.locator('svg[data-icon]').count()).toBe(1)
  await page.getByTestId('sidebar-toggle').click()

  await openAbout(page)
  await expect(page.getByTestId('about-version')).toHaveText(`Version ${version}`)
  expect(await page.getByTestId('about-logo').getAttribute('src')).toBe('/app-icon.svg')
  await expect(page.getByTestId('about-result')).toHaveCount(0) // nothing is checked until the user asks
  await page.keyboard.press('Escape')
  await expect(page.getByTestId('about-dialog')).not.toBeVisible()

  await openAbout(page)
  await page.getByTestId('about-close').click()
  await expect(page.getByTestId('about-dialog')).not.toBeVisible()

  await openAbout(page)
  await page.mouse.click(5, 5) // outside the card
  await expect(page.getByTestId('about-dialog')).not.toBeVisible()
})

test('the button, Enter and the sidebar right-click menu all open About', async ({ page }) => {
  await page.getByTestId('about-open').focus()
  await page.keyboard.press('Enter')
  await expect(page.getByTestId('about-dialog')).toBeVisible()
  await page.keyboard.press('Escape')

  await page.getByTestId('sidebar').click({ button: 'right', position: { x: 60, y: 300 } })
  const item = page.getByRole('menuitem', { name: /About Beyon2Reason/ })
  await expect(item).toBeVisible()
  expect(await item.locator('svg[data-icon]').count()).toBe(1)
  await item.click()
  await expect(page.getByTestId('about-dialog')).toBeVisible()
})

test('an available update shows what is new, and Download and Release notes open exactly those addresses', async ({ page }) => {
  await page.route(UPDATE, answer(available))
  const opened: string[] = []
  await page.route(OPEN, (route) => {
    opened.push(JSON.parse(route.request().postData() ?? '{}').url)
    return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ opened: opened.at(-1) }) })
  })
  await openAbout(page)
  await page.getByTestId('about-check').click()
  const result = page.getByTestId('about-result')
  await expect(result).toHaveAttribute('data-status', 'updateAvailable')
  await expect(page.getByTestId('about-message')).toHaveText('Version 0.9.0 is available.')
  await expect(page.getByTestId('about-latest')).toContainText('Latest: 0.9.0')
  await expect(page.getByTestId('about-latest')).toContainText('December')
  await expect(page.getByTestId('about-latest')).toContainText('you have 0.1.0')

  await page.getByTestId('about-download').click()
  await page.getByTestId('about-notes').click()
  await page.getByTestId('about-project').click()
  await expect.poll(() => opened.length).toBe(3)
  expect(opened).toEqual([available.downloadUrl, available.releaseUrl, 'https://github.com/someone/the-app'])

  // the result is remembered while the app runs
  await page.keyboard.press('Escape')
  await openAbout(page)
  await expect(result).toHaveAttribute('data-status', 'updateAvailable')
})

test('an update without a file for this system offers the release page instead of a download', async ({ page }) => {
  await page.route(UPDATE, answer({ ...available, downloadUrl: undefined }))
  await openAbout(page)
  await page.getByTestId('about-check').click()
  await expect(page.getByTestId('about-result')).toHaveAttribute('data-status', 'updateAvailable')
  await expect(page.getByTestId('about-download')).toHaveCount(0)
  await expect(page.getByTestId('about-notes')).toContainText('Open the release page')
})

for (const [status, message] of [
  ['upToDate', 'You have the latest version.'],
  ['noRelease', 'No version has been released yet.'],
  ['unreachable', 'GitHub could not be reached. Check your internet connection.'],
  ['failed', 'GitHub answered 403. Try again later.'],
] as const) {
  test(`the ${status} answer is shown with its message and an icon`, async ({ page }) => {
    await page.route(UPDATE, answer({ currentVersion: '0.1.0', status, message, ...(status === 'upToDate' ? { latestVersion: '0.1.0' } : {}) }))
    await openAbout(page)
    await page.getByTestId('about-check').click()
    await expect(page.getByTestId('about-result')).toHaveAttribute('data-status', status)
    await expect(page.getByTestId('about-message')).toHaveText(message)
    expect(await page.getByTestId('about-result').locator('svg[data-icon]').count()).toBeGreaterThan(0)
    await expect(page.getByTestId('about-download')).toHaveCount(0)
    await expect(page.getByTestId('about-project')).toHaveCount(0) // no release address, so no project page button
  })
}

test('the button shows that it is checking and cannot be pressed twice', async ({ page }) => {
  let calls = 0
  await page.route(UPDATE, async (route) => {
    calls++
    await new Promise((resolve) => setTimeout(resolve, 700))
    await answer({ currentVersion: '0.1.0', status: 'upToDate', latestVersion: '0.1.0', message: 'You have the latest version.' })(route)
  })
  await openAbout(page)
  await page.getByTestId('about-check').click()
  await expect(page.getByTestId('about-check')).toBeDisabled()
  await expect(page.getByTestId('about-check')).toContainText('Checking')
  await expect(page.getByTestId('about-result')).toBeVisible({ timeout: 5000 })
  await expect(page.getByTestId('about-check')).toBeEnabled()
  expect(calls).toBe(1)
})

test('a refused link shows the backend message and the app keeps working', async ({ page }) => {
  await page.route(UPDATE, answer(available))
  await page.route(OPEN, (route) => route.fulfill({ status: 400, contentType: 'application/json', body: JSON.stringify({ error: "Only pages of the app's own GitHub repository can be opened." }) }))
  await openAbout(page)
  await page.getByTestId('about-check').click()
  await page.getByTestId('about-download').click()
  await expect(page.getByTestId('about-error')).toContainText('own GitHub repository')
  await expect(page.getByTestId('about-check')).toBeEnabled()
})

test('a backend that does not answer is reported, not swallowed', async ({ page }) => {
  await page.route(UPDATE, (route) => route.fulfill({ status: 500, contentType: 'application/json', body: JSON.stringify({ error: 'Unexpected server error.' }) }))
  await openAbout(page)
  await page.getByTestId('about-check').click()
  await expect(page.getByTestId('about-error')).toContainText('Unexpected server error')
})

test('the real check answers with one of the five statuses (whatever the network does)', async ({ page }) => {
  await openAbout(page)
  await page.getByTestId('about-check').click()
  await expect(page.getByTestId('about-result')).toBeVisible({ timeout: 20_000 })
  expect(['upToDate', 'updateAvailable', 'noRelease', 'unreachable', 'failed']).toContain(await page.getByTestId('about-result').getAttribute('data-status'))
  expect(await page.getByTestId('about-message').textContent()).toBeTruthy()
})

test('every clickable of the dialog has an icon and is focusable', async ({ page }) => {
  await page.route(UPDATE, answer(available))
  await openAbout(page)
  await page.getByTestId('about-check').click()
  await expect(page.getByTestId('about-result')).toBeVisible()
  const problems = await page.getByTestId('about-dialog').evaluate((dialog) => {
    const bad: string[] = []
    for (const element of Array.from(dialog.querySelectorAll<HTMLElement>('button, a[href], [tabindex]'))) {
      const label = element.getAttribute('data-testid') ?? element.tagName
      if (!element.querySelector('svg[data-icon]')) bad.push(`${label}: no icon`)
      if (element.tabIndex < 0) bad.push(`${label}: not focusable`)
    }
    return bad
  })
  expect(problems).toEqual([])
})
