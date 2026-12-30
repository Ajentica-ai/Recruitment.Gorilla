import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../test/renderWithProviders';
import UsersPage from './UsersPage';
import type { UserListItem } from '../types';

vi.mock('../services/api', () => ({
  getUsers: vi.fn(),
  createUser: vi.fn(),
  updateUser: vi.fn(),
  resetUserPassword: vi.fn(),
}));
import { getUsers, updateUser, resetUserPassword } from '../services/api';

const user: UserListItem = {
  id: 1, name: 'Ada Lovelace', email: 'ada@test.com', roles: ['Admin'], isActive: true,
  mustChangePassword: false, createdAt: '2026-01-01T00:00:00Z', lastLoginAt: null,
};

describe('UsersPage dialogs', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getUsers).mockResolvedValue([user]);
  });

  const openRowAction = async (action: string) => {
    const ue = userEvent.setup();
    renderWithProviders(<UsersPage />);
    await ue.click(await screen.findByRole('button', { name: 'Actions for Ada Lovelace' }));
    await ue.click(await screen.findByRole('menuitem', { name: action }));
    return ue;
  };

  it('Cancel on the Edit user form closes it without saving or toasting', async () => {
    const ue = await openRowAction('Edit user');
    await screen.findByText('Edit user', { selector: '[data-slot="dialog-title"], h2' });

    await ue.click(screen.getByRole('button', { name: 'Cancel' }));

    expect(updateUser).not.toHaveBeenCalled();
    expect(screen.queryByText('User updated.')).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('Cancel on the Reset password form closes it without resetting', async () => {
    const ue = await openRowAction('Reset password');
    await screen.findByText('Reset password', { selector: '[data-slot="dialog-title"], h2' });
    await ue.keyboard('longenough1'); // the password field is auto-focused
    // Cancel must not submit the form. The API call itself is not a reliable signal here, because
    // closing the dialog clears the reset target before the mutation function runs.
    const onSubmit = vi.fn((e: Event) => e.preventDefault());
    document.addEventListener('submit', onSubmit);

    await ue.click(screen.getByRole('button', { name: 'Cancel' }));
    document.removeEventListener('submit', onSubmit);

    expect(onSubmit).not.toHaveBeenCalled();
    expect(resetUserPassword).not.toHaveBeenCalled();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });
});

describe('UsersPage table', () => {
  it('left-aligns every data column header so it lines up with its cells', async () => {
    vi.mocked(getUsers).mockResolvedValue([user]);
    renderWithProviders(<UsersPage />);
    await screen.findByText('Ada Lovelace');

    for (const name of ['Name', 'Email', 'Roles', 'Status', 'Last login']) {
      expect(screen.getByRole('columnheader', { name })).toHaveClass('text-left');
    }
  });
});

describe('UsersPage when the list cannot be loaded (#287)', () => {
  it('says so and offers a retry instead of "No users yet"', async () => {
    vi.clearAllMocks();
    vi.mocked(getUsers).mockRejectedValueOnce(new Error('500')).mockResolvedValue([user]);
    renderWithProviders(<UsersPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't load the users");
    expect(screen.queryByText('No users yet')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('Ada Lovelace')).toBeInTheDocument();
  });
});

describe('UsersPage deactivation (#294)', () => {
  const choose = async (shown: UserListItem, action: string) => {
    vi.clearAllMocks();
    vi.mocked(getUsers).mockResolvedValue([shown]);
    renderWithProviders(<UsersPage />);
    await userEvent.click(await screen.findByRole('button', { name: 'Actions for Ada Lovelace' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: action }));
  };

  it('asks first, shows a refusal in the dialog, and deactivates only after a yes', async () => {
    vi.mocked(updateUser).mockReset();
    await choose(user, 'Deactivate');
    const dialog = await screen.findByRole('dialog', { name: 'Deactivate user?' });
    expect(dialog).toHaveTextContent('Ada Lovelace is signed out on every device');
    expect(updateUser).not.toHaveBeenCalled();

    vi.mocked(updateUser).mockRejectedValueOnce({ isAxiosError: true, response: { status: 400, data: { message: 'The last Super Admin.' } } });
    await userEvent.click(screen.getByRole('button', { name: 'Deactivate' }));
    expect(await screen.findByText('The last Super Admin.')).toBeInTheDocument();

    vi.mocked(updateUser).mockResolvedValue({ ...user, isActive: false });
    await userEvent.click(screen.getByRole('button', { name: 'Deactivate' }));
    expect(await screen.findByText('User deactivated.')).toBeInTheDocument();
    expect(updateUser).toHaveBeenLastCalledWith(1, { name: 'Ada Lovelace', roles: ['Admin'], isActive: false });
  });

  it('does not ask before activating someone again', async () => {
    vi.mocked(updateUser).mockResolvedValue(user);
    await choose({ ...user, isActive: false }, 'Activate');
    expect(await screen.findByText('User activated.')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });
});
