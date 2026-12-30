import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, within } from '@testing-library/react';
import { renderWithProviders } from '../../test/renderWithProviders';
import ScorecardBody from './ScorecardBody';
import { twoLines } from '../../utils/twoLines';
import type { Scorecard, ScorecardDomain, ScorecardScore } from '../../types';

// recharts measures zero in jsdom, so the chart itself is checked in e2e/scorecard-layout.spec.ts.
vi.mock('./ScorecardRadar', () => ({ default: () => <div data-testid="scorecard-radar" /> }));

const wide = vi.hoisted(() => ({ value: true }));
vi.mock('../../hooks/useMediaQuery', () => ({ useMediaQuery: () => wide.value }));

const domain = (
  name: string, weight: number, ratedCount: number, criteriaCount: number, sum: number,
  status: ScorecardDomain['status'], gate = false,
): ScorecardDomain => ({
  name, weight, ratedCount, criteriaCount, average: sum / ratedCount, contribution: (sum / ratedCount / 5) * weight, status,
  gateMinAverage: gate ? 3 : null, gateLabel: null, gatePassed: gate ? true : null,
});

/** The design mockup's figures (docs/mockups/weighted-scorecard on the design branch), as the API returns them. */
const mockup: ScorecardScore = {
  score: 71.6, band: 'Hire', bandBeforeGates: null, gatesPassed: true, assessedWeight: 100, totalWeight: 100, hiringBar: 3, strongThreshold: 3.75,
  domains: [
    domain('Communication & Thinking Quality', 20, 7, 7, 29, 'Strong', true),
    domain('LLM / GenAI Fundamentals', 5, 4, 4, 16, 'Strong'),
    domain('Production AI & Agentic Systems', 20, 7, 8, 27, 'Strong', true),
    domain('AI-Assisted Development Practice', 20, 7, 7, 26, 'MeetsBar', true),
    domain('Backend, Data & Cloud Engineering', 10, 4, 4, 10, 'BelowBar'),
    domain('Security & Reliability', 10, 3, 4, 9, 'MeetsBar'),
    domain('Delivery, Ownership & Collaboration', 10, 5, 5, 16, 'MeetsBar'),
    domain('Problem Solving (live scenario)', 5, 3, 3, 10, 'MeetsBar'),
  ],
  bands: [
    { label: 'Strong Hire', minScore: 80, isGateFailureCap: false }, { label: 'Hire', minScore: 70, isGateFailureCap: false },
    { label: 'Lean Hire', minScore: 60, isGateFailureCap: true }, { label: 'Lean No Hire', minScore: 50, isGateFailureCap: false },
    { label: 'No Hire', minScore: 0, isGateFailureCap: false },
  ],
};

const card = (result: ScorecardScore | null, evaluation: Partial<Scorecard['evaluation']> = {}): Scorecard => ({
  interviewId: 1, candidateId: 2, candidateName: 'Sample Candidate', roleApplied: 'AI Engineer', scheduledAt: '2026-10-20T09:00:00Z',
  rubricName: 'AI rubric', isLegacy: result === null, result,
  evaluation: {
    id: 1, interviewerUserId: 5, interviewerName: 'F. Interviewer', generalAssessment: 'Precise communicator.', recommendation: 'Recommended',
    recommendationOther: null, overallRating: 4, isSubmitted: true, submittedAt: '2026-10-20T10:00:00Z',
    items: [{ criterionKey: 'CoreTechnicalCompetency', rating: 4, comment: 'Solid' }], ...evaluation,
  },
});

