import { createHmac } from 'node:crypto'

import { expect, type Page } from '@playwright/test'

/** Staff helpers for end-to-end tests. Seeded by the API in Development (DevelopmentSeeder). */
const ADMIN_EMAIL = 'admin@englishschool.local'
const PASSWORD = 'Dev-password-2026'
const STAFF_AUTHENTICATOR_KEY = 'DEVSTAFFTWOFACTORKEYDEVSTAFFTWOF'

/** The current RFC 6238 code (SHA-1, 6 digits, 30 seconds) for a base32 key, as an authenticator app shows it. */
export function totp(base32: string, now = Date.now()): string {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
  let bits = ''
  for (const char of base32.replace(/=+$/, '')) bits += alphabet.indexOf(char).toString(2).padStart(5, '0')
  const key = Buffer.from(bits.match(/.{8}/g)!.map((byte) => parseInt(byte, 2)))
  const counter = Buffer.alloc(8)
  counter.writeBigUInt64BE(BigInt(Math.floor(now / 30_000)))
  const hmac = createHmac('sha1', key).update(counter).digest()
  const offset = hmac[hmac.length - 1]! & 0xf
  return String((hmac.readUInt32BE(offset) & 0x7fffffff) % 1_000_000).padStart(6, '0')
}

export async function signInAsAdmin(page: Page): Promise<void> {
  await page.goto('/sign-in')
  await page.getByLabel('Email address').fill(ADMIN_EMAIL)
  await page.getByLabel('Password').fill(PASSWORD)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await page.getByLabel('6-digit code').fill(totp(STAFF_AUTHENTICATOR_KEY))
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page).toHaveURL(/\/dashboard$/)
}
