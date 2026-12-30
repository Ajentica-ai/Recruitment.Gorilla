import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { AxiosError, AxiosHeaders } from 'axios';
import { Route, Routes } from 'react-router-dom';

import { AuthContext } from '../auth/AuthContext';
import AppShell from '../components/shell/AppShell';
import ConfirmModal from '../components/common/ConfirmModal';
import LeaveQuestion from '../components/common/LeaveQuestion';
import RowActions, { RowAction } from '../components/common/RowActions';
import { Button } from '../components/ui/button';
import MaintenanceTab from '../pages/configuration/MaintenanceTab';
import { getMaintenance, setMaintenance } from '../services/api';
import { renderWithProviders } from '../test/renderWithProviders';
import { ThemeProvider } from '../theme/ThemeContext';
import { isMaintenanceError, ReadOnlyContext } from './readOnly';

vi.mock('../services/api', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../services/api')>()),
  getMaintenance: vi.fn(),
  setMaintenance: vi.fn(),
  getNotifications: vi.fn().mockResolvedValue({ items: [], unreadCount: 0 }),
  getDraftBatches: vi.fn().mockResolvedValue([]),
  getCandidateDrafts: vi.fn().mockResolvedValue({ items: [], totalPending: 0 }),
}));

const status = (enabled: boolean) => ({ enabled, updatedAt: '2026-12-30T10:00:00Z' });

type Auth = NonNullable<React.ContextType<typeof AuthContext>>;
const auth = (admin: boolean, mustChangePassword = false) =>
  ({
    isAuthenticated: true,
    user: { id: 1, name: 'Test', email: 't@x.io', roles: [admin ? 'Admin' : 'Interviewer'], mustChangePassword },
    isAdminOrAbove: admin,
    mustChangePassword,
    hasRole: () => admin,
    hasAnyRole: () => admin,
  }) as unknown as Auth;

const renderShell = (value: Auth) =>
  renderWithProviders(
    <ThemeProvider>
      <AuthContext.Provider value={value}>
        <Routes>
          <Route element={<AppShell />}>
            <Route path="*" element={<><Button write>Save</Button><Button>Search</Button></>} />
          </Route>
        </Routes>
      </AuthContext.Provider>
    </ThemeProvider>,
  );

beforeEach(() => vi.clearAllMocks());

describe('the shell in maintenance mode', () => {
  it('warns everyone and disables only the buttons that write', async () => {
    vi.mocked(getMaintenance).mockResolvedValue(status(true));
    renderShell(auth(false));
    expect(await screen.findByText('The platform is under maintenance.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Search' })).toBeEnabled();
    expect(screen.queryByRole('link', { name: 'Manage maintenance mode' })).not.toBeInTheDocument();
  });

  it('points an admin to the switch', async () => {
    vi.mocked(getMaintenance).mockResolvedValue(status(true));
    renderShell(auth(true));
    expect(await screen.findByRole('link', { name: 'Manage maintenance mode' })).toHaveAttribute(
      'href',
      '/configuration?tab=maintenance',
    );
  });

  it('shows nothing and disables nothing when it is off', async () => {
    vi.mocked(getMaintenance).mockResolvedValue(status(false));
    renderShell(auth(true));
    await waitFor(() => expect(getMaintenance).toHaveBeenCalled());
    expect(screen.getByRole('button', { name: 'Save' })).toBeEnabled();
    expect(screen.queryByText('The platform is under maintenance.')).not.toBeInTheDocument();
  });

  it('does not ask while a temporary password is pending', () => {
    renderShell(auth(false, true));
    expect(getMaintenance).not.toHaveBeenCalled();
  });
});

describe('write controls', () => {
  it('disables a write row action', async () => {
    renderWithProviders(
      <ReadOnlyContext.Provider value={true}>
        <RowActions><RowAction write onClick={vi.fn()}>Delete</RowAction></RowActions>
      </ReadOnlyContext.Provider>,
    );
    await userEvent.click(screen.getByRole('button', { name: 'Row actions' }));
    expect(await screen.findByRole('menuitem', { name: 'Delete' })).toHaveAttribute('aria-disabled', 'true');
  });

  it('disables confirming but not cancelling', () => {
    renderWithProviders(
      <ReadOnlyContext.Provider value={true}>
        <ConfirmModal show title="Delete?" onConfirm={vi.fn()} onCancel={vi.fn()}>Sure?</ConfirmModal>
      </ReadOnlyContext.Provider>,
    );
    expect(screen.getByRole('button', { name: 'Delete' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled();
  });

  it('never holds someone on a page with unsaved work', async () => {
    const leave = vi.fn();
    renderWithProviders(
      <ReadOnlyContext.Provider value={true}>
        <LeaveQuestion warning={{ title: 'Leave?', message: 'Not saved.', leaveLabel: 'Leave' }} onLeave={leave} onStay={vi.fn()} />
      </ReadOnlyContext.Provider>,
    );
    await userEvent.click(screen.getByRole('button', { name: 'Leave' }));
    expect(leave).toHaveBeenCalled();
  });
});

describe('MaintenanceTab', () => {
  it('turns it on only after confirming', async () => {
    vi.mocked(getMaintenance).mockResolvedValue({ enabled: false, updatedAt: null });
    vi.mocked(setMaintenance).mockResolvedValue(status(true));
    renderWithProviders(<MaintenanceTab />);
    await userEvent.click(await screen.findByRole('button', { name: 'Turn on maintenance mode' }));
    expect(setMaintenance).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole('button', { name: 'Turn on' }));
    expect(await screen.findByRole('button', { name: 'Turn off maintenance mode' })).toBeInTheDocument();
    expect(vi.mocked(setMaintenance).mock.calls[0][0]).toBe(true);
  });

  it('can be turned off while everything else is read-only', async () => {
    vi.mocked(getMaintenance).mockResolvedValue(status(true));
    vi.mocked(setMaintenance).mockResolvedValue(status(false));
    renderWithProviders(<ReadOnlyContext.Provider value={true}><MaintenanceTab /></ReadOnlyContext.Provider>);
    await userEvent.click(await screen.findByRole('button', { name: 'Turn off maintenance mode' }));
    expect(await screen.findByText('Maintenance mode is off.')).toBeInTheDocument();
    expect(vi.mocked(setMaintenance).mock.calls[0][0]).toBe(false);
  });

  it('says why when the change fails', async () => {
    vi.mocked(getMaintenance).mockResolvedValue(status(true));
    vi.mocked(setMaintenance).mockRejectedValue(new Error('down'));
    renderWithProviders(<MaintenanceTab />);
    await userEvent.click(await screen.findByRole('button', { name: 'Turn off maintenance mode' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not change maintenance mode.');
  });
});

describe('isMaintenanceError', () => {
  const error = (code: number, data: unknown) =>
    new AxiosError('x', undefined, undefined, undefined, {
      status: code, data, statusText: '', headers: {}, config: { headers: new AxiosHeaders() },
    });

  it('recognises the refusal and not another 503', () => {
    expect(isMaintenanceError(error(503, { code: 'maintenance' }))).toBe(true);
    expect(isMaintenanceError(error(503, '<html>'))).toBe(false);
    expect(isMaintenanceError(error(400, { code: 'maintenance' }))).toBe(false);
  });
});
