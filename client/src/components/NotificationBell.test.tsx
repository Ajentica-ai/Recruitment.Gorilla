import { describe, it, expect, vi, beforeEach } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../test/renderWithProviders';
import { useLocation } from 'react-router-dom';
import NotificationBell from './NotificationBell';
import { getNotifications, markAllNotificationsRead, markNotificationRead } from '../services/api';

vi.mock('../services/api', () => ({
  getNotifications: vi.fn(),
  markNotificationRead: vi.fn(),
  markAllNotificationsRead: vi.fn(),
}));

// Whether the signed-in user still has to change a temporary password (#264).
const auth = vi.hoisted(() => ({ value: undefined as { mustChangePassword: boolean } | undefined }));
vi.mock('../auth/AuthContext', () => ({ useOptionalAuth: () => auth.value }));

describe('NotificationBell', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    auth.value = undefined;
    vi.mocked(getNotifications).mockResolvedValue({ items: [], unreadCount: 0 });
  });

  it('polls notifications for a normal user', async () => {
    auth.value = { mustChangePassword: false };
    renderWithProviders(<NotificationBell />);

    await waitFor(() => expect(getNotifications).toHaveBeenCalled());
  });

  it('makes no request while a password change is pending, since the API refuses everything else', async () => {
    auth.value = { mustChangePassword: true };
    renderWithProviders(<NotificationBell />);

    await new Promise((r) => setTimeout(r, 50));
    expect(getNotifications).not.toHaveBeenCalled();
  });

  it('says when the notifications could not be loaded, and tries again (#287)', async () => {
    vi.mocked(getNotifications).mockRejectedValueOnce(new Error('500'));
    renderWithProviders(<NotificationBell />);
    await userEvent.click(screen.getByRole('button', { name: 'Notifications' }));

    expect(await screen.findByRole('menuitem', { name: "Couldn't load your notifications." })).toBeInTheDocument();
    expect(screen.queryByText('No notifications.')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('menuitem', { name: 'Try again' }));
    expect(await screen.findByText('No notifications.')).toBeInTheDocument();
  });
});

describe('NotificationBell by keyboard (#289)', () => {
  const note = (id: number, isRead: boolean) => ({
    id, title: `Note ${id}`, message: `Message ${id}`, linkUrl: `/interviews/${id}`, isRead, createdAt: new Date().toISOString(),
  });
  const Path = () => <span data-testid="path">{useLocation().pathname}</span>;
  const open = async (items: ReturnType<typeof note>[]) => {
    vi.clearAllMocks();
    auth.value = undefined;
    vi.mocked(markNotificationRead).mockResolvedValue(undefined);
    vi.mocked(getNotifications).mockResolvedValue({ items, unreadCount: items.filter((n) => !n.isRead).length } as never);
    renderWithProviders(<><NotificationBell /><Path /></>);
    await waitFor(() => expect(getNotifications).toHaveBeenCalled());
    await userEvent.tab();
    await userEvent.keyboard('{Enter}');
    await screen.findByRole('menu');
  };

  it('reaches a notification with the arrows and opens it with Enter', async () => {
    await open([note(1, false), note(2, true)]);
    expect(await screen.findByRole('menuitem', { name: 'Mark all read' })).toHaveFocus();
    await userEvent.keyboard('{ArrowDown}');
    expect(screen.getByRole('menuitem', { name: /^Unread: ?Note 1/ })).toHaveFocus();
    expect(screen.getByRole('menuitem', { name: /^Note 2/ })).toBeInTheDocument();

    await userEvent.keyboard('{Enter}');
    expect(screen.getByTestId('path')).toHaveTextContent('/interviews/1');
    expect(markNotificationRead).toHaveBeenCalledWith(1);
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();
  });

  it('marks everything read, stays open and keeps the arrows working', async () => {
    await open([note(1, false), note(2, false)]);
    vi.mocked(markAllNotificationsRead).mockImplementation(async () => {
      vi.mocked(getNotifications).mockResolvedValue({ items: [note(1, true), note(2, true)], unreadCount: 0 } as never);
    });
    await userEvent.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('menuitem', { name: 'Mark all read' })).not.toBeInTheDocument());
    expect(markAllNotificationsRead).toHaveBeenCalledTimes(1);
    // The focused item is gone. Focus must land on what is left, not on the page behind the menu.
    await waitFor(() => expect(screen.getByRole('menuitem', { name: /^Note 1/ })).toHaveFocus());
    await userEvent.keyboard('{ArrowDown}');
    expect(screen.getByRole('menuitem', { name: /^Note 2/ })).toHaveFocus();
  });

  it('puts nothing clickable in the menu that the arrows cannot reach', async () => {
    await open([note(1, false)]);
    expect(screen.getByRole('menu').querySelectorAll('button, a, input')).toHaveLength(0);
  });
});
