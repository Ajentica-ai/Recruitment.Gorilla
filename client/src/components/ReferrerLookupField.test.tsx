import { useState } from 'react';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../test/renderWithProviders';
import ReferrerLookupField, { type Referrer } from './ReferrerLookupField';
import { getReferrer, searchReferrers } from '../services/api';
import type { ReferrerOption, ReferrerOptions } from '../types';

vi.mock('../services/api', () => ({ searchReferrers: vi.fn(), getReferrer: vi.fn() }));

const nusrat: ReferrerOption = {
  employeeId: 'AJ-1', fullName: 'Nusrat Jahan', workEmail: 'nusrat@ajentica.ai', jobTitle: 'Engineer', department: 'Eng', isActive: true,
};
const found = (...items: ReferrerOption[]): ReferrerOptions => ({ available: true, reason: null, items, truncated: false });
const no = (reason: 'not_configured' | 'unavailable' | 'invalid_query'): ReferrerOptions => ({ available: false, reason, items: [], truncated: false });

/** Our API's answers: the free "is there a directory?" question, then whatever a search returns. */
const directory = (search: (q: string) => ReferrerOptions) =>
  vi.mocked(searchReferrers).mockImplementation(async (q) => (q === '' ? no('invalid_query') : search(q)));

const EMPTY: Referrer = { name: '', email: '', employeeId: '' };
const seen = vi.fn();
function Harness({ initial = EMPTY }: { initial?: Referrer }) {
  const [value, setValue] = useState(initial);
  return <ReferrerLookupField value={value} onChange={(v) => { seen(v); setValue(v); }} />;
}
const open = (initial?: Referrer) => renderWithProviders(<Harness initial={initial} />);
const searchBox = () => screen.findByRole('combobox');
const nameInput = () => screen.findByLabelText(/Referrer name/);
const searches = () => vi.mocked(searchReferrers).mock.calls.map(([q]) => q).filter(Boolean);

