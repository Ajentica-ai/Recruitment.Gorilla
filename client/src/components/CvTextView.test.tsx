import { act, screen } from '@testing-library/react';
import { focusManager, onlineManager } from '@tanstack/react-query';
import { expect, it, vi } from 'vitest';
import { renderWithProviders } from '../test/renderWithProviders';
import { getCvText } from '../services/api';
import CvTextView from './CvTextView';

vi.mock('../services/api', () => ({ getCvText: vi.fn().mockResolvedValue({ text: 'Ten years of Go' }) }));

it('asks for the text once per opening, however often the browser tab is left (#279)', async () => {
  renderWithProviders(<CvTextView candidateId={1} fileId={2} />);
  await screen.findByText('Ten years of Go');

  await act(async () => {
    for (let i = 0; i < 3; i++) {
      focusManager.setFocused(false);
      focusManager.setFocused(true);
      onlineManager.setOnline(false);
      onlineManager.setOnline(true);
      await Promise.resolve();
    }
  });
  focusManager.setFocused(undefined);

  expect(getCvText).toHaveBeenCalledTimes(1);
});
