import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import CvPreviewDialog from './CvPreviewDialog';
import { renderWithProviders } from '../test/renderWithProviders';
import { downloadCvFile, getCvText } from '../services/api';

vi.mock('../services/api', () => ({ downloadCvFile: vi.fn(), getCvText: vi.fn() }));

const preview = { url: 'blob:cv', contentType: 'application/pdf', fileName: 'jane.pdf', fileId: 9 };

describe('CvPreviewDialog download', () => {
  beforeEach(() => vi.clearAllMocks());

  it('downloads through the candidate endpoint by default', async () => {
    render(<CvPreviewDialog candidateId={42} preview={preview} onClose={vi.fn()} />);

    await userEvent.click(screen.getAllByRole('button', { name: /Download/ })[0]);

    expect(downloadCvFile).toHaveBeenCalledWith(42, 9, false);
  });

  it('downloads through the grant-checked shared endpoint in shared mode', async () => {
    render(<CvPreviewDialog candidateId={42} preview={preview} onClose={vi.fn()} shared />);

    await userEvent.click(screen.getAllByRole('button', { name: /Download/ })[0]);

    expect(downloadCvFile).toHaveBeenCalledWith(42, 9, true);
  });
});

describe('CvPreviewDialog text view (#14)', () => {
  beforeEach(() => vi.clearAllMocks());
  const open = (search?: string, shared = false) =>
    renderWithProviders(
      <CvPreviewDialog candidateId={42} preview={preview} onClose={vi.fn()} search={search} shared={shared} />,
    );
  const marks = () => [...document.querySelectorAll('mark')].map((m) => m.textContent);

  it('opens on the text with the searched terms marked, and steps through them', async () => {
    vi.mocked(getCvText).mockResolvedValue({ text: 'React developer. Built react apps.' });
    open('react');

    expect(await screen.findByText('Match 1 of 2 for react')).toBeInTheDocument();
    expect(getCvText).toHaveBeenCalledWith(42, 9);
    expect(marks()).toEqual(['React', 'react']);

    await userEvent.click(screen.getByRole('button', { name: 'Next match' }));
    expect(screen.getByText('Match 2 of 2 for react')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Next match' }));
    expect(screen.getByText('Match 1 of 2 for react')).toBeInTheDocument();
  });

  it('opens on the document without a search, and does not fetch the text until asked', async () => {
    vi.mocked(getCvText).mockResolvedValue({ text: 'Plain text' });
    open();

    expect(screen.getByTitle('Preview of jane.pdf')).toBeInTheDocument();
    expect(getCvText).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole('radio', { name: 'Text' }));
    expect(await screen.findByText('Plain text')).toBeInTheDocument();
  });

  it.each([null, ''])('says so when the file has no text (%s)', async (text) => {
    vi.mocked(getCvText).mockResolvedValue({ text });
    open('react');
    expect(await screen.findByText(/No text could be read/)).toBeInTheDocument();
  });

  it('says when the CV matched on something other than its text', async () => {
    vi.mocked(getCvText).mockResolvedValue({ text: 'Vue developer' });
    open('react');
    expect(await screen.findByText("No matches for react in this CV's text")).toBeInTheDocument();
  });

  it('offers no text view to a grantee, who cannot reach the endpoint', () => {
    open('react', true);
    expect(screen.getByTitle('Preview of jane.pdf')).toBeInTheDocument();
    expect(screen.queryByRole('radio', { name: 'Text' })).not.toBeInTheDocument();
  });
});
