import { describe, it, expect, vi, afterEach } from 'vitest';
import { act, render, screen, waitFor } from '@testing-library/react';
import { queryKeys } from '@/queryKeys';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { ToastProvider } from '../components/ToastStack';
import CandidateDetailPage from './CandidateDetailPage';

// The page opens many small panels, each with its own request: they all find nothing unless a test says otherwise.
vi.mock('../services/api', async (importOriginal) =>
  Object.fromEntries(Object.keys(await importOriginal<object>()).map((name) => [name, vi.fn().mockResolvedValue([])])));
vi.mock('../auth/AuthContext', () => {
  const auth = { user: { id: 1, name: 'Admin', email: 'admin@test.com' }, canWriteCandidates: true, isAdminOrAbove: true, hasAnyRole: () => true };
  return { useAuth: () => auth, useOptionalAuth: () => auth };
});

import userEvent from '@testing-library/user-event';
import { getActiveRoleOptions, getCandidate, previewCvFile, updateCandidate } from '../services/api';
import type { CandidateDetail } from '../types';

afterEach(() => vi.clearAllMocks());

/**
 * Uses a QueryClient with global retry:3 so the test proves the per-query retry
 * override (not retry:false) is what prevents the 404 from being retried.
 */
function renderCandidate(id: number) {
  const qc = new QueryClient({
    defaultOptions: { queries: { retry: 3 }, mutations: { retry: false } },
  });
  const view = render(
    <QueryClientProvider client={qc}>
      <ToastProvider>
        <RouterProvider
          router={createMemoryRouter(
            [{ path: '/candidates/:id', element: <CandidateDetailPage /> }, { path: '*', element: <p>Another page</p> }],
            { initialEntries: [`/candidates/${id}`] },
          )}
        />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { ...view, client: qc };
}

describe('CandidateDetailPage — 404 handling', () => {
  it('shows the error state immediately without retrying on 404', async () => {
    vi.mocked(getCandidate).mockRejectedValue({
      isAxiosError: true,
      response: { status: 404 },
    });

    renderCandidate(999);

    // 2 s is well above the render time but far below the ~8-10 s backoff from 3 retries.
    await screen.findByText("Couldn't load this candidate", {}, { timeout: 2000 });
    expect(getCandidate).toHaveBeenCalledTimes(1);
  });
});

describe('CandidateDetailPage: failures say what went wrong (#287)', () => {
  const candidate = {
    id: 5, fullName: 'Jane Doe', email: 'jane@test.com', phone: null, currentTitle: null, relevantExperience: '3 Years',
    currentStatus: 'Uploaded', roleApplied: 'Backend', roleAppliedOptionId: 4, roleClosed: false, isReferred: false,
    skillOptions: [], statusHistory: [], educations: [], experiences: [],
    cvFiles: [{ id: 9, originalFileName: 'jane.pdf', fileType: 'PDF', fileSizeBytes: 10, uploadedAt: '2026-01-01T00:00:00Z' }],
    createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z',
  } as unknown as CandidateDetail;

  const open = async () => {
    vi.mocked(getCandidate).mockResolvedValue(candidate);
    vi.mocked(getActiveRoleOptions).mockResolvedValue([{ id: 4, name: 'Backend', isActive: true, endDate: '2099-01-01T00:00:00Z' }] as never);
    renderCandidate(5);
    await screen.findByRole('heading', { name: 'Jane Doe' });
  };
  const saveRefusedWith = async (status: number, data: string) => {
    vi.mocked(updateCandidate).mockRejectedValue({ isAxiosError: true, response: { status, data } });
    await open();
    await userEvent.click(screen.getByRole('button', { name: 'More actions for Jane Doe' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Edit profile' }));
    await userEvent.click(screen.getByRole('button', { name: /^Save/ }));
  };

  it('when the CV cannot be opened', async () => {
    vi.mocked(previewCvFile).mockRejectedValue(new Error('500'));
    await open();
    await userEvent.click(screen.getByTitle(/Preview original CV/));
    expect(await screen.findByText('Could not open the CV. Please try again.')).toBeInTheDocument();
  });

  it('next to the Email field when another candidate has the address', async () => {
    await saveRefusedWith(409, 'Another candidate already uses this email address.');

    const email = screen.getByLabelText(/^Email/);
    await waitFor(() => expect(email).toHaveAccessibleDescription('Another candidate already uses this email address.'));
    expect(email).toHaveFocus();
    await userEvent.type(email, 'x');
    expect(screen.queryByText('Another candidate already uses this email address.')).not.toBeInTheDocument();
  });

  it('in a message with the server\'s reason for anything else', async () => {
    await saveRefusedWith(400, "This job opening ('Backend') ended.");
    expect(await screen.findByText("This job opening ('Backend') ended.")).toBeInTheDocument();
  });
});

describe('CandidateDetailPage: a profile edit is not lost silently (#292)', () => {
  const candidate = {
    id: 5, fullName: 'Jane Doe', email: 'jane@test.com', relevantExperience: '3 Years', currentStatus: 'Uploaded', roleApplied: 'Backend',
    roleAppliedOptionId: 4, roleClosed: false, isReferred: false, skillOptions: [], statusHistory: [], educations: [], experiences: [], cvFiles: [],
    createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z',
  } as unknown as CandidateDetail;

  it('asks before leaving a changed form, survives a failed refresh, and does not ask about an unchanged one', async () => {
    vi.mocked(getCandidate).mockResolvedValue(candidate);
    vi.mocked(getActiveRoleOptions).mockResolvedValue([]);
    const { client } = renderCandidate(5);
    await userEvent.click(await screen.findByRole('button', { name: 'More actions for Jane Doe' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Edit profile' }));
    await userEvent.type(screen.getByLabelText(/^Email/), 'x');

    // Someone else's change arrives, then a refresh fails: neither may touch what is being typed.
    vi.mocked(getCandidate).mockResolvedValue({ ...candidate, email: 'new@test.com' });
    await act(async () => { await client.refetchQueries({ queryKey: queryKeys.candidates.detail(5) }); });
    client.setDefaultOptions({ queries: { retry: false } });
    vi.mocked(getCandidate).mockRejectedValue({ isAxiosError: true, response: { status: 500 } });
    void client.refetchQueries({ queryKey: queryKeys.candidates.detail(5) });
    expect(screen.getByLabelText(/^Email/)).toHaveValue('jane@test.comx');

    await userEvent.click(screen.getByRole('link', { name: /Back to candidates/ }));
    expect(screen.getByRole('dialog', { name: 'Leave without saving?' })).toHaveTextContent('Your changes to Jane Doe have not been saved.');
    await userEvent.click(screen.getByRole('button', { name: 'Stay' }));

    await userEvent.type(screen.getByLabelText(/^Email/), '{Backspace}');
    await userEvent.click(screen.getByRole('link', { name: /Back to candidates/ }));
    expect(screen.getByText('Another page')).toBeInTheDocument();
  });
});
