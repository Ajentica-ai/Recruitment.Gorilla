import { expect, test } from '@playwright/test';
import { ADMIN, signIn } from './helpers';

/** Tabs share one session cookie (#284): signing out in one ends them all, and renewing in several at once ends none. */
test.beforeEach(() => {
  test.skip(!ADMIN.email || !ADMIN.password, 'Set E2E_ADMIN_* to run this.');
});

test('signing out in one tab signs the other out within a second, and signing in brings it back', async ({ context, page }) => {
  await signIn(page, ADMIN);
  const other = await context.newPage();
  await other.goto('/candidates');
  await expect(other.getByRole('button', { name: /^Account:/ })).toBeVisible();

  await page.getByRole('button', { name: /^Account:/ }).click();
  await page.getByRole('menuitem', { name: 'Sign out' }).click();
  await expect(other.getByRole('button', { name: 'Sign in' })).toBeVisible({ timeout: 1_000 });

  await page.locator('input[type="email"]').fill(ADMIN.email!);
  await page.locator('input[type="password"]').fill(ADMIN.password!);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(other.getByRole('button', { name: /^Account:/ })).toBeVisible();
});

test('tabs that open together all stay signed in, with and without browser locks', async ({ context, page }) => {
  await signIn(page, ADMIN);
  for (const locks of [true, false]) {
    // Browsers have no locks on plain http over the LAN, so the server alone has to cope there.
    if (!locks) await context.addInitScript(() => Reflect.deleteProperty(Navigator.prototype, 'locks'));
    const tabs = await Promise.all(Array.from({ length: 5 }, () => context.newPage()));
    await Promise.all(tabs.map((tab) => tab.goto('/candidates')));
    for (const tab of tabs) await expect(tab.getByRole('button', { name: /^Account:/ })).toBeVisible();
    await Promise.all(tabs.map((tab) => tab.close()));
  }
});

test('when someone else signs in, the other tab starts over as them', async ({ context, page }) => {
  const other = { email: process.env.E2E_INTERVIEWER_EMAIL!, password: process.env.E2E_INTERVIEWER_PASSWORD! };
  test.skip(!other.email || !other.password, 'Set E2E_INTERVIEWER_* to run this.');
  await signIn(page, ADMIN);
  const login = await context.newPage();
  await login.goto('/');
  await expect(login.getByRole('button', { name: /^Account:/ })).toBeVisible(); // its own renewal is done
  const before = await page.evaluate(() => performance.timeOrigin);
  // As from a login page left open while the other tab was signed in: the news comes without a sign-out first.
  await login.evaluate(async (who) => {
    const { userId } = await (await fetch('/api/auth/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(who) })).json();
    new BroadcastChannel('rg-session').postMessage({ type: 'signed-in', userId });
  }, other);

  await expect(page.getByRole('button', { name: /^Account: .*Interviewer/i })).toBeVisible();
  expect(await page.evaluate(() => performance.timeOrigin)).not.toBe(before);
  await expect(page.getByRole('link', { name: 'Candidates' })).toHaveCount(0);
});
