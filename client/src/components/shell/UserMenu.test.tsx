import { afterEach, expect, it, vi } from 'vitest';
import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { atRisk } from '@/lib/unsavedWork';
import { renderWithProviders } from '@/test/renderWithProviders';
import UserMenu from './UserMenu';

const logout = vi.hoisted(() => vi.fn().mockResolvedValue(undefined));
vi.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 1, name: 'Ada', email: 'ada@test.com', roles: [] }, logout }) }));

afterEach(() => {
  atRisk.clear();
  logout.mockClear();
});

const signOut = async () => {
  await userEvent.click(screen.getByRole('button', { name: 'Account: Ada' }));
  await userEvent.click(await screen.findByRole('menuitem', { name: 'Sign out' }));
};

it('signs out at once when nothing would be lost', async () => {
  renderWithProviders(<UserMenu />);
  await signOut();
  expect(logout).toHaveBeenCalledTimes(1);
});

it('asks first when work would be lost, and leaves the page usable (#292)', async () => {
  renderWithProviders(<UserMenu />);
  act(() => void atRisk.set('form', { title: 'Leave without saving?', message: 'Not saved.', leaveLabel: 'Leave' }));
  await signOut();
  await userEvent.click(await screen.findByRole('button', { name: 'Stay' }));
  expect(logout).not.toHaveBeenCalled();
  await waitFor(() => expect(document.body.style.pointerEvents).not.toBe('none'));

  await signOut();
  await userEvent.click(await screen.findByRole('button', { name: 'Leave' }));
  expect(logout).toHaveBeenCalledTimes(1);
});
