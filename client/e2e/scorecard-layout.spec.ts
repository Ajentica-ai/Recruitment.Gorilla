import { expect, test, type Page } from '@playwright/test';
import { ADMIN, shotPath, signIn } from './helpers';

/**
 * Geometry of the interview scorecard (#165). jsdom applies no CSS and recharts measures zero there, so every claim about
 * position, visibility and print belongs here.
 *
 * The API's answer is replaced with the design mockup's figures, so the spec needs a sign-in and nothing else, and writes
 * nothing.
 */
const NAMES: [string, number, number, number, number, string, boolean][] = [
  ['Communication & Thinking Quality', 20, 7, 7, 29, 'Strong', true],
  ['LLM / GenAI Fundamentals', 5, 4, 4, 16, 'Strong', false],
  ['Production AI & Agentic Systems', 20, 7, 8, 27, 'Strong', true],
  ['AI-Assisted Development Practice', 20, 7, 7, 26, 'MeetsBar', true],
  ['Backend, Data & Cloud Engineering', 10, 4, 4, 10, 'BelowBar', false],
  ['Security & Reliability', 10, 3, 4, 9, 'MeetsBar', false],
  ['Delivery, Ownership & Collaboration', 10, 5, 5, 16, 'MeetsBar', false],
  ['Problem Solving (live scenario)', 5, 3, 3, 10, 'MeetsBar', false],
];

const card = {
  interviewId: 1, candidateId: 1, candidateName: 'Sample Candidate', roleApplied: 'AI Application Engineer', scheduledAt: '2026-10-20T09:00:00Z',
  rubricName: 'AI rubric', isLegacy: false,
  result: {
    score: 71.6, band: 'Hire', bandBeforeGates: null, gatesPassed: true, assessedWeight: 100, totalWeight: 100, hiringBar: 3, strongThreshold: 3.75,
    domains: NAMES.map(([name, weight, ratedCount, criteriaCount, sum, status, gate]) => ({
      name, weight, ratedCount, criteriaCount, average: sum / ratedCount, contribution: (sum / ratedCount / 5) * weight, status,
      gateMinAverage: gate ? 3 : null, gateLabel: null, gatePassed: gate ? true : null,
    })),
    bands: [['Strong Hire', 80], ['Hire', 70], ['Lean Hire', 60], ['Lean No Hire', 50], ['No Hire', 0]].map(([label, minScore]) => ({
      label, minScore, isGateFailureCap: label === 'Lean Hire',
    })),
  },
  evaluation: {
    id: 1, interviewerUserId: 1, interviewerName: 'F. Interviewer', recommendation: 'Recommended', recommendationOther: null, overallRating: 4,
    generalAssessment: 'Precise communicator who clarified two ambiguous questions unprompted.', isSubmitted: true, submittedAt: '2026-10-20T10:00:00Z', items: [],
    strengths: 'Designed an eval gate with 350 scenarios\nClarified an ambiguous scenario before designing', concerns: 'Little multi-tenant design experience',
    redFlags: null, nextSteps: 'Reference check',
  },
};

async function open(page: Page, width: number, height = 900) {
  await signIn(page, ADMIN);
  await page.route('**/api/interviews/1/scorecards', (route) => route.fulfill({ json: [card] }));
  await page.setViewportSize({ width, height });
  await page.goto('/interviews/1/scorecard');
  await expect(page.getByTestId('overall-score')).toHaveText('71.6 / 100');
}

/** Where each row's marker and fill end, as a share of its track. */
const tracks = (page: Page) =>
  page.getByTestId('domain-track').evaluateAll((all) =>
    all.map((track) => {
      const t = track.getBoundingClientRect();
      const at = (id: string, edge: 'left' | 'right') =>
        (track.querySelector(`[data-testid="${id}"]`)!.getBoundingClientRect()[edge] - t.left) / t.width;
      return { marker: at('hiring-bar', 'left'), fill: at('domain-fill', 'right'), width: t.width };
    }),
  );

test.describe('interview scorecard layout (#165)', () => {
  test.skip(!ADMIN.email || !ADMIN.password, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD.');

  for (const width of [360, 390, 768, 1280]) {
    test(`bars share one scale and nothing overflows at ${width}px`, async ({ page }) => {
      await open(page, width);
      const rows = await tracks(page);
      expect(rows).toHaveLength(8);
      rows.forEach((row, i) => {
        const [, , rated, , sum] = NAMES[i];
        expect(row.width).toBeGreaterThan(100);
        expect(Math.abs(row.marker - 0.6), `marker of row ${i + 1}`).toBeLessThan(0.005);
        expect(Math.abs(row.fill - sum / rated / 5), `fill of row ${i + 1}`).toBeLessThan(0.005);
      });
      expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(0);
      await expect(page.getByTestId('scorecard-radar')).toHaveCount(width < 768 ? 0 : 1);
      await page.screenshot({ path: shotPath(`scorecard-${width}.png`), fullPage: true });
    });
  }

  test('the radar draws every domain and keeps its labels inside the chart', async ({ page }) => {
    await open(page, 1280);
    const chart = page.getByTestId('scorecard-radar');
    await expect(chart.locator('text')).toHaveCount(8);
    const outside = await chart.evaluate((el) => {
      const box = el.getBoundingClientRect();
      return [...el.querySelectorAll('text')]
        .map((t) => ({ text: t.textContent, r: t.getBoundingClientRect() }))
        .filter(({ r }) => r.left < box.left || r.right > box.right || r.top < box.top || r.bottom > box.bottom)
        .map(({ text }) => text);
    });
    expect(outside).toEqual([]);
  });

  test('prints on white with the bars still filled', async ({ page }) => {
    await page.emulateMedia({ colorScheme: 'dark' });
    await open(page, 1280);
    await page.emulateMedia({ media: 'print', colorScheme: 'dark' });
    const style = await page.evaluate(() => {
      const fill = getComputedStyle(document.querySelector('[data-testid="domain-fill"]')!);
      const cardStyle = getComputedStyle(document.querySelector('[data-slot="card"]')!);
      return { fill: fill.backgroundColor, adjust: fill.printColorAdjust, card: cardStyle.backgroundColor, breakInside: cardStyle.breakInside };
    });
    expect(style.fill).not.toBe('rgba(0, 0, 0, 0)');
    expect(style).toMatchObject({ adjust: 'exact', card: 'rgb(255, 255, 255)', breakInside: 'avoid' });
    await expect(page.getByRole('button', { name: 'Print' })).toBeHidden();
  });
});
