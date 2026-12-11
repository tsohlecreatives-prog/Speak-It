import { expect, test, type APIRequestContext } from '@playwright/test'

import { linkTo, waitForEmail } from './mailpit'
import { signInAsAdmin } from './staff'

/** A published course with an open reading and a reading that opens after 7 days, built through the admin API. */
async function publishCourse(request: APIRequestContext, title: string): Promise<void> {
  const token = (await (await request.get('/api/v1/antiforgery')).json()) as { token: string }
  const headers = { 'X-XSRF-TOKEN': token.token }
  const send = async (path: string, rowVersion: number | null, data?: unknown) => {
    const response = await request.post(path, {
      headers: rowVersion === null ? headers : { ...headers, 'If-Match': `"${rowVersion}"` },
      data: data ?? {},
    })
    expect(response.ok(), `${path}: ${await response.text()}`).toBeTruthy()
    return (await response.json()) as {
      rowVersion: number
      modules: { id: string }[]
      draftVersionId: string
    }
  }

  const tracks = (await (await request.get('/api/v1/catalogue/tracks')).json()) as {
    id: string
    code: string
  }[]
  const created = await send('/api/v1/catalogue/courses', null, {
    trackId: tracks.find((t) => t.code === 'kids')!.id,
    level: 'A1',
    slug: `e2e-${Date.now()}`,
    title,
    summary: 'First words and phrases for young learners.',
  })
  const version = `/api/v1/catalogue/versions/${created.draftVersionId}`
  let v = (await (await request.get(version)).json()) as { rowVersion: number; modules: { id: string }[] }
  v = await send(`${version}/modules`, v.rowVersion, { title: 'Hello!', week: 1 })
  const reading = (title: string, body: string, unlockRule: { kind: string; days: number | null }) => ({
    type: 'Reading',
    title,
    isGraded: false,
    isFreePreview: false,
    estimatedMinutes: 10,
    dueOffsetDays: 3,
    unlockRule,
    mediaId: null,
    bodyMarkdown: body,
  })
  v = await send(
    `${version}/modules/${v.modules[0]!.id}/items`,
    v.rowVersion,
    reading('Saying hello', '## Hello\n\nWe say **hello** when we meet someone.', {
      kind: 'Always',
      days: null,
    }),
  )
  v = await send(
    `${version}/modules/${v.modules[0]!.id}/items`,
    v.rowVersion,
    reading('Saying goodbye', 'We say goodbye when we leave.', { kind: 'AfterDays', days: 7 }),
  )
  v = await send(`${version}/submit`, v.rowVersion)
  await send(`${version}/publish`, v.rowVersion)
}

/**
 * The Stage 3 learner journey (pulled forward for the demo): a guardian registers, adds a child, finds a course,
 * starts the free trial for the child, opens the first lesson, marks it done, meets a locked lesson, and sees the
 * course on "My learning". Then the child signs in on a fresh browser and sees the same progress, which proves it
 * is saved on the server, not in the browser, and writes a note that the guardian can read but not change.
 */
