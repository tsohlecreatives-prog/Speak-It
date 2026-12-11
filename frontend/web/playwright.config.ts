import { defineConfig, devices } from '@playwright/test'

/**
 * End-to-end tests run against the whole app as `docker compose up` serves it: the API with the built Vue app on one
 * origin (http://localhost:8080) and Mailpit for email (http://localhost:8025). Override with E2E_BASE_URL and
 * E2E_MAILPIT_URL.
 *
 * The whole suite makes more than 20 sign-in requests a minute from one address, which trips the API's per-IP limit
 * (RateLimiting:AuthPermitLimit, 20 by default). Start the API for end-to-end runs with a higher limit, for example
 * RateLimiting__AuthPermitLimit=200. This is test set-up only; the default stays 20.
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  timeout: 60_000,
  // A freshly started API is slow on first use (first password hash, first queries); 5 s is too tight for that.
  expect: { timeout: 15_000 },
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:8080',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
})
