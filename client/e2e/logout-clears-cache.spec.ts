import { expect, test } from '@playwright/test';
import { ADMIN, signIn } from './helpers';

/**
 * Two people on one tab (#281): what the first one loaded must not be on screen for the second, not even for a moment.
 * The second person's own notifications are held back, so anything the bell shows before that came from the cache.
 */
const INTERVIEWER = { email: process.env.E2E_INTERVIEWER_EMAIL, password: process.env.E2E_INTERVIEWER_PASSWORD };

test('the next person to sign in does not see the previous one\'s notifications', async ({ page }) => {
  test.skip(!ADMIN.email || !ADMIN.password || !INTERVIEWER.email || !INTERVIEWER.password,
    'Set E2E_ADMIN_* and E2E_INTERVIEWER_* to run this.');
  const secret = 'Only the admin may read this';

  await page.route('**/api/notifications*', (route) => route.fulfill({
    json: { unreadCount: 1, items: [{ id: 1, title: secret, message: secret, linkUrl: null, isRead: false, createdAt: new Date().toISOString() }] },
  }));
  await signIn(page, ADMIN);
  const bell = page.getByRole('button', { name: /notification/i }).first();
  await bell.click();
  await expect(page.getByText(secret).first()).toBeVisible();
  await page.keyboard.press('Escape');

  await page.unroute('**/api/notifications*');
  await page.route('**/api/notifications*', () => { /* never answered */ });
  await page.getByRole('button', { name: /^Account:/ }).click();
  await page.getByRole('menuitem', { name: 'Sign out' }).click();
  await page.locator('input[type="email"]').fill(INTERVIEWER.email!);
  await page.locator('input[type="password"]').fill(INTERVIEWER.password!);
  await page.getByRole('button', { name: 'Sign in' }).click();

  await expect(bell).toBeVisible();
  await bell.click();
  await expect(page.getByText(secret)).toHaveCount(0);
});