describe('ScorecardBody', () => {
  beforeEach(() => { wide.value = true; });

  it("shows the mockup's figures", () => {
    renderWithProviders(<ScorecardBody card={card(mockup)} />);
    expect(screen.getByTestId('overall-score')).toHaveTextContent('71.6 / 100');
    expect(screen.getByTestId('band')).toHaveTextContent('Hire');
    const rows = screen.getAllByTestId('domain-row');
    expect(rows.map((r) => /(\d\.\d\d)([\d.]+\/\d+)/.exec(r.textContent!)!.slice(1))).toEqual([
      ['4.14', '16.6/20'], ['4.00', '4.0/5'], ['3.86', '15.4/20'], ['3.71', '14.9/20'],
      ['2.50', '5.0/10'], ['3.00', '6.0/10'], ['3.20', '6.4/10'], ['3.33', '3.3/5'],
    ]);
    expect(within(rows[4]).getByText('Below bar')).toBeInTheDocument();
    expect(within(rows[2]).getByText(/7 of 8 rated/)).toBeInTheDocument();
    expect(screen.getAllByText('Pass')).toHaveLength(3);
  });

  it('puts the fill and the marker on one 0 to 5 scale', () => {
    renderWithProviders(<ScorecardBody card={card(mockup)} />);
    expect(screen.getAllByTestId('domain-fill')[4]).toHaveStyle({ width: '50%' });
    screen.getAllByTestId('hiring-bar').forEach((m) => expect(m).toHaveStyle({ left: '60%' }));
  });

  it('says in words why a failed gate lowered the band', () => {
    const domains = mockup.domains.map((d, i) => (i === 0 ? { ...d, gateLabel: 'Communication', gatePassed: false } : d));
    renderWithProviders(<ScorecardBody card={card({ ...mockup, domains, band: 'Lean Hire', bandBeforeGates: 'Hire', gatesPassed: false })} />);
    expect(screen.getByText(/The score alone would be Hire\. It is lowered because Communication did not/)).toBeInTheDocument();
    expect(screen.getByText('Fail')).toBeInTheDocument();
  });

  it('says how much of the rubric was covered, and does not call an unrated domain a failure', () => {
    const domains = [mockup.domains[1], { ...mockup.domains[0], ratedCount: 0, average: null, contribution: null, status: null, gatePassed: null }];
    renderWithProviders(<ScorecardBody card={card({ ...mockup, domains, assessedWeight: 5, totalWeight: 25, gatesPassed: null })} />);
    expect(screen.getByText(/Based on 5 of 25 weight points/)).toBeInTheDocument();
    expect(screen.getAllByText('Not rated')).toHaveLength(2);
    expect(screen.queryByText('Fail')).not.toBeInTheDocument();
  });

  it('lists the notes, treats no red flags as an answer, and drops the other empty panels', () => {
    renderWithProviders(<ScorecardBody card={card(mockup, { strengths: 'One\nTwo' })} />);
    expect(screen.getByText('One').closest('ul')!.children).toHaveLength(2);
    expect(screen.getByText('None observed')).toBeInTheDocument();
    expect(screen.queryByText('Next steps')).not.toBeInTheDocument();
    expect(screen.queryByText('Concerns')).not.toBeInTheDocument();
  });

  it('leaves the radar out on a narrow screen and when there are too few domains for a shape', () => {
    wide.value = false;
    const { unmount } = renderWithProviders(<ScorecardBody card={card(mockup)} />);
    expect(screen.queryByTestId('scorecard-radar')).not.toBeInTheDocument();
    expect(screen.getAllByTestId('domain-row')).toHaveLength(8);
    unmount();

    wide.value = true;
    renderWithProviders(<ScorecardBody card={card({ ...mockup, domains: mockup.domains.slice(0, 2) })} />);
    expect(screen.queryByTestId('scorecard-radar')).not.toBeInTheDocument();
  });

  it('shows an older evaluation as submitted, without a score', () => {
    renderWithProviders(<ScorecardBody card={card(null)} />);
    expect(screen.getByText(/predates weighted scoring/)).toBeInTheDocument();
    expect(screen.getByText('Solid')).toBeInTheDocument();
    expect(screen.queryByTestId('overall-score')).not.toBeInTheDocument();
  });
});

it.each([
  ['Security', ['Security']],
  ['Problem Solving', ['Problem', 'Solving']],
  ['Communication & Thinking Quality', ['Communication &', 'Thinking Quality']],
  ['Averyverylongsingleword', ['Averyverylongsingleword']],
])('twoLines splits %s near the middle', (name, expected) => expect(twoLines(name)).toEqual(expected));