test('a guardian starts a free trial for their child and the child course is ready to learn', async ({
  browser,
}) => {
  const title = `Kids English ${Date.now()}`

  const adminContext = await browser.newContext()
  const admin = await adminContext.newPage()
  await signInAsAdmin(admin)
  await publishCourse(admin.request, title)
  await adminContext.close()

  const page = await (await browser.newContext()).newPage()
  const email = `e2e-guardian-${Date.now()}@example.com`
  const password = 'correct horse battery staple'

  // Register as a guardian and confirm the email.
  await page.goto('/register')
  await page.getByLabel("I'm signing up my child").check()
  await page.getByLabel('Email address').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByLabel('Country').selectOption('ZA')
  await page.getByLabel(/I have read and accept the privacy policy/).check()
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByRole('heading', { name: 'Check your email' })).toBeVisible()
  await page.goto(linkTo(await waitForEmail(page.request, email, '/confirm-email'), '/confirm-email'))
  await expect(page.getByRole('status')).toContainText('Your email address is confirmed')

  await page.goto('/sign-in')
  await page.getByLabel('Email address').fill(email)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page).toHaveURL(/\/dashboard$/)

  // Add a child.
  await page.getByRole('link', { name: 'Add a child' }).first().click()
  await page.getByLabel("Child's first name").fill('Lerato')
  await page.getByLabel('Year of birth').fill(String(new Date().getFullYear() - 8))
  const username = `lerato${Date.now()}`.slice(0, 20)
  await page.getByLabel('Username').fill(username)
  await page.getByLabel('PIN', { exact: true }).fill('482915')
  await page.getByLabel('Type the PIN again').fill('482915')
  await page.getByRole('button', { name: 'Add child' }).click()
  await expect(page).toHaveURL(/\/dashboard$/)

  // Find the course and start the trial for the child.
  await page
    .getByRole('navigation', { name: 'Main navigation' })
    .getByRole('link', { name: 'Courses' })
    .click()
  await page.getByRole('link', { name: title }).click()
  await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible()
  await page.getByRole('button', { name: 'Start 14-day free trial' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Lerato').check()
  await dialog.getByRole('button', { name: 'Start free trial' }).click()

  // The first lesson opens.
  await expect(page.getByRole('heading', { level: 2, name: 'Saying hello' })).toBeVisible()
  await expect(page).toHaveURL(/\/learn\/[^/]+\/[^/]+$/)
  const firstLessonPath = new URL(page.url()).pathname
  await expect(page.getByText('when we meet someone')).toBeVisible()
  await expect(page.getByText('14 days left in your free trial')).toBeVisible()

  // On a 360 px phone the action bar sits above the tab bar: short labels, one line, nothing crowded.
  const desktop = page.viewportSize()!
  await page.setViewportSize({ width: 360, height: 740 })
  const bar = page.locator('footer.above-tabbar')
  await expect(bar.getByRole('button', { name: 'Done, next' })).toBeVisible()
  expect(
    await bar.evaluate((el) => el.getBoundingClientRect().height),
    'action bar height',
  ).toBeLessThanOrEqual(64)
  expect(
    await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),
  ).toBeLessThanOrEqual(0)
  await test.info().attach('lesson-360.png', { body: await page.screenshot(), contentType: 'image/png' })
  await page.setViewportSize(desktop)

  await page.getByRole('button', { name: 'Mark as done and continue' }).click()

  // The second lesson is locked for a week.
  await expect(page.getByRole('heading', { level: 2, name: 'Saying goodbye' })).toBeVisible()
  await expect(page.getByText("This lesson isn't open yet")).toBeVisible()
  await expect(page.getByText(/It opens on/)).toBeVisible()

  // "My learning" shows the course for Lerato with progress.
  await page.getByRole('link', { name: 'My learning' }).first().click()
  await expect(page.getByText('For Lerato')).toBeVisible()
  await expect(page.getByRole('heading', { name: title })).toBeVisible()
  await expect(page.getByRole('progressbar', { name: '1 of 2 lessons done' })).toBeVisible()

  // The child, on another browser with nothing stored, sees the same progress.
  const child = await (await browser.newContext()).newPage()
  await child.goto('/sign-in')
  await child.getByRole('tab', { name: "I'm a child" }).click()
  await child.getByLabel('Username').fill(username)
  await child.getByLabel('PIN').fill('482915')
  await child.getByRole('button', { name: 'Sign in' }).click()
  await expect(child).toHaveURL(/\/dashboard$/)
  await child.goto('/learn')
  await expect(child.getByRole('heading', { name: title })).toBeVisible()
  await expect(child.getByRole('progressbar', { name: '1 of 2 lessons done' })).toBeVisible()

  // The child writes a note on the first lesson...
  await child.goto(firstLessonPath)
  await expect(child.getByRole('heading', { level: 2, name: 'Saying hello' })).toBeVisible()
  await child.getByLabel('New note').fill('hello = sawubona')
  await child.getByRole('button', { name: 'Save note' }).click()
  await expect(child.getByText('hello = sawubona')).toBeVisible()

  // ...and the guardian can read it but has nowhere to write.
  await page.goto(firstLessonPath)
  await expect(page.getByText('hello = sawubona')).toBeVisible()
  await expect(page.getByLabel('New note')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Edit' })).toHaveCount(0)
})
