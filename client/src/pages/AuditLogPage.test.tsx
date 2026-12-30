import { describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../test/renderWithProviders';
import AuditLogPage from './AuditLogPage';
import { getAuditLog } from '../services/api';

vi.mock('../services/api', () => ({
  getAuditLog: vi.fn().mockResolvedValue({ items: [], totalCount: 0, page: 1, pageSize: 50 }),
}));

describe('AuditLogPage filters (#279)', () => {
  it('suggests the CV and draft actions and filters by one', async () => {
    const { container } = renderWithProviders(<AuditLogPage />);
    const field = screen.getByLabelText('Action contains');
    const suggestions = [...container.querySelectorAll(`#${field.getAttribute('list')} option`)].map((o) => o.getAttribute('value'));
    expect(suggestions).toEqual(expect.arrayContaining(['Candidate.CvDownloaded', 'Candidate.CvPreviewed', 'CandidateDraft.Updated', 'CandidateDraft.Discarded']));

    await userEvent.type(field, 'Candidate.CvDownloaded');
    await userEvent.click(screen.getByRole('button', { name: 'Filter' }));

    await waitFor(() => expect(getAuditLog).toHaveBeenLastCalledWith(expect.objectContaining({ action: 'Candidate.CvDownloaded' })));
  });
});
