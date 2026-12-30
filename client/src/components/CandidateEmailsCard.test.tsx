import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../test/renderWithProviders';
import CandidateEmailsCard from './CandidateEmailsCard';
import {
  getCandidateEmailDraft,
  getCandidateEmailOptions,
  getCandidateEmails,
  resendCandidateEmail,
  sendCandidateEmail,
} from '../services/api';
import type { CandidateEmail } from '../types';

vi.mock('../services/api', () => ({
  getCandidateEmailDraft: vi.fn(),
  getCandidateEmailOptions: vi.fn(),
  getCandidateEmails: vi.fn(),
  resendCandidateEmail: vi.fn(),
  sendCandidateEmail: vi.fn(),
}));

const email = (over: Partial<CandidateEmail> = {}): CandidateEmail => ({
  id: 1, templateKey: 'Rejection', templateName: 'Rejection', toEmail: 'ada@example.com', subject: 'Your application',
  body: 'Thank you <b>Ada</b>', status: 'Sent', sentByName: 'Rafi', createdAt: '2026-12-30T08:00:00Z', sentAt: '2026-12-30T08:00:05Z',
  canResend: false, ...over,
});

const open = () => renderWithProviders(<CandidateEmailsCard candidateId={5} email="ada@example.com" />);

describe('CandidateEmailsCard', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCandidateEmails).mockResolvedValue([]);
    vi.mocked(getCandidateEmailOptions).mockResolvedValue([
      { key: 'StatusUpdate', name: 'Status update', enabled: false, statuses: [] },
      { key: 'InterviewCancelled', name: 'Interview cancelled', enabled: false, statuses: [] },
    ]);
  });

  it('shows the status, and the text on demand as plain text', async () => {
    vi.mocked(getCandidateEmails).mockResolvedValue([email()]);
    open();
    expect(await screen.findByText('Sent')).toBeInTheDocument();
    expect(screen.queryByText(/Thank you/)).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Your application' }));
    expect(screen.getByText(/Thank you <b>Ada<\/b>/)).toBeInTheDocument();
  });

  it('offers to send again only what the server allows', async () => {
    vi.mocked(getCandidateEmails).mockResolvedValue([
      email({ id: 2, status: 'Failed', canResend: true }),
      email({ id: 1, status: 'Failed', canResend: false }),
    ]);
    vi.mocked(resendCandidateEmail).mockResolvedValue([email({ id: 2, status: 'Pending' })]);
    open();
    await userEvent.click(await screen.findByRole('button', { name: 'Send again' }));
    expect(resendCandidateEmail).toHaveBeenCalledWith(5, 2);
    expect(await screen.findByText('Waiting to send')).toBeInTheDocument();
  });

  it('fills a template, lets it be edited, and sends the edited text', async () => {
    vi.mocked(getCandidateEmailDraft).mockResolvedValue({ subject: 'Update', body: 'Hi Ada' });
    vi.mocked(sendCandidateEmail).mockResolvedValue([email({ subject: 'Update' })]);
    open();
    await userEvent.click(await screen.findByRole('button', { name: 'Write email' }));
    expect(screen.getByRole('button', { name: 'Send email' })).toBeDisabled();

    await screen.findByRole('option', { name: 'Status update' });
    expect(screen.queryByRole('option', { name: 'Interview cancelled' })).not.toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText('Start from'), 'StatusUpdate');
    await waitFor(() => expect(screen.getByLabelText(/Message/)).toHaveValue('Hi Ada'));
    await userEvent.type(screen.getByLabelText(/Message/), ', edited');
    await userEvent.click(screen.getByRole('button', { name: 'Send email' }));

    await waitFor(() =>
      expect(sendCandidateEmail).toHaveBeenCalledWith(5, { templateKey: 'StatusUpdate', subject: 'Update', body: 'Hi Ada, edited' }),
    );
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Send email' })).not.toBeInTheDocument());
  });

  it("shows the server's reason and keeps the text when sending is refused", async () => {
    vi.mocked(sendCandidateEmail).mockRejectedValue({ response: { data: { message: 'This candidate has no valid email address.' } } });
    open();
    await userEvent.click(await screen.findByRole('button', { name: 'Write email' }));
    await userEvent.type(screen.getByLabelText(/Subject/), 'Hello');
    await userEvent.type(screen.getByLabelText(/Message/), 'Text');
    await userEvent.click(screen.getByRole('button', { name: 'Send email' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('no valid email address');
    expect(screen.getByLabelText(/Message/)).toHaveValue('Text');
  });
});
