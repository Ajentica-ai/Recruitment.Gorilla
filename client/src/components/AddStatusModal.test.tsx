import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../test/renderWithProviders';
import AddStatusModal from './AddStatusModal';
import {
  addStatus,
  getNextStatusOptions,
  getAssignableUsers,
  getActiveInterviewTypes,
  getCandidateEmailOptions,
  getEvaluationShareOptions,
} from '../services/api';

vi.mock('../services/api', () => ({
  addStatus: vi.fn(),
  getCandidateEmailOptions: vi.fn().mockResolvedValue([]),
  getNextStatusOptions: vi.fn(),
  getAssignableUsers: vi.fn(),
  getActiveInterviewTypes: vi.fn(),
  getEvaluationShareOptions: vi.fn(),
}));

// Who is signed in decides whether a past interview time is allowed (#263). No provider means an Admin-like user.
const auth = vi.hoisted(() => ({ roles: null as string[] | null }));
vi.mock('../auth/AuthContext', () => ({
  useOptionalAuth: () =>
    auth.roles === null ? undefined : { hasAnyRole: (...want: string[]) => want.some((r) => auth.roles!.includes(r)) },
}));

describe('AddStatusModal', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    auth.roles = null;
    vi.mocked(getEvaluationShareOptions).mockResolvedValue({ interviews: [], users: [], earlierRoundsWithEvaluations: 0 });
    vi.mocked(getNextStatusOptions).mockResolvedValue([
      { id: 9, name: 'Recommended', sortOrder: 11, isInitial: false },
    ]);
    vi.mocked(getAssignableUsers).mockResolvedValue([]);
    vi.mocked(getCandidateEmailOptions).mockResolvedValue([]);
    vi.mocked(getActiveInterviewTypes).mockResolvedValue([]);
    vi.mocked(addStatus).mockResolvedValue({} as never);
  });

  it('invalidates the dashboard queries after a successful status change', async () => {
    // Regression test for RG-75: the dashboard's KPI tiles (e.g. "Recommended") are keyed off
    // Candidate.CurrentStatus, but this mutation never told them to refetch, so they went stale
    // after a status change until a hard reload.
    const user = userEvent.setup();
    const onAdded = vi.fn();
    const { queryClient } = renderWithProviders(
      <AddStatusModal
        candidateId={42}
        candidateName="Jane Doe"
        initialStatus="Recommended"
        show
        onHide={vi.fn()}
        onAdded={onAdded}
      />,
    );
    const invalidateSpy = vi.spyOn(queryClient, 'invalidateQueries');

    await screen.findByDisplayValue('Recommended');
    await user.click(screen.getByRole('button', { name: /save status/i }));

    await waitFor(() => expect(onAdded).toHaveBeenCalled());

    expect(invalidateSpy).toHaveBeenCalledWith({ queryKey: ['dashboard'] });
    // Unchanged behavior, kept as a guard against the fix accidentally dropping an existing key.
    expect(invalidateSpy).toHaveBeenCalledWith({ queryKey: ['candidates'] });
    expect(invalidateSpy).toHaveBeenCalledWith({ queryKey: ['candidate', 42] });
  });

  it('submits the status change with the expected payload', async () => {
    const user = userEvent.setup();
    renderWithProviders(
      <AddStatusModal
        candidateId={42}
        initialStatus="Recommended"
        show
        onHide={vi.fn()}
        onAdded={vi.fn()}
      />,
    );

    await screen.findByDisplayValue('Recommended');
    await user.click(screen.getByRole('button', { name: /save status/i }));

    await waitFor(() => {
      expect(addStatus).toHaveBeenCalledWith(42, expect.objectContaining({ status: 'Recommended' }));
    });
  });

  it("shows the server's reason when a status change is refused (#270)", async () => {
    vi.mocked(addStatus).mockRejectedValue({ response: { status: 400, data: 'Task details cannot be longer than 1000 characters.' } });
    renderWithProviders(<AddStatusModal candidateId={42} initialStatus="Recommended" show onHide={vi.fn()} onAdded={vi.fn()} />);

    await screen.findByDisplayValue('Recommended');
    await userEvent.click(screen.getByRole('button', { name: /save status/i }));

    expect(await screen.findByText('Task details cannot be longer than 1000 characters.')).toBeInTheDocument();
  });

  it('says so and refreshes the candidate when someone else changed the status first (#276)', async () => {
    const message = "This candidate's status has just changed. Check the current status and try again.";
    vi.mocked(addStatus).mockRejectedValue({ isAxiosError: true, response: { status: 409, data: message } });
    const { queryClient } = renderWithProviders(
      <AddStatusModal candidateId={42} initialStatus="Recommended" show onHide={vi.fn()} onAdded={vi.fn()} />,
    );
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');

    await screen.findByDisplayValue('Recommended');
    await userEvent.click(screen.getByRole('button', { name: /save status/i }));

    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['candidate', 42] });
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['status-options', 'next', 42] });
  });

  describe('emailing the candidate (#15)', () => {
    const options = (enabled: boolean) => [
      { key: 'StatusUpdate', name: 'Status update', enabled: false, statuses: [] },
      { key: 'Rejection', name: 'Rejection', enabled, statuses: ['Reject', 'Not Recommended'] },
    ];
    const box = () => screen.findByRole('checkbox', { name: /Email the candidate/ });
    const open = (status: string) =>
      renderWithProviders(<AddStatusModal candidateId={42} initialStatus={status} show onHide={vi.fn()} onAdded={vi.fn()} />);
    const save = async () => {
      await userEvent.click(screen.getByRole('button', { name: /save status/i }));
      await waitFor(() => expect(addStatus).toHaveBeenCalledTimes(1));
      return vi.mocked(addStatus).mock.calls[0][1];
    };

    beforeEach(() => {
      vi.mocked(getNextStatusOptions).mockResolvedValue([
        { id: 9, name: 'Recommended', sortOrder: 11, isInitial: false },
        { id: 11, name: 'Not Recommended', sortOrder: 13, isInitial: false },
      ]);
    });

    it('starts unticked and sends nothing while the template is off', async () => {
      vi.mocked(getCandidateEmailOptions).mockResolvedValue(options(false));
      open('Not Recommended');
      expect(await box()).not.toBeChecked();
      expect(await save()).toMatchObject({ emailCandidate: false });
    });

    it('starts ticked when an admin switched the template on, and can be unticked', async () => {
      vi.mocked(getCandidateEmailOptions).mockResolvedValue(options(true));
      open('Not Recommended');
      expect(await box()).toBeChecked();
      await userEvent.click(await box());
      expect(await save()).toMatchObject({ emailCandidate: false });
    });

    it('forgets the choice when another status is picked, so a tick never carries over to a rejection', async () => {
      vi.mocked(getCandidateEmailOptions).mockResolvedValue(options(false));
      open('Recommended');
      await userEvent.click(await box());
      expect(await box()).toBeChecked();
      await screen.findByRole('option', { name: 'Not Recommended' });
      await userEvent.selectOptions(screen.getByRole('combobox'), 'Not Recommended');
      expect(await box()).not.toBeChecked();
    });
  });

  describe('sharing earlier rounds when booking an interview (#187)', () => {
    const box = () => screen.findByRole('checkbox', { name: /Share earlier rounds/ });

    beforeEach(() => {
      vi.mocked(getAssignableUsers).mockResolvedValue([{ id: 11, name: 'Ivy Interviewer', email: 'ivy@test.local' }]);
    });

    const withEarlierRounds = (count: number) =>
      vi.mocked(getEvaluationShareOptions).mockResolvedValue({
        interviews: [], users: [], earlierRoundsWithEvaluations: count,
      });

    const renderBooking = (status = 'Interview Scheduled') =>
      renderWithProviders(
        <AddStatusModal candidateId={42} initialStatus={status} show onHide={vi.fn()} onAdded={vi.fn()} />,
      );

    /** Fills the required booking fields: a future date and one interviewer. */
    const fillBooking = async (container: HTMLElement) => {
      const date = container.ownerDocument.querySelector('input[type="date"]') as HTMLInputElement;
      fireEvent.change(date, { target: { value: '2031-06-01' } });
      fireEvent.focus(await screen.findByPlaceholderText('Search users to assign…'));
      fireEvent.mouseDown(await screen.findByRole('option', { name: /Ivy Interviewer/ }));
    };

    it('shows the box, unchecked, only when an earlier round has a submitted evaluation', async () => {
      withEarlierRounds(1);
      const { unmount } = renderBooking();
      expect(await box()).not.toBeChecked();
      unmount();

      withEarlierRounds(0);
      renderBooking();
      await screen.findByText(/Interview date\/time/);
      expect(screen.queryByRole('checkbox', { name: /Share earlier rounds/ })).not.toBeInTheDocument();
    });

    it('does not show it for any other status, and does not even ask', async () => {
      withEarlierRounds(3);
      renderBooking('Recommended');

      await screen.findByDisplayValue('Recommended');
      expect(screen.queryByRole('checkbox', { name: /Share earlier rounds/ })).not.toBeInTheDocument();
      expect(getEvaluationShareOptions).not.toHaveBeenCalled();
    });

    it('books without sharing by default, and with sharing once it is ticked', async () => {
      withEarlierRounds(1);
      const { container } = renderBooking();
      await box();
      await fillBooking(container);

      await userEvent.click(screen.getByRole('button', { name: /save status/i }));
      await waitFor(() => expect(addStatus).toHaveBeenCalledTimes(1));
      expect(vi.mocked(addStatus).mock.calls[0][1]).toMatchObject({
        status: 'Interview Scheduled', interviewerUserIds: [11], shareEarlierRoundsWithPanel: false,
      });
    });

    it('sends true when the recruiter ticks it', async () => {
      withEarlierRounds(1);
      const { container } = renderBooking();
      await userEvent.click(await box());
      await fillBooking(container);

      await userEvent.click(screen.getByRole('button', { name: /save status/i }));

      await waitFor(() => expect(addStatus).toHaveBeenCalledTimes(1));
      expect(vi.mocked(addStatus).mock.calls[0][1]).toMatchObject({ shareEarlierRoundsWithPanel: true });
    });
  });

  describe('booking an interview for a time in the past (#263)', () => {
    beforeEach(() => {
      vi.mocked(getAssignableUsers).mockResolvedValue([{ id: 11, name: 'Ivy Interviewer', email: 'ivy@test.local' }]);
    });

    const fillBooking = async (container: HTMLElement, date: string) => {
      const input = container.ownerDocument.querySelector('input[type="date"]') as HTMLInputElement;
      fireEvent.change(input, { target: { value: date } });
      fireEvent.focus(await screen.findByPlaceholderText('Search users to assign…'));
      fireEvent.mouseDown(await screen.findByRole('option', { name: /Ivy Interviewer/ }));
    };

    const open = () =>
      renderWithProviders(
        <AddStatusModal candidateId={42} initialStatus="Interview Scheduled" show onHide={vi.fn()} onAdded={vi.fn()} />,
      );

    it('refuses it for an Admin with the future-only message', async () => {
      auth.roles = ['Admin'];
      const { container } = open();
      await fillBooking(container, '2020-01-15');

      await userEvent.click(screen.getByRole('button', { name: /save status/i }));

      expect(await screen.findByText('Pick a time in the future.')).toBeInTheDocument();
      expect(addStatus).not.toHaveBeenCalled();
    });

    it.each([['Recruiter'], ['SuperAdmin']])('lets a %s do it with the note, once the comment gives a reason', async (role) => {
      auth.roles = [role];
      const { container } = open();
      await fillBooking(container, '2020-01-15');
      expect(screen.getByText('This time is in the past. Invites will not be sent.')).toBeInTheDocument();

      await userEvent.click(screen.getByRole('button', { name: /save status/i }));
      expect(await screen.findByText('A reason is required when the time is in the past.')).toBeInTheDocument();
      expect(addStatus).not.toHaveBeenCalled();

      await userEvent.type(screen.getByPlaceholderText(/why is this time in the past/i), 'Held by phone, entered late');
      await userEvent.click(screen.getByRole('button', { name: /save status/i }));

      await waitFor(() => expect(addStatus).toHaveBeenCalledTimes(1));
      expect(vi.mocked(addStatus).mock.calls[0][1]).toMatchObject({
        status: 'Interview Scheduled', comment: 'Held by phone, entered late',
      });
    });

    it('shows no note for a future time', async () => {
      auth.roles = ['Recruiter'];
      const { container } = open();
      await fillBooking(container, '2031-06-01');

      expect(screen.queryByText(/Invites will not be sent/)).not.toBeInTheDocument();
    });
  });
});
