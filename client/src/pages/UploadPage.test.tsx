import { act, screen } from '@testing-library/react';
import { atRisk } from '@/lib/unsavedWork';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { renderWithProviders } from '../test/renderWithProviders';
import UploadPage from './UploadPage';

let isAdminOrAbove = false;

vi.mock('../auth/AuthContext', () => ({
  useAuth: () => ({ isAdminOrAbove }),
}));

vi.mock('../components/BulkUploader', () => ({ default: () => <div>CV uploader</div> }));
vi.mock('../components/JsonImporter', () => ({ default: () => <div>JSON importer</div> }));
vi.mock('../components/drafts/DraftReviewWorkspace', () => ({ default: () => null }));
vi.mock('../services/api', () => ({
  getCandidateDrafts: vi.fn().mockResolvedValue({ totalPending: 0 }),
}));

describe('UploadPage intake switch', () => {
  it('lets an Admin (or Super Admin) switch to the JSON importer', async () => {
    isAdminOrAbove = true;
    renderWithProviders(<UploadPage />);

    expect(screen.getByText('CV uploader')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('radio', { name: /JSON \+ CVs/ }));
    expect(screen.getByText('JSON importer')).toBeInTheDocument();
  });

  it('shows no switch and only the CV uploader to a Recruiter', () => {
    isAdminOrAbove = false;
    renderWithProviders(<UploadPage />);

    expect(screen.queryByRole('radio', { name: /JSON \+ CVs/ })).not.toBeInTheDocument();
    expect(screen.getByText('CV uploader')).toBeInTheDocument();
    expect(screen.queryByText('JSON importer')).not.toBeInTheDocument();
  });
});

it('UploadPage asks before a tab takes unfinished work off the screen (#292)', async () => {
  isAdminOrAbove = true;
  renderWithProviders(<UploadPage />);
  act(() => void atRisk.set('upload', { title: 'Leave while CVs are uploading?', message: '3 files still uploading.', leaveLabel: 'Leave' }));

  await userEvent.click(screen.getByRole('button', { name: /Upload & Intake/ })); // already open: nothing to ask
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

  await userEvent.click(screen.getByRole('button', { name: /Review/ }));
  expect(screen.getByRole('dialog', { name: 'Leave while CVs are uploading?' })).toHaveTextContent('3 files still uploading.');
  await userEvent.click(screen.getByRole('button', { name: 'Stay' }));
  expect(screen.getByText('CV uploader')).toBeInTheDocument();

  await userEvent.click(screen.getByRole('button', { name: /Review/ }));
  await userEvent.click(screen.getByRole('button', { name: 'Leave' }));
  expect(screen.queryByText('CV uploader')).not.toBeInTheDocument();
  atRisk.clear();
});
