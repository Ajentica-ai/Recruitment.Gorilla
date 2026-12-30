import { expect, test } from '@playwright/test';
import { ADMIN, apiAuth } from './helpers';
import { seedCandidate } from './seed';

/** Work under way is saved by itself or asked about, never dropped (#292). */
const INTERVIEWER = { email: process.env.E2E_INTERVIEWER_EMAIL, password: process.env.E2E_INTERVIEWER_PASSWORD };

test('an evaluation saves itself, survives a reload, and asks before it is left', async ({ page, context, request }) => {
  test.skip(!ADMIN.email || !ADMIN.password || !INTERVIEWER.email || !INTERVIEWER.password, 'Set E2E_ADMIN_* and E2E_INTERVIEWER_* to run this.');
  const auth = await apiAuth(request, ADMIN);
  const candidate = await seedCandidate(request, auth, `Unsaved Probe ${Date.now()}`);
  try {
    const users = await (await request.get('/api/interviews/assignable-users', { headers: auth })).json() as { id: number; email: string }[];
    const interviewer = users.find((u) => u.email === INTERVIEWER.email)!;
    for (const step of [
      { status: 'Call for Interview' },
      { status: 'Interview Scheduled', interviewAt: new Date(Date.now() + 864e5).toISOString(), interviewerUserIds: [interviewer.id], interviewDurationMinutes: 60 },
    ]) expect((await request.post(`/api/candidates/${candidate}/status`, { headers: auth, data: step })).ok()).toBeTruthy();
    const history = (await (await request.get(`/api/candidates/${candidate}`, { headers: auth })).json()).statusHistory as { interviewId?: number }[];
    const url = `/interviews/${history.find((h) => h.interviewId)!.interviewId}`;

    await page.goto('/');
    await page.locator('input[type="email"]').fill(INTERVIEWER.email!);
    await page.locator('input[type="password"]').fill(INTERVIEWER.password!);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByRole('button', { name: /^Account:/ })).toBeVisible();
    await page.getByRole('link', { name: 'My Interviews' }).first().click();
    await page.locator(`a[href="${url}"]`).first().click(); // a link, so that going back stays inside the app

    const notes = page.getByLabel(/General assessment/i);
    await notes.fill('Strong on design');
    await expect(page.getByText('Saved just now')).toBeVisible({ timeout: 13_000 });
    await page.reload();
    await expect(notes).toHaveValue('Strong on design');

    await notes.fill('Strong on design and testing');
    const question = page.getByRole('dialog', { name: 'Leave without saving?' });
    await page.getByRole('link', { name: 'My Interviews' }).first().click();
    await expect(question).toBeVisible();
    await question.getByRole('button', { name: 'Stay' }).click();
    await page.goBack();
    await expect(question).toBeVisible();
    await question.getByRole('button', { name: 'Stay' }).click();
    await expect(page).toHaveURL(new RegExp(`${url}$`));
    await expect(notes).toHaveValue('Strong on design and testing');

    // Signing out asks too, and an expired session is not held up by a question nobody can answer.
    await page.getByRole('button', { name: /^Account:/ }).click();
    await page.getByRole('menuitem', { name: 'Sign out' }).click();
    await question.getByRole('button', { name: 'Stay' }).click();
    await context.clearCookies();
    await page.route('**/api/interviews/*/evaluation', (route) => route.fulfill({ status: 401, body: '' }));
    await page.getByRole('button', { name: 'Save draft' }).click();
    await expect(page.getByText(/Your session expired/)).toBeVisible();
  } finally {
    await request.delete(`/api/candidates/${candidate}`, { headers: auth });
  }
});
