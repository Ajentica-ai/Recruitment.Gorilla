import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import ScorecardPage from './ScorecardPage';
import { getScorecards } from '../services/api';

vi.mock('../services/api', () => ({ getScorecards: vi.fn(), getInterviewEvaluationRubric: vi.fn() }));
vi.mock('../components/scorecard/ScorecardBody', () => ({
  default: ({ card }: { card: { evaluation: { interviewerName: string } } }) => <p>Card of {card.evaluation.interviewerName}</p>,
}));
const auth = vi.hoisted(() => ({ canWriteCandidates: true }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => auth }));

const card = (userId: number, name: string) => ({
  interviewId: 7, candidateId: 3, candidateName: 'Ada', roleApplied: null, scheduledAt: '2026-10-20T09:00:00Z', rubricName: 'R', isLegacy: false,
  result: null, evaluation: { interviewerUserId: userId, interviewerName: name },
});
const open = (search = '', state?: object) =>
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={[{ pathname: '/interviews/7/scorecard', search, state }]}>
        <Routes><Route path="/interviews/:id/scorecard" element={<ScorecardPage />} /></Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );

describe('ScorecardPage', () => {
  beforeEach(() => {
    auth.canWriteCandidates = true;
    vi.mocked(getScorecards).mockResolvedValue([card(5, 'Ivy'), card(6, 'Omar')] as never);
  });

  it('opens the linked interviewer and switches between them', async () => {
    open('?by=6');
    expect(await screen.findByText('Card of Omar')).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText('Interviewer'), 'Ivy');
    expect(screen.getByText('Card of Ivy')).toBeInTheDocument();
  });

  it('goes back to where it was opened from, else to a page the reader can open', async () => {
    const { unmount } = open('', { from: '/shared/candidates/3/evaluations' });
    expect(await screen.findByRole('link', { name: 'Back' })).toHaveAttribute('href', '/shared/candidates/3/evaluations');
    unmount();
    const second = open();
    expect(await screen.findByRole('link', { name: 'Back' })).toHaveAttribute('href', '/candidates/3/evaluations');
    second.unmount();
    auth.canWriteCandidates = false;
    open();
    expect(await screen.findByRole('link', { name: 'Back' })).toHaveAttribute('href', '/interviews/7');
  });

  it('is an empty state, not an error, when there is nothing for this reader', async () => {
    vi.mocked(getScorecards).mockRejectedValue({ isAxiosError: true, response: { status: 404 } });
    open();
    expect(await screen.findByText('No scorecard to show')).toBeInTheDocument();
  });
});
