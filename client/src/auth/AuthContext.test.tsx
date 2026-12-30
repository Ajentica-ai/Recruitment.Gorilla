import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { AuthProvider, useAuth } from './AuthContext';
import type { Role } from '../types';

// No network: the provider calls refreshSession() on mount.
vi.mock('../services/api', () => ({
  refreshSession: vi.fn(),
  login: vi.fn(),
  logout: vi.fn(),
}));
import { login, logout, refreshSession } from '../services/api';
import { queryClient } from '../queryClient';
import { onSessionEnd } from '../services/session';
import userEvent from '@testing-library/user-event';

function Flags() {
  const { isSuperAdmin, isAdminOrAbove, canWriteCandidates, isInterviewerOnly, loading } = useAuth();
  return (
    <div>
      <span data-testid="loading">{String(loading)}</span>
      <span data-testid="super">{String(isSuperAdmin)}</span>
      <span data-testid="admin">{String(isAdminOrAbove)}</span>
      <span data-testid="write">{String(canWriteCandidates)}</span>
      <span data-testid="intonly">{String(isInterviewerOnly)}</span>
    </div>
  );
}

async function renderWithRoles(roles: Role[] | null) {
  vi.mocked(refreshSession).mockResolvedValue(
    roles === null
      ? null
      : { token: 't', userId: 1, name: 'Test', email: 'test@x.io', roles, mustChangePassword: false, expiresAt: '' },
  );
  render(
    <AuthProvider>
      <Flags />
    </AuthProvider>,
  );
  await waitFor(() => expect(screen.getByTestId('loading').textContent).toBe('false'));
}

const flag = (id: string) => screen.getByTestId(id).textContent;

describe('AuthContext role derivation', () => {
  beforeEach(() => vi.clearAllMocks());

  it('SuperAdmin: super + admin-or-above + write, not interviewer-only', async () => {
    await renderWithRoles(['SuperAdmin']);
    expect(flag('super')).toBe('true');
    expect(flag('admin')).toBe('true');
    expect(flag('write')).toBe('true');
    expect(flag('intonly')).toBe('false');
  });

  it('Admin: admin-or-above + write but not super', async () => {
    await renderWithRoles(['Admin']);
    expect(flag('super')).toBe('false');
    expect(flag('admin')).toBe('true');
    expect(flag('write')).toBe('true');
    expect(flag('intonly')).toBe('false');
  });

  it('Recruiter: write only — not admin-or-above, not interviewer-only', async () => {
    await renderWithRoles(['Recruiter']);
    expect(flag('admin')).toBe('false');
    expect(flag('write')).toBe('true');
    expect(flag('intonly')).toBe('false');
  });

  it('Interviewer: no write/admin, is interviewer-only', async () => {
    await renderWithRoles(['Interviewer']);
    expect(flag('admin')).toBe('false');
    expect(flag('write')).toBe('false');
    expect(flag('intonly')).toBe('true');
  });

  it('no session: everything false (interviewer-only requires a user)', async () => {
    await renderWithRoles(null);
    expect(flag('super')).toBe('false');
    expect(flag('admin')).toBe('false');
    expect(flag('write')).toBe('false');
    expect(flag('intonly')).toBe('false');
  });

  it('multiple roles combine (Recruiter + Interviewer → write, not interviewer-only)', async () => {
    await renderWithRoles(['Recruiter', 'Interviewer']);
    expect(flag('write')).toBe('true');
    expect(flag('intonly')).toBe('false');
  });
});

describe('AuthContext: one person never sees what another left behind (#281)', () => {
  const session = (userId: number) => ({
    token: 't', userId, name: `User ${userId}`, email: `u${userId}@x.io`, roles: ['Admin'] as Role[], mustChangePassword: false, expiresAt: '',
  });

  /** Reads the cache as a page would, and notes what it held when each user first appeared. */
  const seen: Record<string, unknown> = {};
  function Page() {
    const { user, login: signIn, logout: signOut, refresh } = useAuth();
    if (user && !(user.id in seen)) seen[user.id] = queryClient.getQueryData(['notifications']);
    return (
      <div>
        <span data-testid="user">{user?.name ?? 'nobody'}</span>
        <button onClick={() => void signIn({ email: 'b', password: 'b' })}>Sign in</button>
        <button onClick={() => void signOut()}>Sign out</button>
        <button onClick={() => void refresh()}>Refresh</button>
      </div>
    );
  }

  async function open(asUser: number) {
    vi.mocked(refreshSession).mockResolvedValue(session(asUser));
    render(<AuthProvider><Page /></AuthProvider>);
    await screen.findByText(`User ${asUser}`);
    queryClient.setQueryData(['notifications'], 'private to user 1');
  }

  beforeEach(() => {
    vi.clearAllMocks();
    queryClient.clear();
    for (const key of Object.keys(seen)) delete seen[key];
    vi.mocked(logout).mockResolvedValue(undefined);
    vi.mocked(login).mockResolvedValue(session(2));
  });

  it('empties the cache and tells everything else when signing out', async () => {
    const ended = vi.fn();
    const stop = onSessionEnd(ended);
    await open(1);
    expect(ended).not.toHaveBeenCalled(); // restoring a session is not the end of one

    await userEvent.click(screen.getByText('Sign out'));

    await screen.findByText('nobody');
    expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    expect(ended).toHaveBeenCalledTimes(1);
    stop();
  });

  it('starts a new user with an empty cache even without a sign-out first', async () => {
    await open(1);
    await userEvent.click(screen.getByText('Sign in'));

    await screen.findByText('User 2');
    expect(seen).toHaveProperty('2', undefined);
    expect(queryClient.getQueryData(['notifications'])).toBeUndefined();
  });

  it('empties it when the session cannot be renewed or belongs to someone else, and keeps it for the same person', async () => {
    await open(1);
    await userEvent.click(screen.getByText('Refresh'));
    await waitFor(() => expect(refreshSession).toHaveBeenCalledTimes(2));
    expect(queryClient.getQueryData(['notifications'])).toBe('private to user 1');

    vi.mocked(refreshSession).mockResolvedValue(session(2));
    await userEvent.click(screen.getByText('Refresh'));
    await screen.findByText('User 2');
    expect(queryClient.getQueryData(['notifications'])).toBeUndefined();

    queryClient.setQueryData(['notifications'], 'private to user 2');
    vi.mocked(refreshSession).mockResolvedValue(null);
    await userEvent.click(screen.getByText('Refresh'));
    await screen.findByText('nobody');
    await waitFor(() => expect(queryClient.getQueryData(['notifications'])).toBeUndefined());
  });
});
