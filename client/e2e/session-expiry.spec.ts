import { expect, test } from '@playwright/test';
import { ADMIN, signIn } from './helpers';

/** When a session ends by itself, signing in again brings the person back to the page they were on (#291). */
test('an expired session returns to the same page after signing in', async ({ page, context }) => {
  test.skip(!ADMIN.email || !ADMIN.password, 'Set E2E_ADMIN_* to run this.');
  await signIn(page, ADMIN);
  await page.goto('/audit?probe=1');
  await expect(page.getByRole('button', { name: /^Account:/ })).toBeVisible();
  await page.evaluate(() => { (window as { samePage?: boolean }).samePage = true; });

  // The session cookie is gone and the next request is refused, as after seven days or a deactivation.
  await context.clearCookies();
  await page.route('**/api/candidates?*', (route) => route.fulfill({ status: 401, body: '' }));
  await page.getByRole('link', { name: 'Candidates' }).first().click();

  await expect(page.getByText(/Your session expired/)).toBeVisible();
  expect(await page.evaluate(() => (window as { samePage?: boolean }).samePage)).toBe(true); // no page load
  await page.unroute('**/api/candidates?*');
  await page.locator('input[type="email"]').fill(ADMIN.email!);
  await page.locator('input[type="password"]').fill(ADMIN.password!);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/candidates/);
  await expect(page.getByText(/Your session expired/)).toHaveCount(0);
});
