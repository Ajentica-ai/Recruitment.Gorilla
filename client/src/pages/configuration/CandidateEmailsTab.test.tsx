import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../../test/renderWithProviders';
import CandidateEmailsTab from './CandidateEmailsTab';
import { getCandidateEmailTemplates, saveCandidateEmailTemplate } from '../../services/api';
import type { CandidateEmailTemplate } from '../../types';

vi.mock('../../services/api', () => ({ getCandidateEmailTemplates: vi.fn(), saveCandidateEmailTemplate: vi.fn() }));

const template = (key: string, name: string): CandidateEmailTemplate => ({
  key, name, when: 'When it happens.', tags: ['candidate_name', 'role_title'], subject: `${name} subject`,
  body: 'Hi {{candidate_name}}', enabled: false, updatedAt: '2026-12-30T00:00:00Z',
});
const data = (deliveryWarning: string | null = null) => ({
  templates: [template('ApplicationReceived', 'Application received'), template('Rejection', 'Rejection'), template('InterviewCancelled', 'Interview cancelled')],
  deliveryWarning,
});

describe('CandidateEmailsTab', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCandidateEmailTemplates).mockResolvedValue(data());
  });

  it('previews the text live, inserts a detail, and leaves an unknown tag visible', async () => {
    renderWithProviders(<CandidateEmailsTab />);
    expect(await screen.findByTestId('preview-body')).toHaveTextContent('Hi Nadia Karim');

    await userEvent.click(screen.getByLabelText(/Message/));
    await userEvent.keyboard(' ');
    await userEvent.click(screen.getByRole('button', { name: 'role title' }));
    expect(screen.getByTestId('preview-body')).toHaveTextContent('Senior Backend Engineer');

    await userEvent.type(screen.getByLabelText(/Message/), ' {{{{salary}}');
    expect(screen.getByTestId('preview-body')).toHaveTextContent('{{salary}}');
  });

  it('saves the chosen template with its switch', async () => {
    vi.mocked(saveCandidateEmailTemplate).mockResolvedValue(data());
    renderWithProviders(<CandidateEmailsTab />);
    await userEvent.selectOptions(await screen.findByLabelText('Email'), 'Rejection');
    await userEvent.click(screen.getByRole('checkbox', { name: /by default/ }));
    await userEvent.click(screen.getByRole('button', { name: 'Save email' }));
    await waitFor(() =>
      expect(saveCandidateEmailTemplate).toHaveBeenCalledWith('Rejection', {
        subject: 'Rejection subject', body: 'Hi {{candidate_name}}', enabled: true,
      }),
    );
  });

  it('warns when candidates cannot be reached, and offers no switch for cancellations', async () => {
    vi.mocked(getCandidateEmailTemplates).mockResolvedValue(data('The Notification API only delivers to ajentica.ai.'));
    renderWithProviders(<CandidateEmailsTab />);
    expect(await screen.findByText(/only delivers to ajentica.ai/)).toBeInTheDocument();
    expect(screen.getByRole('checkbox')).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText('Email'), 'InterviewCancelled');
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
  });
});
