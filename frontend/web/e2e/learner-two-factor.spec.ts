import { expect, test } from '@playwright/test'

import { linkTo, waitForEmail } from './mailpit'
import { totp } from './staff'

/**
 * An adult turns on two-step sign-in with an authenticator app (Google Authenticator or similar), signs in with a
 * code, then turns it off again with one of the recovery codes (a just-used 6-digit code may be refused).
 */
test('an adult turns two-step sign-in on, signs in with a code and turns it off', async ({ page, request }) => {
  const email = `e2e-2fa-${Date.now()}-${Math.floor(Math.random() * 1e6)}@example.com`
  const password = 'correct horse battery staple'

  await page.goto('/register')
  await page.getByLabel("I'm learning for myself").check()
  await page.getByLabel('Email address').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByLabel('Your name').fill('Two Step')
  await page.getByLabel('Year of birth').fill(String(new Date().getFullYear() - 30))
  await page.getByLabel('Country').selectOption('ZA')
  await page.getByLabel(/I have read and accept the privacy policy/).check()
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByRole('heading', { name: 'Check your email' })).toBeVisible()
  await page.goto(linkTo(await waitForEmail(request, email, '/confirm-email'), '/confirm-email'))
  await expect(page.getByRole('status')).toContainText('Your email address is confirmed')

  const signIn = async (): Promise<void> => {
    await page.goto('/sign-in')
    await page.getByLabel('Email address').fill(email)
    await page.getByLabel('Password').fill(password)
    await page.getByRole('button', { name: 'Sign in' }).click()
  }
  await signIn()
  await expect(page).toHaveURL(/\/dashboard$/)

  // The account menu leads to sign-in security.
  await page.getByRole('button', { name: /account menu/i }).click()
  await page.getByRole('link', { name: 'Sign-in security' }).click()
  await expect(page).toHaveURL(/\/account\/security$/)
  await expect(page.getByRole('heading', { level: 1, name: 'Two-step sign-in' })).toBeVisible()

  // Turn it on with a code from the key on screen; the recovery codes are shown once.
  const key = (await page.locator('code').innerText()).replace(/\s/g, '').toUpperCase()
  await page.getByLabel('Enter the 6-digit code the app shows').fill(totp(key))
  await page.getByRole('button', { name: 'Turn on two-step sign-in' }).click()
  const codes = page.getByRole('list', { name: 'Your recovery codes' }).getByRole('listitem')
  await expect(codes).toHaveCount(10)
  const recoveryCode = await codes.first().innerText()
  await page.getByLabel('I have saved my recovery codes').check()
  await page.getByRole('button', { name: 'Continue' }).click()
  await expect(page.getByText('You have 10 recovery codes left.')).toBeVisible()

  // Sign out, then signing in needs the code.
  await page.getByRole('button', { name: /account menu/i }).click()
  await page.getByRole('button', { name: 'Sign out' }).click()
  await signIn()
  await page.getByLabel('6-digit code').fill(totp(key))
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page).toHaveURL(/\/dashboard$/)

  // Turn it off with a recovery code.
  await page.goto('/account/security')
  await page.getByLabel('Code from your app, or a recovery code').fill(recoveryCode)
  await page.getByRole('button', { name: 'Turn off two-step sign-in' }).click()
  await expect(page.getByText('Two-step sign-in is off.')).toBeVisible()
})
