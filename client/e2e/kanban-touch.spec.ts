import { expect, test } from '@playwright/test';
import { ADMIN, apiAuth, signIn } from './helpers';
import { seedCandidate } from './seed';

/** A phone can neither hover nor drag a card, so Advance is the only way to move a candidate there (#290). */
test.use({ hasTouch: true, isMobile: true, viewport: { width: 375, height: 740 } });

test('on a phone, tapping Advance moves a candidate to the next stage', async ({ page, request }) => {
  test.skip(!ADMIN.email || !ADMIN.password, 'Set E2E_ADMIN_* to run this.');
  const auth = await apiAuth(request, ADMIN);
  const name = `Touch Probe ${Date.now()}`;
  const id = await seedCandidate(request, auth, name);
  try {
    await signIn(page, ADMIN);
    await page.setViewportSize({ width: 375, height: 740 });
    await page.goto(`/candidates?q=${encodeURIComponent(name)}`);
    await page.getByRole('group', { name: 'Candidate view mode' }).getByRole('button', { name: 'Board' }).tap();

    const advance = page.getByRole('button', { name: `Advance ${name}` });
    await expect(advance).toHaveCSS('opacity', '1');
    expect((await advance.boundingBox())!.height).toBeGreaterThanOrEqual(40);
    await advance.tap();

    const panel = page.getByRole('dialog');
    await panel.getByRole('combobox').first().selectOption('Call for Interview');
    await panel.getByRole('button', { name: /save status/i }).tap();
    await expect(panel).toBeHidden();
    const column = page.locator('.kanban-column').filter({ hasText: 'Call for Interview' });
    await expect(column.locator(`[data-candidate-id="${id}"]`)).toBeVisible();
  } finally {
    await request.delete(`/api/candidates/${id}`, { headers: auth });
  }
});