describe('ReferrerLookupField', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getReferrer).mockResolvedValue(found());
  });

  it('is the three plain inputs, with no hint of a directory, when none is set up', async () => {
    vi.mocked(searchReferrers).mockResolvedValue(no('not_configured'));
    open();
    await userEvent.type(await nameInput(), 'Rafi');
    expect(seen).toHaveBeenLastCalledWith({ name: 'Rafi', email: '', employeeId: '' });
    expect(screen.queryByText(/directory|search/i)).not.toBeInTheDocument();
    expect(searches()).toEqual([]);
  });

  it('is the plain inputs when our own API fails', async () => {
    vi.mocked(searchReferrers).mockRejectedValue(new Error('500'));
    open();
    expect(await nameInput()).toBeInTheDocument();
    expect(screen.queryByText(/directory/i)).not.toBeInTheDocument();
  });

  it('fills name, email and employee id together from one pick', async () => {
    directory(() => found(nusrat));
    open();
    await userEvent.type(await searchBox(), 'nus');
    fireEvent.mouseDown(await screen.findByRole('option', { name: /Nusrat Jahan/ }));

    expect(seen).toHaveBeenLastCalledWith({ name: 'Nusrat Jahan', email: 'nusrat@ajentica.ai', employeeId: 'AJ-1' });
    expect(await screen.findByText('nusrat@ajentica.ai · AJ-1 · Engineer')).toBeInTheDocument();
    expect(getReferrer).not.toHaveBeenCalled(); // the pick is already known
  });

  it('asks once after typing stops, and never for a single character', async () => {
    directory(() => found(nusrat));
    open();
    await userEvent.type(await searchBox(), 'n');
    await new Promise((r) => setTimeout(r, 400));
    expect(searches()).toEqual([]);

    await userEvent.type(await searchBox(), 'usrat');
    await screen.findByRole('option', { name: /Nusrat/ });
    expect(searches()).toEqual(['nusrat']);
  });

  it('shows a match the local filter would have hidden', async () => {
    directory(() => found(nusrat));
    open();
    await userEvent.type(await searchBox(), 'nushrat');
    expect(await screen.findByRole('option', { name: /Nusrat Jahan/ })).toBeInTheDocument();
  });

  it('is not a dead end when nobody matches: what was typed becomes the name', async () => {
    directory(() => found());
    open();
    await userEvent.type(await searchBox(), 'Contractor Kim');
    expect(await screen.findByText('No matching employee')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Enter manually' }));
    expect(await nameInput()).toHaveValue('Contractor Kim');
  });

  it('hands over to the inputs with a hint, keeping what was typed, when the directory is down', async () => {
    directory(() => no('unavailable'));
    open();
    await userEvent.type(await searchBox(), 'nusrat');
    expect(await nameInput()).toHaveValue('nusrat');
    expect(screen.getByText(/Employee directory is unavailable/)).toBeInTheDocument();
  });

  it('keeps the last results on screen when the directory goes down mid-typing', async () => {
    directory((q) => (q === 'nus' ? found(nusrat) : no('unavailable')));
    open();
    await userEvent.type(await searchBox(), 'nus');
    await screen.findByRole('option', { name: /Nusrat/ });
    await userEvent.type(await searchBox(), 'r');
    expect(await screen.findByText(/Employee directory is unavailable/)).toBeInTheDocument();
    expect(screen.getByRole('option', { name: /Nusrat/ })).toBeInTheDocument();
  });

  it('clears only the employee id when switching a picked employee to manual', async () => {
    directory(() => found(nusrat));
    vi.mocked(getReferrer).mockResolvedValue(found(nusrat));
    open({ name: 'Nusrat Jahan', email: 'nusrat@ajentica.ai', employeeId: 'AJ-1' });
    await userEvent.click(await screen.findByRole('button', { name: 'Enter manually' }));
    expect(seen).toHaveBeenLastCalledWith({ name: 'Nusrat Jahan', email: 'nusrat@ajentica.ai', employeeId: '' });
    expect(await nameInput()).toHaveValue('Nusrat Jahan');
  });

  it('shows a stored referrer who has left, with a badge', async () => {
    directory(() => found());
    vi.mocked(getReferrer).mockResolvedValue(found({ ...nusrat, isActive: false }));
    open({ name: 'Nusrat Jahan', email: 'nusrat@ajentica.ai', employeeId: 'AJ-1' });
    expect(await screen.findByText('No longer at Ajentica')).toBeInTheDocument();
  });

  it.each([
    ['an id the directory does not know', { name: 'Old Name', email: 'o@x.co', employeeId: '42' }],
    ['a referrer typed by hand', { name: 'Old Name', email: 'o@x.co', employeeId: '' }],
  ])('opens %s in the inputs, unchanged', async (_, stored) => {
    directory(() => found());
    open(stored);
    expect(await screen.findByRole('button', { name: 'Search employees instead' })).toBeInTheDocument();
    expect(await nameInput()).toHaveValue('Old Name');
    expect(screen.getByLabelText('Employee ID')).toHaveValue(stored.employeeId);
    expect(seen).not.toHaveBeenCalled();
  });

  it('does not swap the inputs away under someone who is already typing', async () => {
    let answer!: (v: ReferrerOptions) => void;
    vi.mocked(getReferrer).mockReturnValue(new Promise((r) => { answer = r; }));
    directory(() => found());
    open({ name: 'Nusrat', email: 'n@x.co', employeeId: 'AJ-1' });
    await screen.findByRole('button', { name: 'Search employees instead' });
    await userEvent.type(await nameInput(), ' J');
    answer(found(nusrat));
    await waitFor(() => expect(getReferrer).toHaveBeenCalled());
    await new Promise((r) => setTimeout(r, 50));
    expect(await nameInput()).toHaveValue('Nusrat J');
  });
});
