import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../../test/renderWithProviders';
import HrDirectorySettingsTab from './HrDirectorySettingsTab';
import { getHrDirectorySettings, saveHrDirectorySettings, testHrDirectory } from '../../services/api';

vi.mock('../../services/api', () => ({ getHrDirectorySettings: vi.fn(), saveHrDirectorySettings: vi.fn(), testHrDirectory: vi.fn() }));

const settings = { enabled: false, baseUrl: 'https://hr.test', apiKeySet: true, configFallback: false, updatedAt: null };

describe('HrDirectorySettingsTab', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getHrDirectorySettings).mockResolvedValue(settings);
  });

  it('keeps the stored key when the field is left blank', async () => {
    vi.mocked(saveHrDirectorySettings).mockResolvedValue({ ...settings, enabled: true });
    renderWithProviders(<HrDirectorySettingsTab />);
    await userEvent.click(await screen.findByRole('checkbox'));
    await userEvent.click(screen.getByRole('button', { name: 'Save settings' }));
    await waitFor(() =>
      expect(saveHrDirectorySettings).toHaveBeenCalledWith({ enabled: true, baseUrl: 'https://hr.test', apiKey: null }),
    );
    expect(await screen.findByText('On')).toBeInTheDocument();
  });

  it("shows the server's reason when a save is refused", async () => {
    vi.mocked(saveHrDirectorySettings).mockRejectedValue({ response: { data: { message: 'Enter the API key again.' } } });
    renderWithProviders(<HrDirectorySettingsTab />);
    await userEvent.click(await screen.findByRole('button', { name: 'Save settings' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter the API key again.');
  });

  it.each([
    [{ ok: true, error: null }, 'The directory answered.'],
    [{ ok: false, error: 'The directory did not accept the API key (401).' }, /did not accept the API key/],
  ])('reports the test result', async (result, text) => {
    vi.mocked(testHrDirectory).mockResolvedValue(result);
    renderWithProviders(<HrDirectorySettingsTab />);
    await userEvent.click(await screen.findByRole('button', { name: 'Test saved connection' }));
    expect(await screen.findByText(text)).toBeInTheDocument();
  });
});
